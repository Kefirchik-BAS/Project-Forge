using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Group assignment is add-only, never replacing an existing script, linked object or incompatible behaviour.</summary>
    private bool GroupCSharpEligible(ForgeSceneManifest scene, ForgeSceneEntity entity) =>
        !_fixedObjects.Contains(entity.Id) && !_hiddenObjects.Contains(entity.Id) && entity.PrefabInstance is null &&
        !entity.Components.Any(c => c.TypeId == SceneCSharpBehaviour.TypeId) && SceneCSharpBehaviour.Eligible(scene, entity);

    private void RefreshGroupBindingActions(bool group, bool editable, IReadOnlySet<Guid> ids)
    {
        var scene = _currentScene;
        var targets = group && scene is not null ? scene.Entities.Where(e => ids.Contains(e.Id)).ToArray() : [];
        bool visible = targets.Any(e => !e.Components.Any(c => c.TypeId == SceneCSharpBehaviour.TypeId));
        GroupBindingButton.IsVisible = visible;
        GroupBindingButton.IsEnabled = GroupBindingMenu.IsEnabled = editable && visible && scene is not null &&
            targets.Length == ids.Count && targets.Length is >= 2 and <= SceneCSharpBehaviour.MaximumBindings &&
            targets.All(e => GroupCSharpEligible(scene,e));
        bool removable=targets.Any(e=>e.Components.Any(c=>c.TypeId==SceneCSharpBehaviour.TypeId));
        GroupBindingRemoveButton.IsVisible=group&&removable;
        GroupBindingRemoveButton.IsEnabled=GroupBindingRemoveMenu.IsEnabled=editable&&removable&&
            targets.Length==ids.Count&&targets.Length is >=2 and <=SceneCSharpBehaviour.MaximumBindings;
    }

    /// <summary>Detach reviewed C# references without source loading, deletion or runtime execution.</summary>
    private async void OnGroupBindingRemoveClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected)||
            selected.Length>SceneCSharpBehaviour.MaximumBindings)return;
        var ids=selected.Select(e=>e.Id).ToHashSet();var locked=_fixedObjects.ToHashSet();var hidden=_hiddenObjects.ToHashSet();
        bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&ids.SetEquals(SelectedIds())&&
            locked.SetEquals(_fixedObjects)&&hidden.SetEquals(_hiddenObjects)&&!_saving&&!_switching&&!_bindingBusy&&!_boundPreviewBusy&&
            _runtimeService is null&&!_dragEntityId.HasValue&&_marquee is null&&_hierarchyDrag is null&&!_isPanning&&
            _placementAsset is null&&_prefabPlacement is null&&!_spritePickerMode&&_dockPointer is null&&!_importingSprites&&
            _brushStroke is null&&_eraseOperation is null;
        _confirming=true;
        try
        {
            var guard=await GroupComponentRemovalGuard.ReadAsync(project,scene);
            if(!Current())return;
            var review=GroupBindingRemovalPlan.Review(scene,selected,locked,hidden,guard);
            if(!review.Rows.Any(row=>row.ClassName is not null))return;
            if(!await new GroupBindingRemovalWindow(review).ShowDialog<bool>(this))return;
            var latest=await GroupComponentRemovalGuard.ReadAsync(project,scene);
            if(!Current()||!guard.SameRevision(latest)){SetStatus(EditorLocalization.Get("GroupParameterStale"),warning:true);return;}
            var next=GroupBindingRemovalPlan.Review(scene,selected,locked,hidden,latest);
            if(!next.CanApply||!next.Rows.SequenceEqual(review.Rows)){SetStatus(EditorLocalization.Get("GroupParameterStale"),warning:true);return;}
            RememberScene();_currentScene=next.Scene;RefreshHierarchy(selectionIds:selected.Select(e=>e.Id).ToArray());
            SetStatus(EditorLocalization.Format("GroupBindingRemoveDone",next.Rows.Count(row=>row.Remove)));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("GroupBindingRemoveTitle"),error);}
        finally{_confirming=false;}
    }

    /// <summary>Check saved source once, review exact UUIDs, then write one add-only transaction; never execute or copy script settings.</summary>
    private async void OnGroupBindingClick(object? sender, RoutedEventArgs args)
    {
        if (!CanUseSceneSelectionSets() || _bindingBusy || _importingSprites ||
            !TryGroupEditTargets(out var project,out var scene,out var targets) ||
            targets.Length > SceneCSharpBehaviour.MaximumBindings || targets.Any(e => !GroupCSharpEligible(scene,e))) return;
        var ids = targets.Select(e => e.Id).ToHashSet();
        bool Current() => CanUseSceneSelectionSets() && !_importingSprites &&
            TryGroupEditTargets(out var p,out var s,out var selected) && ReferenceEquals(p,project) && ReferenceEquals(s,scene) &&
            ids.SetEquals(selected.Select(e => e.Id)) && selected.All(e => GroupCSharpEligible(scene,e));
        static bool Room(ForgeSceneManifest[] catalog,int add) => catalog.Sum(s => s.Entities.Count(e =>
            e.Components.Any(c => c.TypeId == SceneCSharpBehaviour.TypeId))) <= SceneCSharpBehaviour.MaximumBindings-add;
        _bindingBusy=true;
        try
        {
            SetStatus(EditorLocalization.Get("BoundChecking"));
            var sources=ProjectService.ReadSavedCSharpSources(project);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
            if(!Current())return;
            if(!Room(catalog,targets.Length)){ SetStatus(EditorLocalization.Get("GroupBindingQuota"),warning:true); return; }
            var result=await CSharpSourceCheck.CheckAsync(sources,CancellationToken.None);
            if(!Current())return;
            var decision=await new CSharpBindingWindow(scene,targets[0],result,targets).ShowDialog<CSharpBindingWindow.Selection?>(this);
            if(decision?.ClassName is not string className||!Current())return;
            var latest=await _projectService.LoadSceneCatalogAsync(project,scene);
            if(!Current()||result.Status!=CSharpCheckStatus.Success||result.Behaviours is not {Complete:true} checkedClasses||
                !checkedClasses.Names.Contains(className,StringComparer.Ordinal)||
                !ProjectService.ReadSavedCSharpSources(project).SequenceEqual(sources))
            {SetStatus(EditorLocalization.Get("GroupParameterStale"),warning:true);return;}
            if(!Room(latest,targets.Length)){SetStatus(EditorLocalization.Get("GroupBindingQuota"),warning:true);return;}
            var next=scene with { Entities=scene.Entities.Select(e=>ids.Contains(e.Id)?
                SceneCSharpBehaviour.Write(e,new SceneCSharpBehaviour(className)):e).ToArray() };
            RememberScene();_currentScene=next;RefreshHierarchy(selectionIds:ids.ToArray());
            SetStatus(EditorLocalization.Format("GroupBindingDone",targets.Length));
        }
        catch(Exception error) when(error is IOException or InvalidDataException or InvalidOperationException or UnauthorizedAccessException or ArgumentException)
        {ReportError(EditorLocalization.Get("GroupBindingTitle"),error);}
        finally{_bindingBusy=false;}
    }
}
