using Avalonia.Interactivity;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Create scene-level weather/decor states using existing graph and shared project data.</summary>
    private async void OnWeatherClick(object? sender,RoutedEventArgs args)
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
            var existing=WeatherEdit.Recognize(acquired,source?.Document);
            if(existing is null&&SceneHud.Elements(acquired).Any(e=>e.Screen==WeatherAuthoring.Screen("")))
            {
                SetStatus(WeatherAuthoring.L("Окружение изменено вручную. Откройте его обычный граф.","Environment has manual changes. Open its regular graph."));return;
            }
            WeatherPlan? plan=null;WeatherAuthoring.Prepared? prepared=null;
            var creator=new WeatherWindow(acquired,source?.Document,report,settings=>{
                if(!Current())throw WeatherAuthoring.Unavailable();
                if(existing is null)
                {
                    if(!settings.SourcesAvailable(acquired,source?.Document,report))throw WeatherAuthoring.Unavailable();
                    var candidate=WeatherAuthoring.Create(acquired,settings);
                    prepared=WeatherAuthoring.Prepare(candidate,catalog,source);plan=candidate;
                }
                else
                {
                    if(source is null||!existing.Accepts(settings)||!existing.SourcesAvailable(acquired,report))throw WeatherAuthoring.Unavailable();
                    var editScene=existing.UpdateScene(acquired,settings);
                    var colliders=ProjectService.GraphColliderTargets(editScene);var animation=ProjectService.GraphAnimationTargets(editScene);
                    var editDraft=new SceneGraphDraft(source.Document,colliders.Triggers,ProjectService.GraphSceneTargets(editScene,catalog),ProjectService.GraphEntities(editScene),
                        ProjectService.GraphButtons(editScene),ProjectService.GraphHudElements(editScene),animation.Animations,animation.Clips,
                        colliders.Dynamic,colliders.Solid,colliders.Angular,ProjectService.GraphTransformTargets(editScene),ProjectService.GraphLights(editScene),
                        ProjectService.GraphEmitters(editScene),ProjectService.GraphObjects3D(editScene),ProjectService.GraphDynamicBodies3D(editScene),
                        ProjectService.GraphPhysicalBodies3D(editScene),ProjectService.GraphPositionTargets3D(editScene),animation.Markers,
                        ProjectService.GraphHudTexts(editScene),ProjectService.GraphBehaviourKinds(editScene),nativeSensors:colliders.NativeSensors);
                    editDraft.UpdateWeather(editScene,existing,settings);SceneHud.ValidateBindings(editScene,editDraft.Document);
                    plan=new(editScene,settings,existing.Caption);prepared=new(editDraft,source.Document,existing.Entry);
                }
            },existing);
            var result=await creator.ShowDialog<WeatherSettings?>(this);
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
                return Current()&&(existing is null?chosen.Settings.SourcesAvailable(acquired,latest?.Document,currentReport):
                    existing.Accepts(chosen.Settings)&&existing.SourcesAvailable(acquired,currentReport));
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
            }) {ValidateBeforeSave=document=>{
                WeatherAuthoring.RequireActions(document,chosen);
                if(existing is not null&&(WeatherEdit.Recognize(prospective,document) is not {} actual||actual.Entry!=existing.Entry||
                    actual.Caption!=existing.Caption||actual.Timer!=existing.Timer||!actual.CaptionNodes.SequenceEqual(existing.CaptionNodes)||
                    !actual.VisualNodes.SelectMany(x=>x).SequenceEqual(existing.VisualNodes.SelectMany(x=>x))||!WeatherEditShape.Same(actual.Initial,chosen.Settings)))
                    throw WeatherAuthoring.Unavailable();
            }};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,draft.Draft,draft.Baseline,draft.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Погода и декорации сохранены.","Weather and decorations saved."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(ProjectItems.L("Настроить погоду и декорации","Set up weather and decorations"),error);}
        finally{_confirming=false;}
    }
}
