using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open the same exact painter-order review from group appearance, scene context or the command palette.</summary>
    private async void OnGroupDrawOrderClick(object? sender,RoutedEventArgs args)=>await EditGroupDrawOrderAsync();

    private async Task EditGroupDrawOrderAsync()
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected))return;
        if(selected.Length>GroupDrawOrderPlan.Limit||scene.Entities.Length>GroupDrawOrderPlan.SceneLimit)
        {SetStatus(EditorLocalization.Get("GroupDrawOrderInvalid"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();var locked=_fixedObjects.ToHashSet();var hidden=_hiddenObjects.ToHashSet();
        GroupDrawOrderReview? approved;
        _confirming=true;
        try{approved=await new GroupDrawOrderWindow(scene,selected,locked,hidden).ShowDialog<GroupDrawOrderReview?>(this);}
        catch(Exception error){ReportError(EditorLocalization.Get("GroupDrawOrderTitle"),error);return;}
        finally{_confirming=false;}
        if(approved is not {CanApply:true})return;
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var actualProject,out var actualScene,out var actualSelected)||
            !ReferenceEquals(project,actualProject)||!ReferenceEquals(scene,actualScene)||
            !ids.SetEquals(actualSelected.Select(e=>e.Id))||!locked.SetEquals(_fixedObjects)||!hidden.SetEquals(_hiddenObjects))
        {SetStatus(EditorLocalization.Get("GroupTransformStale"),warning:true);return;}
        try
        {
            var current=GroupDrawOrderPlan.Review(scene,selected,approved.Request,locked,hidden);
            if(!current.CanApply||current.DepthSort!=approved.DepthSort||!current.Rows.SequenceEqual(approved.Rows))
            {SetStatus(EditorLocalization.Get("GroupTransformStale"),warning:true);return;}
            var next=GroupDrawOrderPlan.Apply(scene,current);
            if(ReferenceEquals(next,scene))return;
            ProjectService.ValidateLinkedPrefabScene(next.Entities);
            RememberScene();_currentScene=next;RefreshHierarchy(selectionIds:selected.Select(e=>e.Id).ToArray());
            SetStatus(EditorLocalization.Format("GroupDrawOrderDone",current.Changes.Count));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("GroupDrawOrderTitle"),error);}
    }
}
