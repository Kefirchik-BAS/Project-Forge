using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using Avalonia.Threading;
using ProjectForge.GameSdk;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One revision-checked saved project and every authored C# binding. No user code has been loaded.</summary>
internal sealed record CSharpBoundProject(ForgeProjectManifest Project, ForgeSceneManifest[] Scenes,
    Dictionary<Guid, SceneGraphAsset> Graphs, string Digest)
{
    internal sealed record Binding(Guid SceneId, string SceneName, Guid EntityId, string EntityName, string ClassName, SceneCSharpBehaviour Authored);
    internal Binding[] Bindings => Scenes.SelectMany(scene => scene.Entities
        .Select(e => (Entity: e, Binding: SceneCSharpBehaviour.Read(e)))
        .Where(e => e.Binding.HasValue)
        .Select(e => new Binding(scene.SceneId, scene.Name, e.Entity.Id, e.Entity.Name, e.Binding!.Value.ClassName, e.Binding.Value))).ToArray();

    /// <summary>Validate the saved catalog and exact scene/graph revisions, including every transition target.</summary>
    internal static async Task<CSharpBoundProject> LoadAsync(string path)
    {
        var service = new ProjectService();
        var project = await service.OpenAsync(path).ConfigureAwait(false);
        var scenes = await service.LoadSceneCatalogAsync(project).ConfigureAwait(false);
        ProjectService.ValidateSceneTransitions(scenes);
        var graphs = await ProjectService.LoadSceneGraphsAsync(project, scenes).ConfigureAwait(false);
        if (project.SourceRevision is null || scenes.Any(scene => scene.SourceRevision is null))
            throw new InvalidDataException("C# preview requires saved scene revisions.");
        var revisions = scenes.OrderBy(scene => scene.SceneId).Select(scene => new
        {
            scene.SceneId, scene.SourceRevision, Graph = graphs.GetValueOrDefault(scene.SceneId)?.Digest
        }).ToArray();
        var digest = CSharpBehaviourTrial.Digest(JsonSerializer.SerializeToUtf8Bytes(new { project.ProjectId, project.SourceRevision, Revisions = revisions }));
        var reviewed = new CSharpBoundProject(project, scenes, graphs, digest);
        var bindings = reviewed.Bindings;
        if (bindings.Length is < 1 or > SceneCSharpBehaviour.MaximumBindings)
            throw new InvalidDataException(EditorLocalization.Get("BoundCountInvalid"));
        foreach (var binding in bindings)
        {
            var scene = scenes.Single(level => level.SceneId == binding.SceneId);
            var entity = scene.Entities.Single(item => item.Id == binding.EntityId);
            if (!SceneCSharpBehaviour.Eligible(scene, entity))
                throw new InvalidDataException(EditorLocalization.Format("BoundTargetInvalid", binding.SceneName, binding.EntityName));
        }
        return reviewed;
    }

    /// <summary>Ensure every binding is a verified candidate before any assembly can be loaded.</summary>
    internal void RequireCatalogue(CSharpBehaviourCatalog catalogue)
    {
        if (!catalogue.Complete) throw new InvalidDataException(EditorLocalization.Get("BoundCatalogueInvalid"));
        var missing = Bindings.FirstOrDefault(b => !catalogue.Names.Contains(b.ClassName, StringComparer.Ordinal));
        if (missing is not null) throw new InvalidDataException(EditorLocalization.Format("BoundMissingClass", missing.ClassName));
        var bridge = Bindings.FirstOrDefault(b => b.Authored.GraphBridge && !catalogue.SupportsGraphBridge(b.ClassName));
        if (bridge is not null) throw new InvalidDataException(EditorLocalization.Format("BoundGraphBridgeClass", bridge.ClassName));
    }
}

internal sealed record CSharpBoundRequest(string ProjectPath, Guid ProjectId, Guid StartScene, string CatalogDigest,
    string SourceDigest, string AssemblyDigest);
internal enum CSharpBoundStatus { Closed, Cancelled, Rejected, Failed }
internal sealed record CSharpBoundResult(CSharpBoundStatus Status, string Error = "");

/// <summary>Approved interactive execution in a distinct apphost process. This is not a security sandbox.</summary>
internal static class CSharpBoundGame
{
    internal const string Prefix = "ProjectForge-Bound-";
    internal const int RequestMax = 32 * 1024;
    private const int LogMax = 16 * 1024;

    internal static CSharpBoundRequest CreateRequest(CSharpBoundProject reviewed, Guid startScene, string sourceDigest, byte[] artifact)
    {
        if (!reviewed.Scenes.Any(scene => scene.SceneId == startScene) || !ValidDigest(sourceDigest) ||
            artifact.Length is < 1 or > CSharpBehaviourTrial.MaxAssemblyBytes)
            throw new InvalidDataException("Invalid bound C# preview request.");
        return new(reviewed.Project.ProjectFilePath, reviewed.Project.ProjectId, startScene, reviewed.Digest, sourceDigest, CSharpBehaviourTrial.Digest(artifact));
    }

    private static bool ValidDigest(string? hash) => hash is { Length: 64 } && hash.All(Uri.IsHexDigit);

    /// <summary>The parent only writes exact bounded review bytes, starts its own apphost and awaits closure or an explicit stop.</summary>
    internal static async Task<CSharpBoundResult> RunAsync(CSharpBoundRequest request, byte[] artifact, CancellationToken token)
    {
        if (token.IsCancellationRequested) return new(CSharpBoundStatus.Cancelled);
        if (artifact.Length is < 1 or > CSharpBehaviourTrial.MaxAssemblyBytes ||
            CSharpBehaviourTrial.Digest(artifact) != request.AssemblyDigest) return new(CSharpBoundStatus.Rejected);
        string? temporary = null;
        Process? process = null;
        try
        {
            temporary = Directory.CreateTempSubdirectory(Prefix).FullName;
            string requestPath = Path.Combine(temporary, "request.json");
            var bytes = JsonSerializer.SerializeToUtf8Bytes(request);
            if (bytes.Length > RequestMax) return new(CSharpBoundStatus.Rejected);
            await File.WriteAllBytesAsync(requestPath, bytes, token);
            await File.WriteAllBytesAsync(Path.Combine(temporary, "behaviour.dll"), artifact, token);
            string executable = Path.Combine(Path.GetDirectoryName(typeof(CSharpBoundGame).Assembly.Location)!,
                OperatingSystem.IsWindows() ? "ProjectForge.Editor.exe" : "ProjectForge.Editor");
            if (!File.Exists(executable)) return new(CSharpBoundStatus.Failed, "Project Forge worker apphost is unavailable.");
            var info = new ProcessStartInfo(executable)
            {
                WorkingDirectory = temporary, UseShellExecute = false, CreateNoWindow = false,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            info.ArgumentList.Add("--script-game-worker");
            info.ArgumentList.Add(requestPath);
            info.ArgumentList.Add(CSharpBehaviourTrial.Digest(bytes));
            info.Environment.Remove("DOTNET_STARTUP_HOOKS");
            info.Environment.Remove("DOTNET_ADDITIONAL_DEPS");
            info.Environment.Remove("DOTNET_SHARED_STORE");
            info.Environment["CORECLR_ENABLE_PROFILING"] = "0";
            process = Process.Start(info) ?? throw new IOException("Cannot start C# preview worker.");
            var stdout = DrainAsync(process.StandardOutput, token);
            var stderr = DrainAsync(process.StandardError, token);
            await process.WaitForExitAsync(token).ConfigureAwait(false);
            string log = await stdout.ConfigureAwait(false) + "\n" + await stderr.ConfigureAwait(false);
            string bounded = log.Trim();
            if (bounded.Length > LogMax) bounded = bounded[..LogMax];
            return process.ExitCode == 0 ? new(CSharpBoundStatus.Closed, bounded) : new(CSharpBoundStatus.Failed, bounded);
        }
        catch (OperationCanceledException) { return new(CSharpBoundStatus.Cancelled); }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or InvalidOperationException or ArgumentException or System.ComponentModel.Win32Exception)
        { return new(CSharpBoundStatus.Failed, error.Message); }
        finally
        {
            if (process is not null)
            {
                try { if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(2000); } }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
                process.Dispose();
            }
            try
            {
                if (temporary is not null && Directory.Exists(temporary) &&
                    (File.GetAttributes(temporary) & FileAttributes.ReparsePoint) == 0) Directory.Delete(temporary, true);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Drain both redirected streams even after the bounded display log is full.</summary>
    private static async Task<string> DrainAsync(StreamReader stream, CancellationToken token)
    {
        var text = new StringBuilder(); var buffer = new char[2048];
        int count;
        while ((count = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            int take = Math.Min(count, Math.Max(0, LogMax - text.Length));
            if (take > 0) text.Append(buffer, 0, take);
        }
        return text.ToString();
    }

    /// <summary>Child-only preparation checks the exact request, saved catalog, saved sources and in-memory assembly before loading any code.</summary>
    internal static RuntimePreviewWindow OpenWindow(string requestPath, string digest)
    {
        if (!Path.IsPathFullyQualified(requestPath) || Path.GetFileName(requestPath) != "request.json" || !ValidDigest(digest))
            throw new InvalidDataException("Invalid C# preview request.");
        string temporary = Path.GetDirectoryName(Path.GetFullPath(requestPath))!;
        if (!Path.GetFileName(temporary).StartsWith(Prefix, StringComparison.Ordinal)) throw new InvalidDataException("Invalid C# preview directory.");
        var bytes = CSharpBehaviourTrial.ReadRegular(temporary, "request.json", RequestMax);
        if (CSharpBehaviourTrial.Digest(bytes) != digest) throw new InvalidDataException("Changed C# preview request.");
        var request = JsonSerializer.Deserialize<CSharpBoundRequest>(bytes) ?? throw new InvalidDataException("Missing C# preview request.");
        if (!Path.IsPathFullyQualified(request.ProjectPath) || request.ProjectId == Guid.Empty || request.StartScene == Guid.Empty ||
            !ValidDigest(request.CatalogDigest) || !ValidDigest(request.SourceDigest) || !ValidDigest(request.AssemblyDigest))
            throw new InvalidDataException("Invalid C# preview identity.");
        var artifact = CSharpBehaviourTrial.ReadRegular(temporary, "behaviour.dll", CSharpBehaviourTrial.MaxAssemblyBytes);
        if (CSharpBehaviourTrial.Digest(artifact) != request.AssemblyDigest) throw new InvalidDataException("Changed C# preview artifact.");
        var reviewed = Task.Run(() => CSharpBoundProject.LoadAsync(request.ProjectPath)).GetAwaiter().GetResult();
        if (reviewed.Project.ProjectId != request.ProjectId || reviewed.Digest != request.CatalogDigest ||
            !reviewed.Scenes.Any(scene => scene.SceneId == request.StartScene) ||
            ProjectService.CSharpSourceDigest(ProjectService.ReadSavedCSharpSources(reviewed.Project)) != request.SourceDigest)
            throw new InvalidDataException(EditorLocalization.Get("BoundStale"));
        reviewed.RequireCatalogue(CSharpBehaviourCatalog.Read(artifact, CancellationToken.None));
        // Explicit trust was obtained in the parent. User code is only loaded here, in the child.
        using var stream = new MemoryStream(artifact, writable: false);
        Assembly assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
        var types = reviewed.Bindings.Select(binding => binding.ClassName).Distinct(StringComparer.Ordinal).ToDictionary(name => name, name =>
        {
            var type = assembly.GetType(name, throwOnError: true, ignoreCase: false)!;
            if (!type.IsPublic || type.IsAbstract || type.ContainsGenericParameters || !typeof(GameBehaviour).IsAssignableFrom(type) ||
                type.GetConstructor(Type.EmptyTypes) is null) throw new InvalidDataException("Invalid reviewed C# behaviour type.");
            return type;
        }, StringComparer.Ordinal);
        void Attach(ForgeSceneManifest scene, EngineRuntimeService runtime)
        {
            foreach (var binding in reviewed.Bindings.Where(binding => binding.SceneId == scene.SceneId))
            {
                var behaviour = (GameBehaviour)Activator.CreateInstance(types[binding.ClassName])!;
                runtime.AttachBoundCSharpBehaviour(binding.EntityId, behaviour, binding.Authored);
            }
        }
        var game = RuntimePreviewWindow.OpenPreparedGame(reviewed.Project, reviewed.Scenes, reviewed.Graphs,
            request.StartScene, Path.Combine(temporary, "save-data"), Attach, preview: true);
#if FORGE_EDITOR_TEST
        // The Windows integration suite opens the real child window and closes after actual fixed ticks.
        if (Environment.GetEnvironmentVariable("FORGE_TEST_CSHARP_BOUND_CHILD") == "1")
        {
            game.Opened += async (_, _) => { await Task.Delay(4000); game.Close(); };
        }
#endif
        return game;
    }
}
