using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private sealed record HierarchyDragSession(ForgeProjectManifest Project, ForgeSceneManifest Scene,
        Guid[] Selection, Guid[] Moving, HashSet<Guid> Eligible, IPointer Pointer, TextBlock Handle, Point Start)
    {
        internal bool Dragging { get; set; }
        internal Grid? Highlight { get; set; }
    }

    private HierarchyDragSession? _hierarchyDrag;
    private static readonly IBrush HierarchyDropBrush = new SolidColorBrush(Color.Parse("#66442B"));
    private static readonly Cursor HierarchyDragCursor = new(StandardCursorType.Hand);

    /// <summary>A dedicated handle is distinct from ordinary list selection and fold arrows.</summary>
    private TextBlock BuildHierarchyDragHandle(Guid id)
    {
        var handle = new TextBlock { Name = "HierarchyDragHandle", Tag = id, Text = "⋮⋮",
            Background = Brushes.Transparent, Foreground = Brushes.DarkGray, Cursor = HierarchyDragCursor,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Stretch,
            TextAlignment = TextAlignment.Center, IsEnabled = !_renderedHierarchySearch };
        ToolTip.SetTip(handle, EditorLocalization.Get("HierarchyDragHelp"));
        Avalonia.Automation.AutomationProperties.SetName(handle, EditorLocalization.Get("HierarchyDragTitle"));
        handle.PointerPressed += OnHierarchyDragPressed;
        handle.PointerMoved += OnHierarchyDragMoved;
        handle.PointerReleased += OnHierarchyDragReleased;
        handle.PointerCaptureLost += (_, args) =>
        {
            if (_hierarchyDrag is { } drag && drag.Pointer == args.Pointer) CancelHierarchyDrag();
        };
        return handle;
    }

    /// <summary>Protect all moved branches, including a locked descendant not explicitly selected.</summary>
    private static bool HierarchyDragBranchesUnlocked(ForgeSceneEntity[] entities, HashSet<Guid> roots, IReadOnlySet<Guid> locked)
    {
        if (locked.Count == 0) return true;
        var byId = entities.ToDictionary(entity => entity.Id);
        foreach (var id in locked)
        {
            if (!byId.ContainsKey(id)) continue;
            for (Guid? p = id; p.HasValue; p = byId[p.Value].ParentId)
                if (roots.Contains(p.Value)) return false;
        }
        return true;
    }

    /// <summary>Only a stable unfiltered tree may accept a drag; no competing edit gesture or modal.</summary>
    private bool CanStartHierarchyDrag() => CanUseResources() && HierarchyTreeToggle.IsChecked == true &&
        string.IsNullOrWhiteSpace(SceneHierarchySearch.Text) && !_isPanning && _brushStroke is null &&
        _eraseOperation is null && _dockPointer is null;

    /// <summary>Snapshot the exact source scope without selecting or editing on button press.</summary>
    private void OnHierarchyDragPressed(object? sender, PointerPressedEventArgs args)
    {
        if (sender is not TextBlock { Tag: Guid id } handle || args.Pointer.Type != PointerType.Mouse ||
            !args.GetCurrentPoint(handle).Properties.IsLeftButtonPressed || args.KeyModifiers != KeyModifiers.None)
            return;
        args.Handled = true;
        if (_hierarchyDrag is not null || !CanStartHierarchyDrag() ||
            _currentProject is not { } project || _currentScene is not { } scene) return;
        try
        {
            var selection = SelectedIds();
            Guid[] moving = selection.Contains(id) ? selection : [id];
            var roots = SceneHierarchy2D.MoveRoots(scene.Entities, moving.ToHashSet()).ToHashSet();
            if (!HierarchyDragBranchesUnlocked(scene.Entities, roots, _fixedObjects))
            { SetStatus(EditorLocalization.Get("ProtectedSelection")); return; }
            var eligible = SceneHierarchy2D.ParentChoices(scene.Entities, roots, _fixedObjects)
                .Select(row => row.Entity.Id).ToHashSet();
            _hierarchyDrag = new(project, scene, selection, moving, eligible, args.Pointer, handle, args.GetPosition(this));
            args.Pointer.Capture(handle);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("HierarchyDragTitle"), error); }
    }

    /// <summary>A stale scene, selection, tree mode, filter or modal invalidates the entire gesture.</summary>
    private bool HierarchyDragScopeMatches(HierarchyDragSession drag) => CanStartHierarchyDrag() &&
        ReferenceEquals(drag.Project, _currentProject) && ReferenceEquals(drag.Scene, _currentScene) &&
        drag.Selection.SequenceEqual(SelectedIds());

    /// <summary>Resolve the exact visible row under the pointer, not a row label or stale index.</summary>
    private (ForgeSceneEntity Entity, Grid Row)? HierarchyDragTarget(PointerEventArgs args)
    {
        var point = args.GetPosition(SceneHierarchyList);
        if (!new Rect(SceneHierarchyList.Bounds.Size).Contains(point) ||
            SceneHierarchyList.InputHitTest(point) is not Visual hit) return null;
        var item = hit.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault();
        if (item?.Content is not ForgeSceneEntity entity) return null;
        var row = item.GetVisualDescendants().OfType<Grid>()
            .FirstOrDefault(grid => grid.Name == "HierarchyDragRow" && grid.Tag is Guid id && id == entity.Id);
        return row is null ? null : (entity, row);
    }

    /// <summary>Only movement beyond the threshold shows a drop preview; ordinary handle clicks are no-ops.</summary>
    private void OnHierarchyDragMoved(object? sender, PointerEventArgs args)
    {
        if (_hierarchyDrag is not { } drag || drag.Pointer != args.Pointer) return;
        args.Handled = true;
        if (!HierarchyDragScopeMatches(drag) || !args.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        { CancelHierarchyDrag(); return; }
        var position = args.GetPosition(this);
        double dx = position.X - drag.Start.X, dy = position.Y - drag.Start.Y;
        if (!drag.Dragging && dx * dx + dy * dy < 49) return;
        bool previousPreview = drag.Dragging;
        drag.Dragging = true;
        var target = HierarchyDragTarget(args);
        bool eligible = target is { } hit && drag.Eligible.Contains(hit.Entity.Id);
        if (previousPreview && ReferenceEquals(drag.Highlight, eligible ? target!.Value.Row : null)) return;
        if (drag.Highlight is { } old) old.Background = null;
        drag.Highlight = null;
        if (eligible && target is { } next)
        {
            drag.Highlight = next.Row; next.Row.Background = HierarchyDropBrush;
            SetStatus(EditorLocalization.Format("HierarchyDragPreview", next.Entity.Name, next.Entity.Id.ToString("D")));
        }
        else SetStatus(EditorLocalization.Get("HierarchyDragInvalid"));
    }

    /// <summary>Release capture and remove the preview before any scene change, including cancellation.</summary>
    private void CancelHierarchyDrag()
    {
        if (_hierarchyDrag is not { } drag) return;
        _hierarchyDrag = null;
        if (drag.Highlight is { } highlight) highlight.Background = null;
        if (drag.Pointer.Captured == drag.Handle) drag.Pointer.Capture(null);
        if (drag.Dragging) SetStatus(EditorLocalization.Get("HierarchyDragCancelled"));
    }

    /// <summary>Commit only an explicitly previewed valid destination in one ordinary authored reparent operation.</summary>
    private void OnHierarchyDragReleased(object? sender, PointerReleasedEventArgs args)
    {
        if (_hierarchyDrag is not { } drag || drag.Pointer != args.Pointer) return;
        args.Handled = true;
        var target = HierarchyDragTarget(args);
        bool valid = args.InitialPressMouseButton == MouseButton.Left && drag.Dragging && HierarchyDragScopeMatches(drag) &&
            target is { } hit && drag.Eligible.Contains(hit.Entity.Id) && ReferenceEquals(hit.Row, drag.Highlight);
        CancelHierarchyDrag();
        if (!valid || target is not { } destination) return;
        try
        {
            var ids = drag.Moving.ToHashSet();
            var roots = SceneHierarchy2D.MoveRoots(drag.Scene.Entities, ids).ToHashSet();
            if (_fixedObjects.Contains(destination.Entity.Id) || !HierarchyDragBranchesUnlocked(drag.Scene.Entities, roots, _fixedObjects))
            { SetStatus(EditorLocalization.Get("ProtectedSelection")); return; }
            var entities = SceneHierarchy2D.Reparent(drag.Scene.Entities, ids, destination.Entity.Id, _fixedObjects);
            if (ReferenceEquals(entities, drag.Scene.Entities))
            { SetStatus(EditorLocalization.Get("HierarchyDragUnchanged")); return; }
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();
            _currentScene = drag.Scene with { Entities = entities };
            RefreshHierarchy(selectionIds: drag.Moving);
            SetStatus(EditorLocalization.Format("HierarchyParentChanged", roots.Count));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("HierarchyDragTitle"), error); }
    }
}
