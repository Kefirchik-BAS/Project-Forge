using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Expose creation and sprite fitting without mixing them with arbitrary physics parameters.</summary>
    private void RefreshGroupColliderActions(bool group, bool editable)
    {
        bool missing = group && _currentScene is { } scene &&
            scene.Entities.Any(entity => IsSelected(entity.Id) && !entity.Components.Any(c => c.TypeId == SceneBox2D.TypeId));
        bool present=group&&_currentScene is {} current&&current.Entities.Any(entity=>IsSelected(entity.Id)&&entity.Components.Any(c=>c.TypeId==SceneBox2D.TypeId));
        GroupColliderButton.IsVisible=group&&(missing||present);
        GroupColliderButton.IsEnabled=GroupColliderMenu.IsEnabled=editable&&(missing||present);
        GroupColliderRemoveButton.IsVisible=present;
        GroupColliderRemoveButton.IsEnabled=GroupColliderRemoveMenu.IsEnabled=editable&&present;
    }

    /// <summary>Evaluate the same target group and asset snapshots before creating or individually fitting rectangles.</summary>
    private async void OnGroupColliderClick(object? sender, RoutedEventArgs args)
    {
        if (!CanUseSceneSelectionSets() || !TryGroupEditTargets(out var project, out var scene, out var selected) ||
            _runtimeService is not null || _boundPreviewBusy || _bindingBusy || _hierarchyDrag is not null ||
            _isPanning || _placementAsset is not null || _prefabPlacement is not null || _spritePickerMode || _dockPointer is not null ||
            _brushStroke is not null || _eraseOperation is not null || _importingSprites) return;
        if (selected.Length > GroupColliderPlan.Limit)
        { SetStatus(EditorLocalization.Get("GroupColliderInvalid"), warning: true); return; }
        var ids = selected.Select(e => e.Id).ToHashSet();
        var locked = _fixedObjects.ToHashSet(); var hidden = _hiddenObjects.ToHashSet();
        string root = Path.GetDirectoryName(project.ProjectFilePath)!;
        bool ScopeValid() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
            ids.SetEquals(SelectedIds()) && locked.SetEquals(_fixedObjects) && hidden.SetEquals(_hiddenObjects) &&
            !_saving && !_switching && !_dragEntityId.HasValue && _marquee is null && _hierarchyDrag is null &&
            !_isPanning && _placementAsset is null && _prefabPlacement is null && !_spritePickerMode && _dockPointer is null &&
            _brushStroke is null && _eraseOperation is null && !_importingSprites &&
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
            var initialScope=selected.All(e=>SceneBox2D.Read(e).HasValue)?GroupColliderScope.Existing:GroupColliderScope.Missing;
            var review = await new GroupColliderWindow(selected.Length, Inspect, initialScope).ShowDialog<GroupColliderReview?>(this);
            if (review is null) return;
            var current = await Inspect(review.Request, CancellationToken.None);
            if (!ScopeValid() || !current.CanApply || !review.Rows.SequenceEqual(current.Rows))
            { SetStatus(EditorLocalization.Get("GroupColliderChanged"), warning: true); return; }
            var next = GroupColliderPlan.Apply(scene, current);
            if (ReferenceEquals(next, scene)) return;
            ProjectService.ValidateLinkedPrefabScene(next.Entities);
            RememberScene();
            _currentScene = next;
            RefreshHierarchy(selectionIds: selected.Select(e => e.Id).ToArray());
            int added=current.Rows.Count(row=>row.Box.HasValue&&!row.Existing),fitted=current.Rows.Count(row=>row.Box.HasValue&&row.Existing);
            SetStatus(current.Request.Scope==GroupColliderScope.Missing?EditorLocalization.Format("GroupColliderDone",added):
                EditorLocalization.Format("GroupColliderRefitDone",added,fitted));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("GroupColliderTitle"), error); }
        finally { _confirming = false; }
    }

    /// <summary>Remove only reviewed colliders from an unchanged scene and graph snapshot, with exactly one Undo.</summary>
    private async void OnGroupColliderRemoveClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected))return;
        if(selected.Length>GroupColliderPlan.Limit){SetStatus(EditorLocalization.Get("GroupColliderInvalid"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();var locked=_fixedObjects.ToHashSet();var hidden=_hiddenObjects.ToHashSet();
        bool ScopeValid()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&ids.SetEquals(SelectedIds())&&
            locked.SetEquals(_fixedObjects)&&hidden.SetEquals(_hiddenObjects)&&!_saving&&!_switching&&!_bindingBusy&&!_boundPreviewBusy&&
            _runtimeService is null&&!_dragEntityId.HasValue&&_marquee is null&&_hierarchyDrag is null&&!_isPanning&&
            _placementAsset is null&&!_spritePickerMode&&_dockPointer is null&&!_importingSprites;
        _confirming=true;
        try
        {
            var guard=await GroupComponentRemovalGuard.ReadAsync(project,scene);
            if(!ScopeValid())return;
            var review=GroupColliderRemovalPlan.Review(scene,selected,locked,hidden,guard);
            var approved=await new GroupColliderRemovalWindow(review).ShowDialog<GroupColliderRemovalReview?>(this);
            if(approved is null)return;
            var current=await GroupComponentRemovalGuard.ReadAsync(project,scene);
            if(!ScopeValid()||!guard.SameRevision(current))
            {SetStatus(EditorLocalization.Get("GroupColliderRemoveChanged"),warning:true);return;}
            var next=GroupColliderRemovalPlan.Review(scene,selected,locked,hidden,current);
            if(!next.CanApply||!approved.Rows.SequenceEqual(next.Rows))
            {SetStatus(EditorLocalization.Get("GroupColliderRemoveChanged"),warning:true);return;}
            RememberScene();_currentScene=next.Scene;RefreshHierarchy(selectionIds:selected.Select(e=>e.Id).ToArray());
            SetStatus(EditorLocalization.Format("GroupColliderRemoveDone",next.Rows.Count(row=>row.Remove)));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("GroupColliderRemoveTitle"),error);}
        finally{_confirming=false;}
    }
}
