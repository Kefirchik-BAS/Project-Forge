using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ProjectForge.Editor;

public sealed partial class MainWindow
{
    /// <summary>Applies or removes a selected body's distance constraint as one scene history entry.</summary>
    private async void OnDistanceJointClick(object? sender, RoutedEventArgs args)
    {
        if (ProtectedSelection() || _currentScene is not { } scene || _dragEntityId.HasValue ||
            _switching || _confirming || _saving || _selectedEntityId is not Guid id) return;
        var source = scene.Entities.FirstOrDefault(e => e.Id == id);
        if (source is null) return;
        var dialog = new DistanceJointWindow(source,scene.Entities);
        var result = await dialog.ShowDialog<DistanceJointWindow.Result?>(this);
        if (result is null || !ReferenceEquals(scene,_currentScene) || id != _selectedEntityId ||
            SceneDistanceJoint2D.Read(source) == result.Value) return;
        try
        {
            var entities = scene.Entities.Select(e => e.Id == id ? SceneDistanceJoint2D.Write(e,result.Value) : e).ToArray();
            SceneDistanceJoint2D.ValidateScene(entities);
            RememberScene(); _currentScene = scene with { Entities = entities };
            RefreshHierarchy(id); SetStatus(EditorLocalization.Get("JointSaved"));
        }
        catch (InvalidDataException ex) { SetStatus(ex.Message); }
    }

    /// <summary>Shows authored joint anchors for selected or visible-collider entities; the overlay is not a collider.</summary>
    private void DrawDistanceJoints(ForgeSceneEntity[] entities)
    {
        bool showAll = ShowBoxes.IsChecked == true;
        // The scene admission validator checks every joint independently of this editor overlay.
        if (!showAll && _selectedEntityId is null && _groupSelection.Length == 0) return;
        Dictionary<Guid, ForgeSceneEntity>? lookup = null;
        foreach (var e in entities)
        {
            if (_hiddenObjects.Contains(e.Id) || SceneDistanceJoint2D.Read(e) is not { } joint ||
                (!showAll && !IsSelected(e.Id) && !IsSelected(joint.Target)) || _hiddenObjects.Contains(joint.Target)) continue;
            // Do not allocate an index for an ordinary scene with no visible joint guides.
            lookup ??= entities.ToDictionary(item => item.Id);
            if (!lookup.TryGetValue(joint.Target, out var target)) continue;
            Point first = DistanceJointWindow.Anchor(ForgeSceneTransform2D.Read(e),joint.AnchorX,joint.AnchorY);
            Point last = DistanceJointWindow.Anchor(ForgeSceneTransform2D.Read(target),joint.TargetAnchorX,joint.TargetAnchorY);
            Point Screen(Point p) => new(SceneCanvas.Bounds.Width/2+_cameraOffset.X+p.X*_cameraZoom,
                SceneCanvas.Bounds.Height/2+_cameraOffset.Y+p.Y*_cameraZoom);
            var brush = new SolidColorBrush(Color.Parse(joint.Spring ? "#85F4DB" : "#B7A1FF"));
            SceneCanvas.Children.Add(new Line { Name = "DistanceJointGuide", StartPoint = Screen(first), EndPoint = Screen(last),
                IsHitTestVisible = false, Stroke = brush, StrokeThickness = 2,
                Opacity = e.Enabled && target.Enabled ? 1 : .4 });
        }
    }
}
