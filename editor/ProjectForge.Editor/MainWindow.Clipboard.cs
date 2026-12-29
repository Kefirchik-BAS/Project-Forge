using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    // Scene edits replace entity records, so the clipboard retains the original snapshot.
    private ForgeSceneEntity[] _objectClipboard = [];
    private Guid? _clipboardScene;
    private readonly Scene3DClipboard _scene3DClipboard=new();

    /// <summary>Project-relative asset references must not cross project boundaries.</summary>
    private void ClearObjectClipboard()
    {
        _objectClipboard = [];
        _clipboardScene = null;
        _scene3DClipboard.Clear();
        ClearInspectorTransformClipboard();
        PasteObjectsMenu.IsEnabled = PasteOriginalMenu.IsEnabled = false;
    }

    /// <summary>Routes menu items through the keyboard command implementations.</summary>
    private void OnObjectClipboardClick(object? sender, RoutedEventArgs args)
    {
        if (sender == FocusObjectsMenu) FocusSelection();
        else if (sender == PasteObjectsMenu || sender == PasteOriginalMenu) PasteSelection(sender == PasteOriginalMenu);
        else CopySelection(sender == CutObjectsMenu);
    }

    /// <summary>Frames just the current selection, including objects outside the viewport.</summary>
    private void FocusSelection()
    {
        if (_currentScene is null || _dragEntityId.HasValue || _marquee is not null) return;
        var ids = SelectedIds().ToHashSet();
        var objects = _currentScene.Entities.Where(e => ids.Contains(e.Id)).ToArray();
        if (objects.Length == 0) { SetStatus(EditorLocalization.Get("SelectForClipboard")); return; }
        FitObjects(objects);
        SceneCanvas.Focus();
    }

    /// <summary>Captures layer order before using the existing undoable delete command for a cut.</summary>
    private void CopySelection(bool cut)
    {
        if (_currentScene is null || _dragEntityId.HasValue || _marquee is not null || _switching || _confirming || _saving) return;
        var ids = SelectedIds().ToHashSet();
        if (cut && ProtectedSelection()) return;
        var items = _currentScene.Entities.Where(e => ids.Contains(e.Id)).ToArray();
        if (items.Length == 0) { SetStatus(EditorLocalization.Get("SelectForClipboard")); return; }
        _objectClipboard = items;
        _clipboardScene = _currentScene.SceneId;
        PasteObjectsMenu.IsEnabled = PasteOriginalMenu.IsEnabled = true;
        if (cut) OnDeleteObjectClick(this, new RoutedEventArgs());
        SetStatus(EditorLocalization.Format(cut ? "ObjectsCut" : "ObjectsCopied", items.Length));
    }

    /// <summary>Capture the same world anchor as sprite placement, plus the exact local clipboard and destination.
    /// This is deliberately separate from ordinary center/original-position paste.</summary>
    private MenuItem? PasteHereMenu(ContextMenu menu, Point point, bool snap)
    {
        if (!CanUseSceneSelectionSets() || _bindingBusy || _importingSprites ||
            _currentProject is not { } project || _currentScene is not { } scene ||
            ScenePrimitives3D.Read(scene).Length != 0 || _objectClipboard.Length == 0 ||
            !new Rect(SceneCanvas.Bounds.Size).Contains(point) || PlacementTransform(point, snap) is not { } anchor)
            return null;
        var clipboard = _objectClipboard;
        var clipboardScene = _clipboardScene;
        var item = new MenuItem { Name = "PasteObjectsHere", Header = EditorLocalization.Format("PasteObjectsHere", clipboard.Length) };
        ToolTip.SetTip(item, EditorLocalization.Get("PasteObjectsHereHelp"));
        item.Click += (_, _) =>
        {
            if (!menu.IsOpen) return;
            menu.Close();
            if (!CanUseSceneSelectionSets() || _bindingBusy || _importingSprites ||
                !ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene) ||
                !ReferenceEquals(clipboard, _objectClipboard) || clipboardScene != _clipboardScene)
            {
                SetStatus(EditorLocalization.Get("PasteObjectsHereStale"), warning: true);
                return;
            }
            PasteSelection(original: false, anchor: anchor);
        };
        return item;
    }

    /// <summary>Inserts fresh identities, preserving internal links and only valid same-scene external parents.
    /// A context anchor places the whole group's origin bounds at the reviewed point, never truncating its offset.</summary>
    private void PasteSelection(bool original, ForgeTransform2D? anchor = null)
    {
        if (_currentScene is null || _dragEntityId.HasValue || _marquee is not null || _switching || _confirming || _saving) return;
        if (_objectClipboard.Length == 0) { SetStatus(EditorLocalization.Get("ObjectClipboardEmpty")); return; }
        var valid = _objectClipboard.Select(e => e.Id).ToHashSet();
        if (_clipboardScene == _currentScene.SceneId) valid.UnionWith(_currentScene.Entities.Select(e => e.Id));
        var sources = _objectClipboard.Select(e => e.ParentId is Guid parent && !valid.Contains(parent)
            ? e with { ParentId = null } : e).ToArray();
        (double X, double Y) delta = (0, 0);
        if (!original)
        {
            var positions = sources.Select(e => ForgeSceneTransform2D.Read(e)).ToArray();
            var x = -_cameraOffset.X / _cameraZoom - (positions.Min(t => t.PositionX) + positions.Max(t => t.PositionX)) / 2;
            var y = -_cameraOffset.Y / _cameraZoom - (positions.Min(t => t.PositionY) + positions.Max(t => t.PositionY)) / 2;
            if (anchor is { } target)
            {
                if (!InspectorTransformRules.IsValid(target) || positions.Any(p => !InspectorTransformRules.IsValid(p)))
                { SetStatus(EditorLocalization.Get("PasteObjectsHereBounds"), warning: true); return; }
                x = target.PositionX - (positions.Min(t => t.PositionX) + positions.Max(t => t.PositionX)) / 2;
                y = target.PositionY - (positions.Min(t => t.PositionY) + positions.Max(t => t.PositionY)) / 2;
            }
            else if (_snapAlways)
            {
                x = SnapWorld(positions[0].PositionX + x) - positions[0].PositionX;
                y = SnapWorld(positions[0].PositionY + y) - positions[0].PositionY;
            }
            delta = LimitGroupDelta(positions, x, y);
            if (anchor.HasValue && delta != (x, y))
            { SetStatus(EditorLocalization.Get("PasteObjectsHereBounds"), warning: true); return; }
        }
        var copies = CopyObjects(sources, delta);
        var entities = _currentScene.Entities.Concat(copies).ToArray();
        if (anchor.HasValue)
        {
            // Validate the entire destination before adding anything. Reuse normal clipboard parent and joint
            // remapping, including removal of external joint endpoints instead of attaching to original objects.
            try
            {
                SceneDistanceJoint2D.ValidateScene(entities);
                SceneLighting2D.Validate(entities);
                SceneShadow2D.Validate(entities);
                SceneParticleEmitter.ValidateScene(entities);
                _ = SceneHierarchy2D.Validate(entities);
            }
            catch (InvalidDataException error)
            {
                Log(error.Message);
                SetStatus(EditorLocalization.Get("PasteObjectsHereInvalid"), warning: true);
                return;
            }
        }
        RememberScene();
        _currentScene = _currentScene with { Entities = entities };
        RefreshHierarchy(selectionIds: copies.Select(e => e.Id).ToArray());
        SceneCanvas.Focus();
        SetStatus(EditorLocalization.Format("ObjectsPasted", copies.Length));
    }
}
