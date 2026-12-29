using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Input.Raw;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual template buttons and real viewport pointer events, not direct scene mutation.</summary>
    private async Task VerifyPrefabPlacementAsync(DirectoryInfo root)
    {
        await VerifyPrefabCatalogAsync(root);
        var project = await _projectService.CreateAsync(root.FullName, "Prefab placement");
        var parent = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Root" },
            new ForgeTransform2D(10, 20, 15, 2, 1));
        var child = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Child", ParentId = parent.Id },
            new ForgeTransform2D(42, 4, 25, 1, 2));
        string branch = await _projectService.CreateBranchPrefabAsync(project, "Branch place", [parent, child], parent.Id);
        string single = await _projectService.CreatePrefabAsync(project, "Single place", parent);
        await ShowProjectAsync(project);
        project = _currentProject!;
        var baseline = _currentScene!;
        string path = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Prefabs", branch);
        byte[] source = File.ReadAllBytes(path), saved = File.ReadAllBytes(baseline.SceneFilePath);
        ResetHistory(); RefreshHierarchy();
        async Task Until(Func<bool> predicate, string error)
        {
            for (int i = 0; i < 250; i++) { if (predicate()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        async Task Arm(string file, Button button)
        {
            RefreshPrefabs(file);
            await Until(() => button.IsEnabled && Equals(PrefabFilesList.SelectedItem, file), "Prefab action unavailable");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(() => _prefabPlacement is not null && !_switching, "Prefab placement failed to arm");
        }
        await Until(() => SceneCanvas.Bounds.Width > 200 && SceneCanvas.Bounds.Height > 200, "Scene canvas not laid out");
        var point = new Point(SceneCanvas.Bounds.Width * 0.62, SceneCanvas.Bounds.Height * 0.43);
        var windowPoint = SceneCanvas.TranslatePoint(point, this)!.Value;
        var pointer = new Pointer(701, PointerType.Mouse, true);
        void Move() => SceneCanvas.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent, SceneCanvas,
            pointer, this, windowPoint, 1, new PointerPointProperties(RawInputModifiers.None, PointerUpdateKind.Other), KeyModifiers.Shift));
        void Click() => SceneCanvas.RaiseEvent(new PointerPressedEventArgs(SceneCanvas, pointer, this, windowPoint, 2,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton, PointerUpdateKind.LeftButtonPressed), KeyModifiers.Shift, 1));
        void Unchanged()
        {
            if (!ReferenceEquals(baseline, _currentScene) || UndoMenu.IsEnabled || HasChanges ||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved))
                throw new Exception("Unconfirmed placement altered scene/history/files");
        }

        await Arm(branch, PlacePrefabButton); Move();
        if (PrefabPlacementCanvas.Children.Count != 2 || !SpritePlacementHint.IsVisible || PlaceLinkedPrefabButton.IsEnabled)
            throw new Exception("Branch ghost/linked action incorrect");
        await Task.Delay(120); CaptureTestWindow(this, "prefab-branch-placement");
        SceneCanvas.RaiseEvent(new PointerPressedEventArgs(SceneCanvas, pointer, this, windowPoint, 3,
            new PointerPointProperties(RawInputModifiers.RightMouseButton, PointerUpdateKind.RightButtonPressed), KeyModifiers.None, 1));
        if (_prefabPlacement is not null || PrefabPlacementCanvas.Children.Count != 0) throw new Exception("Right click did not cancel");
        Unchanged();

        await Arm(branch, PlacePrefabButton);
        File.WriteAllBytes(path, source.Concat(new byte[] { 32 }).ToArray());
        Click();
        await Until(() => _prefabPlacement is null && !_switching, "Stale prefab commit did not finish");
        Unchanged(); File.WriteAllBytes(path, source);

        await Arm(branch, PlacePrefabButton); Move();
        var expected = PlacementTransform(point, true)!.Value;
        Click();
        await Until(() => _currentScene!.Entities.Length == baseline.Entities.Length + 2 && !_switching, "Branch placement failed");
        var copies = _currentScene!.Entities[^2..];
        var placed = copies.Single(e => e.ParentId is null); var descendant = copies.Single(e => e.ParentId == placed.Id);
        var placedPose = ForgeSceneTransform2D.Read(placed); var childPose = ForgeSceneTransform2D.Read(descendant);
        if (placedPose != new ForgeTransform2D(expected.PositionX, expected.PositionY, 15, 2, 1) ||
            childPose != new ForgeTransform2D(expected.PositionX + 32, expected.PositionY - 16, 25, 1, 2) ||
            placed.Id == parent.Id || descendant.Id == child.Id || !UndoMenu.IsEnabled ||
            !File.ReadAllBytes(path).SequenceEqual(source) || !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved))
            throw new Exception("Branch pose, identity, link or source bytes wrong");
        MoveHistory(false); Unchanged();
        await Arm(single, PlaceLinkedPrefabButton); Click();
        await Until(() => _currentScene!.Entities.Length == baseline.Entities.Length + 1 && !_switching, "Linked placement failed");
        var linked = _currentScene!.Entities[^1];
        if (linked.PrefabInstance is null || PrefabInstanceRules.CountOverrides(linked) != 0 ||
            ForgeSceneTransform2D.Read(linked) != placedPose) throw new Exception("Linked placement lost source or pose");
        MoveHistory(false); Unchanged();
    }
}
