using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Complete a chosen gameplay preset's configuration without silently saving or replacing authored logic.</summary>
    private async Task ConfigureMechanicScriptAsync(ForgeProjectManifest project,ForgeSceneManifest scene,ForgeSceneEntity entity,
        MechanicPreset preset,Func<bool> stillCurrent)
    {
        if(GuidedMechanicScript.Recipe(preset.Id) is not int recipe||!stillCurrent()||!ReferenceEquals(project,_currentProject))return;
        var acquired=scene with{SourceRevision=_savedSceneRevision};
        bool Current()=>stillCurrent()&&ReferenceEquals(project,_currentProject)&&acquired.SourceRevision==_savedSceneRevision;
        await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
        if(!Current())return;
        async Task<bool> ExactSourceAsync()
        {
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            return Current()&&latest?.Digest==source?.Digest;
        }
        if(GuidedMechanicScript.ExistingEntry(source?.Document,entity.Id) is Guid existing)
        {
            // Existing logic is never replaced with the selected template.
            if(!Current()||!ReferenceEquals(scene,_currentScene))return;
            if(source is not null)await ShowSceneGraphAsync(initialNode:existing,expectedDigest:source.Digest);
            return;
        }
        var target=GuidedMechanicScript.PrepareTrigger(entity,preset);
        var proposed=ReferenceEquals(target,entity)?scene:scene with{Entities=scene.Entities.Select(e=>e.Id==entity.Id?target:e).ToArray()};
        var prospective=proposed with{SourceRevision=acquired.SourceRevision};
        var catalog=await _projectService.LoadSceneCatalogAsync(project,prospective);
        if(!Current())return;
        var keys=SceneSessionKeyCatalog.WithDefaults(SceneSessionKeyCatalog.Collect(source?.Document,SceneHud.Read(prospective),prospective.Entities),project.SessionDefaults).Select(k=>k.Key).ToArray();
        bool canObjective=ObjectiveGateSettings.SupportsEntity(target);
        var destinations=canObjective?catalog.Where(level=>level.SceneId!=scene.SceneId).Select(PortalRepairWindow.Destination.FromScene).ToArray():[];
        var revisions=catalog.Where(level=>level.SceneId!=scene.SceneId).ToDictionary(level=>level.SceneId,level=>level.SourceRevision);
        bool canQuest=QuestTurnInSettings.CanAttach(prospective,target,source?.Document);
        var selection=await new TriggerScriptPickerWindow(CollectibleScriptSettings.SupportsEntity(target),keys,canObjective,destinations,
            canQuest,QuestTurnInSettings.AvailableKeys(prospective,source?.Document),QuestTurnInSettings.AvailableButtons(prospective,source?.Document),
            SceneSessionKeyCatalog.WrittenKeys(prospective,source?.Document),async()=>{
                if(!Current())throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                var report=await ProjectService.ReadProjectSharedKeysAsync(project,prospective,source?.Document,catalog);
                if(!Current())throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                return report;
            },initialRecipe:recipe,lockRecipe:true,projectItems:ProjectItems.List(project),storageOwner:target.Id).ShowDialog<TriggerScriptSelection?>(this);
        if(selection is null||selection.Recipe!=recipe||!Current())return;
        if(!await ExactSourceAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        Guid? destination=selection.CompositeGate?.Destination??selection.LockedPortal?.Destination??(selection.Quest is {Action:QuestTurnInAction.ChangeScene}?selection.Quest.Destination:
            selection.Objective is {Action:ObjectiveGateAction.ChangeScene}?selection.Objective.Destination:null);
        Guid[] requested=selection.ChoicePortal is {} route?[route.FirstScene,route.SecondScene]:destination is Guid one?[one]:[];
        catalog=await _projectService.LoadSceneCatalogAsync(project,prospective);
        if(!Current()||requested.Any(id=>catalog.FirstOrDefault(level=>level.SceneId==id&&id!=scene.SceneId) is not {} latest||
            (!revisions.TryGetValue(id,out var revision)||revision is null||latest.SourceRevision!=revision||
                !destinations.Contains(PortalRepairWindow.Destination.FromScene(latest)))))
        {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        // Validate the actual generated graph before any scene change, preserving its exact fresh IDs.
        var prepared=GuidedMechanicScript.Prepare(prospective,catalog,source,entity.Id,selection,ProjectItems.List(project));
        bool changed=!ReferenceEquals(proposed,scene);
        // Reobserve the exact saved graph and acquired revisions before installing an accepted in-memory collider draft.
        if(!await ExactSourceAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        catalog=await _projectService.LoadSceneCatalogAsync(project,prospective);
        if(!Current()||requested.Any(id=>catalog.FirstOrDefault(level=>level.SceneId==id&&id!=scene.SceneId) is not {} latest||
            (!revisions.TryGetValue(id,out var revision)||revision is null||latest.SourceRevision!=revision||
                !destinations.Contains(PortalRepairWindow.Destination.FromScene(latest)))))
        {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        if(changed)
        {
            SceneParticleEmitter.ValidateScene(proposed.Entities);SceneLighting2D.Validate(proposed.Entities);SceneDistanceJoint2D.ValidateScene(proposed.Entities);SceneTriggerZone2D.ValidateScene(proposed.Entities);
            RememberScene();_currentScene=proposed;RefreshHierarchy(entity.Id);
        }
        if(!ReferenceEquals(_currentScene,proposed)||!ReferenceEquals(_currentProject,project)||
            _selectedEntityId!=entity.Id||_fixedObjects.Contains(entity.Id)||_dragEntityId.HasValue||
            prospective.SourceRevision!=_savedSceneRevision)return;
        // The accepted scene changes and prepared fresh graph UUIDs remain drafts. Only the graph's explicit Save Together writes the scene.
        var session=new GraphEditorWindow.GraphSession{Pending=PendingGraphScene(project,proposed,prospective)};
        session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,prepared.Draft,prepared.Baseline,prepared.Entry);
        var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
        if(await graph.ShowDialog<bool>(this))SetStatus(EditorLocalization.Get("GraphSaved"));
        else SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
    }
}
