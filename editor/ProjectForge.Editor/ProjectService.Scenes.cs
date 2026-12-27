using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Lightweight, project-relative browser metadata; a missing name leaves the file available for diagnostics.</summary>
internal sealed record SceneCatalogRow(string File, Guid? Id, string? Name);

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

    /// <summary>Reads bounded scene labels for the editor browser; a damaged secondary scene does not hide healthy files.</summary>
    internal async Task<SceneCatalogRow[]> ReadSceneRowsAsync(ForgeProjectManifest project)
    {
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
                    var scene = await LoadSceneAsync(project, file).ConfigureAwait(false);
                    (id, name) = (scene.SceneId, scene.Name);
                }
            }
            catch (Exception error) when (IsInspectionInputError(error)) { }
            rows.Add(new(file, id, name));
        }
        return rows.ToArray();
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
        var sourceGraph = await LoadSceneGraphAsync(project, source);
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
                    } : SceneGraphDraft.IsContactEvent(node.NodeTypeId) || node.NodeTypeId is GraphNodeTypes.BranchRay2D or GraphNodeTypes.CreateJoint2D or GraphNodeTypes.BranchTileRoute2D or GraphNodeTypes.ReadTileRouteLength2D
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
            duplicate = CollectibleScriptSettings.RemapFlagBindings(duplicate, ids);
        }
        return await CreateSceneFileAsync(project, sceneName, duplicate, graphCopy);
    }

    /// <summary>Validates a new direct scene filename and commits it without overwriting an existing file.</summary>
    private async Task<ForgeSceneManifest> CreateSceneFileAsync(ForgeProjectManifest project, string sceneName, ForgeSceneManifest contents,
        GraphDocument? graph = null)
    {
        var name = sceneName.Trim();
        ValidateProjectName(name);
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
        var scene = contents with { SceneId = Guid.NewGuid(), Name = name, SceneFilePath = path };
        ValidateSceneEntities(scene.Entities);
        _ = SceneHud.Read(scene);
        _ = SceneTileMap.Read(scene);
        _ = SceneDepthSort.Read(scene);
        _ = ScenePrimitives3D.Read(scene);
        _ = SceneCamera3D.Read(scene);
        _ = SceneLighting3D.Read(scene);
        _ = SceneLighting2D.Ambient(scene);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool graphCreated = false;
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await JsonSerializer.SerializeAsync(stream, scene, JsonOptions);
            if (graph is not null)
            {
                await SaveSceneGraphAsync(project, scene, graph, null);
                graphCreated = true;
            }
            // Do not replace a scene even if another editor created one concurrently.
            string revision = await ReadFileRevisionAsync(Path.GetDirectoryName(project.ProjectFilePath)!, temporary);
            File.Move(temporary, path, false);
            scene = scene with { SourceRevision = revision };
        }
        catch
        {
            if (graphCreated) File.Delete(GraphFilePath(project, scene.SceneId, false));
            throw;
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        return scene;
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
