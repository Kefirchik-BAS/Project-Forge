using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private sealed record ArmedPrefab(ForgeProjectManifest Project, ForgeSceneManifest Scene, PrefabPlacementPlan Plan,PrefabCatalogPreview? Reviewed=null);
    private ArmedPrefab? _prefabPlacement;

    private async void OnPlacePrefabClick(object? sender, RoutedEventArgs e) => await ArmPrefabPlacementAsync(false);
    private async void OnPlaceLinkedPrefabClick(object? sender, RoutedEventArgs e) => await ArmPrefabPlacementAsync(true);

    /// <summary>Load the bounded source without creating authored objects, then arm a camera-aware one-shot tool.</summary>
    private async Task<bool> ArmPrefabPlacementAsync(bool linked,PrefabCatalogPreview? reviewed=null)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene ||
            PrefabFilesList.SelectedItem is not string file || _saving || _switching || _confirming ||
            _dragEntityId.HasValue || _isPanning || _marquee is not null || _hierarchyDrag is not null ||
            _dockPointer is not null || _brushStroke is not null) return false;
        CancelSpritePlacement();
        _switching = true; IsEnabled = false;
        try
        {
            var plan = await _projectService.PreparePrefabPlacementAsync(project, file, linked);
            if(reviewed is not null)
            {
                if(plan.FileName!=reviewed.Row.File||plan.PrefabId!=reviewed.Row.Id||!plan.Bytes.AsSpan().SequenceEqual(reviewed.Bytes))
                    throw new InvalidDataException(EditorLocalization.Get("PrefabCatalogStale"));
                await _projectService.ConfirmPrefabCatalogPreviewAsync(project,reviewed,true);
            }
            foreach (var copy in plan.Copies) ValidatePrefabAssets(project, copy);
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene) ||
                !string.Equals(file, PrefabFilesList.SelectedItem as string, StringComparison.Ordinal)) return false;
            _prefabPlacement = new(project, scene, plan, reviewed);
            SpritePlacementHint.IsVisible = true;
            SpritePlacementMessage.Text = EditorLocalization.Format("PrefabPlacementHint", plan.Copies.Length);
            SetStatus(SpritePlacementMessage.Text);
            return true;
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("PrefabFailed"), error); return false; }
        finally { IsEnabled = true; _switching = false; }
    }

    /// <summary>Translate every stored world pose by one common delta, anchoring the template root to the click.</summary>
    private static ForgeSceneEntity[]? TranslatePrefab(PrefabPlacementPlan plan, ForgeTransform2D anchor)
    {
        var root = ForgeSceneTransform2D.Read(plan.Copies.Single(e => e.ParentId is null));
        double dx = anchor.PositionX - root.PositionX, dy = anchor.PositionY - root.PositionY;
        var translated = new ForgeSceneEntity[plan.Copies.Length];
        for (int i = 0; i < translated.Length; i++)
        {
            var pose = ForgeSceneTransform2D.Read(plan.Copies[i]);
            double x = pose.PositionX + dx, y = pose.PositionY + dy;
            if (!double.IsFinite(x) || !double.IsFinite(y) || Math.Abs(x) > 10000 || Math.Abs(y) > 10000) return null;
            translated[i] = ForgeSceneTransform2D.Write(plan.Copies[i], pose with { PositionX = x, PositionY = y });
        }
        return translated;
    }

    /// <summary>Draw reusable, noninteractive bounds on a separate overlay, never in the authored canvas.</summary>
    private void UpdatePrefabPlacementGhost(Point point, bool snap)
    {
        if (_prefabPlacement is not { } armed) return;
        if (!ReferenceEquals(armed.Project, _currentProject) || !ReferenceEquals(armed.Scene, _currentScene))
        { CancelPrefabPlacement(); return; }
        if (PlacementTransform(point, snap) is not { } anchor) { PrefabPlacementCanvas.Children.Clear(); return; }
        var root = ForgeSceneTransform2D.Read(armed.Plan.Copies.Single(e => e.ParentId is null));
        double dx = anchor.PositionX - root.PositionX, dy = anchor.PositionY - root.PositionY;
        for (int i = 0; i < armed.Plan.Copies.Length; i++)
        {
            var copy = armed.Plan.Copies[i]; var stored = ForgeSceneTransform2D.Read(copy);
            var pose = stored with { PositionX = stored.PositionX + dx, PositionY = stored.PositionY + dy };
            if (!double.IsFinite(pose.PositionX) || !double.IsFinite(pose.PositionY) ||
                Math.Abs(pose.PositionX) > 10000 || Math.Abs(pose.PositionY) > 10000)
            { PrefabPlacementCanvas.Children.Clear(); return; }
            var size = MarkerSize(copy, pose); var center = ScreenCenter(pose);
            Border box;
            if (i < PrefabPlacementCanvas.Children.Count) box = (Border)PrefabPlacementCanvas.Children[i];
            else
            {
                box = new Border { IsHitTestVisible = false, BorderBrush = Brushes.Orange, BorderThickness = new Thickness(2),
                    Background = new SolidColorBrush(Color.FromArgb(48, 255, 171, 116)), RenderTransformOrigin = new RelativePoint(.5, .5, RelativeUnit.Relative) };
                PrefabPlacementCanvas.Children.Add(box);
            }
            box.Width = size.Width; box.Height = size.Height;
            box.RenderTransform = new RotateTransform(pose.RotationDegrees);
            Canvas.SetLeft(box, center.X - size.Width / 2); Canvas.SetTop(box, center.Y - size.Height / 2);
        }
    }

    /// <summary>Cancel the transient mode and ghost without authoring or touching the source file.</summary>
    private void CancelPrefabPlacement()
    {
        if (_prefabPlacement is null) return;
        _prefabPlacement = null;
        PrefabPlacementCanvas.Children.Clear();
        SpritePlacementHint.IsVisible = false;
    }

    /// <summary>Revalidate project, scene, source and dependencies; publish the entire translated branch in one Undo.</summary>
    private async Task<bool> CommitPrefabPlacementAsync(Point point, bool snap)
    {
        if (_prefabPlacement is not { } armed || _saving || _switching || _confirming) return false;
        if (!ReferenceEquals(armed.Project, _currentProject) || !ReferenceEquals(armed.Scene, _currentScene))
        { CancelPrefabPlacement(); SetStatus(EditorLocalization.Get("PrefabPlacementStale")); return false; }
        if (PlacementTransform(point, snap) is not { } anchor || TranslatePrefab(armed.Plan, anchor) is not { } copies)
        { SetStatus(EditorLocalization.Get("PrefabPlacementBounds")); return false; }
        CancelPrefabPlacement();
        _switching = true; IsEnabled = false;
        try
        {
            await _projectService.ConfirmPrefabPlacementAsync(armed.Project, armed.Plan);
            if(armed.Reviewed is {} reviewed)await _projectService.ConfirmPrefabCatalogPreviewAsync(armed.Project,reviewed,true);
            if (!ReferenceEquals(armed.Project, _currentProject) || !ReferenceEquals(armed.Scene, _currentScene) ||
                !string.Equals(PrefabFilesList.SelectedItem as string, armed.Plan.FileName, StringComparison.Ordinal))
            { SetStatus(EditorLocalization.Get("PrefabPlacementStale")); return false; }
            foreach (var copy in copies) ValidatePrefabAssets(armed.Project, copy);
            var entities = armed.Scene.Entities.Concat(copies).ToArray();
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();
            _currentScene = armed.Scene with { Entities = entities };
            RefreshHierarchy(copies.Single(e => e.ParentId is null).Id);
            SetStatus(copies.Length > 1 ? EditorLocalization.Format("PrefabBranchInserted", copies.Length) :
                EditorLocalization.Get(armed.Plan.Linked ? "LinkedPrefabInserted" : "PrefabInserted"));
            return true;
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("PrefabFailed"), error); return false; }
        finally { IsEnabled = true; _switching = false; RefreshPrefabReplacementAction(); }
    }
}
