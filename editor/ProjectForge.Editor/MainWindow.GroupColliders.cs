using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Group creation is separate from changing existing collider/physics parameters.</summary>
    private void RefreshGroupColliderActions(bool group, bool editable)
    {
        bool missing = group && _currentScene is { } scene &&
            scene.Entities.Any(entity => IsSelected(entity.Id) && !entity.Components.Any(c => c.TypeId == SceneBox2D.TypeId));
        GroupColliderButton.IsVisible = group && missing;
        GroupColliderButton.IsEnabled = GroupColliderMenu.IsEnabled = editable && missing;
    }

    /// <summary>Evaluate the same exact target group and asset snapshots before committing newly created boxes.</summary>
    private async void OnGroupColliderClick(object? sender, RoutedEventArgs args)
    {
        if (!TryGroupEditTargets(out var project, out var scene, out var selected) ||
            _runtimeService is not null || _boundPreviewBusy || _bindingBusy || _hierarchyDrag is not null ||
            _isPanning || _placementAsset is not null || _spritePickerMode || _dockPointer is not null || _importingSprites) return;
        if (selected.Length > GroupColliderPlan.Limit)
        { SetStatus(EditorLocalization.Get("GroupColliderInvalid"), warning: true); return; }
        var ids = selected.Select(e => e.Id).ToHashSet();
        var locked = _fixedObjects.ToHashSet(); var hidden = _hiddenObjects.ToHashSet();
        string root = Path.GetDirectoryName(project.ProjectFilePath)!;
        bool ScopeValid() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
            ids.SetEquals(SelectedIds()) && locked.SetEquals(_fixedObjects) && hidden.SetEquals(_hiddenObjects) &&
            !_saving && !_switching && !_dragEntityId.HasValue && _marquee is null && _hierarchyDrag is null &&
            !_isPanning && _placementAsset is null && !_spritePickerMode && _dockPointer is null && !_importingSprites &&
            _runtimeService is null && !_boundPreviewBusy && !_bindingBusy;
        async Task<GroupColliderReview> Inspect(GroupColliderRequest request, CancellationToken token)
        {
            if (!ScopeValid()) throw new InvalidDataException(EditorLocalization.Get("GroupColliderChanged"));
            var review = await GroupColliderPlan.InspectAsync(root, selected, request, locked, hidden, token);
            if (!ScopeValid()) throw new InvalidDataException(EditorLocalization.Get("GroupColliderChanged"));
            return review;
        }
        _confirming = true;
        try
        {
            var review = await new GroupColliderWindow(selected.Length, Inspect).ShowDialog<GroupColliderReview?>(this);
            if (review is null) return;
            var current = await Inspect(review.Request, CancellationToken.None);
            if (!ScopeValid() || !current.CanApply || !review.Rows.SequenceEqual(current.Rows))
            { SetStatus(EditorLocalization.Get("GroupColliderChanged"), warning: true); return; }
            var next = GroupColliderPlan.Apply(scene, current);
            if (ReferenceEquals(next, scene)) return;
            RememberScene();
            _currentScene = next;
            RefreshHierarchy(selectionIds: selected.Select(e => e.Id).ToArray());
            SetStatus(EditorLocalization.Format("GroupColliderDone", current.Rows.Count(row => row.Box.HasValue)));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("GroupColliderTitle"), error); }
        finally { _confirming = false; }
    }
}
