using System.Diagnostics;
using System.Text;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

/// <summary>One immutable source buffer submitted for diagnostics, never loaded as an assembly.</summary>
internal sealed record CSharpSourceSnapshot(string Name, string Text);

internal enum CSharpCheckStatus { Success, CompilerError, SdkMissing, NoSources, InvalidSources, Cancelled, TimedOut, Unavailable }
internal sealed record CSharpCheckResult(CSharpCheckStatus Status, string Diagnostics = "", string SdkVersion = "", CSharpBehaviourCatalog? Behaviours = null, byte[]? TrialAssembly = null);

/// <summary>Explicit offline C# source validation with an installed .NET 10 SDK.
/// Direct csc invocation uses only framework/Forge references, no project, MSBuild targets,
/// analyzers, generators, NuGet, or user assembly loading. Output is temporary and discarded; a separate explicit trial preparation can retain bounded bytes in memory.</summary>
internal static class CSharpSourceCheck
{
    internal const int MaxSources = 64;
    internal const int MaxSourceBytes = 256 * 1024;
    internal const int MaxTotalBytes = 2 * 1024 * 1024;
    private const int MaxDiagnostics = 32 * 1024;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal sealed record Compiler(string Host, string Csc, string[] References, string Version);

    /// <summary>Use installed .NET 10 compiler/reference packs; never download or probe arbitrary PATH executables.</summary>
    internal static Compiler? FindCompiler(IEnumerable<string>? roots = null)
    {
        roots ??= new[]
        {
            Environment.GetEnvironmentVariable("DOTNET_ROOT") ?? "",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet"),
            "/usr/share/dotnet", "/usr/local/share/dotnet",
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".dotnet")
        };
        foreach (var root in roots.Where(r => !string.IsNullOrWhiteSpace(r) && Path.IsPathFullyQualified(r)).Distinct())
        {
            try
            {
                string host = Path.Combine(root, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet");
                if (!File.Exists(host)) continue;
                string[] Versions(string path) => Directory.Exists(path)
                    ? Directory.EnumerateDirectories(path).Where(p => Version.TryParse(Path.GetFileName(p), out var v) && v.Major == 10)
                        .OrderByDescending(p => Version.Parse(Path.GetFileName(p))).ToArray()
                    : [];
                var sdk = Versions(Path.Combine(root, "sdk")).FirstOrDefault(p => File.Exists(Path.Combine(p, "Roslyn", "bincore", "csc.dll")));
                var pack = Versions(Path.Combine(root, "packs", "Microsoft.NETCore.App.Ref"))
                    .Select(p => Path.Combine(p, "ref", "net10.0")).FirstOrDefault(p => File.Exists(Path.Combine(p, "System.Runtime.dll")));
                string forge = typeof(GameBehaviour).Assembly.Location;
                if (sdk is null || pack is null || !File.Exists(forge)) continue;
                string[] references = Directory.EnumerateFiles(pack, "*.dll").OrderBy(p => p, StringComparer.Ordinal).Append(forge).ToArray();
                if (references.Length is < 2 or > 512) continue;
                return new Compiler(host, Path.Combine(sdk, "Roslyn", "bincore", "csc.dll"), references, Path.GetFileName(sdk));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        return null;
    }

    /// <summary>Bound all inputs and reject path syntax and case-insensitive collisions.</summary>
    internal static bool ValidSources(IReadOnlyList<CSharpSourceSnapshot> sources)
    {
        if (sources.Count is < 1 or > MaxSources) return false;
        int total = 0;
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static bool Letter(char c) => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_';
        foreach (var source in sources)
        {
            if (source.Name.Length is < 4 or > 66 || !source.Name.EndsWith(".cs", StringComparison.Ordinal) ||
                !Letter(source.Name[0]) || source.Name[..^3].Any(c => !Letter(c) && c is not (>= '0' and <= '9')) ||
                !names.Add(source.Name)) return false;
            int bytes;
            try { bytes = Utf8.GetByteCount(source.Text); }
            catch (EncoderFallbackException) { return false; }
            if (bytes > MaxSourceBytes || (total += bytes) > MaxTotalBytes) return false;
        }
        return true;
    }

    /// <summary>Check a bounded snapshot in a generated temporary directory; discard the DLL even on success.</summary>
    internal static async Task<CSharpCheckResult> CheckAsync(IReadOnlyList<CSharpSourceSnapshot> sources, CancellationToken cancellationToken, bool prepareTrial = false)
    {
        if (sources.Count == 0) return new(CSharpCheckStatus.NoSources);
        if (!ValidSources(sources)) return new(CSharpCheckStatus.InvalidSources);
        if (cancellationToken.IsCancellationRequested) return new(CSharpCheckStatus.Cancelled);
        var compiler = FindCompiler();
        if (compiler is null) return new(CSharpCheckStatus.SdkMissing);
        string? temporary = null;
        Process? process = null;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(TimeSpan.FromSeconds(30));
        try
        {
            temporary = Directory.CreateTempSubdirectory("ProjectForge-CSharp-").FullName;
            string Quote(string value)
            {
                if (value.Contains('"') || value.Contains('\r') || value.Contains('\n') || value.Contains('\0'))
                    throw new IOException("Invalid compiler path.");
                return "\"" + value + "\"";
            }
            var arguments = new List<string>
            {
                "/nologo", "/nostdlib+", "/target:library", "/langversion:14.0", "/nullable:enable",
                "/utf8output", "/deterministic+", "/warn:4", Quote("/out:" + Path.Combine(temporary, "Check.dll"))
            };
            foreach (string reference in compiler.References) arguments.Add(Quote("/reference:" + reference));
            foreach (var source in sources.OrderBy(s => s.Name, StringComparer.Ordinal))
            {
                string path = Path.Combine(temporary, source.Name);
                await File.WriteAllTextAsync(path, source.Text, Utf8, limit.Token);
                arguments.Add(Quote(path));
            }
            string response = Path.Combine(temporary, "check.rsp");
            await File.WriteAllLinesAsync(response, arguments, Utf8, limit.Token);
            var info = new ProcessStartInfo(compiler.Host)
            {
                WorkingDirectory = temporary, UseShellExecute = false, CreateNoWindow = true,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8
            };
            info.ArgumentList.Add(compiler.Csc);
            info.ArgumentList.Add("/noconfig");
            info.ArgumentList.Add("@" + response);
            info.Environment["DOTNET_ROOT"] = Path.GetDirectoryName(compiler.Host)!;
            info.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
            info.Environment["DOTNET_NOLOGO"] = "1";
            info.Environment.Remove("DOTNET_STARTUP_HOOKS");
            info.Environment.Remove("DOTNET_ADDITIONAL_DEPS");
            info.Environment.Remove("DOTNET_SHARED_STORE");
            info.Environment["CORECLR_ENABLE_PROFILING"] = "0";
            process = Process.Start(info) ?? throw new IOException("Could not start C# compiler.");
            var stdout = ReadBoundedAsync(process.StandardOutput, limit.Token);
            var stderr = ReadBoundedAsync(process.StandardError, limit.Token);
            await process.WaitForExitAsync(limit.Token);
            string diagnostics = ((await stdout) + "\n" + (await stderr)).Trim()
                .Replace(temporary + Path.DirectorySeparatorChar, "", StringComparison.Ordinal);
            if (diagnostics.Length > MaxDiagnostics) diagnostics = diagnostics[..MaxDiagnostics] + "\n…";
            if (process.ExitCode != 0) return new(CSharpCheckStatus.CompilerError, diagnostics, compiler.Version);
            string assemblyPath = Path.Combine(temporary, "Check.dll");
            var behaviours = CSharpBehaviourCatalog.Read(assemblyPath, limit.Token);
            byte[]? trial = null;
            // Normal checks never retain output. The explicit trial path still does not load it.
            if (prepareTrial && behaviours.Complete && behaviours.Names.Length > 0)
            {
                using var stream = new FileStream(assemblyPath, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length is < 1 or > CSharpBehaviourTrial.MaxAssemblyBytes)
                    return new(CSharpCheckStatus.Unavailable, diagnostics, compiler.Version);
                trial = new byte[checked((int)stream.Length)];
                await stream.ReadExactlyAsync(trial, limit.Token);
                if (stream.ReadByte() != -1) return new(CSharpCheckStatus.Unavailable, diagnostics, compiler.Version);
            }
            return new(CSharpCheckStatus.Success, diagnostics, compiler.Version, behaviours, trial);
        }
        catch (OperationCanceledException)
        {
            return new(cancellationToken.IsCancellationRequested ? CSharpCheckStatus.Cancelled : CSharpCheckStatus.TimedOut);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException or System.ComponentModel.Win32Exception)
        { return new(CSharpCheckStatus.Unavailable, e.Message); }
        finally
        {
            if (process is not null)
            {
                try { if (!process.HasExited) { process.Kill(entireProcessTree: true); process.WaitForExit(2000); } }
                catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception or NotSupportedException) { }
                process.Dispose();
            }
            try { if (temporary is not null && Directory.Exists(temporary)) Directory.Delete(temporary, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    /// <summary>Capture bounded compiler diagnostics while draining the stream to prevent deadlock.</summary>
    private static async Task<string> ReadBoundedAsync(StreamReader reader, CancellationToken token)
    {
        char[] buffer = new char[2048];
        var text = new StringBuilder();
        bool truncated = false;
        int count;
        while ((count = await reader.ReadAsync(buffer.AsMemory(), token)) != 0)
        {
            int take = Math.Min(count, Math.Max(0, MaxDiagnostics - text.Length));
            if (take > 0) text.Append(buffer, 0, take);
            if (take < count) truncated = true;
        }
        return text + (truncated ? "\n…" : "");
    }
}
