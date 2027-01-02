using System.Text.Json;
using ProjectForge.VisualLogic;

using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Lightweight, project-relative browser metadata; a missing name leaves the file available for diagnostics.</summary>
internal sealed record SceneCatalogRow(string File, Guid? Id, string? Name);

/// <summary>Only metadata from successful non-startup reads in one exact project-open operation; no scene or asset owners.</summary>
internal sealed class StartupSceneCatalogReads(ForgeProjectManifest project)
{
    internal sealed record Entry(Guid Id,string Name,string Revision);
    private Dictionary<string,Entry>? _rows;

    /// <summary>Capture metadata only after the actual strict scene load and material resolution succeeded.</summary>
    internal void Remember(ForgeProjectManifest current,ForgeSceneManifest scene)
    {
        if(!ReferenceEquals(project,current)||scene.SourceRevision is not { } revision)return;
        _rows??=new(OperatingSystem.IsWindows()?StringComparer.OrdinalIgnoreCase:StringComparer.Ordinal);
        _rows[scene.SceneFilePath]=new(scene.SceneId,scene.Name,revision);
    }

    /// <summary>Only exact same project acquisition and path can be considered for a fresh revision check.</summary>
    internal Entry? Find(ForgeProjectManifest current,string fullPath)=>
        ReferenceEquals(project,current)?_rows?.GetValueOrDefault(fullPath):null;
}

/// <summary>Exact saved scene and graph reviewed for a copy that does not switch the editor.</summary>
internal sealed record SceneCopyReview(ForgeSceneManifest Scene, SceneGraphAsset? Graph, string Name);

public sealed partial class ProjectService
{
    private const string SceneExtension = ".forgeScene";

    /// <summary>Lists direct scene files, excluding links and non-scene resources.</summary>
    public string[] ListSceneFiles(ForgeProjectManifest project)
    {
        var folder = SceneDirectory(project);
        return Directory.EnumerateFiles(folder)
            .Where(file => string.Equals(Path.GetExtension(file), SceneExtension, StringComparison.OrdinalIgnoreCase) &&
                           (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0)
            .Select(file => Path.GetFileName(file))
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase).ToArray();
    }

#if FORGE_EDITOR_TEST
    internal static bool PreviousStartupCatalogRowsForSmoke { get; set; }
    internal static bool MeasureStartupCatalogRowsForSmoke { get; set; }
    internal static (int FullLoads,int Reused,long Bytes,double Milliseconds) LastStartupCatalogRowsForSmoke { get; private set; }
#endif

    /// <summary>Reads bounded scene labels for the editor browser; a damaged secondary scene does not hide healthy files.</summary>
    internal async Task<SceneCatalogRow[]> ReadSceneRowsAsync(ForgeProjectManifest project, ForgeSceneManifest? freshlyLoadedStartup = null,
        StartupSceneCatalogReads? startupReads=null)
    {
#if FORGE_EDITOR_TEST
        long before=0,tick=0;
        int fullLoads=0,reused=0;
        if(MeasureStartupCatalogRowsForSmoke){before=GC.GetTotalAllocatedBytes(true);tick=System.Diagnostics.Stopwatch.GetTimestamp();}
#endif
        const long byteLimit = 16L * 1024 * 1024;
        long remaining = byteLimit;
        var rows = new List<SceneCatalogRow>();
        foreach (var file in ListSceneFiles(project).Take(256))
        {
            Guid? id = null;
            string? name = null;
            try
            {
                var info = new FileInfo(ScenePath(project, file));
                if (info.Length > 0 && info.Length <= remaining &&
                    (info.Attributes & FileAttributes.ReparsePoint) == 0)
                {
                    remaining -= info.Length;
                    // Only ShowProject's freshly validated startup snapshot is eligible. The row still
                    // reads the actual source bytes; timestamps or cached editor state are not revisions.
                    if(await MatchesStartupRevisionAsync(project,freshlyLoadedStartup,info.FullName).ConfigureAwait(false))
                    {
                        (id,name)=(freshlyLoadedStartup!.SceneId,freshlyLoadedStartup.Name);
#if FORGE_EDITOR_TEST
                        reused++;
#endif
                    }
                    else if(startupReads?.Find(project,info.FullName) is { } reviewed&&
                        await MatchesSceneRevisionAsync(info.FullName,reviewed.Revision).ConfigureAwait(false))
                    {
                        (id,name)=(reviewed.Id,reviewed.Name);
#if FORGE_EDITOR_TEST
                        reused++;
#endif
                    }
                    else
                    {
#if FORGE_EDITOR_TEST
                        fullLoads++;
#endif
                        var scene=await LoadSceneAsync(project,file).ConfigureAwait(false);
                        (id,name)=(scene.SceneId,scene.Name);
                    }
                }
            }
            catch (Exception error) when (IsInspectionInputError(error)) { }
            rows.Add(new(file, id, name));
        }
#if FORGE_EDITOR_TEST
        if(MeasureStartupCatalogRowsForSmoke)
            LastStartupCatalogRowsForSmoke=(fullLoads,reused,GC.GetTotalAllocatedBytes(true)-before,
                System.Diagnostics.Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
#endif
        return rows.ToArray();
    }

    /// <summary>Prove that a freshly loaded, fully validated startup scene still has the same source bytes.
    /// No revision is advanced; a changed or inaccessible source follows the old full-validation path.</summary>
    private static async Task<bool> MatchesStartupRevisionAsync(ForgeProjectManifest project,
        ForgeSceneManifest? startup, string fullPath)
    {
        if (startup is null || startup.SceneId != project.DefaultScene || startup.SourceRevision is not { } revision ||
            !fullPath.Equals(startup.SceneFilePath, OperatingSystem.IsWindows()
                ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            return false;
        return await MatchesSceneRevisionAsync(fullPath,revision).ConfigureAwait(false);
    }

    /// <summary>Reuse only after checking the exact current bytes through original regular-path revision validation.</summary>
    private static async Task<bool> MatchesSceneRevisionAsync(string fullPath,string revision)
    {
        try
        {
            string digest = await ReadFileRevisionAsync(Path.GetDirectoryName(fullPath)!, fullPath).ConfigureAwait(false);
            return string.Equals(digest, revision, StringComparison.Ordinal);
        }
        catch (Exception error) when (IsInspectionInputError(error)) { return false; }
    }

    /// <summary>Renames the displayed scene only; UUID, source filename, links and graph are unchanged.</summary>
    internal static ForgeSceneManifest RenameScene(ForgeSceneManifest scene, string name)
    {
        name = name.Trim();
        if (name.Length is < 1 or > 80 || name.Any(char.IsControl))
            throw new ArgumentException("Enter a scene name between 1 and 80 characters without control characters.", nameof(name));
        return name == scene.Name ? scene : scene with { Name = name };
    }

    /// <summary>Loads and validates a direct scene file. Startup identity is validated at catalog level.</summary>
    public async Task<ForgeSceneManifest> LoadSceneAsync(ForgeProjectManifest project, string fileName) =>
        SceneMaterials.Resolve(await ReadSceneManifestFileAsync(ScenePath(project, fileName)), project.Materials);

    /// <summary>Read a previously validated path, optionally with a strict archive-size bound.</summary>
    private static async Task<ForgeSceneManifest> ReadSceneManifestFileAsync(string path, long? maxBytes = null)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("The scene file is missing.", path);
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new InvalidDataException("Scene files must not be symbolic links.");
        var (scene, revision) = await ReadJsonRevisionAsync<ForgeSceneManifest>(Path.GetDirectoryName(path)!, path, maxBytes);
        if (scene is null || scene.Format != "forge-scene" || scene.SchemaVersion != 1 ||
            scene.SceneId == Guid.Empty || string.IsNullOrWhiteSpace(scene.Name))
            throw new InvalidDataException("The scene is invalid.");
        ValidateSceneEntities(scene.Entities);
        SceneBreakable2D.ValidateScene(scene.Entities, ScenePlayer.Read(scene).Id);
        SceneNpcHealth2D.ValidateScene(scene.Entities,ScenePlayer.Read(scene).Id);
        _ = SceneHud.Read(scene);
        _ = SceneTileMap.Read(scene);
        _ = SceneDepthSort.Read(scene);
        _ = ScenePrimitives3D.Read(scene);
        _ = SceneCamera3D.Read(scene);
        _ = SceneLighting3D.Read(scene);
        _ = SceneLighting2D.Ambient(scene);
        return scene with { SceneFilePath = path, SourceRevision = revision };
    }

    /// <summary>Loads all direct scenes with stable unique identities, optionally replacing one with its unsaved editor snapshot.</summary>
    internal async Task<ForgeSceneManifest[]> LoadSceneCatalogAsync(ForgeProjectManifest project, ForgeSceneManifest? active = null)
    {
        var files = ListSceneFiles(project);
        if (files.Length is < 1 or > 256 || !files.Any(IsMain) ||
            files.Distinct(StringComparer.OrdinalIgnoreCase).Count() != files.Length)
            throw new InvalidDataException("A scene catalog requires Main and at most 256 uniquely named scenes.");
        var catalog = new List<ForgeSceneManifest>(files.Length);
        var ids = new HashSet<Guid>();
        bool replaced = false;
        foreach (var file in files)
        {
            var scene = await LoadSceneAsync(project, file).ConfigureAwait(false);
            if (!ids.Add(scene.SceneId)) throw new InvalidDataException("Duplicate scene identity.");
            if (active is not null && active.SceneId == scene.SceneId)
            {
                var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
                if (active.Format != "forge-scene" || active.SchemaVersion != 1 || string.IsNullOrWhiteSpace(active.Name) ||
                    string.IsNullOrEmpty(active.SceneFilePath) ||
                    !Path.GetFullPath(active.SceneFilePath).Equals(scene.SceneFilePath, comparison))
                    throw new InvalidDataException("Active scene no longer matches the saved scene.");
                ValidateSceneEntities(active.Entities);
                _ = SceneHud.Read(active);
                _ = SceneTileMap.Read(active);
                _ = SceneDepthSort.Read(active);
                _ = ScenePrimitives3D.Read(active);
                _ = SceneCamera3D.Read(active);
                _ = SceneLighting3D.Read(active);
                _ = SceneLighting2D.Ambient(active);
                scene = active;
                replaced = true;
            }
            catalog.Add(scene);
        }
        if (project.DefaultScene is not Guid entry || !ids.Contains(entry))
            throw new InvalidDataException("The project startup scene is missing.");
        if (active is not null && !replaced) throw new InvalidDataException("The active scene is missing.");
        return catalog.ToArray();
    }

    /// <summary>Persists only the startup UUID; never renames or rewrites any scene, graph, or asset.</summary>
    internal async Task<ForgeProjectManifest> SetDefaultSceneAsync(ForgeProjectManifest project, Guid sceneId)
    {
        if (sceneId == Guid.Empty) throw new ArgumentException("Select a valid scene.", nameof(sceneId));
        var path = Path.GetFullPath(project.ProjectFilePath);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0 ||
            (File.GetAttributes(Path.GetDirectoryName(path)!) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("The project manifest or directory is redirected.");
        var disk = await OpenAsync(path);
        if (disk.ProjectId != project.ProjectId || disk.DefaultScene != project.DefaultScene)
            throw new InvalidDataException("The project startup setting changed on disk; reopen the project.");
        var catalog = await LoadSceneCatalogAsync(disk);
        if (!catalog.Any(scene => scene.SceneId == sceneId))
            throw new InvalidDataException("The selected startup scene does not exist.");
        if (disk.DefaultScene == sceneId) return disk;
        // The manifest is a single atomic replacement; all scene and graph UUIDs and paths remain stable.
        // Re-read after catalog IO to reject a concurrently changed identity or start selection,
        // and preserve any unrelated manifest fields that were saved in the meantime.
        var latest = await OpenAsync(path);
        if (latest.ProjectId != disk.ProjectId || latest.DefaultScene != disk.DefaultScene)
            throw new InvalidDataException("The project startup setting changed on disk; reopen the project.");
        var updated = latest with { DefaultScene = sceneId };
        return await SaveProjectRevisionAsync(latest, updated);
    }

    /// <summary>Validates enabled portals against the exact runtime catalog, not filesystem paths.</summary>
    internal static void ValidateSceneTransitions(IEnumerable<ForgeSceneManifest> scenes)
    {
        var all = scenes.ToArray();
        SceneWorldPersistence.ValidateCatalog(all);
        var ids = all.Select(scene => scene.SceneId).ToHashSet();
        foreach (var scene in all)
        foreach (var entity in scene.Entities.Where(entity => entity.Enabled))
            if (SceneBox2D.Read(entity) is { TriggerAction: 7, TargetScene: Guid target } &&
                (target == scene.SceneId || !ids.Contains(target)))
                throw new InvalidDataException(EditorLocalization.Format("ScenePortalInvalid", scene.Name, entity.Name));
    }

    /// <summary>Creates a new empty scene with a new UUID without replacing any existing file.</summary>
    public Task<ForgeSceneManifest> CreateSceneAsync(ForgeProjectManifest project, string sceneName) =>
        CreateSceneFileAsync(project, sceneName, new ForgeSceneManifest());

    /// <summary>Duplicates a saved scene, preserving its layers, assets and settings while assigning fresh local identities.</summary>
    internal async Task<ForgeSceneManifest> DuplicateSceneAsync(ForgeProjectManifest project, string sourceFile, string sceneName)
    {
        var source = await LoadSceneAsync(project, sourceFile);
        var sourceGraph = await LoadSceneGraphAsync(project, source);
        return await DuplicateSceneCoreAsync(project, sceneName, source, sourceGraph);
    }

    /// <summary>Acquire the exact saved scene and graph without reading or changing the active editor draft.</summary>
    internal async Task<SceneCopyReview> InspectSceneCopyAsync(ForgeProjectManifest project, string sourceFile, Guid expectedId, string name)
    {
        ValidateSceneCopyName(name);
        VerifySceneCopyDestination(project, name + SceneExtension);
        var source = await LoadSceneAsync(project, sourceFile).ConfigureAwait(false);
        if (source.SceneId != expectedId) throw new ForgeWriteConflictException("SceneCopyChanged");
        var graph = await LoadSceneGraphAsync(project, source).ConfigureAwait(false);
        var review = new SceneCopyReview(source, graph, name);
        await VerifySceneCopyReviewAsync(project, review).ConfigureAwait(false);
        return review;
    }

    /// <summary>Check the reviewed project, saved scene and optional graph again; no revision is silently refreshed.</summary>
    private static async Task VerifySceneCopyReviewAsync(ForgeProjectManifest project, SceneCopyReview review)
    {
        try
        {
            RequireRecoveryDirectory(Path.GetDirectoryName(review.Scene.SceneFilePath)!);
            await VerifyGraphAuthoringSourcesAsync(project, review.Scene).ConfigureAwait(false);
            await RequireGraphRevisionAsync(project, review.Scene, review.Graph?.Digest).ConfigureAwait(false);
        }
        catch (Exception error) when (IsInspectionInputError(error))
        { throw new ForgeWriteConflictException("SceneCopyChanged"); }
    }

    /// <summary>Reuse the ordinary local identity remapping and recheck the reviewed source immediately before publication.</summary>
    internal Task<ForgeSceneManifest> DuplicateReviewedSceneAsync(ForgeProjectManifest project, SceneCopyReview review) =>
        DuplicateSceneCoreAsync(project, review.Name, review.Scene, review.Graph, () => VerifySceneCopyReviewAsync(project, review));

    /// <summary>One identity-remapping implementation for both ordinary and reviewed scene copies.</summary>
    private async Task<ForgeSceneManifest> DuplicateSceneCoreAsync(ForgeProjectManifest project, string sceneName,
        ForgeSceneManifest source, SceneGraphAsset? sourceGraph, Func<Task>? verifySource = null)
    {
        if (verifySource is not null) await verifySource().ConfigureAwait(false);
        var ids = source.Entities.ToDictionary(entity => entity.Id, _ => Guid.NewGuid());
        var player = ScenePlayer.Read(source);
        var camera = SceneCamera.Read(source);
        var duplicate = source with
        {
            Entities = source.Entities.Select(entity => SceneDistanceJoint2D.RemapCopy(entity with
            {
                Id = ids[entity.Id],
                ParentId = entity.ParentId is Guid parent ? ids[parent] : null
            }, ids)).ToArray(),
            Settings = new Dictionary<string, object?>(source.Settings ?? new())
        };
        var items3D=ScenePrimitives3D.Read(source);
        var ids3D=items3D.ToDictionary(p=>p.Id,_=>Guid.NewGuid());
        duplicate = ScenePrimitives3D.Write(duplicate,items3D.Select(p=>p with { Id=ids3D[p.Id] }).ToArray());
        if(SceneCamera3D.Read(source) is { } camera3D && camera3D.FollowId is Guid follow)
            duplicate=SceneCamera3D.Write(duplicate,camera3D with {FollowId=ids3D[follow]});
        // Known scene-local references follow copied objects; scene-to-scene portals remain pointed at their original targets.
        duplicate = new ScenePlayer(player.Id is Guid playerId ? ids[playerId] : null, player.Speed).Write(duplicate);
        duplicate = (camera with { Target = camera.Target is Guid cameraId ? ids[cameraId] : null }).Write(duplicate);
        GraphDocument? graphCopy = sourceGraph?.Document;
        if (graphCopy is not null)
        {
            // Graph-local IDs remain local to the new graph; scene entity references must be remapped.
            graphCopy = graphCopy with
            {
                GraphId = Guid.NewGuid(),
                Nodes = graphCopy.Nodes.Select(node => node.NodeTypeId is GraphNodeTypes.BranchRay3D or GraphNodeTypes.BranchLastContact3D or GraphNodeTypes.BranchPersistentContact3D or GraphNodeTypes.BranchSensorContact3D || GraphNodeTypes.IsContactEvent3D(node.NodeTypeId)
                    ? node with
                    {
                        Properties = new(node.Properties)
                        {
                            ["from_3d_id"] = JsonSerializer.SerializeToElement(ids3D[node.Properties["from_3d_id"].GetGuid()]),
                            ["to_3d_id"] = JsonSerializer.SerializeToElement(ids3D[node.Properties["to_3d_id"].GetGuid()])
                        }
                    } : (node.NodeTypeId is GraphNodeTypes.BranchGround3D or GraphNodeTypes.SetColor3D or GraphNodeTypes.SetVisible3D or GraphNodeTypes.ReadPosition3D or GraphNodeTypes.ReadPose3D or GraphNodeTypes.SetPosition3D or GraphNodeTypes.Translate3D or GraphNodeTypes.SetScale3D or GraphNodeTypes.SetRotation3D or GraphNodeTypes.Rotate3D || GraphNodeTypes.IsSphere3D(node.NodeTypeId) || GraphNodeTypes.IsDynamicBody3DNode(node.NodeTypeId))
                    ? node with
                    {
                        Properties = new(node.Properties)
                        {
                            ["object_3d_id"] = JsonSerializer.SerializeToElement(ids3D[node.Properties["object_3d_id"].GetGuid()])
                        }
                    } : SceneGraphDraft.IsContactEvent(node.NodeTypeId) || node.NodeTypeId is GraphNodeTypes.BranchDistance2D or GraphNodeTypes.BranchRay2D or GraphNodeTypes.CreateJoint2D or GraphNodeTypes.BranchTileRoute2D or GraphNodeTypes.ReadTileRouteLength2D
                    ? node with
                    {
                        Properties = new(node.Properties)
                        {
                            ["entity_id"] = JsonSerializer.SerializeToElement(ids[node.Properties["entity_id"].GetGuid()]),
                            ["other_entity_id"] = JsonSerializer.SerializeToElement(ids[node.Properties["other_entity_id"].GetGuid()])
                        }
                    } : node.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SendBehaviourInt or GraphNodeTypes.BehaviourIntEvent or GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetMirror or GraphNodeTypes.SetTint or GraphNodeTypes.ParticleBurst or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint or GraphNodeTypes.SetPosition2D or GraphNodeTypes.SetRotation2D or GraphNodeTypes.Translate2D or GraphNodeTypes.Rotate2D or GraphNodeTypes.SetScale2D or GraphNodeTypes.ReadTransform2D or GraphNodeTypes.FollowCamera or GraphNodeTypes.PlayMaterialAudio or GraphNodeTypes.ControlAnimation or GraphNodeTypes.SelectAnimation or GraphNodeTypes.BranchAnimationClip or GraphNodeTypes.ReadAnimationState or GraphNodeTypes.AnimationCompleted or GraphNodeTypes.AnimationMarker or GraphNodeTypes.ApplyImpulse2D or GraphNodeTypes.SetVelocity2D or GraphNodeTypes.SetAngularVelocity2D or GraphNodeTypes.ApplyAngularImpulse2D or GraphNodeTypes.BranchArea2D or GraphNodeTypes.BranchJointLength2D or GraphNodeTypes.BranchBodySpeed2D or GraphNodeTypes.BreakJoint2D
                    ? node with
                    {
                        Properties = new(node.Properties)
                        {
                            ["entity_id"] = JsonSerializer.SerializeToElement(ids[node.Properties["entity_id"].GetGuid()])
                        }
                    } : node).Select(node => CollectibleScriptSettings.RemapFlagNode(node, ids)).ToArray()
            };
            graphCopy=SceneGraphDraft.RemapSceneObjectMetadata(graphCopy,ids);
            duplicate = CollectibleScriptSettings.RemapFlagBindings(duplicate, ids);
        }
        return await CreateSceneFileAsync(project, sceneName, duplicate, graphCopy, verifySource);
    }

    /// <summary>Validates a new direct scene filename and commits it without overwriting an existing file.</summary>
    private async Task<ForgeSceneManifest> CreateSceneFileAsync(ForgeProjectManifest project, string sceneName, ForgeSceneManifest contents,
        GraphDocument? graph = null, Func<Task>? verifySource = null)
    {
        var name = sceneName.Trim();
        ValidateProjectName(name);
        if (verifySource is not null) ValidateSceneCopyName(name);
        if (name.EndsWith(".", StringComparison.Ordinal) ||
            IsReservedWindowsName(name) ||
            string.Equals(name, "Main", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a non-reserved scene name.", nameof(sceneName));

        var fileName = name + SceneExtension;
        var files = ListSceneFiles(project);
        if (files.Length >= 256) throw new InvalidDataException("A project supports at most 256 scenes.");
        if (files.Contains(fileName, StringComparer.OrdinalIgnoreCase) ||
            ListArchivedSceneFiles(project).Contains(fileName, StringComparer.OrdinalIgnoreCase))
            throw new IOException("A live or archived scene with that file name already exists.");
        var path = ScenePath(project, fileName);
        if (verifySource is not null) VerifySceneCopyDestination(project, fileName);
        var scene = contents with { SceneId = Guid.NewGuid(), Name = name, SceneFilePath = path };
        ValidateSceneEntities(scene.Entities);
        SceneBreakable2D.ValidateScene(scene.Entities, ScenePlayer.Read(scene).Id);
        SceneNpcHealth2D.ValidateScene(scene.Entities,ScenePlayer.Read(scene).Id);
        _ = SceneHud.Read(scene);
        _ = SceneTileMap.Read(scene);
        _ = SceneDepthSort.Read(scene);
        _ = ScenePrimitives3D.Read(scene);
        _ = SceneCamera3D.Read(scene);
        _ = SceneLighting3D.Read(scene);
        _ = SceneLighting2D.Ambient(scene);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        SceneGraphAsset? graphCreated = null;
        bool temporaryCreated = false;
        try
        {
            if (verifySource is not null) await verifySource().ConfigureAwait(false);
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                temporaryCreated = true;
                await JsonSerializer.SerializeAsync(stream, scene, JsonOptions);
            }
            if (graph is not null)
            {
                graphCreated = await SaveSceneGraphAsync(project, scene, graph, null);
            }
            // Do not replace a scene even if another editor created one concurrently.
            string revision = await ReadFileRevisionAsync(Path.GetDirectoryName(project.ProjectFilePath)!, temporary);
            if (verifySource is not null)
            {
                await verifySource().ConfigureAwait(false);
                // The destination may have appeared while the review was being rechecked.
                VerifySceneCopyDestination(project, fileName);
                if (graphCreated is not null)
                    await RequireGraphRevisionAsync(project, scene, graphCreated.Digest).ConfigureAwait(false);
                await RequireRevisionAsync(Path.GetDirectoryName(project.ProjectFilePath)!, temporary, revision,
                    "SceneCopyChanged").ConfigureAwait(false);
            }
            AtomicFilePublication.MoveNoReplace(temporary, path);
            temporaryCreated = false;
            scene = scene with { SourceRevision = revision };
        }
        catch
        {
            if (graphCreated is not null)
            {
                // Remove only the new graph still containing the bytes that this operation published.
                try
                {
                    if ((await ReadSceneGraphSourceAsync(project, scene).ConfigureAwait(false))?.Digest == graphCreated.Digest)
                        File.Delete(GraphFilePath(project, scene.SceneId, false));
                }
                catch (Exception error) when (IsInspectionInputError(error))
                { Console.Error.WriteLine("Could not safely remove the new scene graph."); }
            }
            throw;
        }
        finally
        {
            if (temporaryCreated && File.Exists(temporary))
            {
                try
                {
                    RequireRecoveryDirectory(Path.GetDirectoryName(temporary)!);
                    RequireRegularRevisionFile(Path.GetDirectoryName(project.ProjectFilePath)!, temporary);
                    File.Delete(temporary);
                }
                catch (Exception error) when (IsInspectionInputError(error))
                { Console.Error.WriteLine("Could not safely remove the temporary scene file."); }
            }
        }
        return scene;
    }

    /// <summary>Reject unsafe or reserved destination names before showing the review dialog.</summary>
    private static void ValidateSceneCopyName(string name)
    {
        try
        {
            ValidateNewProjectName(name);
            if (string.Equals(name, "Main", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException();
        }
        catch (ArgumentException)
        { throw new ArgumentException(EditorLocalization.Get("SceneCopyInvalidName"), nameof(name)); }
    }

    /// <summary>Refuse occupied direct names (including links and case variants) and a full catalog.</summary>
    private void VerifySceneCopyDestination(ForgeProjectManifest project, string fileName)
    {
        string directory = SceneDirectory(project);
        RequireRecoveryDirectory(directory);
        var siblings = Directory.EnumerateFileSystemEntries(directory).Take(4097).ToArray();
        if (siblings.Length > 4096 ||
            siblings.Any(path => Path.GetFileName(path).Equals(fileName, StringComparison.OrdinalIgnoreCase)) ||
            ListArchivedSceneFiles(project).Contains(fileName, StringComparer.OrdinalIgnoreCase) ||
            ListSceneFiles(project).Length >= 256)
            throw new IOException(EditorLocalization.Get("SceneCopyNameUnavailable"));
    }

    /// <summary>Saves the active scene to its validated original file; never redirects an additional scene to Main.</summary>
    public async Task SaveSceneAsync(ForgeProjectManifest project, ForgeSceneManifest scene)
    {
        var fileName = Path.GetFileName(scene.SceneFilePath);
        var path = ScenePath(project, fileName);
        var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        if (!Path.GetFullPath(scene.SceneFilePath).Equals(path, comparison) ||
            scene.Format != "forge-scene" || scene.SchemaVersion != 1 || string.IsNullOrWhiteSpace(scene.Name))
            throw new InvalidDataException("The scene path or format is invalid.");
        var existing = await LoadSceneAsync(project, fileName);
        if (scene.SceneId != existing.SceneId)
            throw new InvalidDataException("The scene identity changed on disk; saving would overwrite another scene.");
        ValidateSceneWriteContents(scene);
        await WriteJsonAtomicallyAsync(path, scene);
    }

    /// <summary>Validate the same authored content for ordinary checked saves and explicit service writes.</summary>
    private static void ValidateSceneWriteContents(ForgeSceneManifest scene)
    {
        if (scene.Format != "forge-scene" || scene.SchemaVersion != 1 || scene.SceneId == Guid.Empty || string.IsNullOrWhiteSpace(scene.Name))
            throw new InvalidDataException("The scene format is invalid.");
        ValidateSceneEntities(scene.Entities);
        SceneBreakable2D.ValidateScene(scene.Entities, ScenePlayer.Read(scene).Id);
        SceneNpcHealth2D.ValidateScene(scene.Entities,ScenePlayer.Read(scene).Id);
        _ = SceneHud.Read(scene);
        _ = SceneTileMap.Read(scene);
        _ = SceneDepthSort.Read(scene);
        _ = ScenePrimitives3D.Read(scene);
        _ = SceneCamera3D.Read(scene);
        _ = SceneLighting3D.Read(scene);
        _ = SceneLighting2D.Ambient(scene);
    }

    /// <summary>Returns the project-local real Scenes folder, rejecting redirected directories.</summary>
    private static string SceneDirectory(ForgeProjectManifest project)
    {
        ValidateManifest(project);
        var root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        var directory = Path.Combine(root, "Scenes");
        if (!Directory.Exists(directory) || (File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0 ||
            (File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("The project Scenes folder is missing or redirected.");
        return directory;
    }

    /// <summary>Only a single direct filename with the supported extension is permitted.</summary>
    private static string ScenePath(ForgeProjectManifest project, string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName) ||
            fileName.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0 ||
            !string.Equals(Path.GetExtension(fileName), SceneExtension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Select a scene file directly inside the project's Scenes folder.", nameof(fileName));
        return Path.Combine(SceneDirectory(project), fileName);
    }

    /// <summary>Identifies the default scene filename consistently across supported platforms.</summary>
    private static bool IsMain(string fileName) =>
        string.Equals(fileName, "Main.forgeScene", StringComparison.OrdinalIgnoreCase);

    /// <summary>Rejects Windows device names even when a project is created on Linux.</summary>
    private static bool IsReservedWindowsName(string name)
    {
        var stem = name.Split('.')[0].ToUpperInvariant();
        return stem is "CON" or "PRN" or "AUX" or "NUL" ||
            (stem.Length == 4 && (stem.StartsWith("COM", StringComparison.Ordinal) ||
             stem.StartsWith("LPT", StringComparison.Ordinal)) && stem[3] is >= '1' and <= '9');
    }
}
