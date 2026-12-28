using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Globalization;
using System.Text;

namespace ProjectForge.Editor;

/// <summary>Transport-independent progress for the editor and portable installation tests.</summary>
internal enum ForgeUpdateStage { Current, Downloading, Verifying, Ready }
internal readonly record struct ForgeUpdateProgress(ForgeUpdateStage Stage, int Version, int Percent = 0);

/// <summary>Download the public Windows release to a fresh directory, then atomically select it.</summary>
internal static class ForgeUpdater
{
    private const string Repo = "Kefirchik-BAS/Project-Forge";
    private const string Asset = "Project-Forge-win-x64.zip";
    private static readonly string[] RequiredFiles =
    [
        "Project Forge.exe", "Editor/ProjectForge.Editor.exe", "Editor/ProjectForge.Editor.dll",
        "Editor/ProjectForge.Editor.runtimeconfig.json", "Editor/ProjectForge.Editor.deps.json",
        "Editor/coreclr.dll", "Editor/hostfxr.dll", "Editor/hostpolicy.dll", "Editor/forge_audio.dll", "Engine/forge_abi.dll", "Engine/runtime-files.txt", "forge-build.txt"
    ];
    private static readonly DirectoryInfo Package = new DirectoryInfo(AppContext.BaseDirectory).Parent!;
    internal static bool Available => OperatingSystem.IsWindows() && File.Exists(Path.Combine(Package.FullName, "forge-build.txt"))
        && File.Exists(Path.Combine(Package.FullName, "Project Forge.exe"));

    /// <summary>Resolve the original portable installation even after several updates.</summary>
    internal static string ResolveRoot(string packagePath)
    {
        var package = new DirectoryInfo(packagePath);
        if (package.Parent is { Name: "Updates", Parent: { } root } && IsVersionId(package.Name)
            && File.Exists(Path.Combine(root.FullName, "Project Forge.exe")))
            return root.FullName;
        return package.FullName;
    }

    /// <summary>Use the same canonical lowercase directory identifier as the native launcher.</summary>
    private static bool IsVersionId(string id) =>
        id.Length == 32 && id.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private const int RuntimeManifestLimit = 2 * 1024 * 1024;
    private const int RuntimeEntryLimit = 4096;

    /// <summary>Check a regular, nonempty package file without following nested redirects.</summary>
    private static string ResolvePackageFile(string root, string relative)
    {
        if ((File.GetAttributes(root) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new InvalidDataException("Invalid package directory.");
        string path = root;
        var parts = relative.Replace('\\', '/').Split('/');
        for (int i = 0; i < parts.Length; i++)
        {
            string part = parts[i];
            // Apply the Windows path rules even on the portable contract-test host.
            if (part is "" or "." or ".." || part.TrimEnd(' ', '.') != part ||
                part.Any(c => c < 32 || "<>:\"|?*".Contains(c)))
                throw new InvalidDataException("Invalid package path.");
            path = Path.Combine(path, part);
            var expected = i + 1 == parts.Length ? (FileAttributes)0 : FileAttributes.Directory;
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != expected)
                throw new InvalidDataException("Invalid package file.");
        }
        if (new FileInfo(path).Length <= 0) throw new InvalidDataException("Empty package file.");
        return path;
    }

    /// <summary>Validate the published runtime closure for extraction and pending-version recovery.
    /// A locally damaged package can be repaired, but these presence checks are not a digest of its installed bytes.</summary>
    private static bool IsComplete(string packagePath)
    {
        try
        {
            foreach (string required in RequiredFiles) ResolvePackageFile(packagePath, required);
            string manifest = ResolvePackageFile(packagePath, "Engine/runtime-files.txt");
            using var stream = File.OpenRead(manifest);
            if (stream.Length is <= 0 or > RuntimeManifestLimit) return false;
            var bytes = new byte[checked((int)stream.Length)];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) return false;
            string contents = new UTF8Encoding(false, true).GetString(bytes);
            if (contents.StartsWith('\uFEFF')) contents = contents[1..];
            using var reader = new StringReader(contents);
            var entries = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (reader.ReadLine() is { } line)
            {
                string entry = line.Replace('\\', '/');
                if (entries.Count >= RuntimeEntryLimit || !entries.Add(entry)) return false;
                ResolvePackageFile(packagePath, "Editor/" + entry);
            }
            // A corrupted or incomplete list cannot omit the baseline managed files.
            return RequiredFiles.Where(path => path.StartsWith("Editor/", StringComparison.Ordinal))
                .All(path => entries.Contains(path["Editor/".Length..]));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        {
            return false;
        }
    }

    /// <summary>A partially removed version is not a valid pending installation.</summary>
    private static bool TryReadVersion(string packagePath, out int version)
    {
        version = 0;
        var marker = Path.Combine(packagePath, "forge-build.txt");
        return File.Exists(marker) &&
            int.TryParse(File.ReadAllText(marker).Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out version)
            && version > 0;
    }

    /// <summary>Accept only numbered releases and the fixed repository asset with its GitHub digest.</summary>
    internal static async Task InstallAsync(IProgress<ForgeUpdateProgress> progress)
    {
        if (!Available) throw new InvalidOperationException();
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5), MaxResponseContentBufferSize = 1024 * 1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ProjectForge-Editor/1.0");
        await InstallFromReleaseAsync(Package.FullName, client, progress);
    }

    /// <summary>Read the running package marker without preventing startup on a damaged installation.</summary>
    internal static int? RunningBuild()
    {
        try { return TryReadVersion(Package.FullName, out int build) ? build : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Query metadata only. Startup never downloads or activates a package.</summary>
    internal static async Task<int> LatestAsync()
    {
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10), MaxResponseContentBufferSize = 1024 * 1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ProjectForge-Editor/1.0");
        return (await ReadReleaseAsync(client)).Version;
    }

    /// <summary>Validate the same tag and Windows asset for both checking and installation.</summary>
    internal static async Task<(int Version, string Tag, long Size, string Digest)> ReadReleaseAsync(HttpClient client)
    {
        using var release = JsonDocument.Parse(await client.GetByteArrayAsync($"https://api.github.com/repos/{Repo}/releases/latest"));
        var data = release.RootElement;
        string tag = data.GetProperty("tag_name").GetString()!;
        const string prefix = "forge-win-";
        if (!tag.StartsWith(prefix, StringComparison.Ordinal) || !int.TryParse(tag[prefix.Length..], NumberStyles.None, CultureInfo.InvariantCulture, out int version)
            || version <= 0 || tag != prefix + version.ToString(CultureInfo.InvariantCulture)) throw new InvalidDataException();
        var asset = data.GetProperty("assets").EnumerateArray().Single(a => a.GetProperty("name").GetString() == Asset);
        long size = asset.GetProperty("size").GetInt64();
        string digest = asset.GetProperty("digest").GetString()!;
        if (size is < 1 or > 536870912 || digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal)
            || !digest[7..].All(Uri.IsHexDigit))
            throw new InvalidDataException();
        return (version, tag, size, digest);
    }

    /// <summary>Install from the fixed repository; the supplied HTTP transport enables deterministic offline tests.</summary>
    internal static async Task InstallFromReleaseAsync(string runningPackage, HttpClient client, IProgress<ForgeUpdateProgress> progress)
    {
        if (!TryReadVersion(runningPackage, out int current)) throw new InvalidDataException("forge-build.txt");
        string updates = Path.Combine(ResolveRoot(runningPackage), "Updates");
        var (version, tag, size, digest) = await ReadReleaseAsync(client);
        if (version <= current)
        {
            progress.Report(new(ForgeUpdateStage.Current, current));
            return;
        }
        Directory.CreateDirectory(updates);
        if ((File.GetAttributes(updates) & FileAttributes.ReparsePoint) != 0) throw new IOException();
        using var gate = new FileStream(Path.Combine(updates, "install.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        string pointer = Path.Combine(updates, "active.txt");
        if (File.Exists(pointer))
        {
            var selected = File.ReadAllText(pointer).Trim();
            if (IsVersionId(selected) && IsComplete(Path.Combine(updates, selected))
                && TryReadVersion(Path.Combine(updates, selected), out int pending) && pending >= version)
            {
                progress.Report(new(ForgeUpdateStage.Ready, pending));
                return;
            }
        }
        string id = Guid.NewGuid().ToString("N");
        string target = Path.Combine(updates, id);
        string archive = target + ".zip";
        bool committed = false;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(10));
            using var response = await client.GetAsync($"https://github.com/{Repo}/releases/download/{tag}/{Asset}",
                HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            response.EnsureSuccessStatusCode();
            await using var source = await response.Content.ReadAsStreamAsync(timeout.Token);
            await using (var file = new FileStream(archive, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                var buffer = new byte[81920];
                int last = -1;
                while (true)
                {
                    int count = await source.ReadAsync(buffer, timeout.Token);
                    if (count == 0) break;
                    if (file.Position + count > size) throw new InvalidDataException();
                    await file.WriteAsync(buffer.AsMemory(0, count), timeout.Token);
                    int percent = (int)(file.Position * 100 / size);
                    if (last != percent) progress.Report(new(ForgeUpdateStage.Downloading, version, percent));
                    last = percent;
                }
                progress.Report(new(ForgeUpdateStage.Verifying, version));
                file.Position = 0;
                if (file.Length != size || !Convert.ToHexString(SHA256.HashData(file)).Equals(digest[7..], StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                file.Position = 0;
                Extract(file, target, version);
            }
            File.WriteAllText(target + ".tmp", id);
            File.Move(target + ".tmp", pointer, true);
            committed = true;
            progress.Report(new(ForgeUpdateStage.Ready, version));
        }
        finally
        {
            File.Delete(archive);
            File.Delete(target + ".tmp");
            if (!committed && Directory.Exists(target)) Directory.Delete(target, true);
        }
    }

    /// <summary>Bound expansion and validate the editor, native runtime and version before activation.</summary>
    internal static void Extract(Stream stream, string target, int version)
    {
        using var zip = new ZipArchive(stream, ZipArchiveMode.Read, true);
        if (zip.Entries.Count > 10000 || zip.Entries.Sum(e => e.Length) > 2147483648L ||
            zip.Entries.Any(e => e.FullName.Contains(':'))) throw new InvalidDataException();
        zip.ExtractToDirectory(target, false);
        if (!IsComplete(target)) throw new InvalidDataException("Incomplete editor package.");
        if (File.ReadAllText(Path.Combine(target, "forge-build.txt")).Trim() != version.ToString(CultureInfo.InvariantCulture))
            throw new InvalidDataException();
    }
}
