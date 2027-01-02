using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Author equipment from the selected player, keeping existing scene and graph untouched until Save Together.</summary>
    private async Task OpenPlayerGearAsync(ForgeSceneManifest scene,ForgeSceneEntity entity)
    {
        if(_currentProject is not {} project||!ReferenceEquals(scene,_currentScene)||_selectedEntityId!=entity.Id||
            ScenePlayer.Read(scene).Id!=entity.Id||_fixedObjects.Contains(entity.Id)||_hiddenObjects.Contains(entity.Id)||_switching||_saving||_confirming)return;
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
            if(items.Length==0)throw new InvalidOperationException(ProjectItems.L("Сначала создайте предметы экипировки в библиотеке предметов проекта.","First create equipment items in the project item library."));
            if(report.Incomplete)throw new InvalidOperationException(EditorLocalization.Get("ScriptMultiDialogueScanIncomplete"));
            if(SceneHud.Elements(acquired).Any(e=>e.Screen==GearAuthoring.Screen))
            {
                if(source is null||GearEdit.Recognize(acquired,source.Document,items) is not {} existing||!await SharedLoadoutCatalog.CanEditGearAsync(project,acquired,source,catalog,report,items,existing)||!Current())
                    throw GearEdit.Unavailable();
                await EditPlayerGearAsync(project,scene,acquired,entity,source,catalog,report,items,existing,Current);
                return;
            }
            if(!ConsumableRecipeSettings.HasPlayer(acquired)||source?.Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.PlayerSpeed)==true)
                throw GearAuthoring.Unavailable();
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            GearPlan? plan=null;GearAuthoring.Prepared? prepared=null;
            var creator=new GearWindow(acquired,source?.Document,items,report,path=>InventorySlotIconReview.ReadAsync(directory,path),settings=>{
                if(!Current()||!settings.SourcesAvailable(acquired,source?.Document,report,items))throw GearAuthoring.Unavailable();
                var candidate=GearAuthoring.Create(acquired,settings);
                var draft=GearAuthoring.Prepare(candidate,catalog,source);
                plan=candidate;prepared=draft;
            });
            var result=await creator.ShowDialog<GearWindow.Result?>(this);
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
                if(!Current()||!chosen.Settings.SourcesAvailable(acquired,latest?.Document,currentReport,ProjectItems.List(project))||
                    !chosen.Settings.AllOptions.Select(o=>o.Item.Icon).ToHashSet(StringComparer.Ordinal).SetEquals(result.IconDigests.Keys))return false;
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
            }) {ValidateBeforeSave=document=>GearAuthoring.RequireActions(document,chosen)};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,draft.Draft,draft.Baseline,draft.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Экипировка сохранена.","Equipment saved."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(ProjectItems.L("Настроить экипировку","Set up equipment"),error);}
        finally{_confirming=false;}
    }

    /// <summary>Edit existing exact speed literals and HUD captions, preserving the original saved slot and graph identities.</summary>
    private async Task EditPlayerGearAsync(ForgeProjectManifest project,ForgeSceneManifest scene,ForgeSceneManifest acquired,ForgeSceneEntity entity,
        SceneGraphSource source,ForgeSceneManifest[] catalog,ProjectSharedKeyReport report,ForgeItemDefinition[] items,
        GearEditShape shape,Func<bool> current)
    {
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        GearEditResult? edited=null;
        var creator=new GearWindow(acquired,source.Document,items,report,path=>InventorySlotIconReview.ReadAsync(directory,path),settings=>{
            if(!current())throw GearEdit.Unavailable();
            edited=GearEdit.Apply(shape,settings,catalog,items);
        },existing:shape.Settings);
        var result=await creator.ShowDialog<GearWindow.Result?>(this);
        if(result is null||edited is null||!current())return;
        if(result.Settings.AllOptions.SequenceEqual(shape.Settings.AllOptions)){SetStatus(ProjectItems.L("Скорость не изменена.","Speed unchanged."));return;}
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
            if(!current()||!await SharedLoadoutCatalog.CanEditGearAsync(project,acquired,latest,catalog,currentReport,currentItems,shape)||!current()||
                !shape.Settings.AllOptions.Select(o=>o.Item.Icon).ToHashSet(StringComparer.Ordinal).SetEquals(result.IconDigests.Keys))return false;
            foreach(var (path,digest) in result.IconDigests)
            {
                var reviewed=await SceneSpriteSwap.ReadTargetAsync(directory,new(ProjectResourceKind.Sprite,Path.GetFileName(path),path));
                if(!current()||reviewed.Digest!=digest)return false;
            }
            return true;
        }
        if(!await ExactAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        var prospective=chosen.Scene;var proposed=prospective with{SourceRevision=scene.SourceRevision};bool staged=false;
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
        }) {ValidateBeforeSave=document=>GearEdit.RequireActions(document,chosen,ProjectItems.List(project))};
        var session=new GraphEditorWindow.GraphSession{Pending=pending};
        session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,chosen.Draft,chosen.Baseline,chosen.Entry);
        var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
        if(await graph.ShowDialog<bool>(this))SetStatus(ProjectItems.L("Скорость экипировки изменена.","Equipment speed updated."));
        else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
        RefreshOwnedParameters();
    }
}
