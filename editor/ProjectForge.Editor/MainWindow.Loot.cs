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
            if(!CollectibleScriptSettings.SupportsEntity(entity,true)||SceneTriggerZone2D.Read(entity).HasValue||entity.PrefabInstance is not null||
                ScenePlayer.Read(acquired).Id is not Guid player||player==entity.Id||
                acquired.Entities.SingleOrDefault(e=>e.Id==player&&e.Enabled) is not {} actor||SceneBox2D.Read(actor) is not {IsTrigger:false} body)
                throw new InvalidOperationException(L("Нужен отдельный объект со спрайтом, игрок и свободный коллайдер-триггер подбора.","A separate sprite object, a player and an unused pickup trigger collider are required."));
            var target=entity;
            if(SceneBox2D.Read(entity) is null)
            {
                int layer=Enumerable.Range(1,8).FirstOrDefault(n=>(body.CollidesWith&(1<<(n-1)))!=0);
                if(layer==0||!TryComponentSpriteBounds(entity,out var bounds))throw new InvalidOperationException(L("Не удалось определить границы спрайта или совместимый слой игрока.","Cannot resolve sprite bounds or a compatible player layer."));
                target=SceneBox2D.Write(entity,new SceneBox2D(Math.Clamp(bounds.Width,1,20000),Math.Clamp(bounds.Height,1,20000),
                    IsTrigger:true,Layer:layer,CollidesWith:1<<(body.Layer-1)));
            }
            if(SceneBox2D.Read(target) is not {} trigger||!body.CanCollide(trigger))
                throw new InvalidOperationException(L("Коллайдер подбора должен взаимодействовать со слоем игрока.","The pickup collider must interact with the player layer."));
            var prospective=ReferenceEquals(target,entity)?acquired:acquired with{Entities=acquired.Entities.Select(e=>e.Id==entity.Id?target:e).ToArray()};
            SceneTriggerZone2D.ValidateScene(prospective.Entities);ProjectService.ValidateLinkedPrefabScene(prospective.Entities);
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            LootPlan? plan=null;LootAuthoring.Prepared? prepared=null;
            var creator=new LootWindow(entity.Name,items,report,path=>InventorySlotIconReview.ReadAsync(directory,path),settings=>{
                if(!Current()||!settings.SourcesAvailable(report,items))throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                var candidate=LootAuthoring.Create(prospective,entity.Id,settings);
                var draft=LootAuthoring.Prepare(candidate,catalog,source);
                plan=candidate;prepared=draft;
            });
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
}
