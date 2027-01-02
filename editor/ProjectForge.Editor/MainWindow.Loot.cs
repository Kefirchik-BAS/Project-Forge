using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Selected-object entry; absent pickup collider is prepared in a private draft, existing solids are never replaced.</summary>
    private async Task OpenObjectLootAsync(ForgeSceneManifest scene,ForgeSceneEntity entity)
    {
        if(_currentProject is not {} project||!ReferenceEquals(scene,_currentScene)||_selectedEntityId!=entity.Id||
            _fixedObjects.Contains(entity.Id)||_hiddenObjects.Contains(entity.Id)||_switching||_saving||_confirming)return;
        static string L(string ru,string en)=>ProjectItems.L(ru,en);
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
            if(items.Length==0)throw new InvalidOperationException(L("Сначала создайте предметы в библиотеке предметов проекта.","First create items in the project item library."));
            if(report.Incomplete)throw new InvalidOperationException(EditorLocalization.Get("ScriptMultiDialogueScanIncomplete"));
            bool afterDefeat=LootAuthoring.IsDefeatSource(entity);
            if(source is not null&&(LootAuthoring.HasFlagReference(source.Document,entity.Id)||
                !afterDefeat&&source.Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==entity.Id)))
            {
                if(LootEdit.Recognize(acquired,source.Document,entity.Id,items) is not {} existing||!LootEdit.SourcesAvailable(existing,report,items))
                    throw LootEdit.Unavailable();
                await EditObjectLootAsync(project,scene,acquired,entity,source,catalog,report,items,existing,Current);
                return;
            }
            if(entity.PrefabInstance is not null||ScenePlayer.Read(acquired).Id is not Guid player||player==entity.Id||
                acquired.Entities.SingleOrDefault(e=>e.Id==player&&e.Enabled) is not {} actor||SceneBox2D.Read(actor) is not {IsTrigger:false} body)
                throw new InvalidOperationException(L("Нужен отдельный объект и игрок с обычным коллайдером.","A separate object and player with an ordinary collider are required."));
            var target=entity;
            if(!afterDefeat)
            {
                if(!CollectibleScriptSettings.SupportsEntity(entity,true)||SceneTriggerZone2D.Read(entity).HasValue)
                    throw LootAuthoring.Unavailable();
                if(SceneBox2D.Read(entity) is null)
                {
                    int layer=Enumerable.Range(1,8).FirstOrDefault(n=>(body.CollidesWith&(1<<(n-1)))!=0);
                    if(layer==0||!TryComponentSpriteBounds(entity,out var bounds))throw new InvalidOperationException(L("Не удалось определить границы спрайта или совместимый слой игрока.","Cannot resolve sprite bounds or a compatible player layer."));
                    target=SceneBox2D.Write(entity,new SceneBox2D(Math.Clamp(bounds.Width,1,20000),Math.Clamp(bounds.Height,1,20000),
                        IsTrigger:true,Layer:layer,CollidesWith:1<<(body.Layer-1)));
                }
                if(SceneBox2D.Read(target) is not {} trigger||!body.CanCollide(trigger))
                    throw new InvalidOperationException(L("Коллайдер подбора должен взаимодействовать со слоем игрока.","The pickup collider must interact with the player layer."));
            }
            var prospective=ReferenceEquals(target,entity)?acquired:acquired with{Entities=acquired.Entities.Select(e=>e.Id==entity.Id?target:e).ToArray()};
            SceneTriggerZone2D.ValidateScene(prospective.Entities);ProjectService.ValidateLinkedPrefabScene(prospective.Entities);
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            LootPlan? plan=null;LootAuthoring.Prepared? prepared=null;
            var creator=new LootWindow(entity.Name,items,report,path=>InventorySlotIconReview.ReadAsync(directory,path),settings=>{
                if(!Current()||!settings.SourcesAvailable(report,items))throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                var candidate=LootAuthoring.Create(prospective,entity.Id,settings);
                var draft=LootAuthoring.Prepare(candidate,catalog,source);
                plan=candidate;prepared=draft;
            },afterDefeat:afterDefeat);
            var result=await creator.ShowDialog<LootSettings?>(this);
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
                return Current()&&chosen.Settings.SourcesAvailable(currentReport,ProjectItems.List(project));
            }
            if(!await ExactAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            var proposed=chosen.Scene with{SourceRevision=scene.SourceRevision};bool staged=false;
            var pending=new GraphEditorWindow.PendingSceneSave(prospective,async()=>{
                if(!await ExactAsync())throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                var savedBefore=_savedScene;var selection=SelectedIds();CancelSpritePlacement();_currentScene=proposed;
                if(!await SaveCurrentAsync()||!ReferenceEquals(proposed,_currentScene)||!ReferenceEquals(project,_currentProject))
                {
                    if(ReferenceEquals(project,_currentProject)&&ReferenceEquals(proposed,_currentScene)&&ReferenceEquals(savedBefore,_savedScene))
                    {_currentScene=scene;UpdateWindowTitle();RefreshFirstProjectGuideContext();}
                    throw new InvalidOperationException(EditorLocalization.Get("GraphSceneWriteFailed"));
                }
                if(!ReferenceEquals(target,entity)){_history.Record((scene,selection));UpdateHistoryMenu();}
                staged=true;RefreshHierarchy(entity.Id);
                return prospective with{SourceRevision=_savedSceneRevision};
            }) {ValidateBeforeSave=document=>LootAuthoring.RequireActions(document,chosen)};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,draft.Draft,draft.Baseline,draft.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(L("Случайная добыча сохранена.","Random loot saved."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(L("Настроить добычу","Set up loot"),error);}
        finally{_confirming=false;}
    }

    /// <summary>Open the existing exact table; no collider, scene item, or collected flag is changed.</summary>
    private async Task EditObjectLootAsync(ForgeProjectManifest project,ForgeSceneManifest scene,ForgeSceneManifest acquired,ForgeSceneEntity entity,
        SceneGraphSource source,ForgeSceneManifest[] catalog,ProjectSharedKeyReport report,ForgeItemDefinition[] items,
        LootEditShape shape,Func<bool> current)
    {
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        LootEditResult? edited=null;
        var creator=new LootWindow(entity.Name,items,report,path=>InventorySlotIconReview.ReadAsync(directory,path),settings=>{
            if(!current()||!LootEdit.SourcesAvailable(shape,report,items))throw LootEdit.Unavailable();
            edited=LootEdit.Apply(shape,settings,catalog,items);
        },existing:shape.Settings,afterDefeat:shape.Plan.AfterDefeat);
        var result=await creator.ShowDialog<LootSettings?>(this);
        if(result is null||edited is null||!current())return;
        if(result.EmptyWeight==shape.Settings.EmptyWeight&&result.Offers.SequenceEqual(shape.Settings.Offers))
        {SetStatus(ProjectItems.L("Таблица не изменена.","Table unchanged."));return;}
        var chosen=edited;
        async Task<bool> ExactAsync()
        {
            if(!current())return false;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            if(!current()||latest is null||latest.Digest!=source.Digest)return false;
            catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            var keys=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,latest.Document,catalog);
            return current()&&LootEdit.SourcesAvailable(shape,keys,ProjectItems.List(project));
        }
        if(!await ExactAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        // No scene changes are introduced by this operation. Preserve an unrelated dirty scene with
        // the ordinary Save Together contract; on an already-saved scene use the usual graph-only Save.
        var existingPending=PendingGraphScene(project,scene,acquired);
        GraphEditorWindow.PendingSceneSave? pending=null;
        if(existingPending is not null)
            pending=new GraphEditorWindow.PendingSceneSave(existingPending.Scene,async()=>{
                if(!await ExactAsync())throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                return await existingPending.Save();
            }){ValidateBeforeSave=document=>LootEdit.RequireActions(document,chosen,ProjectItems.List(project))};
        var session=new GraphEditorWindow.GraphSession{Pending=pending};
        session.Tabs[acquired.SceneId]=new GraphEditorWindow.GraphTab(acquired,source,chosen.Draft,chosen.Baseline,chosen.Entry);
        var graph=new GraphEditorWindow(project,acquired,source,catalog,allowSceneSwitch:false,session:session);
        if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Таблица добычи изменена.","Loot table updated."));
        RefreshOwnedParameters();
    }
}
