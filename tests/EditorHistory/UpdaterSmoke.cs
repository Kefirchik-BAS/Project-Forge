using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ProjectForge.Editor;

/// <summary>Exercise the shipping update transaction through a deterministic HTTP transport, without network or executing downloads.</summary>
internal static class UpdaterSmoke
{
    private const string Asset = "Project-Forge-win-x64.zip";
    private const string Repo = "Kefirchik-BAS/Project-Forge";
    private static readonly string[] PackageFiles =
    [
        "Project Forge.exe", "Editor/ProjectForge.Editor.exe", "Editor/ProjectForge.Editor.dll",
        "Editor/ProjectForge.Editor.runtimeconfig.json", "Editor/ProjectForge.Editor.deps.json",
        "Editor/coreclr.dll", "Editor/hostfxr.dll", "Editor/hostpolicy.dll", "Editor/forge_audio.dll", "Engine/forge_abi.dll", "Engine/runtime-files.txt", "forge-build.txt",
        "Editor/Avalonia.Base.dll", "Editor/ThirdPartyNotices/index.json"
    ];

    /// <summary>Produce two concrete differently versioned archives, including enough data to stream several chunks.</summary>
    private static byte[] Archive(int version, string? omitted = null, bool traversal = false, string? empty = null,
        string? extraManifestLine = null, string? omittedManifestLine = null)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, true))
        {
            foreach (var name in PackageFiles.Where(name => name != omitted))
            {
                using var writer = new StreamWriter(zip.CreateEntry(name).Open());
                if (name == empty) continue;
                if (name == "Engine/runtime-files.txt")
                {
                    foreach (string entry in PackageFiles.Where(f => f.StartsWith("Editor/", StringComparison.Ordinal))
                        .Select(f => f["Editor/".Length..]).Where(f => f != omittedManifestLine))
                        writer.WriteLine(entry.Replace('/', '\\'));
                    if (extraManifestLine is not null) writer.WriteLine(extraManifestLine);
                }
                else writer.Write(version);
            }
            using (var payload = zip.CreateEntry("Editor/fixture.bin", CompressionLevel.NoCompression).Open())
                payload.Write(new byte[190000]);
            if (traversal) zip.CreateEntry("../escaped-update.txt");
        }
        return buffer.ToArray();
    }

    /// <summary>Serve only the two exact GitHub endpoints that production is allowed to request.</summary>
    private sealed class ReleaseHandler(int version, byte[] archive, long? size = null, string? digest = null,
        string? tag = null, bool unavailable = false) : HttpMessageHandler
    {
        public int Downloads { get; private set; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var uri = request.RequestUri?.AbsoluteUri;
            if (request.Method != HttpMethod.Get) throw new Exception("Unexpected updater HTTP method");
            if (uri == $"https://api.github.com/repos/{Repo}/releases/latest")
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(JsonSerializer.Serialize(new
                    {
                        tag_name = tag ?? $"forge-win-{version}",
                        assets = new[] { new { name = Asset, size = size ?? archive.LongLength,
                            digest = digest ?? ("sha256:" + Convert.ToHexString(SHA256.HashData(archive))) } }
                    }), Encoding.UTF8, "application/json")
                });
            if (uri != $"https://github.com/{Repo}/releases/download/forge-win-{version}/{Asset}")
                throw new Exception("Unexpected updater URL");
            Downloads++;
            return Task.FromResult(new HttpResponseMessage(unavailable ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(archive)
            });
        }
    }

    private sealed class InlineProgress(Action<ForgeUpdateProgress> report) : IProgress<ForgeUpdateProgress>
    {
        public void Report(ForgeUpdateProgress value) => report(value);
    }

    /// <summary>Two successive installs, repeat, downgrade, damaged package recovery and atomic rejection preserve the original installation.</summary>
    public static async Task RunAsync()
    {
        var probe = new ReleaseHandler(149, Archive(149));
        using (var client = new HttpClient(probe))
            if ((await ForgeUpdater.ReadReleaseAsync(client)).Version != 149 || probe.Downloads != 0)
                throw new Exception("Startup should read metadata only");
        string root = Path.Combine(Path.GetTempPath(), "forge-update-" + Guid.NewGuid().ToString("N"), "Исходная сборка");
        Directory.CreateDirectory(root);
        try
        {
            File.WriteAllText(Path.Combine(root, "Project Forge.exe"), "original launcher");
            File.WriteAllText(Path.Combine(root, "forge-build.txt"), "76");
            File.WriteAllText(Path.Combine(root, "project-preserve.txt"), "user work");
            string updates = Path.Combine(root, "Updates");
            string pointer = Path.Combine(updates, "active.txt");
            string? Active() => File.Exists(pointer) ? File.ReadAllText(pointer) : null;
            string[] Versions() => Directory.Exists(updates) ? Directory.GetDirectories(updates).OrderBy(x => x).ToArray() : [];
            void Clean(string? before, string[] versions)
            {
                if (Active() != before || !Versions().SequenceEqual(versions)
                    || Directory.Exists(updates) && Directory.GetFiles(updates).Any(f => Path.GetExtension(f) is ".zip" or ".tmp"))
                    throw new Exception("Failed update modified the active release or left staging files");
            }

            async Task<ForgeUpdateProgress[]> Install(string source, ReleaseHandler handler)
            {
                var old = Active();
                var stages = new List<ForgeUpdateProgress>();
                using var client = new HttpClient(handler);
                await ForgeUpdater.InstallFromReleaseAsync(source, client, new InlineProgress(progress =>
                {
                    // Nothing may change until verification/extraction and atomic selection have finished.
                    if (progress.Stage is not ForgeUpdateStage.Ready && Active() != old)
                        throw new Exception("Update pointer changed before verification");
                    stages.Add(progress);
                }));
                return stages.ToArray();
            }

            async Task Reject(ReleaseHandler handler, string source)
            {
                string? old = Active();
                var versions = Versions();
                try
                {
                    await Install(source, handler);
                    throw new Exception("Invalid release accepted");
                }
                catch (Exception error) when (error is InvalidDataException or IOException or HttpRequestException) { }
                Clean(old, versions);
            }

            var first = new ReleaseHandler(77, Archive(77));
            var progress = await Install(root, first);
            string id77 = Active() ?? throw new Exception("No selected update");
            string package77 = Path.Combine(updates, id77);
            if (first.Downloads != 1 || !Guid.TryParseExact(id77, "N", out _) ||
                progress.Length < 4 || progress[0].Stage != ForgeUpdateStage.Downloading ||
                progress[^2].Stage != ForgeUpdateStage.Verifying || progress[^1] != new ForgeUpdateProgress(ForgeUpdateStage.Ready, 77)
                || File.ReadAllText(Path.Combine(package77, "forge-build.txt")) != "77" ||
                File.ReadAllText(Path.Combine(package77, "Editor", "ProjectForge.Editor.exe")) != "77" ||
                ForgeUpdater.ResolveRoot(package77) != root)
                throw new Exception("First update did not become the complete active installation");

            var repeat = new ReleaseHandler(77, Archive(77));
            var versions77 = Versions();
            if ((await Install(root, repeat)).Single() != new ForgeUpdateProgress(ForgeUpdateStage.Ready, 77)
                || repeat.Downloads != 0) throw new Exception("Pending build redownload");
            Clean(id77, versions77);

            var same = new ReleaseHandler(77, Archive(77));
            if ((await Install(package77, same)).Single() != new ForgeUpdateProgress(ForgeUpdateStage.Current, 77)
                || same.Downloads != 0) throw new Exception("Current build redownload");
            Clean(id77, versions77);

            var downgrade = new ReleaseHandler(76, Archive(76));
            if ((await Install(package77, downgrade)).Single() != new ForgeUpdateProgress(ForgeUpdateStage.Current, 77)
                || downgrade.Downloads != 0) throw new Exception("Downgrade accepted");
            Clean(id77, versions77);

            var second = new ReleaseHandler(78, Archive(78));
            if ((await Install(package77, second)).Last() != new ForgeUpdateProgress(ForgeUpdateStage.Ready, 78)
                || second.Downloads != 1) throw new Exception("Second update failed");
            string id78 = Active() ?? throw new Exception("No second update");
            string package78 = Path.Combine(updates, id78);
            if (id77 == id78 || Versions().Length != 2 || !Directory.Exists(package77) ||
                File.ReadAllText(Path.Combine(package78, "forge-build.txt")) != "78")
                throw new Exception("Second update overwrote previous version");

            byte[] third = Archive(79);
            await Reject(new ReleaseHandler(79, third, digest: "sha256:" + new string('0', 64)), package78);
            await Reject(new ReleaseHandler(79, third, digest: "sha256:" + new string('x', 64)), package78);
            await Reject(new ReleaseHandler(79, third, size: third.LongLength + 1), package78);
            await Reject(new ReleaseHandler(79, third, size: third.LongLength - 1), package78);
            await Reject(new ReleaseHandler(79, Archive(80)), package78);
            await Reject(new ReleaseHandler(79, Archive(79, empty: "Editor/ProjectForge.Editor.dll")), package78);
            await Reject(new ReleaseHandler(79, Archive(79, omitted: "Editor/ProjectForge.Editor.runtimeconfig.json")), package78);
            await Reject(new ReleaseHandler(79, Archive(79, omitted: "Editor/coreclr.dll")), package78);
            await Reject(new ReleaseHandler(79, Archive(79, omitted: "Engine/forge_abi.dll")), package78);
            await Reject(new ReleaseHandler(79, Archive(79, omitted: "Editor/Avalonia.Base.dll")), package78);
            await Reject(new ReleaseHandler(79, Archive(79, empty: "Editor/ThirdPartyNotices/index.json")), package78);
            await Reject(new ReleaseHandler(79, Archive(79, extraManifestLine: "thirdpartynotices/index.json")), package78);
            await Reject(new ReleaseHandler(79, Archive(79, extraManifestLine: "../forge-build.txt")), package78);
            await Reject(new ReleaseHandler(79, Archive(79, omittedManifestLine: "hostfxr.dll")), package78);
            await Reject(new ReleaseHandler(79, Archive(79, traversal: true)), package78);
            await Reject(new ReleaseHandler(79, third, tag: "forge-win-079"), package78);
            await Reject(new ReleaseHandler(79, third, unavailable: true), package78);
            if (File.Exists(Path.Combine(updates, "escaped-update.txt")))
                throw new Exception("Archive escaped staging");

            // A user may accidentally remove a staged version's marker. Do not trap the updater on that pointer.
            File.Delete(Path.Combine(package78, "forge-build.txt"));
            var repair = new ReleaseHandler(78, Archive(78));
            if ((await Install(package77, repair)).Last() != new ForgeUpdateProgress(ForgeUpdateStage.Ready, 78)
                || repair.Downloads != 1 || Active() == id78 || Versions().Length != 3)
                throw new Exception("Incomplete staged version prevented reinstall");
            string repaired = Active()!;
            File.Delete(Path.Combine(updates, repaired, "Editor", "ProjectForge.Editor.dll"));
            var repairFiles = new ReleaseHandler(78, Archive(78));
            if ((await Install(package77, repairFiles)).Last() != new ForgeUpdateProgress(ForgeUpdateStage.Ready, 78)
                || repairFiles.Downloads != 1 || Active() == repaired || Versions().Length != 4)
                throw new Exception("Missing mandatory file prevented reinstall");
            // Missing transitive published dependencies were previously mistaken for a ready update.
            string repairedAgain = Active()!;
            File.Delete(Path.Combine(updates, repairedAgain, "Editor", "Avalonia.Base.dll"));
            var repairDependency = new ReleaseHandler(78, Archive(78));
            if ((await Install(package77, repairDependency)).Last() != new ForgeUpdateProgress(ForgeUpdateStage.Ready, 78)
                || repairDependency.Downloads != 1 || Active() == repairedAgain || Versions().Length != 5)
                throw new Exception("Missing published runtime dependency prevented reinstall");
            string repairedClosure = Active()!;
            File.AppendAllText(Path.Combine(updates, repairedClosure, "Engine", "runtime-files.txt"), "../forge-build.txt\n");
            var repairManifest = new ReleaseHandler(78, Archive(78));
            if ((await Install(package77, repairManifest)).Last() != new ForgeUpdateProgress(ForgeUpdateStage.Ready, 78)
                || repairManifest.Downloads != 1 || Active() == repairedClosure || Versions().Length != 6)
                throw new Exception("Invalid installed runtime manifest prevented reinstall");
            if (File.ReadAllText(Path.Combine(root, "Project Forge.exe")) != "original launcher"
                || File.ReadAllText(Path.Combine(root, "forge-build.txt")) != "76"
                || File.ReadAllText(Path.Combine(root, "project-preserve.txt")) != "user work")
                throw new Exception("Update changed the original installation or user project");
            Clean(Active(), Versions());
            Console.WriteLine("Updater: successive installs, rollback files, digest, size, malformed ZIP, runtime closure and recovery PASS");
        }
        finally { Directory.Delete(Directory.GetParent(root)!.FullName, true); }
    }
}
