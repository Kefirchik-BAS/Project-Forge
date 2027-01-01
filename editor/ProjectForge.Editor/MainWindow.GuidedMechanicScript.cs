using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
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
            if(HasChanges)
            {
                if(!await ConfirmMechanicScriptSaveAsync(entity,preset,existing:true,triggerChanged:false)||!Current()||
                    !await ExactSourceAsync()||!await SaveCurrentAsync()||HasChanges)return;
            }
            if(!ReferenceEquals(scene,_currentScene)||!ReferenceEquals(project,_currentProject)||HasChanges)return;
            if(source is not null)await ShowSceneGraphAsync(initialNode:existing,expectedDigest:source.Digest);
            return;
        }
        var target=GuidedMechanicScript.PrepareTrigger(entity,preset);
        var proposed=ReferenceEquals(target,entity)?scene:scene with{Entities=scene.Entities.Select(e=>e.Id==entity.Id?target:e).ToArray()};
        var prospective=proposed with{SourceRevision=acquired.SourceRevision};
        var catalog=await _projectService.LoadSceneCatalogAsync(project,prospective);
        if(!Current())return;
        var keys=SceneSessionKeyCatalog.Collect(source?.Document,SceneHud.Read(prospective),prospective.Entities).Select(k=>k.Key).ToArray();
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
            },initialRecipe:recipe,lockRecipe:true).ShowDialog<TriggerScriptSelection?>(this);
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
        var prepared=GuidedMechanicScript.Prepare(prospective,catalog,source,entity.Id,selection);
        bool changed=!ReferenceEquals(proposed,scene);
        if(changed||HasChanges)
        {
            if(!await ConfirmMechanicScriptSaveAsync(entity,preset,existing:false,triggerChanged:changed)||!Current())return;
            if(!await ExactSourceAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            // Recheck chosen destination identities/revisions once more after the save confirmation.
            catalog=await _projectService.LoadSceneCatalogAsync(project,prospective);
            if(!Current()||requested.Any(id=>catalog.FirstOrDefault(level=>level.SceneId==id&&id!=scene.SceneId) is not {} latest||
                (!revisions.TryGetValue(id,out var revision)||revision is null||latest.SourceRevision!=revision||
                !destinations.Contains(PortalRepairWindow.Destination.FromScene(latest)))))
            {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            if(changed)
            {
                SceneParticleEmitter.ValidateScene(proposed.Entities);SceneLighting2D.Validate(proposed.Entities);SceneDistanceJoint2D.ValidateScene(proposed.Entities);
                RememberScene();_currentScene=proposed;RefreshHierarchy(entity.Id);
            }
            if(!await SaveCurrentAsync()||HasChanges)return;
        }
        if(!ReferenceEquals(_currentScene,proposed)||!ReferenceEquals(_currentProject,project)||HasChanges||
            _selectedEntityId!=entity.Id||_fixedObjects.Contains(entity.Id)||_dragEntityId.HasValue)return;
        var saved=proposed with{SourceRevision=_savedSceneRevision};
        await ProjectService.VerifyGraphAuthoringSourcesAsync(project,saved);
        var currentSource=await ProjectService.ReadSceneGraphSourceAsync(project,saved);
        if(currentSource?.Digest!=source?.Digest||!ReferenceEquals(_currentScene,proposed)||!ReferenceEquals(_currentProject,project)||HasChanges)
        {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        catalog=await _projectService.LoadSceneCatalogAsync(project,saved);
        if(!ReferenceEquals(_currentScene,proposed)||!ReferenceEquals(_currentProject,project)||HasChanges||requested.Any(id=>
            !revisions.TryGetValue(id,out var revision)||revision is null||catalog.FirstOrDefault(level=>level.SceneId==id)?.SourceRevision!=revision))
        {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        // Reuse ordinary graph undo and Save against the acquired saved scene. The prepared UUIDs are not regenerated.
        var session=new GraphEditorWindow.GraphSession();
        session.Tabs[saved.SceneId]=new GraphEditorWindow.GraphTab(saved,source,prepared.Draft,prepared.Baseline,prepared.Entry);
        var graph=new GraphEditorWindow(project,saved,source,catalog,allowSceneSwitch:false,session:session);
        if(await graph.ShowDialog<bool>(this))SetStatus(EditorLocalization.Get("GraphSaved"));
        else SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
    }

    /// <summary>Explicit ordinary-save authorization after the isolated script review, before any authored change.</summary>
    private async Task<bool> ConfirmMechanicScriptSaveAsync(ForgeSceneEntity entity,MechanicPreset preset,bool existing,bool triggerChanged)
    {
        var dialog=new Window{Name="MechanicGuidedSaveReview",Title=EditorLocalization.Get("PresetGuidedReview"),Width=520,Height=285,
            MinWidth=420,MinHeight=240,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var text=new TextBlock{TextWrapping=Avalonia.Media.TextWrapping.Wrap,Text=entity.Name+" ["+entity.Id.ToString("D")+"]\n"+preset.Title+"\n\n"+
            EditorLocalization.Get(existing?"PresetGuidedExistingSave":triggerChanged?"PresetGuidedTriggerSave":"PresetGuidedSceneSave")};
        var save=new Button{Name="MechanicGuidedSave",Content=EditorLocalization.Get("PresetGuidedSaveOpen"),IsDefault=true};
        save.Classes.Add("primary");
        var cancel=new Button{Name="MechanicGuidedCancel",Content=EditorLocalization.Get("Cancel"),IsCancel=true};
        save.Click+=(_,_)=>dialog.Close(true);cancel.Click+=(_,_)=>dialog.Close(false);
        var grid=new Grid{Margin=new Thickness(14),RowDefinitions=new("*,Auto"),RowSpacing=8};
        grid.Children.Add(new ScrollViewer{Content=text});
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,save}};
        Grid.SetRow(actions,1);grid.Children.Add(actions);dialog.Content=grid;
        return await dialog.ShowDialog<bool>(this);
    }
}
