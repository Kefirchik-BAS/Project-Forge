using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

/// <summary>One reviewed, saved startup scene and its optional visual graph. Only ordinary enabled 2D objects are trial targets.</summary>
internal sealed record CSharpTrialScene(ForgeProjectManifest Project, ForgeSceneManifest Scene, SceneGraphAsset? Graph)
{
    internal ForgeSceneEntity[] Targets
    {
        get
        {
            Guid? player = ScenePlayer.Read(Scene).Id;
            return Scene.Entities.Where(entity => entity.Enabled && entity.Id != player &&
                SceneBox2D.Read(entity) is null && SceneDecorBehaviour.Read(entity) is null).ToArray();
        }
    }

    /// <summary>Load the same validated saved project/scene/graph catalog as normal gameplay, without authoring writes.</summary>
    internal static async Task<CSharpTrialScene> LoadAsync(string path)
    {
        var service = new ProjectService();
        var project = await service.OpenAsync(path).ConfigureAwait(false);
        var scenes = await service.LoadSceneCatalogAsync(project).ConfigureAwait(false);
        ProjectService.ValidateSceneTransitions(scenes);
        var graphs = await ProjectService.LoadSceneGraphsAsync(project, scenes).ConfigureAwait(false);
        var scene = scenes.Single(level => level.SceneId == project.DefaultScene);
        if (ScenePrimitives3D.Read(scene).Length != 0) throw new InvalidDataException("C# trial requires a 2D startup scene.");
        return new(project, scene, graphs.GetValueOrDefault(scene.SceneId));
    }
}

internal sealed record CSharpTrialRequest(string ProjectPath, Guid ProjectId, string ProjectRevision,
    Guid SceneId, string SceneRevision, string? GraphRevision, Guid EntityId, string TypeName, string AssemblyDigest);
internal enum CSharpTrialStatus { Success, Faulted, Rejected, Failed, Cancelled, TimedOut, StoppedEarly }
internal sealed record CSharpTrialResult(CSharpTrialStatus Status, uint Steps = 0, bool Started = false,
    bool Faulted = false, ForgeTransform2D? Before = null, ForgeTransform2D? After = null,
    KeyValuePair<string, int>[]? SessionBefore = null, KeyValuePair<string, int>[]? SessionAfter = null,
    string[]? Diagnostics = null, string? Error = null);

/// <summary>
/// Explicit execution of one reviewed C# artifact in a separate, time-limited editor child process.
/// This is process isolation for the editor's availability, NOT an OS security sandbox. The approved
/// project code executes with the current user's permissions. Neither the normal compiler check nor
/// ordinary F5/standalone opens this worker or automatically loads a user's assembly.
/// </summary>
internal static class CSharpBehaviourTrial
{
    internal const int MaxAssemblyBytes = 16 * 1024 * 1024;
    private const int MaxRequestBytes = 32 * 1024, MaxReportBytes = 256 * 1024, MaxLogChars = 16 * 1024;
    private const string DirectoryPrefix = "ProjectForge-Trial-";
    internal const int FixedFrames = 60;
    internal static readonly TimeSpan RunLimit = TimeSpan.FromSeconds(15);

    /// <summary>Bind the exact reviewed project/scene/graph revisions and selected metadata candidate to immutable bytes.</summary>
    internal static CSharpTrialRequest CreateRequest(CSharpTrialScene reviewed, Guid entity, string candidate, byte[] assembly)
    {
        if (!reviewed.Targets.Any(target => target.Id == entity) || !ValidCandidate(candidate) ||
            assembly.Length is < 1 or > MaxAssemblyBytes || reviewed.Project.SourceRevision is not { } projectRevision ||
            reviewed.Scene.SourceRevision is not { } sceneRevision)
            throw new InvalidDataException("Invalid trial target or artifact.");
        return new(reviewed.Project.ProjectFilePath, reviewed.Project.ProjectId, projectRevision, reviewed.Scene.SceneId,
            sceneRevision, reviewed.Graph?.Digest, entity, candidate, Digest(assembly));
    }

    /// <summary>SHA-256 of exact bytes; display and worker verification use the same value.</summary>
    internal static string Digest(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));
    private static bool ValidDigest(string? hash) => hash is { Length: 64 } && hash.All(Uri.IsHexDigit);
    private static bool ValidCandidate(string? candidate) => candidate is { Length: > 0 and <= 256 } && !candidate.Any(char.IsControl);
    private static string Bounded(string? value, int max = 2048) => string.IsNullOrEmpty(value) ? "" :
        value.Length <= max ? value : value[..max] + "…";

    /// <summary>Only fixed filenames in the temporary trial directory are read; redirected files are rejected.</summary>
    internal static byte[] ReadRegular(string directory, string name, int maximum)
    {
        if (Path.GetFileName(name) != name || (File.GetAttributes(directory) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new IOException("Invalid trial directory.");
        string path = Path.Combine(directory, name);
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new IOException("Invalid trial file.");
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 || stream.Length > maximum) throw new IOException("Trial file exceeds its limit.");
        var bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new IOException("Trial file changed.");
        return bytes;
    }

    /// <summary>Parent side: bounded process lifetime, output drain and exact artifact/receipt validation.</summary>
    internal static async Task<CSharpTrialResult> RunAsync(CSharpTrialRequest request, byte[] assembly, CancellationToken token)
    {
        if (assembly.Length is < 1 or > MaxAssemblyBytes || Digest(assembly) != request.AssemblyDigest ||
            !ValidCandidate(request.TypeName)) return new(CSharpTrialStatus.Rejected);
        if (token.IsCancellationRequested) return new(CSharpTrialStatus.Cancelled);
        string? temporary = null;
        Process? process = null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
        limit.CancelAfter(RunLimit);
        try
        {
            temporary = Directory.CreateTempSubdirectory(DirectoryPrefix).FullName;
            string requestPath = Path.Combine(temporary, "request.json");
            var requestBytes = JsonSerializer.SerializeToUtf8Bytes(request);
            if (requestBytes.Length > MaxRequestBytes) return new(CSharpTrialStatus.Rejected);
            await File.WriteAllBytesAsync(requestPath, requestBytes, limit.Token);
            await File.WriteAllBytesAsync(Path.Combine(temporary, "behaviour.dll"), assembly, limit.Token);
            var appDirectory = Path.GetDirectoryName(typeof(CSharpBehaviourTrial).Assembly.Location)!;
            var executable = Path.Combine(appDirectory, OperatingSystem.IsWindows() ? "ProjectForge.Editor.exe" : "ProjectForge.Editor");
            // Published and normal development builds both own this apphost. Do not locate an arbitrary PATH executable.
            if (!File.Exists(executable)) return new(CSharpTrialStatus.Failed, Error: "Project Forge worker apphost is unavailable.");
            var info = new ProcessStartInfo(executable)
            {
                WorkingDirectory = temporary, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            info.ArgumentList.Add("--script-trial-worker");
            info.ArgumentList.Add(requestPath);
            info.ArgumentList.Add(Digest(requestBytes));
            info.Environment.Remove("DOTNET_STARTUP_HOOKS");
            info.Environment.Remove("DOTNET_ADDITIONAL_DEPS");
            info.Environment.Remove("DOTNET_SHARED_STORE");
            info.Environment["CORECLR_ENABLE_PROFILING"] = "0";
            process = Process.Start(info) ?? throw new IOException("Cannot start the trial worker.");
            var stdout = DrainAsync(process.StandardOutput, limit.Token);
            var stderr = DrainAsync(process.StandardError, limit.Token);
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
            string output = Bounded((await stdout.ConfigureAwait(false)) + "\n" + (await stderr.ConfigureAwait(false)), MaxLogChars);
            if (process.ExitCode != 0) return new(CSharpTrialStatus.Failed, Error: output);
            var result = JsonSerializer.Deserialize<CSharpTrialResult>(ReadRegular(temporary, "result.json", MaxReportBytes));
            if (result is null || !Enum.IsDefined(result.Status) || result.Steps > FixedFrames ||
                !ValidSession(result.SessionBefore) || !ValidSession(result.SessionAfter) || result.Diagnostics?.Length > 32 ||
                result.Status == CSharpTrialStatus.Success && (result.Steps != FixedFrames || !result.Started || result.Faulted))
                return new(CSharpTrialStatus.Failed, Error: "Invalid trial receipt.");
            return result;
        }
        catch (OperationCanceledException) { return new(token.IsCancellationRequested ? CSharpTrialStatus.Cancelled : CSharpTrialStatus.TimedOut); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException or System.ComponentModel.Win32Exception or ArgumentException)
        { return new(CSharpTrialStatus.Failed, Error: Bounded(error.Message)); }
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

    /// <summary>Validate bounded and unique keys before the UI turns the receipt into dictionaries.</summary>
    private static bool ValidSession(KeyValuePair<string, int>[]? session) => session is null ||
        session.Length <= ProjectForge.VisualLogic.GraphSessionState.MaxKeys && session.All(pair => ProjectForge.VisualLogic.GraphSessionState.IsValidKey(pair.Key)) &&
        session.Select(pair => pair.Key).Distinct(StringComparer.Ordinal).Count() == session.Length;

    /// <summary>Drain both redirected streams even after the bounded display log is full.</summary>
    private static async Task<string> DrainAsync(StreamReader stream, CancellationToken token)
    {
        var text = new StringBuilder(); char[] buffer = new char[2048];
        int count;
        while ((count = await stream.ReadAsync(buffer, token).ConfigureAwait(false)) != 0)
        {
            int take = Math.Min(count, Math.Max(0, MaxLogChars - text.Length));
            if (take > 0) text.Append(buffer, 0, take);
        }
        return text.ToString();
    }

    /// <summary>Private child-mode entry. Recheck all scene identities and exact bytes before loading the reviewed type.</summary>
    internal static int RunWorker(string requestPath, string digest)
    {
        string? temporary = null;
        try
        {
            if (!Path.IsPathFullyQualified(requestPath) || Path.GetFileName(requestPath) != "request.json" ||
                !ValidDigest(digest)) return 2;
            temporary = Path.GetDirectoryName(Path.GetFullPath(requestPath))!;
            if (!Path.GetFileName(temporary).StartsWith(DirectoryPrefix, StringComparison.Ordinal)) return 2;
            var requestBytes = ReadRegular(temporary, "request.json", MaxRequestBytes);
            if (Digest(requestBytes) != digest) return 2;
            var request = JsonSerializer.Deserialize<CSharpTrialRequest>(requestBytes);
            if (request is null || !Path.IsPathFullyQualified(request.ProjectPath) || !ValidDigest(request.ProjectRevision) ||
                !ValidDigest(request.SceneRevision) || !ValidDigest(request.AssemblyDigest) ||
                (request.GraphRevision is not null && !ValidDigest(request.GraphRevision)) ||
                !ValidCandidate(request.TypeName) || request.ProjectId == Guid.Empty || request.SceneId == Guid.Empty ||
                request.EntityId == Guid.Empty) return 2;
            var bytes = ReadRegular(temporary, "behaviour.dll", MaxAssemblyBytes);
            CSharpTrialResult result;
            if (Digest(bytes) != request.AssemblyDigest) result = new(CSharpTrialStatus.Rejected);
            else result = ExecuteReviewed(request, bytes);
            var report = JsonSerializer.SerializeToUtf8Bytes(result);
            if (report.Length > MaxReportBytes) return 2;
            using var output = new FileStream(Path.Combine(temporary, "result.json"), FileMode.CreateNew, FileAccess.Write, FileShare.None);
            output.Write(report);
            return 0;
        }
        catch (Exception error)
        {
            Console.Error.WriteLine(Bounded(error.Message));
            return 2;
        }
    }

    /// <summary>Build a real native runtime with the saved visual graph, attach the chosen verified type, then advance at most 60 ticks.</summary>
    private static CSharpTrialResult ExecuteReviewed(CSharpTrialRequest request, byte[] bytes)
    {
        try
        {
            // Validate the selected saved scene before any user assembly can be loaded. A changed
            // project, scene or graph requires a new review. Project resources are read as saved.
            var reviewed = CSharpTrialScene.LoadAsync(request.ProjectPath).GetAwaiter().GetResult();
            if (reviewed.Project.ProjectId != request.ProjectId || reviewed.Project.SourceRevision != request.ProjectRevision ||
                reviewed.Scene.SceneId != request.SceneId || reviewed.Scene.SourceRevision != request.SceneRevision ||
                reviewed.Graph?.Digest != request.GraphRevision || !reviewed.Targets.Any(target => target.Id == request.EntityId))
                return new(CSharpTrialStatus.Rejected);
            // Verify metadata for the exact in-memory bytes, never load a second path after hashing.
            var names = CSharpBehaviourCatalog.Read(bytes, CancellationToken.None);
            if (!names.Complete || !names.Names.Contains(request.TypeName, StringComparer.Ordinal))
                return new(CSharpTrialStatus.Rejected);
            var scene = reviewed.Scene;
            var authored = SceneCSharpBehaviour.Read(scene.Entities.Single(e => e.Id == request.EntityId));
            bool matchingBridge = authored is { GraphBridge: true } && authored.Value.ClassName == request.TypeName;
            if (matchingBridge && !names.SupportsGraphBridge(request.TypeName)) return new(CSharpTrialStatus.Rejected);
            var player = ScenePlayer.Read(scene);
            using var runtime = EngineRuntimeService.StartScene(Path.GetDirectoryName(reviewed.Project.ProjectFilePath)!, scene.Entities,
                scene.Entities.FirstOrDefault(e => e.Id == player.Id), player.Speed, SceneMovementKeys.Read(scene),
                graph: reviewed.Graph?.Compiled, hud: SceneHud.Read(scene), session:ForgeSessionDefaults.CreateSession(reviewed.Project), tileMap: SceneTileMap.Read(scene),
                depthSort: SceneDepthSort.Read(scene), ambientLight: SceneLighting2D.Ambient(scene), materials: reviewed.Project.Materials, deferBehaviourSignals: matchingBridge);
            var before = runtime.CaptureSnapshot().SingleOrDefault(e => e.Id == request.EntityId)?.Transform;
            if (before is null) return new(CSharpTrialStatus.Rejected);
            var sessionBefore = runtime.SessionState.Inspect();
            // The child alone loads and constructs the explicitly selected type. User code is trusted
            // for this run and may execute module initializers; no other script binding is authorized.
            using var stream = new MemoryStream(bytes, writable: false);
            var assembly = AssemblyLoadContext.Default.LoadFromStream(stream);
            var type = assembly.GetType(request.TypeName, throwOnError: true, ignoreCase: false)!;
            if (!type.IsPublic || type.IsAbstract || type.ContainsGenericParameters || !typeof(GameBehaviour).IsAssignableFrom(type) ||
                type.GetConstructor(Type.EmptyTypes) is null) return new(CSharpTrialStatus.Rejected);
            var behaviour = (GameBehaviour)Activator.CreateInstance(type)!;
            Guid binding = authored is { } exact && exact.ClassName == request.TypeName
                ? runtime.AttachBoundCSharpBehaviour(request.EntityId, behaviour, exact)
                : runtime.AttachTrustedBehaviour(request.EntityId, behaviour);
            runtime.CompleteBehaviourAttachment();
            uint steps = 0;
            for (int frame = 0; frame < FixedFrames && !runtime.GameEnded && runtime.PendingScene is null; frame++)
                steps += runtime.Update(1.0 / 60).StepsExecuted;
            var entry = runtime.InspectBehaviours().SingleOrDefault(item => item.BindingId == binding);
            var diagnostics = runtime.DrainBehaviourDiagnostics().Where(item => item.BindingId == binding)
                .Take(32).Select(item => Bounded(item.Callback + ": " + item.Message)).ToArray();
            var after = runtime.CaptureSnapshot().SingleOrDefault(e => e.Id == request.EntityId)?.Transform;
            bool faulted = entry is null || entry.Faulted || diagnostics.Length != 0;
            return new(faulted ? CSharpTrialStatus.Faulted : steps < FixedFrames || entry?.Started != true ? CSharpTrialStatus.StoppedEarly : CSharpTrialStatus.Success, steps, entry?.Started == true,
                faulted, before, after, sessionBefore, runtime.SessionState.Inspect(), diagnostics);
        }
        catch (Exception error) { return new(CSharpTrialStatus.Failed, Error: Bounded(error.Message)); }
    }
}
