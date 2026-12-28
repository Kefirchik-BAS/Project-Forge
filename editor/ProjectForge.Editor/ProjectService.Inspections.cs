using System.Text.Json;
using System.Security.Cryptography;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Stable diagnostic code, project-relative location, and localized explanation key; no source dump.</summary>
internal sealed record ProjectInspectionIssue(string Code, string Location, string Explanation, ProjectInspectionTarget? Target = null);

internal enum ProjectInspectionTargetKind { Entity, HudImage, GraphNode, PortalRepair, Scene, Hud }

/// <summary>Exact scene and authoring identity, with source filename/revision captured independently of printable diagnostics.</summary>
internal sealed record ProjectInspectionTarget(Guid SceneId, Guid ItemId, string Name, ProjectInspectionTargetKind Kind = ProjectInspectionTargetKind.Entity,
    string? GraphDigest = null, string? SceneFile = null, string? SceneRevision = null, bool Active = true);

/// <summary>Read-only counts for one successfully parsed scene, including the active editor snapshot.</summary>
internal sealed record ProjectSceneInspection(string File, Guid Id, bool Active, int Entities, int Enabled,
    long Components, int HudElements, int? GraphNodes);

/// <summary>Bounded inspection result, independent of editor UI and runtime state.</summary>
internal sealed record ProjectInspection(IReadOnlyList<ProjectSceneInspection> Scenes,
    IReadOnlyList<ProjectInspectionIssue> Issues, int IssueCount, int Prefabs);

public sealed partial class ProjectService
{
    /// <summary>Scans only direct scene files and their known graph/sprite references. Never starts runtime, saves, or executes project code.</summary>
    internal async Task<ProjectInspection> InspectProjectAsync(ForgeProjectManifest project, ForgeSceneManifest? active = null,
        CancellationToken cancellation = default)
    {
        cancellation.ThrowIfCancellationRequested();
        const long byteLimit = 16L * 1024 * 1024;
        const int reportLimit = 500;
        var rows = new List<ProjectSceneInspection>();
        var issues = new List<ProjectInspectionIssue>();
        int issueCount = 0, prefabs = 0;
        void Issue(string code, string location, string explanation, ProjectInspectionTarget? target = null)
        {
            issueCount++;
            if (issues.Count < reportLimit) issues.Add(new(code, location, explanation, target));
        }
        ProjectInspection Result() => new(rows.AsReadOnly(), issues.AsReadOnly(), issueCount, prefabs);
        var directory = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        var scenes = new List<(string File, ForgeSceneManifest Scene, bool Active, string Revision)>();
        var ids = new HashSet<Guid>();
        var ambiguousIds = new HashSet<Guid>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        long sceneBytes = 0, graphBytes = 0;
        bool activeFound = false, mainFound = false;
        string folder;
        try
        {
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Redirected project root.");
            folder = SceneDirectory(project);
        }
        catch (Exception error) when (IsInspectionInputError(error))
        {
            Issue("PI_SCENE_ROOT", "Scenes/", "InspectSceneRoot");
            return Result();
        }

        string[] candidates;
        try
        {
            // Bound enumeration even when the directory contains unrelated files.
            candidates = Directory.EnumerateFileSystemEntries(folder).Take(4097).ToArray();
        }
        catch (Exception error) when (IsInspectionInputError(error))
        {
            Issue("PI_SCENE_ROOT", "Scenes/", "InspectSceneRoot");
            return Result();
        }
        var files = candidates.Where(file => string.Equals(Path.GetExtension(file), SceneExtension, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).ThenBy(file => file, StringComparer.Ordinal).ToArray();
        if (candidates.Length > 4096 || files.Length > 256)
        {
            Issue("PI_LIMIT", "Scenes/", "InspectLimit");
            return Result();
        }
        foreach (var path in files)
        {
            cancellation.ThrowIfCancellationRequested();
            string file = Path.GetFileName(path), location = "Scenes/" + file;
            mainFound |= IsMain(file);
            try
            {
                if (!names.Add(file) || (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new InvalidDataException("Duplicate or redirected scene file.");
                // Read a limited exact byte snapshot; the deserializer never follows external references.
                await using var stream = new FileStream(ScenePath(project, file), FileMode.Open, FileAccess.Read,
                    FileShare.Read, 4096, useAsync: true);
                long length = stream.Length;
                if (length < 1 || length > byteLimit - sceneBytes)
                {
                    Issue("PI_LIMIT", location, "InspectLimit");
                    continue;
                }
                sceneBytes += length;
                var bytes = new byte[checked((int)length)];
                await stream.ReadExactlyAsync(bytes, cancellation).ConfigureAwait(false);
                if (stream.ReadByte() != -1) throw new InvalidDataException("Scene changed during scan.");
                var scene = JsonSerializer.Deserialize<ForgeSceneManifest>(bytes, JsonOptions);
                if (scene is null || scene.Format != "forge-scene" || scene.SchemaVersion != 1 ||
                    scene.SceneId == Guid.Empty || string.IsNullOrWhiteSpace(scene.Name))
                    throw new InvalidDataException("Invalid scene identity.");
                ValidateSceneEntities(scene.Entities);
                _ = SceneHud.Read(scene);
                _ = SceneTileMap.Read(scene);
                _ = SceneDepthSort.Read(scene);
                _ = ScenePrimitives3D.Read(scene);
                _ = SceneCamera3D.Read(scene);
                _ = SceneLighting3D.Read(scene);
                _ = SceneLighting2D.Ambient(scene);
                scene = scene with { SceneFilePath = path };
                bool isActive = active is not null && active.SceneId == scene.SceneId;
                if (isActive)
                {
                    if (active!.Format != "forge-scene" || active.SchemaVersion != 1 || string.IsNullOrWhiteSpace(active.Name) ||
                        !string.Equals(Path.GetFullPath(active.SceneFilePath), path, comparison))
                        throw new InvalidDataException("Active scene does not match the saved scene.");
                    ValidateSceneEntities(active.Entities);
                    _ = SceneHud.Read(active);
                    _ = SceneTileMap.Read(active);
                    _ = SceneDepthSort.Read(active);
                    _ = ScenePrimitives3D.Read(active);
                    _ = SceneCamera3D.Read(active);
                    _ = SceneLighting3D.Read(active);
                    _ = SceneLighting2D.Ambient(active);
                    scene = active;
                }
                if (!ids.Add(scene.SceneId))
                {
                    ambiguousIds.Add(scene.SceneId);
                    throw new InvalidDataException("Duplicate scene identity.");
                }
                activeFound |= isActive;
                scenes.Add((file, scene, isActive, Convert.ToHexString(SHA256.HashData(bytes))));
            }
            catch (Exception error) when (IsInspectionInputError(error))
            {
                Issue("PI_SCENE_INVALID", location, "InspectSceneInvalid");
            }
        }
        if (!mainFound) Issue("PI_MAIN_MISSING", "Scenes/Main.forgeScene", "InspectMainMissing");
        if (project.DefaultScene is not Guid entry || !ids.Contains(entry))
            Issue("PI_START_MISSING", "Project.forgeproj", "InspectStartMissing");
        if (active is not null && !activeFound) Issue("PI_ACTIVE_STALE", "Scenes/", "InspectActiveStale");

        var graphIds = new HashSet<Guid>();
        var catalog = scenes.Select(item => item.Scene).ToArray();
        try { ProjectMeshAssets.ValidateCatalog(directory,catalog); }
        catch(Exception error) when(IsInspectionInputError(error)) { Issue("PI_MESH_INVALID","Assets/Meshes/","InspectMeshInvalid"); }
        var assetCache = new Dictionary<string, bool>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        int referenceCount = 0;
        bool ReferenceMissing(string asset)
        {
            if (++referenceCount > 100_000)
            {
                if (referenceCount == 100_001) Issue("PI_LIMIT", "Assets/Sprites/", "InspectLimit");
                return false;
            }
            if (!assetCache.TryGetValue(asset, out bool missing))
                assetCache[asset] = missing = ProjectSpritePath.Resolve(directory, asset) is null;
            return missing;
        }
        try
        {
            foreach(var brush in TileBrushStore.Read(directory).Brushes)
            {
                cancellation.ThrowIfCancellationRequested();
                string location=TileBrushStore.RelativePath+" · "+brush.Name+" · "+brush.AssetPath;
                if(ReferenceMissing(brush.AssetPath)||!TileBrushStore.SourceAvailable(directory,brush))
                    Issue("PI_TILE_BRUSH_SOURCE",location,"TileBrushSourceMissing");
            }
        }
        catch(Exception error) when(IsInspectionInputError(error))
        {Issue("PI_TILE_BRUSH_CATALOG",TileBrushStore.RelativePath,"TileBrushCatalogInvalid");}
        try
        {
            foreach(var stamp in TileStampStore.Read(directory).Presets)
            {
                cancellation.ThrowIfCancellationRequested();
                foreach(var group in stamp.Tiles.GroupBy(t=>t.AssetPath,StringComparer.Ordinal))
                {
                    string location=TileStampStore.RelativePath+" · "+stamp.Name+" · "+group.Key;
                    if(ReferenceMissing(group.Key)||!TileStampStore.SourceAvailable(directory,group.Key,group))
                        Issue("PI_TILE_STAMP_SOURCE",location,"TileStampSourceInvalid");
                }
            }
        }
        catch(Exception error) when(IsInspectionInputError(error))
        {Issue("PI_TILE_STAMP_CATALOG",TileStampStore.RelativePath,"TileStampCatalogInvalid");}
        foreach (var (file, scene, isActive, revision) in scenes)
        {
            cancellation.ThrowIfCancellationRequested();
            string location = "Scenes/" + file;
            int? graphNodes = null;
            // Other saved scenes now carry the exact revision actually read by the inspection. Duplicate
            // scene identities are still report-only; never navigate ambiguously via a display name.
            ProjectInspectionTarget? Bind(ProjectInspectionTarget target) => ambiguousIds.Contains(scene.SceneId) ? null :
                target with { SceneFile = file, SceneRevision = revision, Active = isActive };
            ProjectInspectionTarget? Target(ForgeSceneEntity entity) => Bind(new(scene.SceneId, entity.Id, entity.Name));
            ProjectInspectionTarget? SceneTarget() => isActive ? null : Bind(new(scene.SceneId, scene.SceneId, scene.Name, ProjectInspectionTargetKind.Scene));
            ProjectInspectionTarget? HudTarget() => Bind(new(scene.SceneId, scene.SceneId, scene.Name, ProjectInspectionTargetKind.Hud));
            // Each authored entity and HUD location identifies the offending reference without leaking absolute paths.
            foreach (var entity in scene.Entities)
            {
                cancellation.ThrowIfCancellationRequested();
                if (entity.Enabled && SceneBox2D.Read(entity) is { TriggerAction: 7, TargetScene: Guid target } &&
                    (target == scene.SceneId || !ids.Contains(target)))
                    Issue("PI_PORTAL_TARGET", location + " · " + entity.Id, "InspectPortalTarget", Target(entity));
                var assets = SceneAnimationLibrary.AllFrames(entity).Append(ForgeSceneSprite2D.ReadAssetPath(entity))
                    .OfType<string>().Distinct(StringComparer.Ordinal);
                foreach (string asset in assets)
                    if (ReferenceMissing(asset))
                        Issue("PI_SPRITE_MISSING", location + " · " + entity.Id + " · " + asset, "InspectSpriteMissing", Target(entity));
            }
            foreach(var id in SceneSpriteRegion.InvalidAssets(directory,scene.Entities))
                Issue("PI_SPRITE_REGION", location + " · " + id, "SpriteRegionInvalid",
                    scene.Entities.FirstOrDefault(entity => entity.Id == id) is { } entity ? Target(entity) : SceneTarget());
            foreach (var asset in SceneTileMap.Read(scene).Assets)
                if (ReferenceMissing(asset))
                    Issue("PI_SPRITE_MISSING", location + " · TileMap2D · " + asset, "InspectSpriteMissing", SceneTarget());
            foreach(var asset in SceneTileMap.Read(scene).InvalidRegionAssets(directory))
                Issue("PI_TILE_REGION",location+" · TileMap2D · "+asset,"TileRegionInvalid", SceneTarget());
            var hud = SceneHud.Read(scene);
            foreach (var image in hud.Images)
                if (ReferenceMissing(image.AssetPath))
                    Issue("PI_SPRITE_MISSING", location + " · HUD " + image.Id + " · " + image.AssetPath, "InspectSpriteMissing",
                        Bind(new(scene.SceneId, image.Id, image.Text, ProjectInspectionTargetKind.HudImage)));

            string graphLocation = SceneGraphRelative(scene.SceneId);
            SceneGraphSource? inspectedSource = null;
            try
            {
                // Check the remaining catalog budget before the existing bounded graph reader.
                var graphPath = GraphFilePath(project, scene.SceneId, false);
                if (Directory.Exists(graphPath)) throw new InvalidDataException("Graph path is a directory.");
                if (File.Exists(graphPath) && new FileInfo(graphPath).Length > byteLimit - graphBytes)
                {
                    Issue("PI_LIMIT", graphLocation, "InspectLimit");
                }
                else
                {
                    var source = inspectedSource = await ReadSceneGraphSourceAsync(project, scene).ConfigureAwait(false);
                    cancellation.ThrowIfCancellationRequested();
                    if (source is not null)
                    {
                        graphBytes += source.Bytes.Length;
                        if (graphBytes > byteLimit)
                            Issue("PI_LIMIT", graphLocation, "InspectLimit");
                        else
                        {
                            graphNodes = source.Document.Nodes?.Length;
                            if (!graphIds.Add(source.Document.GraphId))
                                Issue("PI_GRAPH_ID", graphLocation, "InspectGraphDuplicate", SceneTarget());
                            try { SceneHud.ValidateBindings(scene, source.Document); }
                            catch (InvalidDataException) { Issue("PI_HUD_BINDING", location, "InspectHudBinding", HudTarget()); }
                            var compiled = GraphCompiler.Compile(source.Document, GraphTriggers(scene), GraphSceneTargets(scene, catalog),
                                GraphEntities(scene), GraphButtons(scene), GraphHudElements(scene), GraphAnimations(scene), GraphAnimationClips(scene), GraphDynamicBodies(scene), GraphSolidBodies(scene), GraphAngularBodies(scene), GraphTransformTargets(scene), GraphLights(scene), GraphEmitters(scene), GraphObjects3D(scene), GraphDynamicBodies3D(scene), GraphPhysicalBodies3D(scene), GraphPositionTargets3D(scene), GraphAnimationMarkers(scene), GraphHudTexts(scene), behaviourKinds:GraphBehaviourKinds(scene));
                            long pcmBytes = 0;
                            foreach (var clip in ProjectAudioAssets.GraphClipPaths(compiled, SceneMaterials.AudioVoices(scene.Entities, project.Materials, compiled).Values.Select(v => v.AssetPath)))
                            {
                                cancellation.ThrowIfCancellationRequested();
                                try { pcmBytes += ProjectAudioAssets.ReadGraphClip(directory, clip).DataBytes; }
                                catch (Exception error) when (IsInspectionInputError(error))
                                { Issue("PI_AUDIO_INVALID", graphLocation + " · " + clip, "InspectAudioInvalid", SceneTarget()); }
                            }
                            if (pcmBytes > ProjectForge.Audio.WaveClip.MaxFileBytes)
                                Issue("PI_AUDIO_BUDGET", graphLocation, "InspectAudioBudget", SceneTarget());
                        }
                    }
                    else
                    {
                        graphNodes = 0;
                        try { SceneHud.ValidateBindings(scene, null); }
                        catch (InvalidDataException) { Issue("PI_HUD_BINDING", location, "InspectHudBinding", HudTarget()); }
                    }
                }
            }
            catch (GraphDiagnosticException error)
            {
                var nodeTarget = InspectGraphNodeTarget(scene, inspectedSource, error);
                Issue(error.Code, graphLocation + (error.NodeId is Guid node ? " · " + node : ""), GraphExplanation(error.Code),
                    nodeTarget is not null ? Bind(nodeTarget) : SceneTarget());
            }
            catch (Exception error) when (IsInspectionInputError(error))
            {
                Issue("PI_GRAPH_INVALID", graphLocation, "InspectGraphInvalid", SceneTarget());
            }
            rows.Add(new(location, scene.SceneId, isActive, scene.Entities.Length, scene.Entities.Count(entity => entity.Enabled),
                scene.Entities.Sum(entity => (long)entity.Components.Length), SceneHud.Elements(scene).Length, graphNodes));
        }
        // A valid archived scene remains the owner of its unchanged UUID-named graph.
        var archiveIds = new HashSet<Guid>();
        try
        {
            cancellation.ThrowIfCancellationRequested();
            var archived = await ReadArchivedSceneCatalogAsync(project).ConfigureAwait(false);
            foreach (var scene in archived)
            {
                if (ids.Contains(scene.SceneId) || names.Contains(Path.GetFileName(scene.SceneFilePath)))
                    Issue("PI_ARCHIVE_CONFLICT", "Scenes/Archive/" + Path.GetFileName(scene.SceneFilePath), "InspectArchiveInvalid");
                else archiveIds.Add(scene.SceneId);
            }
        }
        catch (Exception error) when (IsInspectionInputError(error))
        { Issue("PI_ARCHIVE_INVALID", "Scenes/Archive/", "InspectArchiveInvalid"); }

        // Find graph files that cannot be associated with a validated live or archived scene without reading their content.
        try
        {
            string scripts = Path.Combine(directory, "Scripts");
            string logic = Path.Combine(scripts, "Logic");
            if (Directory.Exists(scripts) || File.Exists(scripts))
            {
                if ((File.GetAttributes(scripts) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    throw new InvalidDataException("Unsafe Scripts folder.");
                if (Directory.Exists(logic) || File.Exists(logic))
                {
                    if ((File.GetAttributes(logic) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                        throw new InvalidDataException("Unsafe Logic folder.");
                    var entries = Directory.EnumerateFileSystemEntries(logic).Take(4097).ToArray();
                    if (entries.Length > 4096) Issue("PI_LIMIT", "Scripts/Logic/", "InspectLimit");
                    else foreach (string file in entries.Where(p => Path.GetExtension(p).Equals(".forgeGraph", StringComparison.OrdinalIgnoreCase))
                        .Order(StringComparer.Ordinal))
                    {
                        cancellation.ThrowIfCancellationRequested();
                        string name = Path.GetFileName(file), location = "Scripts/Logic/" + name;
                        if ((File.GetAttributes(file) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                            Issue("PI_GRAPH_UNSAFE", location, "InspectGraphUnsafe");
                        else if (!Guid.TryParseExact(Path.GetFileNameWithoutExtension(file), "N", out var owner) || owner == Guid.Empty ||
                            !string.Equals(location, SceneGraphRelative(owner), comparison))
                            Issue("PI_GRAPH_NAME", location, "InspectGraphName");
                        else if (!ids.Contains(owner) && !archiveIds.Contains(owner)) Issue("PI_GRAPH_OWNER_UNKNOWN", location, "InspectGraphOwner");
                    }
                }
            }
        }
        catch (Exception error) when (IsInspectionInputError(error))
        { Issue("PI_GRAPH_ROOT", "Scripts/Logic/", "InspectGraphUnsafe"); }

        // Validate standalone prefabs without assigning new entity IDs or instantiating anything.
        try
        {
            string folderPath = PrefabDirectory(project, false);
            if (Directory.Exists(folderPath) || File.Exists(folderPath))
            {
                if ((File.GetAttributes(folderPath) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                    throw new InvalidDataException("Unsafe Prefabs folder.");
                var entries = Directory.EnumerateFileSystemEntries(folderPath).Take(4097).ToArray();
                var prefabIds = new HashSet<Guid>();
                var prefabNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                long totalBytes = 0;
                if (entries.Length > 4096) Issue("PI_LIMIT", "Prefabs/", "InspectLimit");
                else foreach (string file in entries.Where(p => Path.GetExtension(p).Equals(PrefabExtension, StringComparison.OrdinalIgnoreCase))
                    .Order(StringComparer.Ordinal))
                {
                    cancellation.ThrowIfCancellationRequested();
                    string name = Path.GetFileName(file), location = "Prefabs/" + name;
                    try
                    {
                        if (!prefabNames.Add(name) || (File.GetAttributes(file) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                            throw new InvalidDataException("Unsafe or duplicate prefab file.");
                        await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
                        long length = stream.Length;
                        if (length < 1 || length > MaxPrefabBytes || length > byteLimit - totalBytes)
                        { Issue("PI_LIMIT", location, "InspectLimit"); continue; }
                        totalBytes += length;
                        var bytes = new byte[checked((int)length)];
                        await stream.ReadExactlyAsync(bytes, cancellation).ConfigureAwait(false);
                        if (stream.ReadByte() != -1) throw new InvalidDataException("Prefab changed during scan.");
                        var prefab = JsonSerializer.Deserialize<ForgePrefabManifest>(bytes, PrefabJsonOptions) ??
                            throw new InvalidDataException("Empty prefab.");
                        ValidatePrefab(prefab);
                        if (!prefabIds.Add(prefab.PrefabId)) Issue("PI_PREFAB_ID", location, "InspectPrefabDuplicate");
                        else prefabs++;
                        var prefabEntities = prefab.OrderedEntities();
                        foreach (var asset in prefabEntities.SelectMany(entity => SceneAnimationLibrary.AllFrames(entity).Append(ForgeSceneSprite2D.ReadAssetPath(entity)))
                            .OfType<string>().Distinct(StringComparer.Ordinal))
                            if (ReferenceMissing(asset)) Issue("PI_SPRITE_MISSING", location + " · " + asset, "InspectSpriteMissing");
                        foreach(var id in SceneSpriteRegion.InvalidAssets(directory,prefabEntities))
                            Issue("PI_SPRITE_REGION",location+" · "+id,"SpriteRegionInvalid");
                    }
                    catch (Exception error) when (IsInspectionInputError(error))
                    { Issue("PI_PREFAB_INVALID", location, "InspectPrefabInvalid"); }
                }
            }
        }
        catch (Exception error) when (IsInspectionInputError(error))
        { Issue("PI_PREFAB_ROOT", "Prefabs/", "InspectPrefabInvalid"); }
        return Result();
    }

    /// <summary>Load only the exact saved scene that was diagnosed, with the same per-document bound as the inspection.</summary>
    internal static async Task<ForgeSceneManifest> ReadInspectedSceneAsync(ForgeProjectManifest project, ProjectInspectionTarget target)
    {
        try
        {
            if (target.Active || target.SceneFile is not { } file || target.SceneRevision is not { } revision)
                throw new InvalidDataException("Inspection target does not identify a saved scene.");
            await VerifyProjectRevisionAsync(project).ConfigureAwait(false);
            var scene = await ReadSceneManifestFileAsync(ScenePath(project, file), 16L * 1024 * 1024).ConfigureAwait(false);
            if (scene.SceneId != target.SceneId || scene.SourceRevision != revision)
                throw new InvalidDataException("Inspected scene bytes or identity changed.");
            await VerifyProjectRevisionAsync(project).ConfigureAwait(false);
            return SceneMaterials.Resolve(scene, project.Materials);
        }
        catch (Exception error) when (IsInspectionInputError(error))
        { throw new InvalidDataException(EditorLocalization.Get("InspectSceneSourceChanged"), error); }
    }

    /// <summary>Offer navigation only for an editor-supported source and an actual compiler-diagnosed node of that exact graph.</summary>
    private static ProjectInspectionTarget? InspectGraphNodeTarget(ForgeSceneManifest scene, SceneGraphSource? source, GraphDiagnosticException error)
    {
        if (source is null || source.Document.GraphId != error.GraphId || error.NodeId is not Guid id) return null;
        try
        {
            // The draft constructor validates authoring support, not compilation or execution.
            var draft = new SceneGraphDraft(source.Document, []);
            if (draft.Find(id) is not { } node) return null;
            return new(scene.SceneId, id, GraphEditorWindow.NodeLabel(node.NodeTypeId),
                ProjectInspectionTargetKind.GraphNode, source.Digest);
        }
        catch (Exception caught) when (IsInspectionInputError(caught)) { return null; }
    }

    /// <summary>Stable graph validation categories mapped to actionable explanations without exposing imported source text.</summary>
    private static string GraphExplanation(string code) => code switch
    {
        "GRAPH_CONNECTION" or "GRAPH_PORT" => "InspectGraphConnections",
        "GRAPH_CYCLE" or "GRAPH_UNREACHABLE" or "GRAPH_EVENT" => "InspectGraphFlow",
        "GRAPH_REFERENCE" or "GRAPH_VARIABLE" => "InspectGraphReferences",
        "GRAPH_TYPE" or "GRAPH_PROPERTY" or "GRAPH_DIVIDE_ZERO" => "InspectGraphValues",
        _ => "InspectGraphInvalid"
    };

    /// <summary>Known invalid input failures are diagnostics; unexpected defects still surface to the editor.</summary>
    private static bool IsInspectionInputError(Exception error) =>
        error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or ArgumentException or
            InvalidOperationException or NotSupportedException or OverflowException or FormatException;
}
