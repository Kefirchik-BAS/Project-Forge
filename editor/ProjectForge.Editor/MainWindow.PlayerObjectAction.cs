using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>One graph draft for a configurable player action. Cancelling leaves the scene and graph unmodified.</summary>
    private async Task OpenPlayerObjectActionAsync()
    {
        if(_currentProject is not {} project||_currentScene is not {} scene||_switching||_saving||_confirming)return;
        _confirming=true;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
                acquired.SourceRevision==_savedSceneRevision&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            var items=ProjectItems.List(project);
            if(!Current())return;
            if(!ConsumableRecipeSettings.HasPlayer(acquired)||PlayerObjectActionSettings.EligibleTargets(acquired).Length==0)
            {SetStatus(PlayerObjectActionSettings.Unavailable().Message);return;}
            PlayerObjectActionAuthoring.Prepared? prepared=null;
            var wizard=new PlayerObjectActionWindow(acquired,source?.Document,items,s=>{
                if(!Current())throw PlayerObjectActionSettings.Unavailable();
                prepared=PlayerObjectActionAuthoring.Prepare(acquired,catalog,source,s,items);
            });
            var accepted=await wizard.ShowDialog<PlayerObjectActionSettings?>(this);
            if(accepted is null||prepared is null||!Current())return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            if(!Current()||latest?.Digest!=source?.Digest||!accepted.SourcesAvailable(acquired,latest?.Document,ProjectItems.List(project)))
            {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            var session=new GraphEditorWindow.GraphSession{Pending=PendingGraphScene(project,scene,acquired)};
            session.Tabs[acquired.SceneId]=new GraphEditorWindow.GraphTab(acquired,source,prepared.Draft,prepared.Baseline,prepared.Entry);
            var graph=new GraphEditorWindow(project,acquired,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Действие игрока сохранено.","Player action saved."));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(ProjectItems.L("Действие игрока по объектам","Player action on objects"),error);}
        finally{_confirming=false;}
    }
}
