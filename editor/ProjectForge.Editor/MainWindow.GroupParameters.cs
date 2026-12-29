using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Expose group tuning only when at least one selected object has authored C# parameter values.</summary>
    private void RefreshGroupParameterActions(bool group,bool editable,IReadOnlySet<Guid> ids)
    {
        bool available=group&&_currentScene is {} scene&&scene.Entities.Any(e=>ids.Contains(e.Id)&&GroupParameterCopyPlan.HasParameterPayload(e));
        GroupParameterButton.IsVisible=available;
        GroupParameterButton.IsEnabled=GroupParameterMenu.IsEnabled=editable&&available;
    }
    /// <summary>Review exact existing class/parameter values without loading code and apply one complete authoring history entry.</summary>
    private async void OnGroupParameterClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected))return;
        if(selected.Length>SceneCSharpBehaviour.MaximumBindings){SetStatus(EditorLocalization.Get("GroupParameterInvalid"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();
        var locked=_fixedObjects.ToHashSet();var hidden=_hiddenObjects.ToHashSet();
        GroupParameterReview? review;
        _bindingBusy=_confirming=true;
        try{review=await new GroupParameterCopyWindow(scene,selected,locked,hidden).ShowDialog<GroupParameterReview?>(this);}
        catch(Exception error){ReportError(EditorLocalization.Get("GroupParameterTitle"),error);return;}
        finally{_bindingBusy=_confirming=false;}
        if(review is null)return;
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
            !ids.SetEquals(SelectedIds())||!locked.SetEquals(_fixedObjects)||!hidden.SetEquals(_hiddenObjects))
        {SetStatus(EditorLocalization.Get("GroupParameterStale"),warning:true);return;}
        try
        {
            var current=GroupParameterCopyPlan.Review(scene,selected,review.Request,locked,hidden);
            if(!current.CanApply||current.SourceClass!=review.SourceClass||current.SourceValues!=review.SourceValues||
                !current.Rows.SequenceEqual(review.Rows))
            {SetStatus(EditorLocalization.Get("GroupParameterStale"),warning:true);return;}
            var next=GroupParameterCopyPlan.Apply(scene,current);
            if(ReferenceEquals(next,scene))return;
            RememberScene();_currentScene=next;RefreshHierarchy(selectionIds:ids.ToArray());
            SetStatus(EditorLocalization.Format("GroupParameterDone",current.Request.Keys.Length,current.Rows.Count(r=>r.Changed)));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("GroupParameterTitle"),error);}
    }
}
