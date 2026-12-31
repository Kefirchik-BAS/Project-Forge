using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Offer animation transfer only for a group containing an actual animation component.</summary>
    private void RefreshGroupAnimationActions(bool group, bool editable)
    {
        bool source = group && _currentScene is { } scene && scene.Entities.Any(entity => IsSelected(entity.Id) &&
            entity.Components.Any(component => component.TypeId == SceneSpriteAnimation.TypeId));
        GroupAnimationButton.IsVisible = GroupAnimationPlaybackButton.IsVisible = source;
        GroupAnimationButton.IsEnabled = GroupAnimationMenu.IsEnabled = GroupAnimationPlaybackButton.IsEnabled =
            GroupAnimationPlaybackMenu.IsEnabled = editable && source;
    }

    /// <summary>Review optional playback changes without creating animation components or overwriting clip identities.</summary>
    private async void OnGroupAnimationPlaybackClick(object? sender, RoutedEventArgs args)
    {
        if(!TryGroupEditTargets(out var project,out var scene,out var selected)||
            !CanUseSceneSelectionSets()||_bindingBusy||_importingSprites)return;
        if(selected.Length>GroupAnimationCopyPlan.Limit)
        {SetStatus(EditorLocalization.Get("GroupAnimationLimit"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();
        var hidden=_hiddenObjects.ToHashSet();var locked=_fixedObjects.ToHashSet();
        Dictionary<Guid,ForgeSceneEntity>? changes;
        _confirming=true;
        try{changes=await new GroupAnimationPlaybackWindow(selected,hidden,Path.GetDirectoryName(project.ProjectFilePath)).ShowDialog<Dictionary<Guid,ForgeSceneEntity>?>(this);}
        catch(Exception error){ReportError(EditorLocalization.Get("GroupPlaybackTitle"),error);return;}
        finally{_confirming=false;}
        if(changes is null||changes.Count==0)return;
        if(!TryGroupEditTargets(out var currentProject,out var currentScene,out var currentSelected)||
            !ReferenceEquals(project,currentProject)||!ReferenceEquals(scene,currentScene)||
            !ids.SetEquals(currentSelected.Select(e=>e.Id))||!hidden.SetEquals(_hiddenObjects)||!locked.SetEquals(_fixedObjects)||
            !CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            changes.Any(pair=>!ids.Contains(pair.Key)||pair.Value.Id!=pair.Key||hidden.Contains(pair.Key)))
        {SetStatus(EditorLocalization.Get("GroupAnimationChanged"),warning:true);return;}
        var next=scene with{Entities=scene.Entities.Select(e=>changes.TryGetValue(e.Id,out var entity)?entity:e).ToArray()};
        ProjectService.ValidateLinkedPrefabScene(next.Entities);
        RememberScene();_currentScene=next;
        RefreshHierarchy(selectionIds:selected.Select(e=>e.Id).ToArray());
        SetStatus(EditorLocalization.Format("GroupPlaybackDone",changes.Count));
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
            var review = await new GroupAnimationCopyWindow(selected, Inspect,root).ShowDialog<GroupAnimationCopyReview?>(this);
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
