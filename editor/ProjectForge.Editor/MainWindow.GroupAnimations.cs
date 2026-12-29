using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Offer animation transfer only for a group containing an actual animation component.</summary>
    private void RefreshGroupAnimationActions(bool group, bool editable)
    {
        bool source = group && _currentScene is { } scene && scene.Entities.Any(entity => IsSelected(entity.Id) &&
            entity.Components.Any(component => component.TypeId == SceneSpriteAnimation.TypeId));
        GroupAnimationButton.IsVisible = source;
        GroupAnimationButton.IsEnabled = GroupAnimationMenu.IsEnabled = editable && source;
    }

    /// <summary>Copy a reviewed clip or entire set to the exact group as a single authored edit.</summary>
    private async void OnGroupAnimationClick(object? sender, RoutedEventArgs args)
    {
        if (!TryGroupEditTargets(out var project, out var scene, out var selected) ||
            _runtimeService is not null || _boundPreviewBusy || _bindingBusy || _hierarchyDrag is not null ||
            _isPanning || _placementAsset is not null || _prefabPlacement is not null || _spritePickerMode || _dockPointer is not null ||
            _brushStroke is not null || _eraseOperation is not null || _importingSprites) return;
        if (selected.Length > GroupAnimationCopyPlan.Limit)
        { SetStatus(EditorLocalization.Get("GroupAnimationLimit"), warning: true); return; }
        var ids = selected.Select(e => e.Id).ToHashSet();
        var locked = _fixedObjects.ToHashSet(); var hidden = _hiddenObjects.ToHashSet();
        string root = Path.GetDirectoryName(project.ProjectFilePath)!;
        bool ScopeValid() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
            ids.SetEquals(SelectedIds()) && locked.SetEquals(_fixedObjects) && hidden.SetEquals(_hiddenObjects) &&
            !_saving && !_switching && !_dragEntityId.HasValue && _marquee is null && _hierarchyDrag is null &&
            !_isPanning && _placementAsset is null && _prefabPlacement is null && !_spritePickerMode && _dockPointer is null &&
            _brushStroke is null && _eraseOperation is null && !_importingSprites &&
            _runtimeService is null && !_boundPreviewBusy && !_bindingBusy;
        async Task<GroupAnimationCopyReview> Inspect(GroupAnimationCopyRequest request, CancellationToken token)
        {
            if (!ScopeValid()) throw new InvalidDataException(EditorLocalization.Get("GroupAnimationChanged"));
            var result = await GroupAnimationCopyPlan.InspectAsync(root, selected, request, locked, hidden, token);
            if (!ScopeValid()) throw new InvalidDataException(EditorLocalization.Get("GroupAnimationChanged"));
            return result;
        }
        _confirming = true;
        try
        {
            var review = await new GroupAnimationCopyWindow(selected, Inspect).ShowDialog<GroupAnimationCopyReview?>(this);
            if (review is null) return;
            var current = await Inspect(review.Request, CancellationToken.None);
            if (!ScopeValid() || !current.CanApply || !review.Rows.SequenceEqual(current.Rows) || !review.Frames.SequenceEqual(current.Frames))
            { SetStatus(EditorLocalization.Get("GroupAnimationChanged"), warning: true); return; }
            var next = GroupAnimationCopyPlan.Apply(scene, selected, current);
            if (ReferenceEquals(next, scene)) return;
            ProjectService.ValidateLinkedPrefabScene(next.Entities);
            RememberScene(); _currentScene = next;
            RefreshHierarchy(selectionIds: selected.Select(e => e.Id).ToArray());
            SetStatus(EditorLocalization.Format("GroupAnimationDone", current.Rows.Length));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("GroupAnimationTitle"), error); }
        finally { _confirming = false; }
    }
}
