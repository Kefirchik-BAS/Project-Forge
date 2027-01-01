using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Show real-bound layout where at least one selected object has a sprite or collider.</summary>
    private void RefreshGroupBoundsLayoutActions(bool group,bool editable,IReadOnlySet<Guid> groupIds)
    {
        bool available=group&&_currentScene is {} scene&&scene.Entities.Any(e=>groupIds.Contains(e.Id)&&
            e.Components.Any(c=>c.TypeId=="forge.sprite2d"||c.TypeId==SceneBox2D.TypeId));
        GroupBoundsLayoutButton.IsVisible=available;
        GroupBoundsLayoutButton.IsEnabled=GroupBoundsLayoutMenu.IsEnabled=editable&&available;
    }

    /// <summary>Validate the same scene, selection, protection and resource bytes before committing one position-only history entry.</summary>
    private async void OnGroupBoundsLayoutClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected))return;
        if(selected.Length>GroupBoundsLayoutPlan.Limit)
        {SetStatus(EditorLocalization.Get("GroupBoundsInvalid"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();var locked=_fixedObjects.ToHashSet();var hidden=_hiddenObjects.ToHashSet();
        string root=Path.GetDirectoryName(project.ProjectFilePath)!;
        bool ScopeValid()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
            ids.SetEquals(SelectedIds())&&locked.SetEquals(_fixedObjects)&&hidden.SetEquals(_hiddenObjects)&&
            !_saving&&!_switching&&!_bindingBusy&&!_boundPreviewBusy&&_runtimeService is null&&!_dragEntityId.HasValue&&
            _marquee is null&&_hierarchyDrag is null&&!_isPanning&&_placementAsset is null&&_prefabPlacement is null&&
            !_spritePickerMode&&_dockPointer is null&&_brushStroke is null&&_eraseOperation is null&&!_importingSprites;
        async Task<GroupBoundsReview> Inspect(GroupBoundsRequest request,CancellationToken token)
        {
            if(!ScopeValid())throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
            var prepared=await GroupBoundsLayoutPlan.PrepareAsync(root,scene,selected,request.Source,locked,hidden,token);
            if(!ScopeValid())throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
            return GroupBoundsLayoutPlan.Review(prepared,request);
        }
        _confirming=true;
        try
        {
            var initialSource=selected.All(e=>SceneBox2D.Read(e).HasValue)&&selected.Any(e=>ForgeSceneSprite2D.ReadAssetPath(e) is null)
                ?GroupBoundsSource.Collider:GroupBoundsSource.Sprite;
            var approved=await new GroupBoundsLayoutWindow(selected.Length,initialSource,Inspect).ShowDialog<GroupBoundsReview?>(this);
            if(approved is not {CanApply:true})return;
            var current=await Inspect(approved.Request,CancellationToken.None);
            if(!ScopeValid()||!current.CanApply||current.Gap!=approved.Gap||!current.Rows.SequenceEqual(approved.Rows))
            {SetStatus(EditorLocalization.Get("GroupTransformStale"),warning:true);return;}
            var next=GroupBoundsLayoutPlan.Apply(scene,current);
            if(ReferenceEquals(next,scene))return;
            ProjectService.ValidateLinkedPrefabScene(next.Entities);
            RememberScene();_currentScene=next;RefreshHierarchy(selectionIds:selected.Select(e=>e.Id).ToArray());
            SetStatus(EditorLocalization.Format("GroupBoundsDone",current.Rows.Count(row=>row.Changed)));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("GroupBoundsLayoutTitle"),error);}
        finally{_confirming=false;}
    }
}
