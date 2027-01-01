using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Show nominal sizing where the selection contains at least one sprite; the preview explains incompatible members.</summary>
    private void RefreshGroupSpriteSizeActions(bool group,bool editable,IReadOnlySet<Guid> groupIds)
    {
        bool available=group&&_currentScene is {} scene&&scene.Entities.Any(e=>groupIds.Contains(e.Id)&&e.Components.Any(c=>c.TypeId=="forge.sprite2d"));
        GroupSpriteSizeButton.IsVisible=available;
        GroupSpriteSizeButton.IsEnabled=GroupSpriteSizeMenu.IsEnabled=editable&&available;
    }

    /// <summary>Read exact source bytes before and after the modal review, then apply one immutable transform transaction.</summary>
    private async void OnGroupSpriteSizeClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected))return;
        if(selected.Length>GroupSpriteSizePlan.Limit)
        {SetStatus(EditorLocalization.Get("GroupSpriteSizeInvalid"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();var locked=_fixedObjects.ToHashSet();var hidden=_hiddenObjects.ToHashSet();
        string root=Path.GetDirectoryName(project.ProjectFilePath)!;
        bool ScopeValid()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
            ids.SetEquals(SelectedIds())&&locked.SetEquals(_fixedObjects)&&hidden.SetEquals(_hiddenObjects)&&
            !_saving&&!_switching&&!_bindingBusy&&!_boundPreviewBusy&&_runtimeService is null&&!_dragEntityId.HasValue&&
            _marquee is null&&_hierarchyDrag is null&&!_isPanning&&_placementAsset is null&&_prefabPlacement is null&&
            !_spritePickerMode&&_dockPointer is null&&_brushStroke is null&&_eraseOperation is null&&!_importingSprites;
        async Task<GroupSpriteSizeTarget[]> Prepare()
        {
            if(!ScopeValid())throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
            var prepared=await GroupSpriteSizePlan.PrepareAsync(root,scene,selected,locked,hidden,CancellationToken.None);
            if(!ScopeValid())throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
            return prepared;
        }
        _confirming=true;
        try
        {
            SetStatus(EditorLocalization.Get("ResourceLoading"));
            var approved=await new GroupSpriteSizeWindow(await Prepare()).ShowDialog<GroupSpriteSizeReview?>(this);
            if(approved is not {CanApply:true})return;
            var current=GroupSpriteSizePlan.Review(await Prepare(),approved.Request);
            if(!ScopeValid()||!current.CanApply||!approved.Rows.SequenceEqual(current.Rows))
            {SetStatus(EditorLocalization.Get("GroupTransformStale"),warning:true);return;}
            var next=GroupSpriteSizePlan.Apply(scene,current);
            if(ReferenceEquals(next,scene))return;
            ProjectService.ValidateLinkedPrefabScene(next.Entities);
            RememberScene();_currentScene=next;RefreshHierarchy(selectionIds:selected.Select(e=>e.Id).ToArray());
            SetStatus(EditorLocalization.Format("GroupSpriteSizeDone",current.Rows.Count(row=>row.Changed)));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("GroupSpriteSizeTitle"),error);}
        finally{_confirming=false;}
    }
}
