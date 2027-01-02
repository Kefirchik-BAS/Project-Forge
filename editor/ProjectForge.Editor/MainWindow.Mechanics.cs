using Avalonia.Interactivity;
using Avalonia.Controls;
using ProjectForge.Gameplay;
using ProjectForge.GameSdk;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private readonly MechanicFavorites _mechanicFavorites = MechanicFavorites.LoadDefault();
    private bool _mechanicsOpening;

    private async void OnMechanicsClick(object? sender, RoutedEventArgs args) => await ShowMechanicsAsync();

    /// <summary>Read exact saved event ownership; unknown or malformed metadata is not an empty assignment list.</summary>
    private static async Task<MechanicsWindow.ObjectLogicSnapshot?> ReadMechanicObjectLogicAsync(
        ForgeProjectManifest project,ForgeSceneManifest scene,Guid owner)
    {
        try
        {
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(source is null)return new(null,[]);
            var ids=SceneGraphDraft.ObjectRuleOwners(source.Document).Where(pair=>pair.Value==owner)
                .Select(pair=>pair.Key).ToHashSet();
            var entries=source.Document.Nodes.Where(node=>ids.Contains(node.Id)).ToArray();
            if(entries.Length!=ids.Count||entries.Select(node=>node.Id).Distinct().Count()!=ids.Count||
                entries.Any(node=>!SceneGraphDraft.IsEvent(node.NodeTypeId)))return null;
            var notes=GraphNodeNotes.Read(source.Document);
            var events=source.Document.Events.ToLookup(item=>item.EntryNodeId);
            var captions=entries.Select(entry=>{
                string type=GraphEditorWindow.NodeLabel(entry.NodeTypeId);
                string? title=notes?.GetValueOrDefault(entry.Id);
                if(string.IsNullOrWhiteSpace(title))title=events[entry.Id].FirstOrDefault()?.Name;
                string fullName=string.IsNullOrWhiteSpace(title)?type:title;
                return (Entry:entry.Id,Type:type,Title:fullName,Caption:GraphNodeNotes.Preview(fullName,48));
            }).ToArray();
            var duplicated=captions.GroupBy(item=>item.Caption,StringComparer.OrdinalIgnoreCase)
                .Where(group=>group.Count()>1).Select(group=>group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
            return new(source.Digest,captions.Select(item=>new MechanicsWindow.LogicLink(item.Entry,
                duplicated.Contains(item.Caption)?item.Caption+" ["+item.Entry.ToString("N")[..8]+"]":item.Caption,
                item.Title+" · "+item.Type+"\n"+item.Entry.ToString("D"))).ToArray());
        }
        catch(Exception error) when(error is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or
            System.Text.Json.JsonException or ArgumentException or NotSupportedException)
        {
            System.Diagnostics.Debug.WriteLine(error.Message);return null;
        }
    }

    /// <summary>Browse and apply a catalog entry as one scene edit, retaining unrelated components.</summary>
    private async Task ShowMechanicsAsync()
    {
        if (_mechanicsOpening || _dragEntityId.HasValue || _switching || _saving || _confirming) return;
        var sourceProject = _currentProject;
        var scene = _currentScene;
        var entity = scene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId);
        bool Multiple() => SelectedIds().Skip(1).Any();
        bool Locked() => SelectedIds().Any(_fixedObjects.Contains);
        bool SameSelection() => scene is not null && entity is not null && ReferenceEquals(scene, _currentScene) &&
            _selectedEntityId == entity.Id && !Multiple() && !_dragEntityId.HasValue && !_switching && !_saving && !_confirming;
        bool StillCurrent() => SameSelection() && !Locked();
        _mechanicsOpening=true;
        try
        {
            MechanicsWindow.ObjectLogicSnapshot? objectLogic=null;
            if(sourceProject is not null&&scene is not null&&entity is not null&&!Multiple())
            {
                objectLogic=await ReadMechanicObjectLogicAsync(sourceProject,scene,entity.Id);
                if(!SameSelection()||!ReferenceEquals(sourceProject,_currentProject))return;
            }
            bool portalAvailable = scene is not null && _sceneRows.Any(row => row.Id is Guid id && id != scene.SceneId);
            var choice = await new MechanicsWindow(scene, entity, Locked(), Multiple(), _mechanicFavorites, portalAvailable, sourceProject?.ProjectFilePath, objectLogic).ShowDialog<MechanicsWindow.Selection?>(this);
            if (choice is null || !SameSelection() || scene is null || entity is null) return;
            if (choice is MechanicsWindow.SelectJointOwner navigation)
            {
                // A locked endpoint may be inspected and leave the selection, but no joint or lock is modified.
                if (scene.Entities.FirstOrDefault(e => e.Id == navigation.Owner) is not { } owner ||
                    SceneDistanceJoint2D.Read(owner)?.Target != entity.Id || owner.Id == entity.Id) return;
                RefreshHierarchy(owner.Id);
                FocusSelection();
                return;
            }
            if (!StillCurrent()) return;
            if(choice is MechanicsWindow.OpenObjectLogic logic)
            {
                // A stale catalog must never bind graph authoring to another project or selected object.
                if(sourceProject is null||!ReferenceEquals(sourceProject,_currentProject))return;
                if(logic.Entry is Guid entry)
                {
                    if(logic.Digest is not null)await ShowSceneGraphAsync(initialNode:entry,expectedDigest:logic.Digest);
                }
                else await ShowSceneGraphAsync(initialObject:entity.Id,initialObjectStart:logic.Start);
                return;
            }
            if (choice is MechanicsWindow.EditExistingParticles edit)
            {
                // A direct edit cannot create or replace an emitter that disappeared while the modal was open.
                if (SceneParticleEmitter.Read(entity) is not { } existing || existing == edit.Settings || !edit.Settings.IsValid) return;
                CommitMechanicEdit(scene, SceneParticleEmitter.Write(entity, edit.Settings), "ParticleUpdated");
                return;
            }
            if(choice is MechanicsWindow.ConfigureScriptPreset guided)
            {
                if(sourceProject is null||!ReferenceEquals(sourceProject,_currentProject)||
                    guided.Preset.Unavailable(scene,entity,Locked(),Multiple(),portalAvailable) is not null||
                    guided.Preset.ReplacementWarning(scene,entity) is not null&&!guided.ReplacementConfirmed)return;
                await ConfigureMechanicScriptAsync(sourceProject,scene,entity,guided.Preset,StillCurrent);
                return;
            }
            if (choice is not MechanicsWindow.ApplyPreset selection) return;
            var preset = selection.Preset;
            var unavailable = preset.Unavailable(scene, entity, Locked(), Multiple(), portalAvailable);
            if (unavailable is not null) { SetStatus(EditorLocalization.Get(unavailable)); return; }
            if (preset.ReplacementWarning(scene, entity) is not null && !selection.ReplacementConfirmed) return;
            var updated = entity;
            var nextScene = scene;
            switch (preset.Kind)
            {
                case "player":
                    if (selection.Value is < 1 or > 10000 || !double.IsFinite(selection.Value)) throw new ArgumentOutOfRangeException();
                    var nextPlayer = new ScenePlayer(entity.Id, selection.Value);
                    if (nextPlayer == ScenePlayer.Read(scene)) return;
                    nextScene = nextPlayer.Write(scene);
                    break;
                case "playerbody":
                    var existingPlayerBody = SceneBox2D.Read(entity);
                    var adjustedPlayerBody = preset.CreatePlayerCollider(selection.Value, selection.Extra, existingPlayerBody);
                    var authoredPlayer = ScenePlayer.Read(scene);
                    var adjustedPlayer = new ScenePlayer(entity.Id, selection.Value);
                    if (existingPlayerBody == adjustedPlayerBody && authoredPlayer == adjustedPlayer) return;
                    if (existingPlayerBody != adjustedPlayerBody) updated = SceneBox2D.Write(entity, adjustedPlayerBody);
                    if (authoredPlayer != adjustedPlayer) nextScene = adjustedPlayer.Write(scene);
                    break;
                case "scripttrigger":
                case "trigger":
                    int action = (int)preset.Value;
                    if (action is 4 or 5 && (selection.Value != Math.Truncate(selection.Value) || selection.Value is < 1 or > 100))
                        throw new ArgumentOutOfRangeException();
                    var existingBox = SceneBox2D.Read(entity);
                    var box = existingBox ?? new SceneBox2D(64, 48);
                    var nextBox = box with { IsTrigger = true, Dynamic = false, Platformer = false,
                        OneWay = false, TravelX = 0, TravelY = 0, TriggerAction = action,
                        TriggerAmount = action is 4 or 5 ? (int)selection.Value : 25, TargetScene = null, PreserveCheckpointHealth = action == 6 && box.PreserveCheckpointHealth };
                    if (existingBox == nextBox)
                    {
                        if (preset.Kind == "scripttrigger") SetStatus(EditorLocalization.Get(preset.Id == "PersistentPickup" ? "PresetCollectibleNext" : preset.Id == "ObjectiveGate" ? "PresetObjectiveNext" : preset.Id == "CompositeGate" ? "PresetCompositeNext" : preset.Id == "QuestTurnIn" ? "PresetQuestNext" : preset.Id == "RepeatableExchange" ? "PresetExchangeNext" : preset.Id == "StorageTransfer" ? "PresetStorageNext" : preset.Id == "TwoResourceCrafting" ? "PresetCraftNext" : preset.Id == "SharedSwitch" ? "PresetSwitchNext" : preset.Id == "ProgressZone" ? "PresetProgressNext" : preset.Id == "TimedActivation" ? "PresetTimedNext" : preset.Id == "ChoicePortal" ? "PresetChoicePortalNext" : preset.Id == "BranchConversation" ? "PresetBranchNext" : preset.Id == "StagedConversation" ? "PresetStagesNext" : preset.Id == "LockedPortal" ? "PresetLockedPortalNext" : "PresetScriptNext"));
                        return;
                    }
                    updated = SceneBox2D.Write(entity, nextBox);
                    break;
                case "triggerbounds":
                    if(SceneTriggerZone2D.Read(entity) is {} independent)
                    {
                        if(preset.Primary?.Accepts(selection.Value)!=true||preset.Secondary?.Accepts(selection.Extra)!=true)throw new ArgumentOutOfRangeException();
                        var resized=independent with{Width=selection.Value,Height=selection.Extra};
                        if(resized==independent)return;
                        updated=SceneTriggerZone2D.Write(entity,resized);break;
                    }
                    var existingBounds = SceneBox2D.Read(entity);
                    var resizedBounds = preset.CreateTriggerBounds(selection.Value, selection.Extra, existingBounds);
                    if (existingBounds == resizedBounds) return;
                    updated = SceneBox2D.Write(entity, resizedBounds);
                    break;
                case "portal":
                    if (_currentProject is not { } portalProject) return;
                    var catalog = await _projectService.LoadSceneCatalogAsync(portalProject, scene);
                    if (!StillCurrent() || !ReferenceEquals(portalProject, _currentProject)) return;
                    var destinations = catalog.Where(level => level.SceneId != scene.SceneId)
                        .Select(PortalRepairWindow.Destination.FromScene).ToArray();
                    if (destinations.Length == 0) { SetStatus(EditorLocalization.Get("PresetPortalNoScenes")); return; }
                    var previousPortal = SceneBox2D.Read(entity);
                    var destination = await new PortalPresetWindow(entity, previousPortal?.TargetScene, destinations)
                        .ShowDialog<PortalRepairWindow.Destination?>(this);
                    if (destination is null) return;
                    catalog = await _projectService.LoadSceneCatalogAsync(portalProject, scene);
                    if (!StillCurrent() || !ReferenceEquals(portalProject, _currentProject) ||
                        preset.Unavailable(scene, entity, Locked(), Multiple(), true) is not null ||
                        !destinations.Contains(destination) || destination.Id == scene.SceneId ||
                        catalog.FirstOrDefault(level => level.SceneId == destination.Id) is not { } latest ||
                        PortalRepairWindow.Destination.FromScene(latest) != destination)
                    { SetStatus(EditorLocalization.Get("InspectRepairStale")); return; }
                    var portalBox = (previousPortal ?? new SceneBox2D(64,48)) with
                    {
                        IsTrigger = true, Dynamic = false, Platformer = false, OneWay = false, TravelX = 0, TravelY = 0,
                        TriggerAction = 7, TargetScene = destination.Id, PreserveCheckpointHealth=false
                    };
                    if (previousPortal == portalBox) return;
                    updated = SceneBox2D.Write(entity, portalBox);
                    break;
                case "decor":
                    var behaviour=preset.CreateDecoration(selection.Value,selection.Extra,SceneDecorBehaviour.Read(entity));
                    if (!behaviour.IsValid) throw new InvalidOperationException(EditorLocalization.Get("PresetInvalid"));
                    if (SceneDecorBehaviour.Read(entity) == behaviour) return;
                    updated = behaviour.Write(entity);
                    break;
                case "route":
                    if (_currentProject is not { } project || preset.Primary?.Accepts(selection.Value) != true ||
                        preset.Secondary?.Accepts(selection.Extra) != true) return;
                    var map = SceneTileMap.Read(scene);
                    var pose = ForgeSceneTransform2D.Read(entity);
                    int padding = (int)selection.Extra;
                    var previous = SceneDecorBehaviour.Read(entity);
                    var initial = previous is { Mode: "tile_route" } route
                        ? new TileNavigationCell(route.TargetCellX, route.TargetCellY)
                        : new TileNavigationCell(int.MaxValue, int.MaxValue);
                    // The picker is a draft; revalidate the exact source scene/project after it closes.
                    var goal = await new TileRoutePickerWindow(map, Path.GetDirectoryName(project.ProjectFilePath)!,
                        pose, initial, padding).ShowDialog<TileNavigationCell?>(this);
                    if (goal is not { } cell || !StillCurrent() || !ReferenceEquals(project, _currentProject)) return;
                    if (!SceneTileMap.ValidCell(map.CellSize, cell.X, cell.Y) ||
                        !SceneTileNavigation.TryAround(map, pose.PositionX, pose.PositionY, cell.X * map.CellSize,
                            cell.Y * map.CellSize, padding, out var query) ||
                        !SceneTileNavigation.TryFind(map, query, out var path, out var info) ||
                        info.Status != TileNavigationStatus.Found || path.Length < 2)
                    { SetStatus(EditorLocalization.Get("DecorTileRouteNoPath")); return; }
                    var routeBehaviour = new SceneDecorBehaviour("tile_route", selection.Value, 0,
                        cell.X, cell.Y, padding, preset.Id == "TilePatrol");
                    if (!routeBehaviour.IsValid) throw new InvalidOperationException(EditorLocalization.Get("PresetInvalid"));
                    if (previous == routeBehaviour) return;
                    updated = routeBehaviour.Write(entity);
                    break;
                case "physics":
                    var existingPhysics = SceneBox2D.Read(entity);
                    var adjustedPhysics = preset.CreateCollider(selection.Value, selection.Extra, existingPhysics);
                    if (existingPhysics == adjustedPhysics) return;
                    updated = SceneBox2D.Write(entity, adjustedPhysics);
                    break;
                case "joint":
                    var existingJoint = SceneDistanceJoint2D.Read(entity);
                    bool spring = preset.Id == "SpringJoint";
                    var jointResult = await new DistanceJointWindow(entity, scene.Entities, spring).ShowDialog<DistanceJointWindow.Result?>(this);
                    if (jointResult?.Value is not { } joint || !StillCurrent() ||
                        preset.Unavailable(scene, entity, Locked(), Multiple()) is not null || joint.Spring != spring ||
                        !joint.IsValid || existingJoint == joint ||
                        scene.Entities.FirstOrDefault(e => e.Id == joint.Target) is not { } jointTarget ||
                        !SceneDistanceJoint2D.Compatible(entity, jointTarget)) return;
                    updated = SceneDistanceJoint2D.Write(entity, joint);
                    break;
                case "camera":
                    if (preset.Primary?.Accepts(selection.Value) != true || preset.Secondary?.Accepts(selection.Extra) != true)
                        throw new ArgumentOutOfRangeException();
                    var camera = SceneCamera.Read(scene);
                    // Preserve the exact authored floating-point value when the displayed percentage is unchanged.
                    double zoom = camera.Target == entity.Id && selection.Value == camera.Zoom * 100 ? camera.Zoom : selection.Value / 100;
                    var nextCamera = new SceneCamera(entity.Id, zoom, camera.Profile with { HalfLife = selection.Extra });
                    if (nextCamera == camera) return;
                    nextScene = nextCamera.Write(scene);
                    break;
                case "light":
                    var existingLight = SceneLighting2D.Read(entity);
                    var light = preset.CreateLight(selection.Value, selection.Extra, existingLight);
                    if (existingLight == light) return;
                    updated = SceneLighting2D.Write(entity, light);
                    break;
                case "particles":
                    var settings = await new ParticleEmitterWindow(preset.Particles!.Value).ShowDialog<ParticleEmitterSettings?>(this);
                    if (settings is null || !StillCurrent() || SceneParticleEmitter.Read(entity) == settings) return;
                    updated = SceneParticleEmitter.Write(entity, settings);
                    break;
                default: return;
            }
            CommitMechanicEdit(nextScene, updated, preset.Id == "PersistentPickup" ? "PresetCollectibleNext" : preset.Id == "ObjectiveGate" ? "PresetObjectiveNext" : preset.Id == "CompositeGate" ? "PresetCompositeNext" : preset.Id == "QuestTurnIn" ? "PresetQuestNext" : preset.Id == "RepeatableExchange" ? "PresetExchangeNext" : preset.Id == "StorageTransfer" ? "PresetStorageNext" : preset.Id == "TwoResourceCrafting" ? "PresetCraftNext" : preset.Id == "SharedSwitch" ? "PresetSwitchNext" : preset.Id == "ProgressZone" ? "PresetProgressNext" : preset.Id == "TimedActivation" ? "PresetTimedNext" : preset.Id == "ChoicePortal" ? "PresetChoicePortalNext" : preset.Id == "BranchConversation" ? "PresetBranchNext" : preset.Id == "StagedConversation" ? "PresetStagesNext" : preset.Id == "LockedPortal" ? "PresetLockedPortalNext" : preset.Kind == "scripttrigger" ? "PresetScriptNext" : "PresetApplied");
        }
        catch(GraphDiagnosticException error){SetStatus(EditorLocalization.Get("GraphDiagnostic_"+error.Code)+" · "+error.Message);}
        catch (Exception error) when (error is InvalidOperationException or ArgumentException or InvalidDataException or IOException or UnauthorizedAccessException)
        { SetStatus(error.Message); }
        finally{_mechanicsOpening=false;}
    }

    /// <summary>Validate the complete proposed scene and publish a single reversible catalog edit.</summary>
    private void CommitMechanicEdit(ForgeSceneManifest scene, ForgeSceneEntity entity, string statusKey)
    {
        var next = scene with { Entities = scene.Entities.Select(e => e.Id == entity.Id ? entity : e).ToArray() };
        SceneParticleEmitter.ValidateScene(next.Entities);
        SceneLighting2D.Validate(next.Entities);
        SceneDistanceJoint2D.ValidateScene(next.Entities);
        SceneTriggerZone2D.ValidateScene(next.Entities);
        RememberScene(); _currentScene = next;
        RefreshHierarchy(entity.Id);
        SetStatus(EditorLocalization.Get(statusKey));
    }

    /// <summary>Open an editable scene graph focused on the selected trigger's script entry.</summary>
    private async void OnAttachVisualScriptClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene ||
            scene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId) is not { } entity ||
            _dragEntityId.HasValue || _switching || _saving || _confirming) return;
        if (SceneBox2D.Read(entity) is not { IsTrigger: true }&&!SceneTriggerZone2D.Read(entity).HasValue)
        { SetStatus(EditorLocalization.Get("ScriptHelp")); return; }
        try
        {
            var graphScene = scene with { SourceRevision = _savedSceneRevision };
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project, graphScene);
            var source = await ProjectService.ReadSceneGraphSourceAsync(project, graphScene);
            var catalog = await _projectService.LoadSceneCatalogAsync(project, graphScene);
            bool Current() => ReferenceEquals(scene, _currentScene) && ReferenceEquals(project, _currentProject) &&
                _selectedEntityId == entity.Id && graphScene.SourceRevision == _savedSceneRevision &&
                !_switching && !_saving && !_confirming && !_dragEntityId.HasValue;
            if (!Current()) return;
            // Already authored entries have nothing to configure: open their exact graph node without a redundant picker.
            TriggerScriptSelection selection = new(0, null);
            if (source?.Document.Nodes?.Any(n => n is not null && n.NodeTypeId == GraphNodeTypes.TriggerEnter && SceneGraphDraft.ReadId(n, "entity_id") == entity.Id) != true)
            {
                if(SceneTriggerZone2D.Read(entity) is {} independent&&(ScenePlayer.Read(scene).Id==entity.Id||!entity.Enabled||
                    scene.Entities.FirstOrDefault(e=>e.Id==ScenePlayer.Read(scene).Id&&e.Enabled) is not {} player||
                    SceneBox2D.Read(player) is not {} body||!body.CanCollide(independent.SensorShape())))
                {SetStatus(EditorLocalization.Get("ScriptObjectiveIneligible"));return;}
                var keys = SceneSessionKeyCatalog.WithDefaults(SceneSessionKeyCatalog.Collect(source?.Document, SceneHud.Read(scene), scene.Entities),project.SessionDefaults)
                    .Select(k => k.Key).ToArray();
                bool canObjective = ObjectiveGateSettings.SupportsEntity(entity);
                var destinations = canObjective ? catalog.Where(level => level.SceneId != scene.SceneId)
                    .Select(PortalRepairWindow.Destination.FromScene).ToArray() : [];
                bool canQuest=QuestTurnInSettings.CanAttach(scene,entity,source?.Document);
                var chosen = await new TriggerScriptPickerWindow(!SceneTriggerZone2D.Read(entity).HasValue&&CollectibleScriptSettings.SupportsEntity(entity), keys, canObjective, destinations,
                    canQuest,QuestTurnInSettings.AvailableKeys(scene,source?.Document),QuestTurnInSettings.AvailableButtons(scene,source?.Document),SceneSessionKeyCatalog.WrittenKeys(scene,source?.Document),
                    async ()=>
                    {
                        if(!Current())throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                        var report=await ProjectService.ReadProjectSharedKeysAsync(project,graphScene,source?.Document,catalog);
                        if(!Current())throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                        return report;
                    },projectItems:ProjectItems.List(project),storageOwner:entity.Id)
                    .ShowDialog<TriggerScriptSelection?>(this);
                if (chosen is null || !Current()) return;
                Guid? destinationTarget=chosen.CompositeGate?.Destination??chosen.LockedPortal?.Destination??(chosen.Quest is {Action:QuestTurnInAction.ChangeScene}?chosen.Quest.Destination:
                    chosen.Objective is {Action:ObjectiveGateAction.ChangeScene}?chosen.Objective.Destination:null);
                var requestedTargets=chosen.ChoicePortal is {} route?new[]{route.FirstScene,route.SecondScene}:
                    destinationTarget is Guid single?new[]{single}:Array.Empty<Guid>();
                if (requestedTargets.Length>0)
                {
                    catalog = await _projectService.LoadSceneCatalogAsync(project, graphScene);
                    if (!Current() || requestedTargets.Any(target=>catalog.FirstOrDefault(level=>level.SceneId==target&&level.SceneId!=scene.SceneId) is not {} latest ||
                        !destinations.Contains(PortalRepairWindow.Destination.FromScene(latest))))
                    { SetStatus(EditorLocalization.Get("InspectRepairStale")); return; }
                }
                selection = chosen;
            }
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project, graphScene);
            if (!Current()) return;
            var window = new GraphEditorWindow(project, graphScene, source, catalog, entity.Id, selection.Recipe,
                interaction: selection.Interaction, collectible: selection.Collectible, objective: selection.Objective,quest:selection.Quest,lockedPortal:selection.LockedPortal,sharedSwitch:selection.SharedSwitch,compositeGate:selection.CompositeGate,progressZone:selection.ProgressZone,timedActivation:selection.TimedActivation,stagedConversation:selection.StagedConversation,branchConversation:selection.BranchConversation,choicePortal:selection.ChoicePortal,crafting:selection.Crafting,storageTransfer:selection.StorageTransfer);
            window.ConfigureSceneSave(PendingGraphScene(project, scene, graphScene));
            if (await window.ShowDialog<bool>(this)) SetStatus(EditorLocalization.Get("GraphSaved"));
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("GraphEditor"), error); }
    }
}
