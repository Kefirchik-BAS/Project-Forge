using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One actionable export blocker, with a project-relative or package-relative location only.</summary>
internal sealed record GameExportIssue(string Code, string Location, string Explanation, bool ProjectIssue,
    CSharpExportDiagnosticTarget? CodeTarget = null, string? SpritePath = null, ProjectInspectionTarget? InspectionTarget = null);

/// <summary>Scene identity for the export chooser; selecting it cannot change the project's authored start scene.</summary>
internal sealed record GameExportSceneChoice(Guid Id, string Name, string File, bool Default, bool Active);

/// <summary>Bounded read-only preflight report. A failed stage cannot masquerade as a complete check.</summary>
internal sealed record GameExportReadiness(GameExportSceneChoice[] Scenes, int? Sprites, int? Meshes, int? Audio,
    GameExportIssue[] Issues, int IssueCount)
{
    internal bool CanExport => Scenes.Length > 0 && Sprites.HasValue && Meshes.HasValue && Audio.HasValue && IssueCount == 0;
    internal bool HasProjectIssues { get; init; }
    // Project Inspection diagnoses resources/graphs, not authored C# compiler diagnostics.
    internal bool HasInspectionIssues { get; init; }
    internal bool CanOpenCSharpEditor { get; init; }
    internal CSharpExportPlan? CSharpPlan { get; init; }
}

public sealed partial class ProjectService
{
    private const int GameExportIssueLimit = 200;

    /// <summary>Validate the same scene snapshot used by the exporter; no directory or file is created.</summary>
    internal static async Task<GameExportReadiness> InspectGameExportAsync(string root, ForgeProjectManifest project,
        ForgeSceneManifest active, bool windowsPackage, CancellationToken cancellation = default, bool prepareCSharp = false)
    {
        cancellation.ThrowIfCancellationRequested();
        var issues = new List<GameExportIssue>();
        int issueCount = 0;
        bool projectIssues = false, inspectionIssues = false, openCSharpEditor = false;
        int? sprites = null, meshes = null, audio = null;
        GameExportSceneChoice[] scenes = [];
        CSharpExportPlan? csharp = null;
        void Issue(string code, string location, string explanation, bool projectIssue, bool inspectable = true,
            CSharpExportDiagnosticTarget? codeTarget = null, string? spritePath = null, ProjectInspectionTarget? inspectionTarget = null)
        {
            issueCount++;
            projectIssues |= projectIssue;
            inspectionIssues |= projectIssue && inspectable;
            if (issues.Count < GameExportIssueLimit)
                issues.Add(new(code, location, explanation, projectIssue, codeTarget, spritePath, inspectionTarget));
        }
        bool CheckFile(string trustedRoot, string path, string location, bool inProject, bool requireNonempty = false, string? spritePath = null)
        {
            cancellation.ThrowIfCancellationRequested();
            try
            {
                var file = ResolveGameFile(trustedRoot, path);
                // Open read-only, no full file copy. This verifies readability as well as existence and path safety.
                using var input = File.OpenRead(file);
                if (requireNonempty && input.Length <= 0)
                    throw new InvalidDataException("Empty runtime file.");
                return true;
            }
            catch (Exception error) when (IsInspectionInputError(error))
            {
                Issue(inProject ? "EXPORT_ASSET_MISSING" : "EXPORT_RUNTIME_FILE", location,
                    inProject ? "InspectSpriteMissing" : "ExportReadinessRuntimeFile", inProject, spritePath: spritePath);
                return false;
            }
        }

        // Even a missing editor package does not hide independent project diagnostics.
        if (!windowsPackage)
            Issue("EXPORT_WINDOWS_PACKAGE", "Engine/", "ExportRequiresWindows", false);
        else
        {
            CheckFile(root, "Project Forge.exe", "Project Forge.exe", false, requireNonempty: true);
            CheckFile(root, "Engine/forge_abi.dll", "Engine/forge_abi.dll", false, requireNonempty: true);
            foreach (var marker in new[] { "box2d.txt", "jolt.txt" })
                if (File.Exists(Path.Combine(root, marker))) CheckFile(root, marker, marker, false, requireNonempty: true);
            if (CheckFile(root, "Engine/runtime-files.txt", "Engine/runtime-files.txt", false))
            {
                try
                {
                    foreach (var entry in ReadGameRuntimeFiles(root))
                        CheckFile(Path.Combine(root, "Editor"), entry, "Editor/" + entry, false, requireNonempty: true);
                }
                catch (Exception error) when (IsInspectionInputError(error))
                { Issue("EXPORT_RUNTIME_MANIFEST", "Engine/runtime-files.txt", "ExportReadinessRuntimeManifest", false); }
            }
        }

        ForgeSceneManifest[]? catalog = null;
        string directory = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        try
        {
            catalog = await new ProjectService().LoadSceneCatalogAsync(project, active).ConfigureAwait(false);
            cancellation.ThrowIfCancellationRequested();
            scenes = catalog.Select(level => new GameExportSceneChoice(level.SceneId, level.Name,
                Path.GetFileName(level.SceneFilePath), level.SceneId == project.DefaultScene, level.SceneId == active.SceneId)).ToArray();
        }
        catch (Exception error) when (IsInspectionInputError(error))
        { Issue("EXPORT_SCENES", "Scenes/", "ExportReadinessScenes", true); }

        if (catalog is not null)
        {
            try { ValidateSceneTransitions(catalog); }
            catch (Exception error) when (IsInspectionInputError(error))
            { Issue("EXPORT_PORTALS", "Scenes/", "InspectPortalTarget", true); }

            if (SceneCSharpBehaviour.HasBindings(catalog))
            {
                if (prepareCSharp)
                {
                    // Diagnose the same eligibility guards used by the authoritative saved-project
                    // loader before invoking the compiler. Never compile an ineligible binding.
                    var targets = catalog.SelectMany(level => level.Entities.Where(entity => SceneCSharpBehaviour.Read(entity).HasValue)
                        .Select(entity => (Level: level, Entity: entity))).Take(SceneCSharpBehaviour.MaximumBindings + 1).ToArray();
                    bool eligible = targets.Length <= SceneCSharpBehaviour.MaximumBindings;
                    if (!eligible) Issue("EXPORT_CSHARP_COUNT", "Scenes/", "BoundExportBindingCount", true, inspectable: false);
                    else foreach (var target in targets.Where(target => !SceneCSharpBehaviour.Eligible(target.Level, target.Entity)))
                    {
                        eligible = false;
                        Issue("EXPORT_CSHARP_TARGET", "Scenes/" + Path.GetFileName(target.Level.SceneFilePath) +
                            " · " + target.Entity.Id.ToString("D"), "BoundExportBindingTarget", true, inspectable: false);
                    }
                    if (eligible)
                    {
                        try { csharp = await CSharpExportPlan.PrepareAsync(project, active, cancellation).ConfigureAwait(false); }
                        catch (CSharpExportPreparationException failure)
                        {
                            openCSharpEditor |= failure.OpenCode;
                            foreach (var issue in failure.Issues)
                                Issue(issue.Code, issue.Location, issue.Explanation, issue.ProjectIssue,
                                    inspectable: issue.Code == "EXPORT_CSHARP_SAVED_CATALOG", codeTarget: issue.CodeTarget);
                        }
                        catch (Exception error) when (IsInspectionInputError(error))
                        { Issue("EXPORT_CSHARP_PREPARE", "Scripts/ · Scenes/", "BoundExportCompileFailed", true, inspectable: false); }
                    }
                }
                else foreach (var level in catalog.Where(level => SceneCSharpBehaviour.HasBindings([level])))
                    Issue("EXPORT_CSHARP_BINDINGS", "Scenes/" + Path.GetFileName(level.SceneFilePath), "BoundExportSaveFirst", true, inspectable: false);
            }
            if (windowsPackage)
                foreach (var key in GamePhysicsBlockers(root, catalog))
                    Issue("EXPORT_PHYSICS", "Engine/", key, false);

            // Unlike full Project Inspection, this checks only resources copied by the exporter.
            // Prefabs, archives, unused library files and brush sources are authoring data, not game blockers.
            try
            {
                var spritePaths = GameSpritePaths(catalog);
                sprites = spritePaths.Length;
                foreach (var (first, other) in GameSpriteCaseCollisions(spritePaths))
                {
                    cancellation.ThrowIfCancellationRequested();
                    Issue("EXPORT_SPRITE_AMBIGUOUS", first + " · " + other,
                        "ExportReadinessSpriteAmbiguous", true, inspectable: false);
                }
                foreach (var asset in spritePaths)
                {
                    cancellation.ThrowIfCancellationRequested();
                    if (!ForgeSceneSprite2D.IsValidAssetPath(asset))
                        Issue("EXPORT_SPRITE_PATH", asset, "InspectSpriteMissing", true);
                    else if (CheckFile(directory, asset, asset, true, spritePath: asset))
                    {
                        try
                        {
                            // Existence alone does not grant a playable texture. Decode one referenced image
                            // at a time with the runtime's per-file limits; unused authoring files are excluded.
                            SpriteImageValidation.Validate(ResolveGameFile(directory, asset),
                                SpriteImageValidation.MaxRuntimeFileBytes);
                        }
                        catch (Exception error) when (IsInspectionInputError(error))
                        { Issue("EXPORT_SPRITE_INVALID", asset, "ExportReadinessSpriteInvalid", true, inspectable: false, spritePath: asset); }
                    }
                }
                meshes = GameMeshPaths(catalog).Length;
            }
            catch (Exception error) when (IsInspectionInputError(error))
            { Issue("EXPORT_ASSET_CATALOG", "Assets/", "ExportReadinessAssets", true); }

            Dictionary<Guid, SceneGraphAsset>? graphs = null;
            try
            {
                // This existing validator also checks HUD images, tile/atlas regions, mesh budgets,
                // unique graph identities, graph bindings and per-scene WAV resources.
                cancellation.ThrowIfCancellationRequested();
                graphs = await InspectSceneGraphsForExportAsync(project,catalog,(level,error,source)=>{
                    ProjectInspectionTarget? target=null;
                    string location=level is null?"Assets/ · Scenes/":"Scenes/"+Path.GetFileName(level.SceneFilePath)+" · "+level.Name;
                    if(level is not null)
                    {
                        bool isActive=level.SceneId==active.SceneId;
                        bool nodeKnown=error is GraphDiagnosticException diagnostic&&diagnostic.NodeId is Guid node&&
                            source is not null&&source.Document.GraphId==diagnostic.GraphId&&source.Document.Nodes?.Count(n=>n?.Id==node)==1;
                        target=nodeKnown&&error is GraphDiagnosticException exact&&source is not null&&exact.NodeId is Guid id?
                            new ProjectInspectionTarget(level.SceneId,id,level.Name,ProjectInspectionTargetKind.GraphNode,
                                source.Digest,Path.GetFileName(level.SceneFilePath),level.SourceRevision,isActive):
                            new ProjectInspectionTarget(level.SceneId,level.SceneId,level.Name,ProjectInspectionTargetKind.Scene,
                                SceneFile:Path.GetFileName(level.SceneFilePath),SceneRevision:level.SourceRevision,Active:isActive);
                    }
                    if(error is GraphDiagnosticException graph)
                        Issue(graph.Code,location+" · "+graph.GraphId.ToString("D")+(graph.NodeId is Guid nodeId?" · "+nodeId.ToString("D"):""),
                            GraphExplanation(graph.Code),true,inspectionTarget:target);
                    else Issue("EXPORT_SCENE_CONTENT",location,"ExportReadinessContent",true,inspectionTarget:target);
                },cancellation).ConfigureAwait(false);
                cancellation.ThrowIfCancellationRequested();
            }
            catch (GraphDiagnosticException error)
            {
                Issue(error.Code, "Scripts/Logic/ · " + error.GraphId.ToString("D") +
                    (error.NodeId is Guid node ? " · " + node.ToString("D") : ""), GraphExplanation(error.Code), true);
            }
            catch (Exception error) when (IsInspectionInputError(error))
            { Issue("EXPORT_SCENE_CONTENT", "Scenes/ · Assets/ · Scripts/Logic/", "ExportReadinessContent", true); }

            if (graphs is not null)
            {
                try
                {
                    var paths = GameAudioPaths(project, catalog, graphs);
                    audio = paths.Length;
                    long total = 0;
                    foreach (var path in paths)
                    {
                        cancellation.ThrowIfCancellationRequested();
                        using var input = ProjectAudioAssets.OpenGraphClip(directory, path);
                        CheckGameAudioLength(input.Length, ref total);
                    }
                }
                catch (Exception error) when (IsInspectionInputError(error))
                { Issue("EXPORT_AUDIO_CATALOG", "Assets/Audio/", "ExportReadinessAudio", true); }
            }
        }
        cancellation.ThrowIfCancellationRequested();
        return new(scenes, sprites, meshes, audio, issues.ToArray(), issueCount) { HasProjectIssues = projectIssues, HasInspectionIssues = inspectionIssues, CanOpenCSharpEditor = openCSharpEditor, CSharpPlan = csharp };
    }

    /// <summary>Resolve a canonical regular file through a trusted, non-redirected root without creating paths.</summary>
    private static string ResolveGameFile(string root, string relative)
    {
        var path = Path.GetFullPath(root);
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new InvalidDataException("Unsafe export root.");
        var segments = relative.Replace('\\', '/').Split('/');
        for (int i = 0; i < segments.Length; i++)
        {
            var segment = segments[i];
            if (segment is "" or "." or ".." || segment.Contains(':') ||
                segment.TrimEnd(' ', '.') != segment || segment.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                throw new InvalidDataException(relative);
            path = Path.Combine(path, segment);
            var expected = i + 1 == segments.Length ? (FileAttributes)0 : FileAttributes.Directory;
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != expected)
                throw new InvalidDataException(relative);
        }
        return path;
    }

    /// <summary>Read the common standalone baseline list. The optional audio backend is required
    /// when installed, including the official audio/update release; base editor packages remain valid.</summary>
    private static string[] ReadGameRuntimeFiles(string root)
    {
        string path = ResolveGameFile(root, "Engine/runtime-files.txt");
        using var stream = File.OpenRead(path);
        var entries = StandaloneRuntimeManifest.Read(stream);
        if ((Path.Exists(Path.Combine(root, "Editor", "forge_audio.dll")) ||
            File.Exists(Path.Combine(root, "forge-build.txt"))) &&
            !entries.Contains("forge_audio.dll", StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Runtime manifest omits the installed audio backend.");
        return entries;
    }

    /// <summary>Use the actual enabled authoring state and installed solver features for both preflight and export.</summary>
    private static IEnumerable<string> GamePhysicsBlockers(string root, ForgeSceneManifest[] catalog)
    {
        if (!File.Exists(Path.Combine(root, "box2d.txt")) &&
            catalog.SelectMany(level => level.Entities).Any(e => e.Enabled &&
                SceneBox2D.Read(e) is { Dynamic: true } or { Moving: true } or { OneWay: true }))
            yield return "PhysicsBuildRequired";
        if (!File.Exists(Path.Combine(root, "jolt.txt")) &&
            catalog.SelectMany(ScenePrimitives3D.Read).Any(p => p.Enabled && p.Body.HasValue))
            yield return "Scene3DPhysicsUnavailable";
        if (catalog.SelectMany(ScenePrimitives3D.Read).Any(p => p.Enabled && p.Body is { HasMotionExtension: true }) &&
            EngineRuntimeService.QueryNativeAbiMinor() < 18)
            yield return "Scene3DPhysicsMotionUnavailable";
    }

    /// <summary>All copied sprite sources, including animation, disabled entities, HUD and TileMap.</summary>
    private static string[] GameSpritePaths(ForgeSceneManifest[] catalog)
    {
        var paths = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entity in catalog.SelectMany(level => level.Entities))
        {
            if (ForgeSceneSprite2D.ReadAssetPath(entity) is { } sprite) paths.Add(sprite.Replace('\\', '/'));
            paths.UnionWith(SceneAnimationLibrary.AllFrames(entity));
        }
        foreach (var level in catalog)
        {
            paths.UnionWith(SceneHud.Read(level).Images.Select(image => image.AssetPath));
            paths.UnionWith(SceneTileMap.Read(level).Assets);
        }
        return paths.Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Report distinct exact spellings that would address the same Windows output file.
    /// Input is the sorted, ordinal-deduplicated sprite closure.</summary>
    private static IEnumerable<(string First, string Other)> GameSpriteCaseCollisions(IEnumerable<string> paths)
    {
        var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var path in paths)
            if (!seen.TryAdd(path, path))
                yield return (seen[path], path);
    }

    /// <summary>Exact referenced OBJ paths; case-ambiguous output names are never copied together.</summary>
    private static string[] GameMeshPaths(ForgeSceneManifest[] catalog)
    {
        var paths = catalog.SelectMany(ScenePrimitives3D.Read).Select(p => p.AssetPath).OfType<string>()
            .Distinct(StringComparer.Ordinal).ToArray();
        if (paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Length)
            throw new InvalidDataException("Ambiguous mesh asset paths.");
        return paths;
    }

    /// <summary>Only graph-indicated local WAV assets, including material sounds for explicit target entities.</summary>
    private static string[] GameAudioPaths(ForgeProjectManifest project, ForgeSceneManifest[] catalog,
        IReadOnlyDictionary<Guid, SceneGraphAsset> graphs)
    {
        var paths = catalog.SelectMany(level => graphs.TryGetValue(level.SceneId, out var graph)
            ? ProjectAudioAssets.GraphClipPaths(graph.Compiled,
                SceneMaterials.AudioVoices(level.Entities, project.Materials, graph.Compiled).Values.Select(v => v.AssetPath))
            : []).Distinct(StringComparer.Ordinal).ToArray();
        if (paths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != paths.Length || paths.Length > ProjectAudioAssets.MaxFiles)
            throw new InvalidDataException("Ambiguous or oversized exported audio catalog.");
        return paths;
    }

    /// <summary>Cross-scene WAV file size limits also apply when the source changes after preflight.</summary>
    private static void CheckGameAudioLength(long bytes, ref long total)
    {
        if (bytes is <= 0 or > ProjectForge.Audio.WaveClip.MaxFileBytes ||
            (total += bytes) > ProjectAudioAssets.MaxLibraryBytes)
            throw new InvalidDataException("Export audio size limit exceeded.");
    }
}
