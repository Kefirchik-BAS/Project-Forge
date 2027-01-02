using ProjectForge.Gameplay;
using Avalonia;
using ProjectForge.VisualLogic;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>In-memory progress at a checkpoint; never written to project files.</summary>
internal sealed record PreviewCheckpoint(Guid Player, Guid Zone, Vector Position, Guid[] Collected, Guid[] UsedHealing, GraphSessionState? SharedState = null, int? Health = null, SavedWorldObject[]? WorldObjects=null);

internal sealed partial class EngineRuntimeService
{
    // Capture only the incoming session, before Start/OnCreate can mutate it. The live world
    // must not share this snapshot, otherwise retries could retain post-entry pickups.
    private GraphSessionState? _entrySession;

    /// <summary>A loss before the first local checkpoint rolls back to scene entry; victory still starts fresh.</summary>
    internal GraphSessionState? RetryEntrySession() =>
        GameLost && RetryCheckpoint is null ? _entrySession?.Clone() : null;

    /// <summary>Validate the union of runtime-owned damage and latch keys before a world is replaced or any keys are reserved.</summary>
    internal static void ValidateReservedWorldState(ForgeSceneEntity[] entities,IReadOnlyDictionary<string,int> values)
    {
        var missing=new HashSet<string>(StringComparer.Ordinal);
        void Require(string damage,string latch)
        {
            if(!values.ContainsKey(damage))missing.Add(damage);
            if(!values.TryGetValue(latch,out int flag))missing.Add(latch);
            else if(flag is not (0 or 1))
                throw new InvalidDataException(ProjectItems.L("Некорректное сохранённое состояние разрушения или NPC.",
                    "Invalid stored destruction or NPC defeat state."));
        }
        foreach(var entity in entities)
        {
            if(SceneNpcHealth2D.Read(entity).HasValue)
                Require(SceneNpcHealth2D.DamageKey(entity.Id),SceneNpcHealth2D.LatchKey(entity.Id));
            if(SceneBreakable2D.Read(entity).HasValue)
                Require(SceneBreakable2D.DamageKey(entity.Id),SceneBreakable2D.LatchKey(entity.Id));
        }
        if(values.Count+missing.Count>GraphSessionState.MaxKeys)
            throw new InvalidDataException(ProjectItems.L(
                "Недостаточно места в общих параметрах для здоровья NPC и разрушаемых объектов этой сцены.",
                "Not enough shared state capacity for NPC health and breakable objects in this scene."));
    }

    /// <summary>Builds a fresh world and optionally restores a valid checkpoint from the same scene.</summary>
    internal static EngineRuntimeService StartScene(string directory, ForgeSceneEntity[] entities,
        ForgeSceneEntity? player, double speed, string keys, PreviewCheckpoint? checkpoint = null, CompiledGraph? graph = null, HudDocument? hud = null, GraphSessionState? session = null, SceneTileMap? tileMap = null, bool depthSort = false, int ambientLight = 100, ScenePrimitive3D[]? scene3D = null, SceneCamera3D? camera3D = null, ForgeMaterial[]? materials = null, bool deferBehaviourSignals = false,int masterAudioVolume=100,Guid? sceneId=null,SavedWorldObject[]? worldObjects=null)
    {
        if (ambientLight is < 0 or > 100) throw new ArgumentOutOfRangeException(nameof(ambientLight));
        if(masterAudioVolume is <0 or >100)throw new ArgumentOutOfRangeException(nameof(masterAudioVolume));
        if (checkpoint is { } saved && player is { Enabled: true } actor && actor.Id == saved.Player &&
            entities.Any(e => e.Id == saved.Zone && e.Enabled && SceneBox2D.Read(e) is { TriggerAction: 6 }))
        {
            // Use an authored transform copy, so ECS/Box2D starts with a coherent pose and no stale handles.
            var replacement = ForgeSceneTransform2D.Write(actor, ForgeSceneTransform2D.Read(actor) with
            {
                PositionX = Math.Clamp(saved.Position.X, -10000, 10000),
                PositionY = Math.Clamp(saved.Position.Y, -10000, 10000)
            });
            player = replacement;
            entities = entities.Select(entity => entity.Id == actor.Id ? replacement : entity).ToArray();
        }
        else checkpoint = null;

        ValidateReservedWorldState(entities,((checkpoint?.SharedState??session)?.Inspect()??[])
            .ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal));

        // The authored entity catalog remains unchanged. Only consolidated static tile bodies enter the live world;
        // their hidden snapshots retain valid IDs for SDK ray queries, contacts and F8 diagnostics.
        tileMap ??= SceneTileMap.Empty;
        var tileBodies=SceneTileCollision.Build(tileMap,entities);
        var world = new EngineRuntimeService(directory, entities.Concat(tileBodies)) { TileMap = tileMap, DepthSortEnabled = depthSort, AmbientLight = ambientLight,MasterAudioVolume=masterAudioVolume };
        world._hiddenVisuals.UnionWith(tileBodies.Select(body=>body.Id));
        world.SessionState = checkpoint?.SharedState?.Clone() ?? session ?? new GraphSessionState();
        // A restored checkpoint retains its own retry contract; only ordinary scene admission
        // needs a separate bounded snapshot of the inherited session.
        if (checkpoint is null) world._entrySession = session?.Clone();
        try
        {
            // Start/OnCreate must see the final live 3D world, not a later rendering-side replacement.
            if (scene3D is not null) world.ConfigureScene3D(scene3D, keys, camera3D);
            if (player is not null) world._graphTransformTargets.Remove(player.Id);
            world.InitializeWorldObjects(sceneId,entities,player?.Id,checkpoint?.WorldObjects??worldObjects);
            world.InitializeNpcHealth(entities,player?.Id,graph);
            world.InitializeBreakables(entities, player?.Id, graph);
            world.InitializeLogic(graph);
            world.InitializeHud(hud);
            world._sceneAudio = SceneAudioPlayback.Open(directory, graph, materialVoices: SceneMaterials.AudioVoices(entities, materials ?? [], graph),masterVolume:masterAudioVolume);
            world.ConfigureMovement(player, speed, keys, checkpoint);
            // No controlled player is also a valid graph scene. Start remains idempotent.
            world.StartLogic();
            world.RestoreWorldObjects();
            world.InitializeDecorBehaviours(entities, player?.Id, deferBehaviourSignals, graph?.SessionWriteKeys);
            world.SyncBreakables();
            return world;
        }
        catch { world.Dispose(); throw; }
    }

    /// <summary>Restores only existing, mutually allowed gameplay pickups; all physical bodies are freshly constructed.</summary>
    private void RestoreCheckpoint(PreviewCheckpoint? checkpoint)
    {
        if (checkpoint is not { } saved || saved.Player != _controlledId ||
            !_triggerZones.Any(zone => zone.Id == saved.Zone && zone.Action == 6)) return;

        var pickups = saved.Collected.ToHashSet();
        var healing = saved.UsedHealing.ToHashSet();
        foreach (var zone in _triggerZones)
        {
            int mode = zone.Action;
            if (mode == 1 && pickups.Contains(zone.Id)) _collected.Add(zone.Id);
            if (mode == 5 && healing.Contains(zone.Id)) _consumedHealing.Add(zone.Id);
        }
        // A restored checkpoint is not a new entry, even when its swept entry pose is exactly on the edge.
        // Allow a new capture only once the player leaves and re-enters.
        _insideTriggers.Add(saved.Zone);
        _restoredCheckpointZone = saved.Zone;
        PlayerHealth = saved.Health ?? 100;
        _checkpoint = new(saved.Player, saved.Zone, saved.Position, _collected.ToArray(), _consumedHealing.ToArray(), SessionState.Clone(), saved.Health,saved.WorldObjects?.ToArray());
    }
}
