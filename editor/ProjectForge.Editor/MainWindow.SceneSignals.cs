using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Connect existing inputs to a real scene-local signal; explicit graph save only.</summary>
    private async Task OpenSceneSignalsAsync(SceneSignalInput? requiredInput=null)
    {
        if(_currentProject is not {} project||_currentScene is not {} scene||_switching||_saving||_confirming)return;
        if(requiredInput is { } exact&&(_selectedEntityId!=exact.Target||_groupSelection.Length>1))return;
        _confirming=true;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
                acquired.SourceRevision==_savedSceneRevision&&!_switching&&!_saving&&
                (requiredInput is null||_selectedEntityId==requiredInput.Target&&_groupSelection.Length<=1);
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            if(!Current())return;
            if(requiredInput is not null&&!SceneSignalAuthoring.AvailableInputs(acquired,source?.Document).Any(c=>c.Input==requiredInput))
            {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            SceneSignalAuthoring.Prepared? prepared=null;
            var wizard=new SceneSignalWindow(acquired,source?.Document,s=>{
                if(!Current()||requiredInput is not null&&!s.Inputs.Contains(requiredInput))throw SceneSignalAuthoring.Unavailable();
                prepared=SceneSignalAuthoring.Prepare(acquired,catalog,source,s);
            },requiredInput);
            var accepted=await wizard.ShowDialog<SceneSignalSettings?>(this);
            if(accepted is null||prepared is null||!Current())return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            if(!Current()||latest?.Digest!=source?.Digest||!accepted.SourcesAvailable(acquired,latest?.Document)||
                requiredInput is not null&&!accepted.Inputs.Contains(requiredInput))
            {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            var session=new GraphEditorWindow.GraphSession{Pending=PendingGraphScene(project,scene,acquired)};
            session.Tabs[acquired.SceneId]=new GraphEditorWindow.GraphTab(acquired,source,prepared.Draft,prepared.Baseline,prepared.Entry);
            var graph=new GraphEditorWindow(project,acquired,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Сигнал сцены сохранён.","Scene signal saved."));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(ProjectItems.L("Сигналы сцены","Scene signals"),error);}
        finally{_confirming=false;}
    }
}
