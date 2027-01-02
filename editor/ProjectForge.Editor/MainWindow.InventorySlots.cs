using Avalonia.Interactivity;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Prepare exactly the graph context of the prospective HUD, including existing authored graph references.</summary>
internal static class InventorySlotsAuthoring
{
    internal sealed record Prepared(SceneGraphDraft Draft,GraphDocument Baseline,Guid Entry);

    /// <summary>Recognize complete existing inventory screens from the current snapshot, not by name alone.</summary>
    internal static InventorySlotsEdit[] Recognize(ForgeSceneManifest acquired,ForgeSceneManifest[] catalog,SceneGraphSource source)
    {
        try{return QuestJournalAuthoring.MakeDraft(acquired,catalog,source).InventorySlotsEdits(acquired);}
        catch(Exception error)when(error is InvalidOperationException or InvalidDataException or ArgumentException or GraphDiagnosticException or KeyNotFoundException)
        {return [];}
    }

    /// <summary>The new scene elements cannot be saved as an inert panel after an Undo or incomplete graph edit.</summary>
    internal static void RequireActions(GraphDocument document,InventorySlotsPlan plan)
    {
        bool Executable(GraphNode node)=>document.Connections.Any(edge=>edge.FromNodeId==node.Id&&edge.FromPortId=="out");
        if(plan.Slots.Select(s=>s.Selector).Append(plan.Use).Append(plan.Close).Any(id=>
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id")==id&&Executable(n)))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.KeyDown&&SceneGraphDraft.ReadValue(n,"key")==plan.Settings.ToggleKey&&Executable(n))||
            plan.Elements.Any(id=>!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudVisible&&SceneGraphDraft.ReadId(n,"element_id")==id))||
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadId(n,"element_id")==plan.Detail))
            throw new InvalidOperationException(EditorLocalization.Get("InventorySlotsActionsMissing"));
    }
    internal static Prepared Prepare(ForgeSceneManifest scene,ForgeSceneManifest[] catalog,SceneGraphSource? source,InventorySlotsPlan plan)
    {
        var colliders=ProjectService.GraphColliderTargets(scene);
        var targets=ProjectService.GraphSceneTargets(scene,catalog);
        var entities=ProjectService.GraphEntities(scene);
        var buttons=ProjectService.GraphButtons(scene);var hud=ProjectService.GraphHudElements(scene);var texts=ProjectService.GraphHudTexts(scene);
        var behaviours=ProjectService.GraphBehaviourKinds(scene);var animation=ProjectService.GraphAnimationTargets(scene);
        var transforms=ProjectService.GraphTransformTargets(scene);var lights=ProjectService.GraphLights(scene);var emitters=ProjectService.GraphEmitters(scene);
        var objects3D=ProjectService.GraphObjects3D(scene);var dynamic3D=ProjectService.GraphDynamicBodies3D(scene);
        var physical3D=ProjectService.GraphPhysicalBodies3D(scene);var position3D=ProjectService.GraphPositionTargets3D(scene);
        var draft=source is null?SceneGraphDraft.Create(scene.Name,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
            animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
            animation.Markers,texts,behaviours,explicitEnd:true,nativeSensors:colliders.NativeSensors):
            new SceneGraphDraft(source.Document,colliders.Triggers,targets,entities,buttons,hud,animation.Animations,
                animation.Clips,colliders.Dynamic,colliders.Solid,colliders.Angular,transforms,lights,emitters,objects3D,dynamic3D,physical3D,position3D,
                animation.Markers,texts,behaviours,nativeSensors:colliders.NativeSensors);
        var baseline=draft.Document;Guid entry=draft.InsertInventorySlots(scene,plan);
        _=draft.Compile();SceneHud.ValidateBindings(scene,draft.Document);
        return new(draft,baseline,entry);
    }
}

public partial class MainWindow
{
    private bool CanOpenInventorySlots()=>CanOpenFirstLevelChecklist()&&_currentProject is not null&&_currentScene is { } scene&&ConsumableRecipeSettings.HasPlayer(scene);

    /// <summary>Open a verified existing inventory by entry ID without making new HUD or changing the scene.</summary>
    private async Task OpenExistingInventorySlotsAsync(Guid entry,string expectedDigest)
    {
        if(!CanOpenInventorySlots()||_currentProject is not {} project||_currentScene is not {} scene||_confirming||_saving||_switching)return;
        _confirming=true;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
                acquired.SourceRevision==_savedSceneRevision&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            if(!Current()||source is null||source.Digest!=expectedDigest){SetStatus(EditorLocalization.Get("InventorySlotsEditUnavailable"));return;}
            var draft=QuestJournalAuthoring.MakeDraft(acquired,catalog,source);
            var shape=draft.InventorySlotsEdits(acquired).SingleOrDefault(e=>e.Entry==entry&&e.Slots.Any(s=>s.Initial.Action!=InventorySlotAction.None));
            if(shape is null){SetStatus(EditorLocalization.Get("InventorySlotsEditUnavailable"));return;}
            var defaults=(project.SessionDefaults??[]).ToDictionary(v=>v.Key,v=>v.Value,StringComparer.Ordinal);
            var result=await new InventorySlotsEditWindow([shape],entry,defaults).ShowDialog<InventorySlotsEditWindow.Result?>(this);
            if(result is null||!Current())return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            if(!Current()||latest?.Digest!=source.Digest||result.Edit.Entry!=entry)
            {SetStatus(EditorLocalization.Get("InventorySlotsEditUnavailable"));return;}
            var baseline=draft.Document;
            if(!draft.EditInventorySlots(acquired,result.Edit,result.Values))
            {SetStatus(EditorLocalization.Get("InventorySlotsEditNoChange"));return;}
            var session=new GraphEditorWindow.GraphSession{Pending=PendingGraphScene(project,scene,acquired)};
            session.Tabs[acquired.SceneId]=new GraphEditorWindow.GraphTab(acquired,source,draft,baseline,entry);
            var graph=new GraphEditorWindow(project,acquired,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(EditorLocalization.Get("GraphSaved"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(EditorLocalization.Get("InventorySlotsEditTitle"),error);}
        finally{_confirming=false;}
    }

    private async void OnInventorySlotsClick(object? sender,RoutedEventArgs args)
    {
        if(!CanOpenInventorySlots()||_currentProject is not {} project||_currentScene is not {} scene)return;
        _confirming=true;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&acquired.SourceRevision==_savedSceneRevision&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            var report=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,source?.Document,catalog);
            if(!Current())return;
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            string[] Icons()=>ProjectResourceCatalog.Scan(directory).Entries.Where(e=>e.Kind==ProjectResourceKind.Sprite)
                .Select(e=>e.RelativePath).Distinct(StringComparer.Ordinal).ToArray();
            var iconPaths=Icons();
            var plan=await new InventorySlotsWindow(acquired,source?.Document,report,iconPaths,path=>InventorySlotIconReview.ReadAsync(directory,path),ProjectItems.List(project)).ShowDialog<InventorySlotsPlan?>(this);
            if(plan is null||!Current())return;

            async Task<bool> ExactAsync()
            {
                if(!Current())return false;
                await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
                var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
                if(!Current()||latest?.Digest!=source?.Digest)return false;
                catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
                var currentReport=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,latest?.Document,catalog);
                if(!Current()||!plan.Settings.SourcesAvailable(acquired,latest?.Document,currentReport,Icons().ToHashSet(StringComparer.Ordinal))||
                    !plan.Slots.Select(s=>s.Spec.Icon).ToHashSet(StringComparer.Ordinal).SetEquals(plan.IconDigests.Keys))return false;
                foreach(var (path,digest) in plan.IconDigests)
                {
                    var reviewed=await SceneSpriteSwap.ReadTargetAsync(directory,new(ProjectResourceKind.Sprite,Path.GetFileName(path),path));
                    if(!Current()||reviewed.Digest!=digest)return false;
                }
                return true;
            }
            if(!await ExactAsync()){SetStatus(EditorLocalization.Get("InventorySlotsChanged"));return;}
            var proposed=SceneHud.Write(scene,plan.Hud);
            var prospective=proposed with{SourceRevision=acquired.SourceRevision};
            SceneHud.ValidateImageReferences(directory,prospective);
            var prepared=InventorySlotsAuthoring.Prepare(prospective,catalog,source,plan);
            // Keep both drafts isolated until explicit graph Save Together. Cancel cannot leave inert slots in the scene.
            bool staged=false;
            var pending=new GraphEditorWindow.PendingSceneSave(prospective,async()=>
            {
                if(!await ExactAsync())throw new InvalidOperationException(EditorLocalization.Get("InventorySlotsChanged"));
                SceneHud.ValidateImageReferences(directory,prospective);
                var savedBefore=_savedScene;
                var selection=SelectedIds();
                CancelSpritePlacement();
                _currentScene=proposed;
                // An unsuccessful scene publication must not leave the new HUD or a spurious Undo in memory.
                if(!await SaveCurrentAsync()||!ReferenceEquals(proposed,_currentScene)||!ReferenceEquals(project,_currentProject))
                {
                    if(ReferenceEquals(project,_currentProject)&&ReferenceEquals(proposed,_currentScene)&&ReferenceEquals(savedBefore,_savedScene))
                    { _currentScene=scene;UpdateWindowTitle();RefreshFirstProjectGuideContext(); }
                    throw new InvalidOperationException(EditorLocalization.Get("GraphSceneWriteFailed"));
                }
                _history.Record((scene,selection));UpdateHistoryMenu();staged=true;
                return prospective with{SourceRevision=_savedSceneRevision};
            }) {ValidateBeforeSave=document=>InventorySlotsAuthoring.RequireActions(document,plan)};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,prepared.Draft,prepared.Baseline,prepared.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(EditorLocalization.Get("InventorySlotsSaved"));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
        }
        catch(Exception error){ReportError(EditorLocalization.Get("InventorySlotsTitle"),error);}
        finally{_confirming=false;}
    }
}
