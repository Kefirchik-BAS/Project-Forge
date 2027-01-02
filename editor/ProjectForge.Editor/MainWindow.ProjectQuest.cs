using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Create an ordered quest from the selected player and existing scene/project data, without replacing logic.</summary>
    private async Task OpenProjectQuestAsync(ForgeSceneManifest scene,ForgeSceneEntity entity)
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
            var items=ProjectItems.List(project);
            if(!Current())return;
            if(items.Length==0)throw new InvalidOperationException(ProjectItems.L("Сначала создайте предмет награды в библиотеке предметов проекта.","First create a reward item in the project item library."));
            if(report.Incomplete)throw new InvalidOperationException(EditorLocalization.Get("ScriptMultiDialogueScanIncomplete"));
            ProjectQuestPlan? plan=null;ProjectQuestAuthoring.Prepared? prepared=null;
            var creator=new ProjectQuestWindow(acquired,source?.Document,report,items,settings=>{
                if(!Current()||!settings.SourcesAvailable(acquired,source?.Document,report,items))throw ProjectQuestAuthoring.Unavailable();
                var candidate=ProjectQuestAuthoring.Create(acquired,settings);
                var draft=ProjectQuestAuthoring.Prepare(candidate,catalog,source);
                plan=candidate;prepared=draft;
            });
            var result=await creator.ShowDialog<ProjectQuestSettings?>(this);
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
                return Current()&&chosen.Settings.SourcesAvailable(acquired,latest?.Document,currentReport,ProjectItems.List(project));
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
            }) {ValidateBeforeSave=document=>ProjectQuestAuthoring.RequireActions(document,chosen)};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,draft.Draft,draft.Baseline,draft.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Задание сохранено.","Quest saved."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(ProjectItems.L("Создать цепочку задания","Create quest chain"),error);}
        finally{_confirming=false;}
    }
}
