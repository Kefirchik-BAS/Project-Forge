using System.Security.Cryptography;
using System.Text.Json;

namespace ProjectForge.DistributionNotices;

internal static class Program
{
    private const string NoticeDirectory = "ThirdPartyNotices";
    private const string RuntimePack = "runtimepack.Microsoft.NETCore.App.Runtime.win-x64";
    private static readonly string[] AvaloniaPackages =
    [
        "Avalonia", "Avalonia.Desktop", "Avalonia.FreeDesktop", "Avalonia.FreeDesktop.AtSpi",
        "Avalonia.HarfBuzz", "Avalonia.Native", "Avalonia.Remote.Protocol", "Avalonia.Skia",
        "Avalonia.Themes.Fluent", "Avalonia.Win32", "Avalonia.X11"
    ];

    // Source-level notice bundle for the optional pinned bgfx diagnostic build.
    // Includes conditional headers and build provenance; it is not a binary link-map claim.
    private static readonly string[] RendererNoticeFiles =
    [
        "bgfx-bx-bimg-BSD-2-Clause.txt", "bgfx-cmake-CC0.txt", "bgfx-directx-headers-MIT.txt",
        "bgfx-khronos-header-notices.txt", "bgfx-renderdoc-header-MIT.txt", "bimg-astc-encoder-Apache-2.0.txt",
        "bimg-astc-header-notice.txt", "bimg-miniz-MIT.txt", "bx-dirent-header-notice.txt",
        "bx-dtoa-MIT.txt", "dirent-MIT.txt", "khronos-Apache-2.0.txt", "khronos-MIT.txt", "SOURCE-REVIEW.md"
    ];

    private sealed record Notice(string File, string Sha256);
    private sealed record PackageNotices(string Package, string Version, Notice[] Notices);

    /// <summary>Collect notices from the exact published Windows dependency closure; never fetch or infer a license.</summary>
    public static int Main(string[] args)
    {
        if (args is ["--self-test"])
        {
            SelfTest();
            return 0;
        }
        if (args.Length is not (3 or 4))
        {
            Console.Error.WriteLine("Usage: DistributionNotices <publish-directory> <project.assets.json> <reviewed-license-directory> [renderer-license-directory]");
            return 2;
        }
        try
        {
            Stage(Path.GetFullPath(args[0]), Path.GetFullPath(args[1]), Path.GetFullPath(args[2]),
                args.Length == 4 ? Path.GetFullPath(args[3]) : null);
            return 0;
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or JsonException or InvalidOperationException or ArgumentException)
        {
            Console.Error.WriteLine("Runtime notice packaging failed: " + error.Message);
            return 1;
        }
    }

    /// <summary>Exercise exact-version admission, missing notices, shared files, hashes and atomic failure.</summary>
    private static void SelfTest()
    {
        string root = Path.Combine(Path.GetTempPath(), "forge-notices-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            string publish = Path.Combine(root, "Publish");
            string cache = Path.Combine(root, "Cache");
            string reviewed = Path.Combine(root, "Reviewed");
            Directory.CreateDirectory(publish);
            Directory.CreateDirectory(reviewed);
            string assets = Path.Combine(root, "assets.json");
            File.WriteAllText(assets, JsonSerializer.Serialize(new { packageFolders = new Dictionary<string, object> { [cache] = new object() } }));
            string runtimePath = Path.Combine(cache, "microsoft.netcore.app.runtime.win-x64", "10.0.16");
            Directory.CreateDirectory(runtimePath);
            File.WriteAllText(Path.Combine(runtimePath, "LICENSE.TXT"), "runtime fixture license");
            File.WriteAllText(Path.Combine(runtimePath, "THIRD-PARTY-NOTICES.TXT"), "runtime fixture notices");
            File.WriteAllText(Path.Combine(reviewed, "avalonia-12.2.2.txt"), "shared fixture notice");
            var libraries = new Dictionary<string, object>
            {
                ["ProjectForge.Editor/1.0.0"] = new { type = "project" },
                [$"{RuntimePack}/10.0.16"] = new { type = "runtimepack" },
                ["Avalonia/12.2.2"] = new { type = "package" },
                ["Avalonia.Desktop/12.2.2"] = new { type = "package" }
            };
            void WriteDeps() => File.WriteAllText(Path.Combine(publish, "ProjectForge.Editor.deps.json"),
                JsonSerializer.Serialize(new { runtimeTarget = new { name = ".NETCoreApp,Version=v10.0/win-x64" }, libraries }));
            void Assert(bool condition, string message)
            {
                if (!condition) throw new InvalidOperationException(message);
            }
            void Reject(string expected)
            {
                WriteDeps();
                try { Stage(publish, assets, reviewed); throw new InvalidOperationException("Accepted invalid package inputs"); }
                catch (Exception error) when ((error is IOException or InvalidDataException) && error.Message.Contains(expected, StringComparison.Ordinal)) { }
                Assert(!Directory.Exists(Path.Combine(publish, NoticeDirectory)) &&
                    !Directory.EnumerateDirectories(publish).Any(), "Partial notice output survived rejection.");
            }
            libraries["Unknown/1.0.0"] = new { type = "package" };
            Reject("Unreviewed package");
            libraries.Remove("Unknown/1.0.0");
            libraries.Remove("Avalonia/12.2.2");
            libraries["Avalonia/99.0.0"] = new { type = "package" };
            Reject("Unreviewed package");
            libraries.Remove("Avalonia/99.0.0");
            libraries["Avalonia/12.2.2"] = new { type = "package" };
            File.Delete(Path.Combine(runtimePath, "THIRD-PARTY-NOTICES.TXT"));
            Reject("Missing or invalid notice");
            File.WriteAllText(Path.Combine(runtimePath, "THIRD-PARTY-NOTICES.TXT"), "runtime fixture notices");
            WriteDeps();
            Stage(publish, assets, reviewed);
            var final = Path.Combine(publish, NoticeDirectory);
            using var index = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(final, "index.json")));
            Assert(index.RootElement.GetProperty("Packages").GetArrayLength() == 3 &&
                Directory.GetFiles(final, "*", SearchOption.AllDirectories).Length == 4, "Incorrect coverage or duplicate notice.");
            foreach (var package in index.RootElement.GetProperty("Packages").EnumerateArray())
                foreach (var notice in package.GetProperty("Notices").EnumerateArray())
                {
                    var path = Path.Combine(final, notice.GetProperty("File").GetString()!);
                    var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();
                    Assert(hash == notice.GetProperty("Sha256").GetString(), "Incorrect index hash.");
                }
            try { Stage(publish, assets, reviewed); throw new InvalidOperationException("Replaced existing notices."); }
            catch (IOException error) when (error.Message.Contains("already exists", StringComparison.Ordinal)) { }
            Assert(File.ReadAllText(Path.Combine(final, "Reviewed", "avalonia-12.2.2.txt")) == "shared fixture notice",
                "Existing notice changed.");
            Assert(index.RootElement.GetProperty("RendererNotices").GetArrayLength() == 0,
                "Optional renderer notices leaked into ordinary package.");
            string renderer = Path.Combine(root, "RendererFixture");
            string rendererPublish = Path.Combine(root, "RendererPublish");
            Directory.CreateDirectory(renderer);
            Directory.CreateDirectory(rendererPublish);
            File.Copy(Path.Combine(publish,"ProjectForge.Editor.deps.json"),Path.Combine(rendererPublish,"ProjectForge.Editor.deps.json"));
            foreach(string file in RendererNoticeFiles.SkipLast(1))
                File.WriteAllText(Path.Combine(renderer,file),"renderer fixture");
            try { Stage(rendererPublish, assets, reviewed, renderer); throw new InvalidOperationException("Accepted incomplete renderer bundle."); }
            catch (InvalidDataException error) when (error.Message.Contains("Missing or invalid notice",StringComparison.Ordinal)) { }
            Assert(!Directory.EnumerateDirectories(rendererPublish).Any(),"Partial renderer notice output survived rejection.");
            File.WriteAllText(Path.Combine(renderer,RendererNoticeFiles[^1]),"renderer fixture provenance");
            Stage(rendererPublish, assets, reviewed, renderer);
            using var rendererIndex=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(rendererPublish,NoticeDirectory,"index.json")));
            Assert(rendererIndex.RootElement.GetProperty("RendererNotices").GetArrayLength()==RendererNoticeFiles.Length,
                "Incomplete renderer notice index.");
            Console.WriteLine("Distribution notices self-test passed.");
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>Map the actual deps.json packages; a new name or reviewed version change must be explicitly audited.</summary>
    private static (string[] Files, string? ReviewedFile) Resolve(string name, string version, string kind)
    {
        if (kind == "runtimepack")
        {
            if (name != RuntimePack || !Version.TryParse(version, out var runtime) ||
                runtime.Major != 10 || runtime.Minor != 0 || runtime.Build < 0 || runtime.Revision != -1)
                throw new InvalidDataException($"Unreviewed runtime pack: {name}/{version}");
            // .NET servicing releases ship their exact runtime LICENSE and cumulative notices in the restored pack.
            return (["LICENSE.TXT", "THIRD-PARTY-NOTICES.TXT"], null);
        }
        if (kind != "package") throw new InvalidDataException($"Unknown runtime dependency type: {kind}");
        if (AvaloniaPackages.Contains(name, StringComparer.Ordinal) && version == "12.2.2")
            return ([], "avalonia-12.2.2.txt");
        return (name, version) switch
        {
            ("Avalonia.Angle.Windows.Natives", "2.1.27548.20260419") => (["LICENSE"], null),
            ("HarfBuzzSharp", "8.3.1.3") => (["LICENSE.txt"], null),
            ("HarfBuzzSharp.NativeAssets.Win32", "8.3.1.3") => (["LICENSE.txt", "THIRD-PARTY-NOTICES.txt"], null),
            ("SkiaSharp", "3.119.4") => (["LICENSE.txt"], null),
            ("SkiaSharp.NativeAssets.Win32", "3.119.4") => (["LICENSE.txt", "THIRD-PARTY-NOTICES.txt"], null),
            ("MicroCom.Runtime", "0.11.7") => ([], "microcom-0.11.7.txt"),
            ("Tmds.DBus.Protocol", "0.94.1") => ([], "tmds-dbus-0.94.1.txt"),
            _ => throw new InvalidDataException($"Unreviewed package: {name}/{version}")
        };
    }

    /// <summary>Locate the exact restored package, respecting the ordered NuGet package folders.</summary>
    private static string PackageFolder(string[] folders, string name, string version)
    {
        string id = (name == RuntimePack ? name["runtimepack.".Length..] : name).ToLowerInvariant();
        foreach (var root in folders)
        {
            var candidate = Path.Combine(root, id, version);
            if (Directory.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException($"Restored package directory missing: {id}/{version}");
    }

    /// <summary>Copy a complete notice verbatim; record its actual output bytes and refuse empty or oversized files.</summary>
    private static Notice Copy(string source, string staging, string relative)
    {
        var input = new FileInfo(source);
        if (!input.Exists || input.Length is <= 0 or > 4 * 1024 * 1024)
            throw new InvalidDataException($"Missing or invalid notice: {source}");
        var target = Path.Combine(staging, relative);
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        File.Copy(input.FullName, target);
        using var stream = File.OpenRead(target);
        return new Notice(relative.Replace('\\', '/'), Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant());
    }

    /// <summary>Publish only a complete index and all its notices, leaving an existing output untouched on errors.</summary>
    private static void Stage(string publish, string assetsPath, string reviewedPath, string? rendererPath = null)
    {
        using var deps = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(publish, "ProjectForge.Editor.deps.json")));
        using var assets = JsonDocument.Parse(File.ReadAllBytes(assetsPath));
        if (deps.RootElement.GetProperty("runtimeTarget").GetProperty("name").GetString() != ".NETCoreApp,Version=v10.0/win-x64")
            throw new InvalidDataException("Expected self-contained .NET 10 win-x64 publish.");
        string[] folders = assets.RootElement.GetProperty("packageFolders").EnumerateObject()
            .Select(f => f.Name).ToArray();
        if (folders.Length == 0 || folders.Any(f => !Path.IsPathFullyQualified(f)))
            throw new InvalidDataException("Invalid restored NuGet package folders.");
        string final = Path.Combine(publish, NoticeDirectory);
        if (Directory.Exists(final) || File.Exists(final))
            throw new IOException("Notice directory already exists. Use a clean publish directory.");
        string staging = Path.Combine(publish, ".forge-notices-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            var list = new List<PackageNotices>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var shared = new Dictionary<string, Notice>(StringComparer.Ordinal);
            foreach (var entry in deps.RootElement.GetProperty("libraries").EnumerateObject().OrderBy(e => e.Name, StringComparer.Ordinal))
            {
                string kind = entry.Value.GetProperty("type").GetString() ?? "";
                if (kind == "project") continue;
                string[] parts = entry.Name.Split('/');
                if (parts.Length != 2 || !seen.Add(parts[0]))
                    throw new InvalidDataException($"Ambiguous published dependency: {entry.Name}");
                var (name, version) = (parts[0], parts[1]);
                var (files, reviewedFile) = Resolve(name, version, kind);
                if (reviewedFile != null)
                {
                    if (!shared.TryGetValue(reviewedFile, out var item))
                    {
                        item = Copy(Path.Combine(reviewedPath, reviewedFile), staging, "Reviewed/" + reviewedFile);
                        shared.Add(reviewedFile, item);
                    }
                    list.Add(new PackageNotices(name, version, [item]));
                }
                else
                {
                    var folder = PackageFolder(folders, name, version);
                    list.Add(new PackageNotices(name, version, files.Select(file =>
                        Copy(Path.Combine(folder, file), staging, name + "/" + version + "/" + file)).ToArray()));
                }
            }
            if (!list.Any(p => p.Package == RuntimePack))
                throw new InvalidDataException("Self-contained .NET runtime pack missing.");
            Notice[] rendererNotices = rendererPath == null ? [] : RendererNoticeFiles.Select(file =>
                Copy(Path.Combine(rendererPath, file), staging, "Renderer/" + file)).ToArray();
            var index = new { SchemaVersion = 1, Packages = list, RendererNotices = rendererNotices };
            File.WriteAllText(Path.Combine(staging, "index.json"), JsonSerializer.Serialize(index,
                new JsonSerializerOptions { WriteIndented = true }));
            Directory.Move(staging, final);
            Console.WriteLine($"Packaged third-party notices for {list.Count} runtime packages.");
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }
}
