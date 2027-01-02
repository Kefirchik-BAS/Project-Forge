using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Build a merchant on the selected object using ordinary HUD, proximity and visual logic.</summary>
    private async Task OpenObjectShopAsync(ForgeSceneManifest scene,ForgeSceneEntity entity)
    {
        if(_currentProject is not {} project||!ReferenceEquals(scene,_currentScene)||_selectedEntityId!=entity.Id||
            _fixedObjects.Contains(entity.Id)||_hiddenObjects.Contains(entity.Id)||_switching||_saving||_confirming)return;
        double width=0,height=0;
        if(TryComponentSpriteBounds(entity,out var bounds)){width=bounds.Width;height=bounds.Height;}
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
            if(items.Length==0||report.Rows.Count(r=>CollectibleScriptSettings.IsCounterKey(r.Key))<2)
                throw new InvalidOperationException(ProjectItems.L("Сначала создайте предметы и валюту в «Проект → Игровое состояние → Библиотека предметов».","First create items and currency under Project → Game state → Item library."));
            if(report.Incomplete)throw new InvalidOperationException(EditorLocalization.Get("ScriptMultiDialogueScanIncomplete"));
            if(SceneHud.Elements(acquired).Any(e=>e.Screen==ShopAuthoring.Screen(entity.Id)))
            {
                if(source is null||ShopEdit.Recognize(acquired,source.Document,entity.Id,items) is not {} existing||!ShopEdit.SourcesAvailable(existing,report,items))
                    throw ShopEdit.Unavailable();
                await EditObjectShopAsync(project,scene,acquired,entity,source,catalog,report,items,existing,Current);
                return;
            }
            ForgeSceneManifest? zoneScene=null;
            try{zoneScene=ObjectDialogueAuthoring.ZoneScene(acquired,entity.Id,source?.Document,width,height);}
            catch(InvalidOperationException){/* Existing dialogue may own the zone; do not replace it. */}
            var signals=ShopAuthoring.AvailableDialogueSignals(acquired,entity.Id,source?.Document,report);
            if(zoneScene is null&&signals.Length==0)throw new InvalidOperationException(ProjectItems.L(
                "Нужна свободная зона или завершённый диалог этого NPC с отдельным общим параметром, который финальный ответ увеличивает.",
                "An unused zone or this NPC's completed dialogue with a separate shared value increased by its final answer is required."));
            ShopPlan Candidate(ShopSettings settings)=>ShopAuthoring.Create(settings.DialogueSignal is null?
                zoneScene??throw ShopAuthoring.Unavailable():acquired,entity.Id,settings,source?.Document);
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            ShopPlan? plan=null;ShopAuthoring.Prepared? prepared=null;
            var creator=new ShopWindow(entity.Name,items,report,path=>InventorySlotIconReview.ReadAsync(directory,path),settings=>{
                if(!Current()||!settings.SourcesAvailable(report,items)||settings.DialogueSignal is {} signal&&!signals.Contains(signal.Key,StringComparer.Ordinal))
                    throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                var candidate=Candidate(settings);
                var draft=ShopAuthoring.Prepare(candidate,catalog,source);
                plan=candidate;prepared=draft;
            },Candidate,signals,normalAvailable:zoneScene is not null);
            var result=await creator.ShowDialog<ShopWindow.Result?>(this);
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
                if(!Current()||!chosen.Settings.SourcesAvailable(currentReport,ProjectItems.List(project))||
                    chosen.Settings.DialogueSignal is {} signal&&!ShopAuthoring.AvailableDialogueSignals(acquired,entity.Id,latest?.Document,currentReport).Contains(signal.Key,StringComparer.Ordinal)||
                    !chosen.Settings.Offers.Select(o=>o.Item.Icon).ToHashSet(StringComparer.Ordinal).SetEquals(result.IconDigests.Keys))return false;
                foreach(var (path,digest) in result.IconDigests)
                {
                    var reviewed=await SceneSpriteSwap.ReadTargetAsync(directory,new(ProjectResourceKind.Sprite,Path.GetFileName(path),path));
                    if(!Current()||reviewed.Digest!=digest)return false;
                }
                return true;
            }
            if(!await ExactAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            var prospective=chosen.Scene;var proposed=prospective with{SourceRevision=scene.SourceRevision};
            SceneHud.ValidateImageReferences(directory,prospective);
            bool staged=false;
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
                _history.Record((scene,selection));UpdateHistoryMenu();staged=true;RefreshHierarchy(entity.Id);
                return prospective with{SourceRevision=_savedSceneRevision};
            }) {ValidateBeforeSave=document=>ShopAuthoring.RequireActions(document,chosen,draft)};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,draft.Draft,draft.Baseline,draft.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Торговец сохранён.","Shop saved."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(ProjectItems.L("Настроить торговца","Set up shop"),error);}
        finally{_confirming=false;}
    }

    /// <summary>Edit exact existing trade terms, preserving the original interaction and all authored identities.</summary>
    private async Task EditObjectShopAsync(ForgeProjectManifest project,ForgeSceneManifest scene,ForgeSceneManifest acquired,ForgeSceneEntity entity,
        SceneGraphSource source,ForgeSceneManifest[] catalog,ProjectSharedKeyReport report,ForgeItemDefinition[] items,
        ShopEditShape shape,Func<bool> current)
    {
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        ShopEditResult? edited=null;
        var signals=shape.Settings.DialogueSignal is {} signal?new[]{signal.Key}:Array.Empty<string>();
        var creator=new ShopWindow(entity.Name,items,report,path=>InventorySlotIconReview.ReadAsync(directory,path),settings=>{
            if(!current()||!ShopEdit.SourcesAvailable(shape,report,items))throw ShopEdit.Unavailable();
            edited=ShopEdit.Apply(shape,settings,catalog,items);
        },settings=>ShopEdit.Preview(shape,settings),signals,normalAvailable:shape.Settings.DialogueSignal is null,existing:shape.Settings);
        var result=await creator.ShowDialog<ShopWindow.Result?>(this);
        if(result is null||edited is null||!current())return;
        if(result.Settings.Offers.SequenceEqual(shape.Settings.Offers)){SetStatus(ProjectItems.L("Предложения не изменены.","Offers unchanged."));return;}
        var chosen=edited;
        async Task<bool> ExactAsync()
        {
            if(!current())return false;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            if(!current()||latest is null||latest.Digest!=source.Digest)return false;
            catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            var currentReport=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,latest.Document,catalog);
            var currentItems=ProjectItems.List(project);
            if(!current()||!ShopEdit.SourcesAvailable(shape,currentReport,currentItems)||
                !shape.Settings.Offers.Select(o=>o.Item.Icon).ToHashSet(StringComparer.Ordinal).SetEquals(result.IconDigests.Keys))return false;
            foreach(var (path,digest) in result.IconDigests)
            {
                var reviewed=await SceneSpriteSwap.ReadTargetAsync(directory,new(ProjectResourceKind.Sprite,Path.GetFileName(path),path));
                if(!current()||reviewed.Digest!=digest)return false;
            }
            return true;
        }
        if(!await ExactAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        var prospective=chosen.Plan.Scene;var proposed=prospective with{SourceRevision=scene.SourceRevision};bool staged=false;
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
            _history.Record((scene,selection));UpdateHistoryMenu();staged=true;RefreshHierarchy(entity.Id);
            return prospective with{SourceRevision=_savedSceneRevision};
        }) {ValidateBeforeSave=document=>ShopEdit.RequireActions(document,chosen,ProjectItems.List(project))};
        var session=new GraphEditorWindow.GraphSession{Pending=pending};
        session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,chosen.Draft,chosen.Baseline,chosen.Entry);
        var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
        if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Предложения торговца изменены.","Shop offers updated."));
        else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
        RefreshOwnedParameters();
    }
}
