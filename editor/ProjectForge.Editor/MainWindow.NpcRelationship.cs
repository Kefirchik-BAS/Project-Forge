using Avalonia.Interactivity;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private async void OnNpcRelationshipClick(object? sender,RoutedEventArgs args)
    {
        if(TryInspectorHeaderTarget(out var scene,out var npc))await OpenNpcRelationshipAsync(scene,npc);
    }

    /// <summary>Configure exact NPC shared behaviour and ordinary graph together, without discarding unsaved edits.</summary>
    private async Task OpenNpcRelationshipAsync(ForgeSceneManifest scene,ForgeSceneEntity npc)
    {
        if(_currentProject is not {} project||!ReferenceEquals(scene,_currentScene)||_selectedEntityId!=npc.Id||
            _fixedObjects.Contains(npc.Id)||_hiddenObjects.Contains(npc.Id)||ProtectedSelection()||_groupSelection.Length>1||
            _switching||_saving||_confirming||_dragEntityId.HasValue)return;
        _confirming=true;Guid? existing=null;string? digest=null;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&acquired.SourceRevision==_savedSceneRevision&&
                _selectedEntityId==npc.Id&&_groupSelection.Length<=1&&!_fixedObjects.Contains(npc.Id)&&!_hiddenObjects.Contains(npc.Id)&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            var report=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,source?.Document,catalog);
            if(!Current())return;
            if(source is not null&&NpcRelationshipSettings.Existing(source.Document,npc) is Guid entry)
            {
                if(NpcRelationshipEdit.Recognize(acquired,source.Document,npc) is {} edit&&NpcRelationshipEdit.SourcesAvailable(edit,report))
                    await EditNpcRelationshipAsync(project,scene,acquired,npc,source,catalog,report,edit,Current);
                else{existing=entry;digest=source.Digest;}
                return;
            }
            if(NpcRelationshipSettings.Reason(acquired,npc,source?.Document,report) is string reason){SetStatus(reason);return;}
            NpcRelationshipPlan? plan=null;NpcRelationshipAuthoring.Prepared? prepared=null;
            var wizard=new NpcRelationshipWindow(acquired,npc,source?.Document,report,settings=>{
                if(!Current())throw NpcRelationshipSettings.Unavailable();
                var candidate=NpcRelationshipAuthoring.Create(acquired,settings,source?.Document,report);
                var draft=NpcRelationshipAuthoring.Prepare(candidate,catalog,source);plan=candidate;prepared=draft;
            });
            var accepted=await wizard.ShowDialog<NpcRelationshipSettings?>(this);
            if(accepted is null||plan is null||prepared is null||!Current())return;
            var chosen=plan;var draft=prepared;
            async Task<bool> ExactAsync()
            {
                if(!Current())return false;
                await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
                var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
                if(!Current()||latest?.Digest!=source?.Digest)return false;
                catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
                var now=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,latest?.Document,catalog);
                return Current()&&chosen.Settings.SourcesAvailable(acquired,latest?.Document,now);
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
                _history.Record((scene,selection));UpdateHistoryMenu();staged=true;RefreshHierarchy(npc.Id);
                return prospective with{SourceRevision=_savedSceneRevision};
            }) {ValidateBeforeSave=document=>NpcRelationshipAuthoring.RequireActions(document,draft)};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,draft.Draft,draft.Baseline,draft.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Отношение NPC сохранено.","NPC relationship saved."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(ProjectItems.L("Отношение NPC","NPC relationship"),error);}
        finally
        {
            _confirming=false;
            if(existing is Guid node&&digest is not null&&ReferenceEquals(project,_currentProject)&&_selectedEntityId==npc.Id)
                await ShowSceneGraphAsync(initialNode:node,expectedDigest:digest);
        }
    }
    /// <summary>Edit an existing verified relationship without rewriting the NPC or its activation reference.</summary>
    private async Task EditNpcRelationshipAsync(ForgeProjectManifest project,ForgeSceneManifest scene,ForgeSceneManifest acquired,
        ForgeSceneEntity npc,SceneGraphSource source,ForgeSceneManifest[] catalog,ProjectSharedKeyReport report,NpcRelationshipEditShape shape,Func<bool> current)
    {
        NpcRelationshipAuthoring.Prepared? prepared=null;
        var wizard=new NpcRelationshipWindow(acquired,npc,source.Document,report,settings=>{
            if(!current()||!shape.Accepts(settings)||settings==shape.Settings||!NpcRelationshipEdit.SourcesAvailable(shape,report))
                throw NpcRelationshipEdit.Unavailable();
            prepared=NpcRelationshipEdit.Apply(shape,settings,catalog);
        },shape);
        var chosen=await wizard.ShowDialog<NpcRelationshipSettings?>(this);
        if(chosen is null||prepared is null||!current())return;
        await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
        var actual=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
        if(!current()||actual is null||actual.Digest!=source.Digest)
        {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
        var now=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,actual.Document,catalog);
        if(!current()||NpcRelationshipEdit.Recognize(acquired,actual.Document,npc) is not {} refreshed||
            refreshed.Entry!=shape.Entry||refreshed.Settings!=shape.Settings||!refreshed.Accepts(chosen)||!NpcRelationshipEdit.SourcesAvailable(refreshed,now))
        {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        var session=new GraphEditorWindow.GraphSession{Pending=PendingGraphScene(project,scene,acquired)};
        session.Tabs[acquired.SceneId]=new GraphEditorWindow.GraphTab(acquired,source,prepared.Draft,prepared.Baseline,prepared.Entry);
        var graph=new GraphEditorWindow(project,acquired,source,catalog,allowSceneSwitch:false,session:session);
        if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Отношение NPC сохранено.","NPC relationship saved."));
        RefreshOwnedParameters();
    }
}
