using Avalonia.Interactivity;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Create scene-level day cycle using existing graph and shared project data, without replacing logic.</summary>
    private async void OnDayCycleClick(object? sender,RoutedEventArgs args)
    {
        if(_currentProject is not {} project||_currentScene is not {} scene||_dragEntityId.HasValue||_switching||_saving||_confirming)return;
        _confirming=true;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
                acquired.SourceRevision==_savedSceneRevision&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            var report=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,source?.Document,catalog);
            if(!Current())return;
            if(report.Incomplete)throw new InvalidOperationException(EditorLocalization.Get("ScriptMultiDialogueScanIncomplete"));
            if(source is not null&&DayCycleEdit.Recognize(acquired,source.Document) is {} existing)
            {
                await EditDayCycleAsync(project,scene,acquired,source,catalog,report,existing,Current);return;
            }
            if(SceneHud.Elements(acquired).Any(e=>e.Screen==DayCycleAuthoring.Screen))
            {
                SetStatus(DayCycleAuthoring.L("Цикл изменён вручную. Откройте его обычный граф.","The cycle has manual changes. Open its regular graph."));return;
            }
            DayCyclePlan? plan=null;DayCycleAuthoring.Prepared? prepared=null;
            var creator=new DayCycleWindow(acquired,source?.Document,report,settings=>{
                if(!Current()||!settings.SourcesAvailable(acquired,source?.Document,report))throw DayCycleAuthoring.Unavailable();
                var candidate=DayCycleAuthoring.Create(acquired,settings);
                var draft=DayCycleAuthoring.Prepare(candidate,catalog,source);
                plan=candidate;prepared=draft;
            });
            var result=await creator.ShowDialog<DayCycleSettings?>(this);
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
                return Current()&&chosen.Settings.SourcesAvailable(acquired,latest?.Document,currentReport);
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
                _history.Record((scene,selection));UpdateHistoryMenu();staged=true;RefreshHierarchy(selectionIds:selection);
                return prospective with{SourceRevision=_savedSceneRevision};
            }) {ValidateBeforeSave=document=>DayCycleAuthoring.RequireActions(document,chosen)};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,draft.Draft,draft.Baseline,draft.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Цикл суток сохранён.","Day cycle saved."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(ProjectItems.L("Настроить цикл суток","Set up day cycle"),error);}
        finally{_confirming=false;}
    }
    /// <summary>Change phase literals without replacing existing HUD, graph identities or saved shared keys.</summary>
    private async Task EditDayCycleAsync(ForgeProjectManifest project,ForgeSceneManifest scene,ForgeSceneManifest acquired,
        SceneGraphSource source,ForgeSceneManifest[] catalog,ProjectSharedKeyReport report,DayCycleEditShape shape,Func<bool> current)
    {
        SceneGraphDraft? edited=null;
        var wizard=new DayCycleWindow(acquired,source.Document,report,values=>{
            if(!current()||!shape.Accepts(values))throw DayCycleAuthoring.Unavailable();
            var colliders=ProjectService.GraphColliderTargets(acquired);var targets=ProjectService.GraphSceneTargets(acquired,catalog);
            var animation=ProjectService.GraphAnimationTargets(acquired);
            var draft=new SceneGraphDraft(source.Document,colliders.Triggers,targets,ProjectService.GraphEntities(acquired),
                ProjectService.GraphButtons(acquired),ProjectService.GraphHudElements(acquired),animation.Animations,animation.Clips,
                colliders.Dynamic,colliders.Solid,colliders.Angular,ProjectService.GraphTransformTargets(acquired),ProjectService.GraphLights(acquired),
                ProjectService.GraphEmitters(acquired),ProjectService.GraphObjects3D(acquired),ProjectService.GraphDynamicBodies3D(acquired),
                ProjectService.GraphPhysicalBodies3D(acquired),ProjectService.GraphPositionTargets3D(acquired),animation.Markers,
                ProjectService.GraphHudTexts(acquired),ProjectService.GraphBehaviourKinds(acquired),nativeSensors:colliders.NativeSensors);
            draft.UpdateDayCycle(acquired,shape,values);SceneHud.ValidateBindings(acquired,draft.Document);edited=draft;
        },shape);
        var accepted=await wizard.ShowDialog<DayCycleSettings?>(this);
        if(accepted is null||edited is null||!current())return;
        await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
        var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
        if(!current()||latest?.Digest!=source.Digest){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        var session=new GraphEditorWindow.GraphSession{Pending=PendingGraphScene(project,scene,acquired)};
        session.Tabs[acquired.SceneId]=new GraphEditorWindow.GraphTab(acquired,source,edited,source.Document,shape.Entry);
        var graph=new GraphEditorWindow(project,acquired,source,catalog,allowSceneSwitch:false,session:session);
        if(await graph.ShowDialog<bool>(this))SetStatus(DayCycleAuthoring.L("Цикл суток изменён.","Day cycle updated."));
        RefreshOwnedParameters();
    }

}
