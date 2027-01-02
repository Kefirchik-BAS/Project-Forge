using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Review item recipes and actual HUD, then stage the scene and graph together.
    /// No source files change until the existing graph Save operation is accepted.</summary>
    private async Task OpenCraftStationAsync(ForgeSceneManifest scene,ForgeSceneEntity entity)
    {
        if(_currentProject is not {} project||!ReferenceEquals(scene,_currentScene)||_selectedEntityId!=entity.Id||
            _fixedObjects.Contains(entity.Id)||_hiddenObjects.Contains(entity.Id)||_switching||_saving||_confirming)return;
        double width=0,height=0;if(TryComponentSpriteBounds(entity,out var bounds)){width=bounds.Width;height=bounds.Height;}
        _confirming=true;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&acquired.SourceRevision==_savedSceneRevision&&
                _selectedEntityId==entity.Id&&_groupSelection.Length<=1&&!_fixedObjects.Contains(entity.Id)&&!_hiddenObjects.Contains(entity.Id)&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            var report=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,source?.Document,catalog);
            var items=ProjectItems.List(project);
            if(!Current())return;
            if(items.Length<2||report.Incomplete)throw CraftStationAuthoring.Unavailable();
            bool existingStation=SceneHud.Elements(acquired).Any(t=>t.Screen==CraftStationAuthoring.Screen(entity.Id));
            var existing=existingStation?CraftStationEdit.Recognize(acquired,source?.Document,entity.Id,items):null;
            if(existingStation&&(existing is null||!CraftStationEdit.SourcesAvailable(existing,report,items)))throw CraftStationEdit.Unavailable();
            var zone=existing is null?ObjectDialogueAuthoring.ZoneScene(acquired,entity.Id,source?.Document,width,height):acquired;
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            CraftStationPlan Candidate(CraftStationSettings settings)=>existing is null?CraftStationAuthoring.Create(zone,entity.Id,settings):CraftStationEdit.Preview(existing,settings);
            CraftStationPlan? plan=null;CraftStationAuthoring.Prepared? prepared=null;CraftStationEditResult? edited=null;
            var creator=new CraftStationWindow(entity.Name,items,report,path=>InventorySlotIconReview.ReadAsync(directory,path),Candidate,settings=>{
                if(!Current()||!settings.SourcesAvailable(report,items))throw CraftStationAuthoring.Unavailable();
                if(existing is not null)
                {
                    edited=CraftStationEdit.Apply(existing,settings,catalog,items);plan=edited.Plan;
                    prepared=new(edited.Draft,edited.Baseline,edited.Entry,edited.Expected);
                }
                else
                {
                    var candidate=Candidate(settings);var draft=CraftStationAuthoring.Prepare(candidate,catalog,source);plan=candidate;prepared=draft;
                }
            },existing:existing?.Settings,project:project);
            var result=await creator.ShowDialog<CraftStationWindow.Result?>(this);
            if(result is null||plan is null||prepared is null||!Current())return;
            var chosen=plan;var draft=prepared;
            async Task<bool> ExactAsync()
            {
                if(!Current())return false;
                await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
                var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
                if(!Current()||latest?.Digest!=source?.Digest)return false;
                catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
                var fresh=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,latest?.Document,catalog);
                var currentItems=ProjectItems.List(project);
                if(!Current()||!chosen.Settings.SourcesAvailable(fresh,currentItems)||
                    !chosen.Settings.Recipes.Select(r=>r.Output.Icon).ToHashSet(StringComparer.Ordinal).SetEquals(result.IconDigests.Keys))return false;
                if(existing is not null&&(CraftStationEdit.Recognize(acquired,latest?.Document,entity.Id,currentItems) is not {} actual||
                    actual.Entry!=existing.Entry||!actual.Nodes.SetEquals(existing.Nodes)||!actual.Accepts(chosen.Settings)))return false;
                foreach(var (path,digest) in result.IconDigests)
                {
                    var reviewed=await SceneSpriteSwap.ReadTargetAsync(directory,new(ProjectResourceKind.Sprite,Path.GetFileName(path),path));
                    if(!Current()||reviewed.Digest!=digest)return false;
                }
                return true;
            }
            if(!await ExactAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            var prospective=chosen.Scene;var proposed=prospective with{SourceRevision=scene.SourceRevision};bool staged=false;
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
                _history.Record((scene,selection));UpdateHistoryMenu();staged=true;RefreshHierarchy(entity.Id);
                return prospective with{SourceRevision=_savedSceneRevision};
            }){ValidateBeforeSave=document=>{
                if(edited is {} edit)CraftStationEdit.RequireActions(document,edit,ProjectItems.List(project));
                else CraftStationAuthoring.RequireActions(document,draft);
            }};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,draft.Draft,draft.Baseline,draft.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(existing is null?ProjectItems.L("Мастерская сохранена.","Workshop saved."):ProjectItems.L("Рецепты мастерской изменены.","Workshop recipes updated."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(ProjectItems.L("Настроить мастерскую","Set up workshop"),error);}
        finally{_confirming=false;}
    }
}
