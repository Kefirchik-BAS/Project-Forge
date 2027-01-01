using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Independent trigger-zone editing is available for any unlocked multiple selection.</summary>
    private void RefreshGroupTriggerZoneActions(bool group,bool editable)
    {
        GroupZoneButton.IsVisible=group;
        GroupZoneButton.IsEnabled=GroupZoneMenu.IsEnabled=editable;
    }

    /// <summary>Re-read exact source image bytes and selection before applying the complete reviewed group.</summary>
    private async void OnGroupTriggerZoneClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected))return;
        if(selected.Length>GroupTriggerZonePlan.Limit)
        {SetStatus(EditorLocalization.Get("GroupZoneInvalid"),warning:true);return;}
        var ids=selected.Select(entity=>entity.Id).ToHashSet();
        var locked=_fixedObjects.ToHashSet();var hidden=_hiddenObjects.ToHashSet();
        string root=Path.GetDirectoryName(project.ProjectFilePath)!;
        bool ScopeValid()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
            ids.SetEquals(SelectedIds())&&locked.SetEquals(_fixedObjects)&&hidden.SetEquals(_hiddenObjects)&&
            !_saving&&!_switching&&!_bindingBusy&&!_boundPreviewBusy&&_runtimeService is null&&!_dragEntityId.HasValue&&
            _marquee is null&&_hierarchyDrag is null&&!_isPanning&&_placementAsset is null&&_prefabPlacement is null&&
            !_spritePickerMode&&_dockPointer is null&&_brushStroke is null&&_eraseOperation is null&&!_importingSprites;
        async Task<GroupTriggerZoneReview> Inspect(GroupTriggerZoneRequest request,CancellationToken token)
        {
            if(!ScopeValid())throw new InvalidDataException(EditorLocalization.Get("GroupZoneChanged"));
            var review=await GroupTriggerZonePlan.InspectAsync(root,scene,selected,request,locked,hidden,token);
            if(!ScopeValid())throw new InvalidDataException(EditorLocalization.Get("GroupZoneChanged"));
            return review;
        }
        _confirming=true;
        try
        {
            var scope=selected.All(entity=>SceneTriggerZone2D.Read(entity).HasValue)?GroupColliderScope.Existing:GroupColliderScope.Missing;
            var approved=await new GroupTriggerZoneWindow(selected.Length,Inspect,scope).ShowDialog<GroupTriggerZoneReview?>(this);
            if(approved is not {CanApply:true})return;
            var current=await Inspect(approved.Request,CancellationToken.None);
            if(!ScopeValid()||!current.CanApply||approved.Total!=current.Total||!approved.Rows.SequenceEqual(current.Rows))
            {SetStatus(EditorLocalization.Get("GroupZoneChanged"),warning:true);return;}
            var next=GroupTriggerZonePlan.Apply(scene,current);
            if(ReferenceEquals(next,scene))return;
            ProjectService.ValidateLinkedPrefabScene(next.Entities);
            RememberScene();_currentScene=next;RefreshHierarchy(selectionIds:selected.Select(entity=>entity.Id).ToArray());
            SetStatus(EditorLocalization.Format("GroupZoneDone",current.Rows.Count(row=>row.Changed)));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("GroupZoneTitle"),error);}
        finally{_confirming=false;}
    }
}
