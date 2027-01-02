using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Author persistent progression from the selected player, keeping existing scene and graph untouched until Save Together.</summary>
    private async Task OpenPlayerProgressionAsync(ForgeSceneManifest scene,ForgeSceneEntity entity)
    {
        if(_currentProject is not {} project||!ReferenceEquals(scene,_currentScene)||_selectedEntityId!=entity.Id||
            ScenePlayer.Read(scene).Id!=entity.Id||_fixedObjects.Contains(entity.Id)||_hiddenObjects.Contains(entity.Id)||_switching||_saving||_confirming)return;
        _confirming=true;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
                acquired.SourceRevision==_savedSceneRevision&&_selectedEntityId==entity.Id&&_groupSelection.Length<=1&&
                !_fixedObjects.Contains(entity.Id)&&!_hiddenObjects.Contains(entity.Id)&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            var report=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,source?.Document,catalog);
            if(!Current())return;
            if(report.Incomplete)throw new InvalidOperationException(EditorLocalization.Get("ScriptMultiDialogueScanIncomplete"));
            if(!ConsumableRecipeSettings.HasPlayer(acquired))throw ProgressionAuthoring.Unavailable();
            var existing=ProgressionEdit.Recognize(acquired,source?.Document);
            if(SceneHud.Elements(acquired).Any(e=>e.Screen==ProgressionAuthoring.Screen)&&
                (existing is null||!ProgressionEdit.SourcesAvailable(existing,report)))throw ProgressionEdit.Unavailable();
            ProgressionPlan? plan=null;ProgressionAuthoring.Prepared? prepared=null;ProgressionEditResult? edited=null;
            var creator=new ProgressionWindow(acquired,source?.Document,report,settings=>{
                if(!Current())throw ProgressionAuthoring.Unavailable();
                if(existing is {} shape)
                {
                    if(!shape.Accepts(settings)||shape.Matches(settings)||!ProgressionEdit.SourcesAvailable(shape,report))throw ProgressionEdit.Unavailable();
                    var edit=ProgressionEdit.Apply(shape,settings,catalog);
                    edited=edit;plan=shape.Plan with{Scene=edit.Scene,Settings=settings};
                    prepared=new(edit.Draft,edit.Baseline,edit.Expected,edit.Entry);return;
                }
                if(!settings.SourcesAvailable(acquired,source?.Document,report))throw ProgressionAuthoring.Unavailable();
                var candidate=ProgressionAuthoring.Create(acquired,settings);
                var draft=ProgressionAuthoring.Prepare(candidate,catalog,source);
                plan=candidate;prepared=draft;
            },existing);
            var result=await creator.ShowDialog<ProgressionSettings?>(this);
            if(result is null||plan is null||prepared is null||!Current())return;
            var chosen=plan;var draft=prepared;
            async Task<bool> ExactAsync()
            {
                if(!Current())return false;
                await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
                var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
                if(!Current()||latest?.Digest!=source?.Digest)return false;
                catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
                var currentReport=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,latest?.Document,catalog);
                if(!Current())return false;
                if(existing is {} old)
                {
                    var current=ProgressionEdit.Recognize(acquired,latest?.Document);
                    return current is not null&&current.Entry==old.Entry&&current.Matches(old.Settings)&&
                        current.Accepts(chosen.Settings)&&ProgressionEdit.SourcesAvailable(current,currentReport);
                }
                return chosen.Settings.SourcesAvailable(acquired,latest?.Document,currentReport);
            }
            if(!await ExactAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            var prospective=chosen.Scene;var proposed=prospective with{SourceRevision=scene.SourceRevision};bool staged=false;
            var pending=new GraphEditorWindow.PendingSceneSave(prospective,async()=>{
                if(!await ExactAsync())throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                var savedBefore=_savedScene;var selection=SelectedIds();CancelSpritePlacement();_currentScene=proposed;
                if(!await SaveCurrentAsync()||!ReferenceEquals(proposed,_currentScene)||!ReferenceEquals(project,_currentProject))
                {
                    if(ReferenceEquals(project,_currentProject)&&ReferenceEquals(proposed,_currentScene)&&ReferenceEquals(savedBefore,_savedScene))
                    {_currentScene=scene;UpdateWindowTitle();RefreshFirstProjectGuideContext();}
                    throw new InvalidOperationException(EditorLocalization.Get("GraphSceneWriteFailed"));
                }
                _history.Record((scene,selection));UpdateHistoryMenu();staged=true;RefreshHierarchy(entity.Id);
                return prospective with{SourceRevision=_savedSceneRevision};
            }) {ValidateBeforeSave=document=>{
                if(edited is {} edit)ProgressionEdit.RequireActions(document,edit);
                else ProgressionAuthoring.RequireActions(document,draft);
            }};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,draft.Draft,draft.Baseline,draft.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Развитие сохранено.","Progression saved."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(ProjectItems.L("Настроить развитие","Set up progression"),error);}
        finally{_confirming=false;}
    }
}
