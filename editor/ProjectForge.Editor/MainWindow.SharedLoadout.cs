using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>One isolated scene/graph draft, using original shared values and fresh local UUIDs.</summary>
    private async Task OpenSharedLoadoutAsync()
    {
        if(_currentProject is not {} project||_currentScene is not {} scene||_switching||_saving||_confirming)return;
        _confirming=true;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&acquired.SourceRevision==_savedSceneRevision&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            var scenes=await _projectService.LoadSceneCatalogAsync(project,acquired);
            var report=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,source?.Document,scenes);
            var catalog=await SharedLoadoutCatalog.ReadAsync(project,acquired,source,scenes,report);
            var items=ProjectItems.List(project);
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            IReadOnlySet<string> Icons()=>ProjectResourceCatalog.Scan(directory).Entries.Where(e=>e.Kind==ProjectResourceKind.Sprite).Select(e=>e.RelativePath).ToHashSet(StringComparer.Ordinal);
            var icons=Icons();var keys=QuestTurnInSettings.AvailableKeys(acquired,source?.Document);
            if(!Current())return;
            var inv=catalog.Inventories.Where(i=>i.SceneId!=scene.SceneId&&keys.Any(k=>(i.Settings with{ToggleKey=k}).SourcesAvailable(acquired,source?.Document,report,icons))&&
                !i.Settings.Slots.Any(s=>catalog.IsGearSelectionKey(s.Key)||s.EffectKey is string effect&&catalog.IsGearSelectionKey(effect))).ToArray();
            var gear=catalog.Gear.Where(g=>g.SceneId!=scene.SceneId&&keys.Length>0&&!SceneHud.Elements(acquired).Any(e=>e.Screen==GearAuthoring.Screen)&&
                !GearSettings.ConflictingGraph(source?.Document,g.Settings.SlotKey)&&!(g.Settings.AccessoryKey is string key&&GearSettings.ConflictingGraph(source?.Document,key))&&
                catalog.SharedGearAvailable(g.Settings,report,items)&&g.Settings.AllOptions.All(o=>icons.Contains(o.Item.Icon))).ToArray();
            if(inv.Length==0&&gear.Length==0){SetStatus(SharedLoadoutAuthoring.L("Нет совместимых готовых наборов в других сценах.","No compatible sets in other scenes."));return;}
            SharedLoadoutPrepared? draft=null;
            var window=new SharedLoadoutWindow(inv,gear,keys,selection=>draft=SharedLoadoutAuthoring.Prepare(acquired,scenes,source,catalog,selection,report,items,icons));
            var choice=await window.ShowDialog<SharedLoadoutChoice?>(this);
            if(choice is null||draft is null||!Current())return;
            var chosen=draft;var prospective=chosen.Scene;var proposed=prospective with{SourceRevision=scene.SourceRevision};bool staged=false;
            var paths=(chosen.Inventory?.Slots.Select(s=>s.Spec.Icon)??Enumerable.Empty<string>()).Concat(chosen.Gear?.Settings.AllOptions.Select(o=>o.Item.Icon)??Enumerable.Empty<string>()).Distinct(StringComparer.Ordinal).ToArray();
            async Task<Dictionary<string,string>> ReadIconsAsync(){var result=new Dictionary<string,string>(StringComparer.Ordinal);foreach(string path in paths)
            {using var reviewed=await InventorySlotIconReview.ReadAsync(directory,path)??throw SharedLoadoutAuthoring.Unavailable();result[path]=reviewed.Digest;}return result;}
            var digests=await ReadIconsAsync();
            async Task<bool> ExactAsync()
            {
                if(!Current())return false;
                await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
                var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
                if(!Current()||latest?.Digest!=source?.Digest)return false;
                scenes=await _projectService.LoadSceneCatalogAsync(project,acquired);
                var currentReport=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,latest?.Document,scenes);
                var actual=await SharedLoadoutCatalog.ReadAsync(project,acquired,latest,scenes,currentReport);
                _=SharedLoadoutAuthoring.Prepare(acquired,scenes,latest,actual,choice,currentReport,ProjectItems.List(project),Icons());
                var latestIcons=await ReadIconsAsync();return Current()&&digests.All(p=>latestIcons.TryGetValue(p.Key,out var value)&&value==p.Value);
            }
            if(!await ExactAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            SceneHud.ValidateImageReferences(directory,prospective);
            var pending=new GraphEditorWindow.PendingSceneSave(prospective,async()=>{
                if(!await ExactAsync())throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                SceneHud.ValidateImageReferences(directory,prospective);
                var savedBefore=_savedScene;var selection=SelectedIds();CancelSpritePlacement();_currentScene=proposed;
                if(!await SaveCurrentAsync()||!ReferenceEquals(proposed,_currentScene)||!ReferenceEquals(project,_currentProject))
                {
                    if(ReferenceEquals(project,_currentProject)&&ReferenceEquals(proposed,_currentScene)&&ReferenceEquals(savedBefore,_savedScene))
                    {_currentScene=scene;UpdateWindowTitle();RefreshFirstProjectGuideContext();}
                    throw new InvalidOperationException(EditorLocalization.Get("GraphSceneWriteFailed"));
                }
                _history.Record((scene,selection));UpdateHistoryMenu();staged=true;RefreshHierarchy(_selectedEntityId);
                return prospective with{SourceRevision=_savedSceneRevision};
            }) {ValidateBeforeSave=document=>SharedLoadoutAuthoring.RequireActions(chosen,document,scenes,ProjectItems.List(project))};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,chosen.Draft,chosen.Baseline,chosen.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,scenes,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(SharedLoadoutAuthoring.L("Наборы подключены. Количество предметов и экипировка общие для сцен.","Sets connected. Item quantities and equipment are shared across scenes."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(SharedLoadoutAuthoring.L("Подключить готовые наборы","Connect existing sets"),error);}
        finally{_confirming=false;}
    }
}
