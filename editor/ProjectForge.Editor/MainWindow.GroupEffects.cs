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
    /// <summary>Expose direct effect authoring even if the group does not yet contain an effect.</summary>
    private void RefreshGroupEffectEditActions(bool group,bool editable)
    {
        GroupEffectEditButton.IsVisible=group;
        GroupEffectEditButton.IsEnabled=GroupEffectEditMenu.IsEnabled=editable;
    }

    /// <summary>Commit a reviewed scene only while its exact group and protections remain unchanged.</summary>
    private async void OnGroupEffectEditClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected))return;
        if(selected.Length>GroupEffectCopyPlan.Limit){SetStatus(EditorLocalization.Get("GroupEffectInvalid"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();
        var locked=_fixedObjects.ToHashSet();var hidden=_hiddenObjects.ToHashSet();
        GroupEffectEditReview? review;
        GroupEffectRemovalGuard removalGuard=GroupEffectRemovalGuard.Unknown;
        _confirming=true;
        try
        {
            // An unreadable graph disables deletion only, never blocks ordinary effect creation or editing.
            try{removalGuard=GroupEffectRemovalGuard.From(await ProjectService.ReadSceneGraphSourceAsync(project,scene));}
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException){}
            if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||!ids.SetEquals(SelectedIds()))return;
            review=await new GroupEffectEditWindow(scene,selected,locked,hidden,removalGuard).ShowDialog<GroupEffectEditReview?>(this);
            if(review is {CanApply:true,RemovesEffects:true})
            {
                var currentGuard=GroupEffectRemovalGuard.From(await ProjectService.ReadSceneGraphSourceAsync(project,scene));
                if(!removalGuard.Known||!currentGuard.Known||currentGuard.Digest!=removalGuard.Digest||
                    !currentGuard.References.SetEquals(removalGuard.References))
                {SetStatus(EditorLocalization.Get("GroupEffectRemoveGraphChanged"),warning:true);return;}
            }
        }
        catch(Exception error){ReportError(EditorLocalization.Get("GroupEffectEditTitle"),error);return;}
        finally{_confirming=false;}
        if(review is not {CanApply:true})return;
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var currentProject,out var currentScene,out var currentSelected)||
            !ReferenceEquals(project,currentProject)||!ReferenceEquals(scene,currentScene)||
            !ids.SetEquals(currentSelected.Select(e=>e.Id))||!locked.SetEquals(_fixedObjects)||!hidden.SetEquals(_hiddenObjects))
        {SetStatus(EditorLocalization.Get("GroupEffectEditStale"),warning:true);return;}
        RememberScene();_currentScene=review.Scene;
        RefreshHierarchy(selectionIds:ids.ToArray());
        SetStatus(EditorLocalization.Format("GroupEffectEditDone",review.Rows.Count(r=>r.Changes.Length>0)));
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
