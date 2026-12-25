using System.IO.Compression;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Updates are opt-in. The active process keeps its current files until the next launch.</summary>
    private async void OnUpdateForge(object? sender, RoutedEventArgs args)
    {
        if (!UpdateForge.IsEnabled) return;
        UpdateForge.IsEnabled = false;
        UpdateForgeStatus.IsVisible = true;
        UpdateForgeStatus.Text = EditorLocalization.Get("UpdateChecking");
        try
        {
            var progress = new Progress<string>(message => UpdateForgeStatus.Text = message);
            await Task.Run(() => ForgeUpdater.InstallAsync(progress));
        }
        catch (Exception error)
        {
            Log(error.ToString());
            UpdateForgeStatus.Text = EditorLocalization.Get("UpdateError");
        }
        finally { UpdateForge.IsEnabled = true; }
    }
}

/// <summary>Download the public Windows release to a fresh directory, then atomically select it.</summary>
internal static class ForgeUpdater
{
    private const string Repo = "Kefirchik-BAS/Project-Forge";
    private const string Asset = "Project-Forge-win-x64.zip";
    private static readonly DirectoryInfo Package = new DirectoryInfo(AppContext.BaseDirectory).Parent!;
    internal static bool Available => OperatingSystem.IsWindows() && File.Exists(Path.Combine(Package.FullName, "forge-build.txt"))
        && File.Exists(Path.Combine(Package.FullName, "Project Forge.exe"));

    /// <summary>Resolve the original portable installation even after several updates.</summary>
    private static string Root()
    {
        if (!Available) throw new InvalidOperationException();
        if (Package.Parent is { Name: "Updates", Parent: { } root } && Guid.TryParseExact(Package.Name, "N", out _)
            && File.Exists(Path.Combine(root.FullName, "Project Forge.exe")))
            return root.FullName;
        return Package.FullName;
    }

    /// <summary>Accept only numbered releases and the fixed repository asset with its GitHub digest.</summary>
    internal static async Task InstallAsync(IProgress<string> progress)
    {
        string updates = Path.Combine(Root(), "Updates");
        using var client = new HttpClient { Timeout = TimeSpan.FromMinutes(5), MaxResponseContentBufferSize = 1024 * 1024 };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("ProjectForge-Editor/1.0");
        using var release = JsonDocument.Parse(await client.GetByteArrayAsync($"https://api.github.com/repos/{Repo}/releases/latest"));
        var data = release.RootElement;
        string tag = data.GetProperty("tag_name").GetString()!;
        const string prefix = "forge-win-";
        if (!tag.StartsWith(prefix, StringComparison.Ordinal) || !int.TryParse(tag[prefix.Length..], out int version)
            || version <= 0 || tag != prefix + version) throw new InvalidDataException();
        int current = int.Parse(File.ReadAllText(Path.Combine(Package.FullName, "forge-build.txt")));
        if (version <= current)
        {
            progress.Report(EditorLocalization.Format("UpdateCurrent", (object)current));
            return;
        }
        var asset = data.GetProperty("assets").EnumerateArray().Single(a => a.GetProperty("name").GetString() == Asset);
        long size = asset.GetProperty("size").GetInt64();
        string digest = asset.GetProperty("digest").GetString()!;
        if (size is < 1 or > 536870912 || digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.Ordinal))
            throw new InvalidDataException();
        Directory.CreateDirectory(updates);
        if ((File.GetAttributes(updates) & FileAttributes.ReparsePoint) != 0) throw new IOException();
        using var gate = new FileStream(Path.Combine(updates, "install.lock"), FileMode.OpenOrCreate, FileAccess.Write, FileShare.None);
        string pointer = Path.Combine(updates, "active.txt");
        if (File.Exists(pointer))
        {
            var selected = File.ReadAllText(pointer).Trim();
            if (Guid.TryParseExact(selected, "N", out _) && File.Exists(Path.Combine(updates, selected, "Editor", "ProjectForge.Editor.exe"))
                && int.TryParse(File.ReadAllText(Path.Combine(updates, selected, "forge-build.txt")), out int pending) && pending >= version)
            {
                progress.Report(EditorLocalization.Format("UpdateReady", (object)pending));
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
                    if (last != percent) progress.Report(EditorLocalization.Format("UpdateDownloading", version, percent));
                    last = percent;
                }
                progress.Report(EditorLocalization.Get("UpdateInstalling"));
                file.Position = 0;
                if (file.Length != size || !Convert.ToHexString(SHA256.HashData(file)).Equals(digest[7..], StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException();
                file.Position = 0;
                Extract(file, target, version);
            }
            File.WriteAllText(target + ".tmp", id);
            File.Move(target + ".tmp", pointer, true);
            committed = true;
            progress.Report(EditorLocalization.Format("UpdateReady", (object)version));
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
        foreach (var path in new[] { "Project Forge.exe", "Editor/ProjectForge.Editor.exe", "Editor/ProjectForge.Editor.dll",
            "Editor/forge_audio.dll", "Engine/forge_abi.dll", "Engine/runtime-files.txt" })
            if (!File.Exists(Path.Combine(target, path))) throw new InvalidDataException(path);
        if (File.ReadAllText(Path.Combine(target, "forge-build.txt")).Trim() != version.ToString())
            throw new InvalidDataException();
    }
}
