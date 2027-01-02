using System.Security.Cryptography;
using ProjectForge.VisualLogic;
using ProjectForge.GameSdk;

using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Original parsed graph source, before compilation, used for safe graph editing.</summary>
internal sealed record SceneGraphSource(GraphDocument Document, byte[] Bytes)
{
    internal string Digest => Convert.ToHexString(SHA256.HashData(Bytes));
}

/// <summary>Exact validated graph source and immutable runtime IR for one scene.</summary>
internal sealed record SceneGraphAsset(GraphDocument Document, byte[] Bytes, CompiledGraph Compiled)
{
    internal string Digest => Convert.ToHexString(SHA256.HashData(Bytes));
}

public sealed partial class ProjectService
{
    /// <summary>Scene UUID, not mutable display name, owns the graph file.</summary>
    internal static string SceneGraphRelative(Guid sceneId) => $"Scripts/Logic/{sceneId:N}.forgeGraph";

    /// <summary>Resolves the optional project-local graph, rejecting redirected directories and files.</summary>
    private static string GraphFilePath(ForgeProjectManifest project, Guid sceneId, bool create)
    {
        if (sceneId == Guid.Empty) throw new InvalidDataException("Invalid graph scene identity.");
        var root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Project directory is redirected.");
        var folder = root;
        foreach (var segment in new[] { "Scripts", "Logic" })
        {
            folder = Path.Combine(folder, segment);
            if ((Directory.Exists(folder) || File.Exists(folder)) && (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Graph directory is redirected.");
            if (create) Directory.CreateDirectory(folder);
        }
        var path = Path.Combine(folder, $"{sceneId:N}.forgeGraph");
        if ((File.Exists(path) || Directory.Exists(path)) && (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Graph file is redirected.");
        return path;
    }

    /// <summary>Only authored trigger UUIDs in this scene may bind trigger-entry graph events; disabled triggers remain dormant.</summary>
    internal static HashSet<Guid> GraphTriggers(ForgeSceneManifest scene) =>
        scene.Entities.Where(entity => SceneBox2D.Read(entity) is { IsTrigger: true } || SceneTriggerZone2D.Read(entity).HasValue)
            .Select(entity => entity.Id).ToHashSet();

    /// <summary>Legacy native sensor membership, independent from the full authored trigger family.</summary>
    internal static HashSet<Guid> GraphNativeSensors(ForgeSceneManifest scene) =>
        scene.Entities.Where(entity=>SceneBox2D.Read(entity) is {IsTrigger:true}).Select(entity=>entity.Id).ToHashSet();

    /// <summary>Independently validated 2D reference families from one scene-local collider traversal.</summary>
    internal sealed record GraphColliderTargetSets(HashSet<Guid> Triggers, HashSet<Guid> Dynamic,
        HashSet<Guid> Solid, HashSet<Guid> Angular)
    {
        // Legacy projections have only collider triggers; combined scene traversal explicitly supplies native sensors.
        internal HashSet<Guid> NativeSensors { get; init; } = Triggers;
    }

    /// <summary>Decode each collider once for combined graph authoring/compilation, retaining legacy disabled trigger membership.</summary>
    internal static GraphColliderTargetSets GraphColliderTargets(ForgeSceneManifest scene)
    {
        var triggers = new HashSet<Guid>();
        var dynamicBodies = new HashSet<Guid>();
        var solid = new HashSet<Guid>();
        var angular = new HashSet<Guid>();
        var nativeSensors=new HashSet<Guid>();
        foreach (var entity in scene.Entities)
        {
            if(SceneTriggerZone2D.Read(entity).HasValue)triggers.Add(entity.Id);
            if (SceneBox2D.Read(entity) is not { } box) continue;
            if (box.IsTrigger){triggers.Add(entity.Id);nativeSensors.Add(entity.Id);}
            if (!entity.Enabled || box.IsTrigger) continue;
            solid.Add(entity.Id);
            if (!box.Dynamic || box.Moving) continue;
            dynamicBodies.Add(entity.Id);
            if (!box.FixedRotation) angular.Add(entity.Id);
        }
        return new(triggers,dynamicBodies,solid,angular){NativeSensors=nativeSensors};
    }

    /// <summary>Visual graph commands target entities that actually exist in the runtime world.</summary>
    internal static HashSet<Guid> GraphEntities(ForgeSceneManifest scene) =>
        scene.Entities.Where(entity => entity.Enabled).Select(entity => entity.Id).ToHashSet();

    /// <summary>Separate graph reference namespace for enabled authored 3D objects.</summary>
    internal static HashSet<Guid> GraphObjects3D(ForgeSceneManifest scene) =>
        ScenePrimitives3D.Read(scene).Where(p => p.Enabled).Select(p => p.Id).ToHashSet();

    /// <summary>Only enabled, nonphysical and non-controlled 3D objects may accept graph positions. Independent angular animation is allowed.</summary>
    internal static bool IsGraphPosition3DTarget(ScenePrimitive3D item) =>
        item.Enabled&&item.Body is null&&item.Character is null&&item.ControlSpeed==0;

    /// <summary>Scene-local UUIDs whose position is not owned by a solver or movement controller.</summary>
    internal static HashSet<Guid> GraphPositionTargets3D(ForgeSceneManifest scene) =>
        ScenePrimitives3D.Read(scene).Where(IsGraphPosition3DTarget).Select(p=>p.Id).ToHashSet();

    /// <summary>Authored free 3D transform targets may not be transferred to another subsystem while referenced.</summary>
    internal static HashSet<Guid> GraphPositionReferences3D(GraphDocument graph) =>
        (graph.Nodes??[]).Where(n=>n is not null&&n.Properties is not null&&GraphNodeTypes.IsFreeTransform3DCommand(n.NodeTypeId))
            .Select(n=>SceneGraphDraft.ReadId(n,"object_3d_id")).OfType<Guid>().ToHashSet();

    /// <summary>Solver contact conditions require enabled physical 3D authoring records (static or dynamic).</summary>
    internal static HashSet<Guid> GraphPhysicalBodies3D(ForgeSceneManifest scene) =>
        ScenePrimitives3D.Read(scene).Where(p=>p.Enabled&&p.Body.HasValue).Select(p=>p.Id).ToHashSet();

    /// <summary>Physical endpoints must not lose their body while referenced by a contact or support condition.</summary>
    internal static HashSet<Guid> GraphContactReferences3D(GraphDocument graph) =>
        (graph.Nodes??[]).Where(n=>n is not null&&n.Properties is not null&&(n.NodeTypeId is GraphNodeTypes.BranchLastContact3D or GraphNodeTypes.BranchPersistentContact3D or GraphNodeTypes.BranchSensorContact3D or GraphNodeTypes.BranchGround3D || GraphNodeTypes.IsContactEvent3D(n.NodeTypeId)))
            .SelectMany(n=>n.NodeTypeId==GraphNodeTypes.BranchGround3D?new[]{SceneGraphDraft.ReadId(n,"object_3d_id")}:new[]{SceneGraphDraft.ReadId(n,"from_3d_id"),SceneGraphDraft.ReadId(n,"to_3d_id")}).OfType<Guid>().ToHashSet();

    /// <summary>3D motion nodes require enabled dynamic Jolt authoring records.</summary>
    internal static HashSet<Guid> GraphDynamicBodies3D(ForgeSceneManifest scene) =>
        ScenePrimitives3D.Read(scene).Where(p => p.Enabled && p.Body is { Motion: "dynamic" }).Select(p => p.Id).ToHashSet();

    /// <summary>Motion command and speed query targets must remain dynamic after an authoring edit.</summary>
    internal static HashSet<Guid> GraphMotionReferences3D(GraphDocument graph) =>
        (graph.Nodes ?? []).Where(n => n is not null && n.Properties is not null && GraphNodeTypes.IsDynamicBody3DNode(n.NodeTypeId))
            .Select(n => SceneGraphDraft.ReadId(n, "object_3d_id")).OfType<Guid>().ToHashSet();

    /// <summary>Read 3D references independently from 2D entity IDs, including incomplete graph drafts.</summary>
    internal static HashSet<Guid> GraphReferences3D(GraphDocument graph) =>
        (graph.Nodes ?? []).Where(n => n is not null && n.Properties is not null && (n.NodeTypeId is GraphNodeTypes.BranchRay3D or GraphNodeTypes.BranchLastContact3D or GraphNodeTypes.BranchPersistentContact3D or GraphNodeTypes.BranchSensorContact3D or GraphNodeTypes.BranchGround3D or GraphNodeTypes.SetColor3D or GraphNodeTypes.SetVisible3D or GraphNodeTypes.ReadPosition3D or GraphNodeTypes.ReadPose3D or GraphNodeTypes.SetPosition3D or GraphNodeTypes.Translate3D or GraphNodeTypes.SetScale3D or GraphNodeTypes.SetRotation3D or GraphNodeTypes.Rotate3D || GraphNodeTypes.IsSphere3D(n.NodeTypeId) || GraphNodeTypes.IsDynamicBody3DNode(n.NodeTypeId) || GraphNodeTypes.IsContactEvent3D(n.NodeTypeId)))
            .SelectMany(n => n.NodeTypeId is GraphNodeTypes.BranchRay3D or GraphNodeTypes.BranchLastContact3D or GraphNodeTypes.BranchPersistentContact3D or GraphNodeTypes.BranchSensorContact3D || GraphNodeTypes.IsContactEvent3D(n.NodeTypeId)
                ? new[] { SceneGraphDraft.ReadId(n, "from_3d_id"), SceneGraphDraft.ReadId(n, "to_3d_id") }
                : new[] { SceneGraphDraft.ReadId(n, "object_3d_id") })
            .OfType<Guid>().ToHashSet();

    /// <summary>Lighting commands require an enabled entity with an authored point light.</summary>
    internal static HashSet<Guid> GraphLights(ForgeSceneManifest scene) =>
        scene.Entities.Where(entity => entity.Enabled && SceneLighting2D.Read(entity).HasValue).Select(entity => entity.Id).ToHashSet();

    /// <summary>Only eligible enabled, non-physical authored built-in behaviours expose registered endpoints.</summary>
    internal static Dictionary<Guid,string> GraphBehaviourKinds(ForgeSceneManifest scene)
    {
        Guid? player=ScenePlayer.Read(scene).Id;
        var result=new Dictionary<Guid,string>();
        foreach(var entity in scene.Entities)
            if(entity.Enabled&&entity.Id!=player&&SceneBox2D.Read(entity) is null&&
                SceneDecorBehaviour.Read(entity) is { } settings&&GraphIntEndpointCatalog.HasEndpoints(settings.Mode))
                result.Add(entity.Id,settings.Mode);
            else if(SceneCSharpBehaviour.Read(entity) is { GraphBridge: true } && SceneCSharpBehaviour.Eligible(scene,entity))
                result.Add(entity.Id,GraphIntEndpointCatalog.UserBridge);
        return result;
    }

    /// <summary>Legacy identity-only view for portable callers; real scene compilation uses exact kinds.</summary>
    internal static HashSet<Guid> GraphBehaviourSignals(ForgeSceneManifest scene)=>GraphBehaviourKinds(scene).Keys.ToHashSet();

    /// <summary>Particle burst commands may target only enabled authored emitters.</summary>
    internal static HashSet<Guid> GraphEmitters(ForgeSceneManifest scene) =>
        scene.Entities.Where(entity => entity.Enabled && SceneParticleEmitter.Read(entity).HasValue).Select(entity => entity.Id).ToHashSet();

    /// <summary>Physical graph commands may target only enabled dynamic solver bodies.</summary>
    internal static HashSet<Guid> GraphDynamicBodies(ForgeSceneManifest scene) =>
        scene.Entities.Where(entity => entity.Enabled && SceneBox2D.Read(entity) is { Dynamic: true, IsTrigger: false, Moving: false })
            .Select(entity => entity.Id).ToHashSet();

    /// <summary>Angular graph commands require enabled dynamic bodies with unlocked rotation.</summary>
    internal static HashSet<Guid> GraphAngularBodies(ForgeSceneManifest scene) =>
        scene.Entities.Where(entity=>entity.Enabled && SceneBox2D.Read(entity) is { Dynamic:true, IsTrigger:false, Moving:false, FixedRotation:false })
            .Select(entity=>entity.Id).ToHashSet();

    /// <summary>Only manually positioned, enabled decorations can accept absolute graph transforms.</summary>
    internal static bool IsGraphTransformTarget(ForgeSceneEntity entity) =>
        entity.Enabled && IsGraphTransformTarget(entity,SceneBox2D.Read(entity));

    /// <summary>Same graph-target rule for a synchronous caller that already strictly read this entity's collider.</summary>
    internal static bool IsGraphTransformTarget(ForgeSceneEntity entity,SceneBox2D? validatedBody) =>
        entity.Enabled && validatedBody is null && SceneDecorBehaviour.Read(entity) is null;

    /// <summary>Player pose belongs to input even when the authored player has no collider.</summary>
    internal static HashSet<Guid> GraphTransformTargets(ForgeSceneManifest scene)
    {
        Guid? player = ScenePlayer.Read(scene).Id;
        return scene.Entities.Where(entity => entity.Id != player && IsGraphTransformTarget(entity))
            .Select(entity => entity.Id).ToHashSet();
    }

    /// <summary>Contact bindings require a real enabled solid collider (not a trigger).</summary>
    internal static HashSet<Guid> GraphSolidBodies(ForgeSceneManifest scene) =>
        scene.Entities.Where(entity => entity.Enabled && SceneBox2D.Read(entity) is { IsTrigger: false })
            .Select(entity => entity.Id).ToHashSet();

    /// <summary>Animation commands may target only enabled entities with an authored sprite clip.</summary>
    internal static HashSet<Guid> GraphAnimations(ForgeSceneManifest scene) =>
        scene.Entities.Where(entity => entity.Enabled && SceneSpriteAnimation.Read(entity) is not null)
            .Select(entity => entity.Id).ToHashSet();

    /// <summary>Resolve stable clip IDs per enabled entity; a clip on another entity is not a valid reference.</summary>
    internal static IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> GraphAnimationClips(ForgeSceneManifest scene) =>
        scene.Entities.Where(entity => entity.Enabled)
            .Select(entity => (entity.Id, Library: SceneAnimationLibrary.Read(entity)))
            .Where(item => item.Library is not null)
            .ToDictionary(item => item.Id, item => (IReadOnlySet<Guid>)item.Library!.Clips.Select(clip => clip.Id).ToHashSet());

    /// <summary>Resolve stable marker UUIDs per enabled animated entity, independent of clip/frame moves.</summary>
    internal static IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> GraphAnimationMarkers(ForgeSceneManifest scene) =>
        scene.Entities.Where(entity => entity.Enabled)
            .Select(entity => (entity.Id, Library: SceneAnimationLibrary.Read(entity)))
            .Where(item => item.Library is not null)
            .ToDictionary(item => item.Id, item => (IReadOnlySet<Guid>)item.Library!.Clips
                .SelectMany(clip => clip.Clip.Markers ?? []).OfType<AnimationFrameMarker>().Select(m => m.Id).ToHashSet());

    /// <summary>Only the UUID projection is retained for a single graph authoring or compilation operation.</summary>
    internal sealed record GraphAnimationProjection(HashSet<Guid> Animations,
        IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> Clips, IReadOnlyDictionary<Guid, IReadOnlySet<Guid>> Markers);

    /// <summary>Validate each enabled animation library once; never retain its decoded frame arrays across objects.</summary>
    internal static GraphAnimationProjection GraphAnimationTargets(ForgeSceneManifest scene)
    {
        var animations = new HashSet<Guid>();
        var clips = new Dictionary<Guid, IReadOnlySet<Guid>>();
        var markers = new Dictionary<Guid, IReadOnlySet<Guid>>();
        Guid? duplicate = null;
        foreach (var entity in scene.Entities)
        {
            if (!entity.Enabled || SceneAnimationLibrary.Read(entity) is not { } library) continue;
            // Keep the default-clip validation made by GraphAnimations, including legacy schemas.
            _ = library.Default.Clip;
            animations.Add(entity.Id);
            if (clips.ContainsKey(entity.Id))
            {
                duplicate ??= entity.Id;
                continue;
            }
            clips.Add(entity.Id, library.Clips.Select(clip => clip.Id).ToHashSet());
            markers.Add(entity.Id, library.Clips.SelectMany(clip => clip.Clip.Markers ?? [])
                .OfType<AnimationFrameMarker>().Select(marker => marker.Id).ToHashSet());
        }
        // The previous GraphAnimations validated all enabled libraries before GraphAnimationClips
        // failed on a duplicate entity UUID. Preserve that diagnostic order even for invalid input.
        if (duplicate is Guid id) clips.Add(id, clips[id]);
        return new(animations, clips, markers);
    }

    /// <summary>Compile with the same scene-scoped reference validation, sharing only this call's animation and collider projections.</summary>
    internal static HashSet<Guid> GraphDestructionTargets(ForgeSceneManifest scene)=>scene.Entities
        .Where(e=>e.Enabled&&(SceneBreakable2D.Read(e).HasValue||SceneNpcHealth2D.Read(e).HasValue)).Select(e=>e.Id).ToHashSet();

    private static CompiledGraph CompileSceneGraph(GraphDocument document, ForgeSceneManifest scene, IReadOnlySet<Guid>? targets)
    {
        EncounterContactSettings.ValidateObstacleGuards(scene,document);
        foreach (var e in scene.Entities)
            if ((SceneBreakable2D.Read(e).HasValue||SceneNpcHealth2D.Read(e).HasValue) && SceneBreakable2D.HasGraphJointReference(document,e.Id))
                throw new InvalidDataException(ProjectItems.L("Разрушаемый объект нельзя соединить физическим соединением в графе.",
                    "A breakable object cannot be a graph joint endpoint."));
        var colliders = GraphColliderTargets(scene);
        var entities = GraphEntities(scene);
        var buttons = GraphButtons(scene);
        var hud = GraphHudElements(scene);
        var animation = GraphAnimationTargets(scene);
        return GraphCompiler.Compile(document, colliders.Triggers, targets, entities, buttons, hud, animation.Animations,
            animation.Clips, colliders.Dynamic, colliders.Solid, colliders.Angular,
            GraphTransformTargets(scene), GraphLights(scene), GraphEmitters(scene), GraphObjects3D(scene),
            GraphDynamicBodies3D(scene), GraphPhysicalBodies3D(scene), GraphPositionTargets3D(scene),
            animation.Markers, GraphHudTexts(scene), behaviourKinds:GraphBehaviourKinds(scene),sceneNativeSensors:colliders.NativeSensors,sceneDestructionTargets:GraphDestructionTargets(scene));
    }

    /// <summary>Graph UI events reference buttons belonging to the same scene HUD.</summary>
    internal static HashSet<Guid> GraphButtons(ForgeSceneManifest scene) =>
        SceneHud.Read(scene).Buttons.Select(button => button.Id).ToHashSet();

    /// <summary>UI visibility targets any authored HUD element in the same scene.</summary>
    internal static HashSet<Guid> GraphHudElements(ForgeSceneManifest scene) =>
        SceneHud.Elements(scene).Select(element => element.Id).ToHashSet();

    /// <summary>Only unbound authored text (not buttons, images, meters or numeric bindings) accepts graph captions.</summary>
    internal static HashSet<Guid> GraphHudTexts(ForgeSceneManifest scene) =>
        SceneHud.Read(scene).Texts.Where(text => text.Binding is null).Select(text => text.Id).ToHashSet();

    /// <summary>Only other scenes in the validated catalog are legal graph transition targets.</summary>
    internal static HashSet<Guid> GraphSceneTargets(ForgeSceneManifest scene, IEnumerable<ForgeSceneManifest> catalog) =>
        catalog.Where(level => level.SceneId != scene.SceneId).Select(level => level.SceneId).ToHashSet();

    /// <summary>Loads target identities when a graph actually contains a scene transition, including during scene duplication.</summary>
    private static async Task<IReadOnlySet<Guid>?> ResolveGraphTargetsAsync(ForgeProjectManifest project, ForgeSceneManifest scene, GraphDocument document)
    {
        if (document.Nodes?.Any(node => node?.NodeTypeId == GraphNodeTypes.ChangeScene) != true) return null;
        var catalog = await new ProjectService().LoadSceneCatalogAsync(project).ConfigureAwait(false);
        return GraphSceneTargets(scene, catalog);
    }

    /// <summary>Reads one immutable source snapshot, bounded even if another editor changes the file.</summary>
    internal static async Task<SceneGraphSource?> ReadSceneGraphSourceAsync(ForgeProjectManifest project, ForgeSceneManifest scene)
    {
        var path = GraphFilePath(project, scene.SceneId, false);
        if (!File.Exists(path)) return null;
        await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
        if (stream.Length is < 1 or > GraphJson.MaxBytes)
            throw new InvalidDataException("Scene graph exceeds its allowed size.");
        var bytes = new byte[checked((int)stream.Length)];
        await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Graph changed during loading.");
        var document = GraphJson.Parse(bytes);
        return new(document, bytes);
    }

    /// <summary>Compiles the exact graph source for the owning scene without changing either file.</summary>
    internal static async Task<SceneGraphAsset?> LoadSceneGraphAsync(ForgeProjectManifest project, ForgeSceneManifest scene, IReadOnlySet<Guid>? targets = null,
        Action<SceneGraphSource?>? observeSource = null)
    {
        var source = await ReadSceneGraphSourceAsync(project, scene).ConfigureAwait(false);
        observeSource?.Invoke(source);
        SceneHud.ValidateBindings(scene, source?.Document);
        if (source is null) return null;
        targets ??= await ResolveGraphTargetsAsync(project, scene, source.Document).ConfigureAwait(false);
        var compiled = CompileSceneGraph(source.Document, scene, targets);
        ProjectAudioAssets.ValidateGraphClips(Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!, compiled,
            SceneMaterials.AudioVoices(scene.Entities, project.Materials, compiled).Values.Select(v => v.AssetPath));
        return new(source.Document, source.Bytes, compiled);
    }

    /// <summary>Validates graph snapshots for every level before preview/export; the whole catalog is bounded.</summary>
    internal static async Task<Dictionary<Guid, SceneGraphAsset>> LoadSceneGraphsAsync(
        ForgeProjectManifest project, ForgeSceneManifest[] catalog)
    {
        var graphs = new Dictionary<Guid, SceneGraphAsset>();
        var graphIds = new HashSet<Guid>();
        long total = 0;
        string projectDirectory = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        ProjectMeshAssets.ValidateCatalog(projectDirectory,catalog);
        foreach (var scene in catalog)
        {
            SceneHud.ValidateImageReferences(projectDirectory, scene);
            SceneTileMap.ValidateAssets(projectDirectory, scene);
            SceneSpriteRegion.ValidateAssets(projectDirectory,scene.Entities);
            var graph = await LoadSceneGraphAsync(project, scene, GraphSceneTargets(scene, catalog)).ConfigureAwait(false);
            if (graph is null) continue;
            if ((total += graph.Bytes.Length) > 16L * 1024 * 1024 || !graphIds.Add(graph.Document.GraphId))
                throw new InvalidDataException("Duplicate graph identity or graph catalog size exceeded.");
            graphs.Add(scene.SceneId, graph);
        }
        return graphs;
    }

    /// <summary>Use the same runtime validators across the whole catalog; report each scene's blocker rather than stopping at the first one.
    /// A partial result is never usable for export. The strict normal loader remains unchanged.</summary>
    internal static async Task<Dictionary<Guid,SceneGraphAsset>?> InspectSceneGraphsForExportAsync(
        ForgeProjectManifest project,ForgeSceneManifest[] catalog,
        Action<ForgeSceneManifest?,Exception,SceneGraphSource?> report,CancellationToken cancellation)
    {
        var graphs=new Dictionary<Guid,SceneGraphAsset>();var graphIds=new HashSet<Guid>();
        string directory=Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        bool complete=true,limit=false;long total=0;
        bool Known(Exception error)=>error is GraphDiagnosticException||IsInspectionInputError(error);
        void Fail(ForgeSceneManifest? scene,Exception error,SceneGraphSource? source=null)
        {complete=false;report(scene,error,source);}
        cancellation.ThrowIfCancellationRequested();
        try{ProjectMeshAssets.ValidateCatalog(directory,catalog);}
        catch(Exception error) when(Known(error)){Fail(null,error);}
        foreach(var scene in catalog)
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                SceneHud.ValidateImageReferences(directory,scene);
                SceneTileMap.ValidateAssets(directory,scene);
                SceneSpriteRegion.ValidateAssets(directory,scene.Entities);
            }
            catch(Exception error) when(Known(error)){Fail(scene,error);}
            SceneGraphSource? source=null;
            try
            {
                var graph=await LoadSceneGraphAsync(project,scene,GraphSceneTargets(scene,catalog),read=>{
                    source=read;
                    if(read is not null&&(total+=read.Bytes.Length)>16L*1024*1024)
                    {limit=true;throw new InvalidDataException("Graph catalog size exceeded.");}
                }).ConfigureAwait(false);
                if(graph is null)continue;
                if(!graphIds.Add(graph.Document.GraphId))throw new InvalidDataException("Duplicate graph identity.");
                graphs.Add(scene.SceneId,graph);
            }
            catch(Exception error) when(Known(error)){Fail(scene,error,source);if(limit)break;}
        }
        cancellation.ThrowIfCancellationRequested();
        return complete?graphs:null;
    }

    /// <summary>Check the exact project and scene bytes on which the editor acquired its authoring context.
    /// Never refresh these expected revisions from the current disk when saving a draft.</summary>
    internal static async Task VerifyGraphAuthoringSourcesAsync(ForgeProjectManifest project, ForgeSceneManifest scene)
    {
        string manifest = Path.GetFullPath(project.ProjectFilePath);
        string root = Path.GetDirectoryName(manifest)!;
        await RequireRevisionAsync(root, manifest, project.SourceRevision, "GraphSaveProjectChanged").ConfigureAwait(false);
        string scenePath;
        try
        {
            scenePath = ScenePath(project, Path.GetFileName(scene.SceneFilePath));
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (scene.SceneId == Guid.Empty || !Path.GetFullPath(scene.SceneFilePath).Equals(scenePath, comparison))
                throw new InvalidDataException("Acquired graph scene identity changed.");
        }
        catch (Exception error) when (IsInspectionInputError(error))
        { throw new ForgeWriteConflictException("GraphSaveSceneChanged"); }
        await RequireRevisionAsync(root, scenePath, scene.SourceRevision, "GraphSaveSceneChanged").ConfigureAwait(false);
    }

    /// <summary>Trusted explicit service writes (e.g. creating a template) may precede the scene's final on-disk revision.</summary>
    internal static Task<SceneGraphAsset> SaveSceneGraphAsync(ForgeProjectManifest project, ForgeSceneManifest scene,
        GraphDocument document, string? expectedDigest) =>
        SaveSceneGraphCoreAsync(project, scene, document, expectedDigest, requireAuthoringRevisions: false);

    /// <summary>Graph editor writes additionally verify the exact saved project and scene used for compilation.</summary>
    internal static Task<SceneGraphAsset> SaveAuthoredSceneGraphAsync(ForgeProjectManifest project, ForgeSceneManifest scene,
        GraphDocument document, string? expectedDigest) =>
        SaveSceneGraphCoreAsync(project, scene, document, expectedDigest, requireAuthoringRevisions: true);

    /// <summary>Fail closed on changed, invalid, missing or redirected graph source; no new revision is acquired implicitly.</summary>
    private static async Task RequireGraphRevisionAsync(ForgeProjectManifest project, ForgeSceneManifest scene, string? expectedDigest)
    {
        try
        {
            var current = await ReadSceneGraphSourceAsync(project, scene).ConfigureAwait(false);
            if (current?.Digest == expectedDigest) return;
        }
        catch (Exception error) when (IsInspectionInputError(error)) { }
        throw new ForgeWriteConflictException("GraphSaveSourceChanged");
    }

    /// <summary>Publish complete validated graph bytes only after rechecking the acquired sources; not a multi-file CAS.</summary>
    private static async Task<SceneGraphAsset> SaveSceneGraphCoreAsync(ForgeProjectManifest project, ForgeSceneManifest scene,
        GraphDocument document, string? expectedDigest, bool requireAuthoringRevisions)
    {
        if (requireAuthoringRevisions)
            await VerifyGraphAuthoringSourcesAsync(project, scene).ConfigureAwait(false);
        var asset = await PrepareGraphWriteAsync(project, scene, document, expectedDigest).ConfigureAwait(false);
        var bytes = asset.Bytes;
        string root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        var path = GraphFilePath(project, scene.SceneId, true);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool created = false;
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync: true))
            {
                created = true;
                await stream.WriteAsync(bytes).ConfigureAwait(false);
            }
            // The uniquely staged graph must still contain the exact compiled draft bytes.
            await RequireRevisionAsync(root, temporary, Convert.ToHexString(SHA256.HashData(bytes)),
                "GraphSaveSourceChanged").ConfigureAwait(false);
            if (requireAuthoringRevisions)
                await VerifyGraphAuthoringSourcesAsync(project, scene).ConfigureAwait(false);
            await RequireGraphRevisionAsync(project, scene, expectedDigest).ConfigureAwait(false);
            RequireRegularRevisionFile(root, temporary);
            if (expectedDigest is null) AtomicFilePublication.MoveNoReplace(temporary, path);
            else File.Move(temporary, path, overwrite: true);
            created = false;
        }
        finally
        {
            if (created && File.Exists(temporary))
            {
                try { RequireRegularRevisionFile(root, temporary); File.Delete(temporary); }
                catch (Exception error) when (IsInspectionInputError(error))
                { Console.Error.WriteLine("Could not safely remove the temporary graph file."); }
            }
        }
        return asset;
    }

    /// <summary>Validate the in-memory scene and graph before either file is changed. Publication repeats these checks.</summary>
    internal static async Task<SceneGraphAsset> PrepareGraphWriteAsync(ForgeProjectManifest project, ForgeSceneManifest scene,
        GraphDocument document, string? expectedDigest)
    {
        SceneHud.ValidateBindings(scene, document);
        var bytes = GraphJson.Serialize(document);
        var targets = await ResolveGraphTargetsAsync(project, scene, document).ConfigureAwait(false);
        var compiled = CompileSceneGraph(document, scene, targets);
        string root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        ProjectAudioAssets.ValidateGraphClips(root, compiled,
            SceneMaterials.AudioVoices(scene.Entities, project.Materials, compiled).Values.Select(v => v.AssetPath));
        await RequireGraphRevisionAsync(project, scene, expectedDigest).ConfigureAwait(false);
        return new(document, bytes, compiled);
    }
}
