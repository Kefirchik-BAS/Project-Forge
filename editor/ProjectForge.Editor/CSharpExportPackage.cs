using ProjectForge.Gameplay;
using System.Runtime.Loader;
using System.Text.Json;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

/// <summary>A frozen, compiled local-source snapshot prepared for packaging, never executed by the editor.</summary>
internal sealed record CSharpExportPlan(CSharpBoundProject Reviewed, CSharpSourceSnapshot[] Sources, byte[] Assembly, string SourceDigest, string AssemblyDigest)
{

    internal static async Task<CSharpExportPlan> PrepareAsync(ForgeProjectManifest project, ForgeSceneManifest active, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        CSharpBoundProject reviewed;
        try { reviewed = await CSharpBoundProject.LoadAsync(project.ProjectFilePath).ConfigureAwait(false); }
        catch (Exception error) when (CSharpExportDiagnostics.InputError(error))
        { throw CSharpExportDiagnostics.Fail("EXPORT_CSHARP_SAVED_CATALOG", "BoundExportSavedCatalog", false, "Scenes/ · Scripts/Logic/"); }
        token.ThrowIfCancellationRequested();
        if (reviewed.Project.ProjectId != project.ProjectId || reviewed.Project.SourceRevision != project.SourceRevision ||
            !reviewed.Scenes.Any(scene => scene.SceneId == active.SceneId && SameScene(scene, active)))
            throw CSharpExportDiagnostics.Fail("EXPORT_CSHARP_SAVE_FIRST", "BoundExportSaveFirst", false, "Scenes/");
        CSharpSourceSnapshot[] sources;
        try { sources = ProjectService.ReadSavedCSharpSources(reviewed.Project); }
        catch (Exception error) when (CSharpExportDiagnostics.InputError(error))
        { throw CSharpExportDiagnostics.Fail("EXPORT_CSHARP_SOURCE_READ", "BoundExportSourceRead", true); }
        var result = await CSharpSourceCheck.CheckAsync(sources, token, prepareTrial: true).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (result.Status != CSharpCheckStatus.Success)
            throw CSharpExportDiagnostics.ForCheck(result, sources);
        if (result.Behaviours is not { Complete: true } catalogue)
            throw CSharpExportDiagnostics.Fail("EXPORT_CSHARP_CATALOGUE", "BoundExportCatalogue", true);
        var missing = reviewed.Bindings.Where(binding => !catalogue.Names.Contains(binding.ClassName, StringComparer.Ordinal))
            .Select(binding => new GameExportIssue("EXPORT_CSHARP_CLASS",
                "Scenes/" + Path.GetFileName(reviewed.Scenes.Single(scene => scene.SceneId == binding.SceneId).SceneFilePath) +
                " · " + binding.EntityId.ToString("D") + " → " + binding.ClassName,
                "BoundExportMissingClass", true)).ToArray();
        if (missing.Length != 0) throw new CSharpExportPreparationException(missing, true);
        if (reviewed.Bindings.Any(binding => binding.Authored.GraphBridge && !catalogue.SupportsGraphBridge(binding.ClassName)))
            throw CSharpExportDiagnostics.Fail("EXPORT_CSHARP_GRAPH_BRIDGE", "BoundGraphBridgeExport", true);
        // Keep the authoritative catalogue check and exact reviewed assembly/snapshot protections.
        reviewed.RequireCatalogue(catalogue);
        if (result.TrialAssembly is not { } artifact)
            throw CSharpExportDiagnostics.Fail("EXPORT_CSHARP_ARTIFACT", "BoundExportArtifact", true);
        var plan = new CSharpExportPlan(reviewed, sources.ToArray(), artifact.ToArray(), ProjectService.CSharpSourceDigest(sources), CSharpBehaviourTrial.Digest(artifact));
        try { await plan.RequireCurrentAsync(token).ConfigureAwait(false); }
        catch (Exception error) when (CSharpExportDiagnostics.InputError(error))
        { throw CSharpExportDiagnostics.Fail("EXPORT_CSHARP_STALE", "BoundExportStale", false, "Scripts/ · Scenes/"); }
        return plan;
    }

    /// <summary>Compare the persisted data representation rather than object identity or an old in-memory revision field.</summary>
    internal static bool SameScene(ForgeSceneManifest left, ForgeSceneManifest right) =>
        JsonSerializer.SerializeToUtf8Bytes(left).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(right));

    /// <summary>Never silently rebuild or substitute a changed source, scene, graph, manifest or assembly.</summary>
    internal async Task RequireCurrentAsync(CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var current = await CSharpBoundProject.LoadAsync(Reviewed.Project.ProjectFilePath).ConfigureAwait(false);
        if (current.Digest != Reviewed.Digest || CSharpBehaviourTrial.Digest(Assembly) != AssemblyDigest ||
            ProjectService.CSharpSourceDigest(Sources) != SourceDigest || !Sources.SequenceEqual(ProjectService.ReadSavedCSharpSources(current.Project)))
            throw new InvalidDataException(EditorLocalization.Get("BoundStale"));
        Reviewed.RequireCatalogue(CSharpBehaviourCatalog.Read(Assembly, token));
        token.ThrowIfCancellationRequested();
    }
}

/// <summary>Fixed, bounded standalone data format. Integrity checks detect changed bytes, not publisher authenticity.</summary>
internal static class CSharpExportPackage
{
    internal const string Folder = "CompiledCSharp";
    internal const string Manifest = "manifest.json";
    internal const string AssemblyFile = "behaviour.dll";
    private sealed record PackageManifest(int Version, Guid ProjectId, Guid StartupScene, string CatalogDigest, string AssemblyDigest);

    /// <summary>Freeze exact exported catalog after copying it; do not copy source code or editor review tokens.</summary>
    internal static async Task WriteAsync(string data, CSharpExportPlan plan, Guid start)
    {
        await plan.RequireCurrentAsync().ConfigureAwait(false);
        var exported = await CSharpBoundProject.LoadAsync(Path.Combine(data, "Project.forgeproj")).ConfigureAwait(false);
        if (exported.Project.DefaultScene != start || exported.Project.ProjectId != plan.Reviewed.Project.ProjectId)
            throw new InvalidDataException("Incorrect compiled game catalogue.");
        exported.RequireCatalogue(CSharpBehaviourCatalog.Read(plan.Assembly, CancellationToken.None));
        var metadata = new PackageManifest(1, exported.Project.ProjectId, start, exported.Digest, plan.AssemblyDigest);
        string folder = Path.Combine(data, Folder);
        Directory.CreateDirectory(folder);
        await File.WriteAllBytesAsync(Path.Combine(folder, AssemblyFile), plan.Assembly).ConfigureAwait(false);
        await File.WriteAllBytesAsync(Path.Combine(folder, Manifest), JsonSerializer.SerializeToUtf8Bytes(metadata)).ConfigureAwait(false);
    }

    /// <summary>Read the fixed compiled package; fail closed on missing/corrupt/redirected data before loading code.</summary>
    internal static RuntimePreviewWindow Open(string projectPath, string? saveRoot = null,
        CheckpointSave? initialSave=null,Guid? expectedProjectId=null,bool persistPlayerOptions=false,GameBriefingReview? briefingReview=null)
    {
        var reviewed = Task.Run(() => CSharpBoundProject.LoadAsync(projectPath)).GetAwaiter().GetResult();
        if(expectedProjectId is {} expected&&reviewed.Project.ProjectId!=expected)
            throw new InvalidDataException(EditorLocalization.Get("GameLaunchProjectChanged"));
        briefingReview?.RequireCurrent(reviewed.Project,reviewed.Scenes);
        if(initialSave is not null)_=GameCheckpointPersistence.Restore(reviewed.Project.ProjectId,reviewed.Scenes,initialSave);
        var folder = Path.Combine(Path.GetDirectoryName(projectPath)!, Folder);
        var bytes = CSharpBehaviourTrial.ReadRegular(folder, Manifest, CSharpBoundGame.RequestMax);
        var manifest = JsonSerializer.Deserialize<PackageManifest>(bytes) ?? throw new InvalidDataException("Missing compiled C# manifest.");
        var artifact = CSharpBehaviourTrial.ReadRegular(folder, AssemblyFile, CSharpBehaviourTrial.MaxAssemblyBytes);
        if (manifest.Version != 1 || manifest.ProjectId != reviewed.Project.ProjectId ||
            manifest.StartupScene != reviewed.Project.DefaultScene || manifest.CatalogDigest != reviewed.Digest ||
            manifest.AssemblyDigest != CSharpBehaviourTrial.Digest(artifact))
            throw new InvalidDataException(EditorLocalization.Get("BoundExportCorrupt"));
        reviewed.RequireCatalogue(CSharpBehaviourCatalog.Read(artifact, CancellationToken.None));
        // Launching the standalone game trusts its packaged code with normal OS rights, like any executable.
        var context = new AssemblyLoadContext("ProjectForge.CompiledGame", isCollectible: false);
        using var stream = new MemoryStream(artifact, writable: false);
        var assembly = context.LoadFromStream(stream);
        var types = reviewed.Bindings.Select(binding => binding.ClassName).Distinct(StringComparer.Ordinal).ToDictionary(name => name, name =>
        {
            var type = assembly.GetType(name, throwOnError: true, ignoreCase: false)!;
            if (!type.IsPublic || type.IsAbstract || type.ContainsGenericParameters || !typeof(GameBehaviour).IsAssignableFrom(type) ||
                type.GetConstructor(Type.EmptyTypes) is null) throw new InvalidDataException("Invalid packaged C# behaviour type.");
            return type;
        }, StringComparer.Ordinal);
        void Attach(ForgeSceneManifest scene, EngineRuntimeService runtime)
        {
            foreach (var binding in reviewed.Bindings.Where(binding => binding.SceneId == scene.SceneId))
                runtime.ConstructBoundCSharpBehaviour(binding.EntityId, types[binding.ClassName], binding.Authored);
        }
        return RuntimePreviewWindow.OpenPreparedGame(reviewed.Project, reviewed.Scenes, reviewed.Graphs, manifest.StartupScene, saveRoot, Attach,initialSave:initialSave,persistPlayerOptions:persistPlayerOptions);
    }

    /// <summary>The regular editor app may never run an arbitrary project's DLL through --play.</summary>
    internal static bool IsOwnGameBundle(string path)
    {
        string? root = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory));
        if (root is null) return false;
        string expected = Path.GetFullPath(Path.Combine(root, "Data", "Project.forgeproj"));
        return string.Equals(Path.GetFullPath(path), expected, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) &&
            File.Exists(Path.Combine(root, "Game.exe")) && !File.Exists(Path.Combine(root, "Project Forge.exe"));
    }
}
