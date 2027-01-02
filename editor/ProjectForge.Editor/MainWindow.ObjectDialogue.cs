using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open the independent project dialogue library without saving or modifying the active scene.</summary>
    private async void OnProjectDialogueClick(object? sender,Avalonia.Interactivity.RoutedEventArgs args)
    {
        if(!CanOpenSessionDefaults()||!CanUseResources()||_currentProject is not {} project||_currentScene is not {} scene)return;
        bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene);
        _confirming=true;
        try
        {
            var graph=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
            var report=await ProjectService.ReadProjectSharedKeysAsync(project,scene,graph?.Document,catalog);
            if(!Current())return;
            var initial=new DialoguePlan();initial.Pages[0].Answers[0].Text=EditorLocalization.Get("ScriptMultiDialogueContinue");
            // Drafts can be saved even if the bounded key scan is incomplete. Attachment still validates all keys.
            var board=new DialogueBoardWindow(null,initial,project,objectInteraction:true,
                sharedKeys:report.Rows.Select(row=>row.Key).Where(CollectibleScriptSettings.IsCounterKey).ToArray());
            await board.ShowDialog(this);
        }
        catch(Exception error){ReportError(EditorLocalization.Get("ProjectDialogueTitle"),error);}
        finally{_confirming=false;}
    }

    /// <summary>Create or reuse a dialogue directly from an exact object, leaving scene and graph untouched on cancel.</summary>
    private async Task OpenObjectDialogueAsync(ForgeSceneManifest scene,ForgeSceneEntity entity,bool clickToStart)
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
            if(!Current())return;
            if(report.Incomplete)throw new InvalidOperationException(EditorLocalization.Get("ScriptMultiDialogueScanIncomplete"));
            if(source is not null&&ObjectDialogueEdit.Recognize(acquired,source.Document,entity.Id) is {} existing)
            {
                await EditObjectDialogueAsync(project,scene,acquired,source,catalog,report,existing,Current);
                return;
            }
            if(SceneHud.Elements(acquired).Any(h=>h.Screen=="Dialogue "+entity.Id.ToString("N")))
            {
                SetStatus(ProjectItems.L("Структура этого диалога изменена вручную. Откройте его граф через игровые системы.",
                    "This dialogue structure has manual changes. Open its graph from Game Systems."));
                return;
            }
            var zoneScene=ObjectDialogueAuthoring.ZoneScene(acquired,entity.Id,source?.Document,width,height);
            var initial=new DialoguePlan();initial.Pages[0].Speaker=entity.Name.Length>64?entity.Name[..64]:entity.Name;
            initial.Pages[0].Answers[0].Text=EditorLocalization.Get("ScriptMultiDialogueContinue");
            ObjectDialoguePlan? plan=null;ObjectDialogueAuthoring.Prepared? prepared=null;
            var board=new DialogueBoardWindow(dialogue=>{
                if(!Current()||!ObjectDialogueAuthoring.KeysAvailable(dialogue,report))throw ObjectDialogueAuthoring.Unavailable();
                var candidate=ObjectDialogueAuthoring.Create(zoneScene,entity.Id,dialogue,clickToStart);
                var result=ObjectDialogueAuthoring.Prepare(candidate,catalog,source);
                plan=candidate;prepared=result;
            },initial,project,objectInteraction:true,sharedKeys:report.Rows.Select(row=>row.Key).Where(CollectibleScriptSettings.IsCounterKey).ToArray());
            await board.ShowDialog<DialoguePlan?>(this);
            if(plan is null||prepared is null||!Current())return;
            var chosen=plan;var draft=prepared;
            async Task<bool> ExactAsync()
            {
                if(!Current())return false;
                await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
                var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
                if(!Current()||latest?.Digest!=source?.Digest)return false;
                catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
                var currentReport=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,latest?.Document,catalog);
                return Current()&&ObjectDialogueAuthoring.KeysAvailable(chosen.Dialogue,currentReport);
            }
            if(!await ExactAsync()){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            var prospective=chosen.Scene;var proposed=prospective with{SourceRevision=scene.SourceRevision};
            SceneHud.ValidateImageReferences(directory,prospective);
            bool staged=false;
            // Same guarded Save Together contract as the inventory authoring path. The graph remains editable before publication.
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
            }) {ValidateBeforeSave=document=>ObjectDialogueAuthoring.RequireActions(document,chosen)};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,draft.Draft,draft.Baseline,draft.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(EditorLocalization.Get("ObjectDialogueSaved"));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(EditorLocalization.Get("ObjectDialogueTitle"),error);}
        finally{_confirming=false;}
    }
    /// <summary>Edit a recognized existing dialogue through the board, keeping all graph and HUD identities and unsaved scene changes.</summary>
    private async Task EditObjectDialogueAsync(ForgeProjectManifest project,ForgeSceneManifest scene,ForgeSceneManifest acquired,
        SceneGraphSource source,ForgeSceneManifest[] catalog,ProjectSharedKeyReport report,ObjectDialogueEditShape shape,Func<bool> current)
    {
        SceneGraphDraft? edited=null;
        bool SignalAvailable(ProjectSharedKeyReport keys,GraphDocument document)=>shape.ShopSignalKey is not string signal||
            ShopAuthoring.AvailableDialogueSignals(acquired,shape.Owner,document,keys).Contains(signal,StringComparer.Ordinal);
        if(!SignalAvailable(report,source.Document))throw new InvalidOperationException(ProjectItems.L(
            "Общий сигнал магазина получил другие источники записи. Проверьте проектные параметры перед редактированием.",
            "The shop signal has other writers. Review project values before editing."));
        var board=new DialogueBoardWindow(plan=>{
            if(!current()||!ObjectDialogueAuthoring.KeysAvailable(plan,report)||!shape.Accepts(plan))throw ObjectDialogueAuthoring.Unavailable();
            var colliders=ProjectService.GraphColliderTargets(acquired);var targets=ProjectService.GraphSceneTargets(acquired,catalog);
            var animation=ProjectService.GraphAnimationTargets(acquired);
            var next=new SceneGraphDraft(source.Document,colliders.Triggers,targets,ProjectService.GraphEntities(acquired),
                ProjectService.GraphButtons(acquired),ProjectService.GraphHudElements(acquired),animation.Animations,animation.Clips,
                colliders.Dynamic,colliders.Solid,colliders.Angular,ProjectService.GraphTransformTargets(acquired),ProjectService.GraphLights(acquired),
                ProjectService.GraphEmitters(acquired),ProjectService.GraphObjects3D(acquired),ProjectService.GraphDynamicBodies3D(acquired),
                ProjectService.GraphPhysicalBodies3D(acquired),ProjectService.GraphPositionTargets3D(acquired),animation.Markers,
                ProjectService.GraphHudTexts(acquired),ProjectService.GraphBehaviourKinds(acquired),nativeSensors:colliders.NativeSensors);
            next.UpdateObjectDialogue(acquired,shape,plan);SceneHud.ValidateBindings(acquired,next.Document);edited=next;
        },shape.Initial,project,objectInteraction:true,sharedKeys:report.Rows.Select(row=>row.Key).Where(CollectibleScriptSettings.IsCounterKey).ToArray(),existing:shape);
        var chosen=await board.ShowDialog<DialoguePlan?>(this);
        if(chosen is null||edited is null||!current())return;
        await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
        var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
        var currentReport=await ProjectService.ReadProjectSharedKeysAsync(project,acquired,latest?.Document,catalog);
        if(!current()||latest?.Digest!=source.Digest||!ObjectDialogueAuthoring.KeysAvailable(chosen,currentReport)||
            latest is null||!SignalAvailable(currentReport,latest.Document))
        {SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
        var session=new GraphEditorWindow.GraphSession{Pending=PendingGraphScene(project,scene,acquired)};
        session.Tabs[acquired.SceneId]=new GraphEditorWindow.GraphTab(acquired,source,edited,source.Document,shape.Entry);
        var graph=new GraphEditorWindow(project,acquired,source,catalog,allowSceneSwitch:false,session:session);
        if(await graph.ShowDialog<bool>(this))SetStatus(EditorLocalization.Get("ObjectDialogueSaved"));
        RefreshOwnedParameters();
    }
}
