using Avalonia.Interactivity;

namespace ProjectForge.Editor;
public partial class MainWindow
{
    /// <summary>Expose effect copying only when a selected source actually has supported authored settings.</summary>
    private void RefreshGroupEffectActions(bool group,bool editable,IReadOnlySet<Guid> ids)
    {
        bool available=group&&_currentScene is {} scene&&scene.Entities.Any(e=>ids.Contains(e.Id)&&GroupEffectCopyPlan.HasEffect(e));
        GroupEffectButton.IsVisible=available;
        GroupEffectButton.IsEnabled=GroupEffectMenu.IsEnabled=editable&&available;
    }
    /// <summary>Capture exact group/scene/protections, review and commit only the unchanged complete plan as one Undo.</summary>
    private async void OnGroupEffectClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected))return;
        if(selected.Length>GroupEffectCopyPlan.Limit){SetStatus(EditorLocalization.Get("GroupEffectInvalid"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();
        var locked=_fixedObjects.ToHashSet();var hidden=_hiddenObjects.ToHashSet();
        GroupEffectReview? review;
        _confirming=true;
        try{review=await new GroupEffectCopyWindow(scene,selected,locked,hidden).ShowDialog<GroupEffectReview?>(this);}
        catch(Exception error){ReportError(EditorLocalization.Get("GroupEffectTitle"),error);return;}
        finally{_confirming=false;}
        if(review is null)return;
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
            !ids.SetEquals(SelectedIds())||!locked.SetEquals(_fixedObjects)||!hidden.SetEquals(_hiddenObjects))
        {SetStatus(EditorLocalization.Get("GroupEffectStale"),warning:true);return;}
        try
        {
            var current=GroupEffectCopyPlan.Review(scene,selected,review.Request,locked,hidden);
            if(!current.CanApply||current.Source!=review.Source||!current.Rows.SequenceEqual(review.Rows)||
                current.Lights!=review.Lights||current.Emitters!=review.Emitters)
            {SetStatus(EditorLocalization.Get("GroupEffectStale"),warning:true);return;}
            var next=GroupEffectCopyPlan.Apply(scene,current);
            if(ReferenceEquals(next,scene))return;
            RememberScene();_currentScene=next;RefreshHierarchy(selectionIds:ids.ToArray());
            SetStatus(EditorLocalization.Format("GroupEffectDone",current.Rows.Count(r=>r.Changed)));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("GroupEffectTitle"),error);}
    }
}
