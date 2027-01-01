using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Make group editing discoverable only with multiple objects selected; a single lock protects the whole group.</summary>
    private void RefreshGroupEditActions()
    {
        bool group = _currentProject is not null && _groupSelection.Length > 1;
        bool editable = group && !_groupSelection.Any(_fixedObjects.Contains);
        GroupRenameButton.IsVisible = GroupVariationButton.IsVisible = GroupFormationButton.IsVisible = group;
        GroupFormationButton.IsEnabled=GroupFormationMenu.IsEnabled=editable;
        GroupRenameButton.IsEnabled = GroupRenameMenu.IsEnabled = GroupVariationButton.IsEnabled = GroupVariationMenu.IsEnabled = editable;
        GroupTransformButton.IsVisible = GroupPivotButton.IsVisible = GroupAppearanceButton.IsVisible = GroupMaterialsButton.IsVisible = group;
        GroupTransformButton.IsEnabled = GroupTransformMenu.IsEnabled = GroupPivotButton.IsEnabled = GroupPivotMenu.IsEnabled = GroupAppearanceButton.IsEnabled = GroupAppearanceMenu.IsEnabled = GroupMaterialsButton.IsEnabled = GroupMaterialsMenu.IsEnabled =
            editable;
        GroupPhysicsButton.IsVisible = group;
        var groupIds = _groupSelection.ToHashSet();
        RefreshGroupSpriteSizeActions(group,editable,groupIds);
        bool hasCollider = group && _currentScene is { } scene &&
            scene.Entities.Any(entity => groupIds.Contains(entity.Id) && entity.Components.Any(c => c.TypeId == SceneBox2D.TypeId));
        GroupPhysicsButton.IsEnabled = GroupPhysicsMenu.IsEnabled = editable && hasCollider;
        RefreshGroupBoundsLayoutActions(group,editable,groupIds);
        RefreshGroupColliderActions(group, editable);
        RefreshGroupTriggerZoneActions(group,editable);
        RefreshGroupColliderCopyActions(group, editable, hasCollider);
        RefreshGroupEffectActions(group,editable,groupIds);
        RefreshGroupEffectEditActions(group,editable);
        RefreshGroupParameterActions(group,editable,groupIds);
        RefreshGroupBindingActions(group,editable,groupIds);
        RefreshGroupAnimationActions(group, editable);
        RefreshGroupRuntimeActions(group, editable);
        RefreshGroupDashboard(group,editable,groupIds);
    }

    /// <summary>Resolve the exact current group before opening or applying a dialog.</summary>
    private bool TryGroupEditTargets(out ForgeProjectManifest project, out ForgeSceneManifest scene, out ForgeSceneEntity[] entities)
    {
        project = null!; scene = null!; entities = [];
        if (_currentProject is not { } currentProject || _currentScene is not { } currentScene ||
            _groupSelection.Length < 2 || _dragEntityId.HasValue || _marquee is not null ||
            _saving || _switching || _confirming || ProtectedSelection()) return false;
        var ids = _groupSelection.ToHashSet();
        var selected = currentScene.Entities.Where(e => ids.Contains(e.Id)).ToArray();
        if (selected.Length != ids.Count || selected.Length < 2) return false;
        project = currentProject; scene = currentScene; entities = selected;
        return true;
    }

    /// <summary>Open independent field editing for the current group.</summary>
    private async void OnGroupTransformClick(object? sender, RoutedEventArgs args) =>
        await EditGroupTransformAsync(targets => new GroupTransformWindow(targets), "GroupTransformTitle");

    /// <summary>Open the shared-center geometric operation for the current group.</summary>
    private async void OnGroupPivotClick(object? sender, RoutedEventArgs args) =>
        await EditGroupTransformAsync(targets => new GroupPivotWindow(targets), "GroupPivotTitle");

    /// <summary>Vary independent object poses, preserving aspect ratios and rejecting stale scene or protection state.</summary>
    private async void OnGroupVariationClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected))return;
        if(selected.Length>GroupVariationPlan.Limit)
        {SetStatus(EditorLocalization.Get("GroupVariationInvalid"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();var hidden=_hiddenObjects.ToHashSet();var locked=_fixedObjects.ToHashSet();
        Dictionary<Guid,ForgeTransform2D>? changes;
        _confirming=true;
        try{changes=await new GroupVariationWindow(GroupVariationPlan.Prepare(scene,selected,hidden)).ShowDialog<Dictionary<Guid,ForgeTransform2D>?>(this);}
        catch(Exception error){ReportError(EditorLocalization.Get("GroupVariationTitle"),error);return;}
        finally{_confirming=false;}
        if(changes is null||changes.Count==0)return;
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var currentProject,out var currentScene,out var currentSelected)||
            !ReferenceEquals(project,currentProject)||!ReferenceEquals(scene,currentScene)||!ids.SetEquals(currentSelected.Select(e=>e.Id))||
            !hidden.SetEquals(_hiddenObjects)||!locked.SetEquals(_fixedObjects)||changes.Any(pair=>!ids.Contains(pair.Key)||
                hidden.Contains(pair.Key)||!InspectorTransformRules.IsValid(pair.Value)))
        {SetStatus(EditorLocalization.Get("GroupTransformStale"),warning:true);return;}
        var allowed=GroupVariationPlan.Prepare(scene,selected,hidden).Where(row=>row.Blocked is null).Select(row=>row.Id).ToHashSet();
        if(changes.Keys.Any(id=>!allowed.Contains(id))){SetStatus(EditorLocalization.Get("GroupTransformStale"),warning:true);return;}
        var next=scene.Entities.Select(entity=>changes.TryGetValue(entity.Id,out var pose)?ForgeSceneTransform2D.Write(entity,pose):entity).ToArray();
        ProjectService.ValidateLinkedPrefabScene(next);
        RememberScene();_currentScene=scene with{Entities=next};
        RefreshHierarchy(selectionIds:selected.Select(e=>e.Id).ToArray());
        SetStatus(EditorLocalization.Format("GroupVariationDone",changes.Count));
    }

    /// <summary>Arrange exact independent origins after comparing the complete preview against the unchanged scene.</summary>
    private async void OnGroupFormationClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var project,out var scene,out var selected))return;
        if(selected.Length>GroupVariationPlan.Limit){SetStatus(EditorLocalization.Get("GroupFormationInvalid"),warning:true);return;}
        var ids=selected.Select(e=>e.Id).ToHashSet();var hidden=_hiddenObjects.ToHashSet();var locked=_fixedObjects.ToHashSet();
        GroupFormationReview? approved;
        _confirming=true;
        try{approved=await new GroupFormationWindow(GroupVariationPlan.Prepare(scene,selected,hidden)).ShowDialog<GroupFormationReview?>(this);}
        catch(Exception error){ReportError(EditorLocalization.Get("GroupFormationTitle"),error);return;}
        finally{_confirming=false;}
        if(approved is not {CanApply:true})return;
        if(!CanUseSceneSelectionSets()||_bindingBusy||_importingSprites||
            !TryGroupEditTargets(out var currentProject,out var currentScene,out var currentSelected)||
            !ReferenceEquals(project,currentProject)||!ReferenceEquals(scene,currentScene)||!ids.SetEquals(currentSelected.Select(e=>e.Id))||
            !hidden.SetEquals(_hiddenObjects)||!locked.SetEquals(_fixedObjects))
        {SetStatus(EditorLocalization.Get("GroupTransformStale"),warning:true);return;}
        try
        {
            var review=GroupFormationPlan.Review(GroupVariationPlan.Prepare(scene,selected,hidden),approved.Request);
            if(!review.CanApply||!approved.Rows.SequenceEqual(review.Rows))
            {SetStatus(EditorLocalization.Get("GroupTransformStale"),warning:true);return;}
            var next=scene.Entities.Select(entity=>review.Changes.TryGetValue(entity.Id,out var pose)?ForgeSceneTransform2D.Write(entity,pose):entity).ToArray();
            ProjectService.ValidateLinkedPrefabScene(next);
            RememberScene();_currentScene=scene with{Entities=next};RefreshHierarchy(selectionIds:selected.Select(e=>e.Id).ToArray());
            SetStatus(EditorLocalization.Format("GroupFormationDone",review.Changes.Count));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("GroupFormationTitle"),error);}
    }

    /// <summary>Open a group dialog, then commit a complete validated plan as one undoable edit.</summary>
    private async Task EditGroupTransformAsync(Func<GroupTransformTarget[], Window> buildDialog, string titleKey)
    {
        if (!TryGroupEditTargets(out var project, out var scene, out var selected)) return;
        var selectedIds = selected.Select(e => e.Id).ToHashSet();
        var targets = selected.Select(e => new GroupTransformTarget(e.Id, e.Name, ForgeSceneTransform2D.Read(e))).ToArray();
        Dictionary<Guid, ForgeTransform2D>? changes;
        _confirming = true;
        try { changes = await buildDialog(targets).ShowDialog<Dictionary<Guid, ForgeTransform2D>?>(this); }
        catch (Exception error) { ReportError(EditorLocalization.Get(titleKey), error); return; }
        finally { _confirming = false; }
        if (changes is null) return;
        if (!TryGroupEditTargets(out var currentProject, out var currentScene, out var currentSelected) ||
            !ReferenceEquals(project, currentProject) || !ReferenceEquals(scene, currentScene) ||
            !selectedIds.SetEquals(currentSelected.Select(e => e.Id)) ||
            changes.Any(pair => !selectedIds.Contains(pair.Key) || !InspectorTransformRules.IsValid(pair.Value)))
        {
            SetStatus(EditorLocalization.Get("GroupTransformStale"));
            return;
        }
        if (changes.Count == 0) { SetStatus(EditorLocalization.Get("InspectorTransformUnchanged")); return; }
        var modified = scene.Entities.Select(e => changes.TryGetValue(e.Id, out var pose)
            ? ForgeSceneTransform2D.Write(e, pose) : e).ToArray();
        RememberScene();
        _currentScene = scene with { Entities = modified };
        RefreshHierarchy(selectionIds: selectedIds.ToArray());
        SetStatus(EditorLocalization.Format("GroupTransformApplied", changes.Count));
    }
}
