using Avalonia.Interactivity;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private async void OnEncounterContactClick(object? sender,RoutedEventArgs args)
    {
        if(TryInspectorHeaderTarget(out var scene,out var npc))await OpenEncounterContactAsync(scene,npc);
    }

    /// <summary>Open a generated ordinary graph from the selected NPC, preserving an unsaved scene.</summary>
    private async Task OpenEncounterContactAsync(ForgeSceneManifest scene,ForgeSceneEntity npc)
    {
        if(_currentProject is not {} project||!ReferenceEquals(scene,_currentScene)||_selectedEntityId!=npc.Id||
            _fixedObjects.Contains(npc.Id)||_hiddenObjects.Contains(npc.Id)||ProtectedSelection()||_groupSelection.Length>1||
            _switching||_saving||_confirming||_dragEntityId.HasValue)return;
        _confirming=true;Guid? existing=null;string? digest=null;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
                acquired.SourceRevision==_savedSceneRevision&&_selectedEntityId==npc.Id&&_groupSelection.Length<=1&&
                !_fixedObjects.Contains(npc.Id)&&!_hiddenObjects.Contains(npc.Id)&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            if(!Current())return;
            var known=EncounterContactSettings.Existing(source?.Document).FirstOrDefault(c=>c.Npc==npc.Id);
            var edit=EncounterContactEdit.Recognize(acquired,source?.Document,npc);
            if(known.Entry!=Guid.Empty&&source is not null&&edit is null){existing=known.Entry;digest=source.Digest;return;}
            if(edit is null&&EncounterContactSettings.Reason(acquired,npc,source?.Document) is string reason){SetStatus(reason);return;}
            EncounterContactAuthoring.Prepared? prepared=null;
            var wizard=new EncounterContactWindow(acquired,npc,source?.Document,settings=>{
                if(!Current())throw EncounterContactSettings.Unavailable();
                prepared=edit is null?EncounterContactAuthoring.Prepare(acquired,catalog,source,settings):EncounterContactEdit.Apply(edit,settings,catalog);
            },edit);
            var accepted=await wizard.ShowDialog<EncounterContactSettings?>(this);
            if(accepted is null||prepared is null||!Current())return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var actual=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            bool exact=edit is null?accepted.SourcesAvailable(acquired,actual?.Document):
                EncounterContactEdit.Recognize(acquired,actual?.Document,npc) is {} refreshed&&refreshed.Entry==edit.Entry&&
                    refreshed.Settings==edit.Settings&&refreshed.Accepts(accepted);
            if(!Current()||actual?.Digest!=source?.Digest||!exact)
            {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            var session=new GraphEditorWindow.GraphSession{Pending=PendingGraphScene(project,scene,acquired)};
            session.Tabs[acquired.SceneId]=new GraphEditorWindow.GraphTab(acquired,source,prepared.Draft,prepared.Baseline,prepared.Entry);
            var graph=new GraphEditorWindow(project,acquired,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(EditorLocalization.Get("GraphSaved"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(ProjectItems.L("Игровой контакт NPC","NPC gameplay contact"),error);}
        finally
        {
            _confirming=false;
            if(existing is Guid node&&digest is not null&&ReferenceEquals(project,_currentProject)&&_selectedEntityId==npc.Id)
                await ShowSceneGraphAsync(initialNode:node,expectedDigest:digest);
        }
    }
}
