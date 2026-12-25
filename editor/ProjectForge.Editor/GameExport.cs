using System.Text.Json;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Export all project scenes, starting with the active editor snapshot, without modifying the source project.</summary>
    private async void OnExportGame(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _dragEntityId.HasValue) return;
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = EditorLocalization.Get("ExportGame"), AllowMultiple = false
            });
            if (folders.FirstOrDefault() is not { } target) return;
            var parent = target.Path.LocalPath;
            string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
            if (!OperatingSystem.IsWindows() || !File.Exists(Path.Combine(root, "Engine", "runtime-files.txt")))
                throw new InvalidOperationException(EditorLocalization.Get("ExportRequiresWindows"));
            SetStatus(EditorLocalization.Get("ExportBusy"));
            string output = await Task.Run(() => ProjectService.ExportGameAsync(root, parent, project, scene));
            Log(output);
            SetStatus(EditorLocalization.Format("ExportDone", output));
        }
        catch (Exception ex) { ReportError(EditorLocalization.Get("ExportGame"), ex); }
    }
}

public sealed partial class ProjectService
{
    /// <summary>Copy a relative path under a trusted root only, never following links or replacing files.</summary>
    private static void CopyGameFile(string root, string relative, string destination)
    {
        var path = root;
        foreach (var segment in relative.Replace('\\', '/').Split('/'))
        {
            if (segment is "" or "." or ".." || segment.Contains(':') || segment.TrimEnd(' ', '.') != segment)
                throw new InvalidDataException(relative);
            path = Path.Combine(path, segment);
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) throw new InvalidDataException(relative);
        }
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(path, destination);
    }

    /// <summary>Stage only published runtime files and referenced sprites. Publish by a same-volume directory rename.</summary>
    internal static async Task<string> ExportGameAsync(string root, string parent, ForgeProjectManifest project, ForgeSceneManifest scene)
    {
        var catalog = await new ProjectService().LoadSceneCatalogAsync(project, scene).ConfigureAwait(false);
        ValidateSceneTransitions(catalog);
        var graphs = await LoadSceneGraphsAsync(project, catalog).ConfigureAwait(false);
        if (!File.Exists(Path.Combine(root, "box2d.txt")) &&
            catalog.SelectMany(level => level.Entities).Any(e => e.Enabled &&
                SceneBox2D.Read(e) is { Dynamic: true } or { Moving: true } or { OneWay: true }))
            throw new InvalidOperationException(EditorLocalization.Get("PhysicsBuildRequired"));
        string projectFolder = Path.GetDirectoryName(project.ProjectFilePath)!;
        string staging = Path.Combine(parent, ".forge-export-" + Guid.NewGuid().ToString("N"));
        string output = Path.Combine(parent, "Game");
        for (int i = 2; Directory.Exists(output) || File.Exists(output); i++)
            output = Path.Combine(parent, $"Game-{i}");
        Directory.CreateDirectory(staging);
        try
        {
            CopyGameFile(root, "Project Forge.exe", Path.Combine(staging, "Game.exe"));
            CopyGameFile(root, "Engine/forge_abi.dll", Path.Combine(staging, "Engine", "forge_abi.dll"));
            if (File.Exists(Path.Combine(root, "box2d.txt")))
                CopyGameFile(root, "box2d.txt", Path.Combine(staging, "box2d.txt"));
            foreach (var entry in File.ReadLines(Path.Combine(root, "Engine", "runtime-files.txt")))
                CopyGameFile(Path.Combine(root, "Editor"), entry, Path.Combine(staging, "Editor", entry));
            var data = Path.Combine(staging, "Data");
            Directory.CreateDirectory(Path.Combine(data, "Scenes"));
            Directory.CreateDirectory(Path.Combine(data, "Assets", "Sprites"));
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entity in catalog.SelectMany(level => level.Entities))
            {
                if (ForgeSceneSprite2D.ReadAssetPath(entity) is { } sprite) paths.Add(sprite.Replace('\\', '/'));
                if (SceneSpriteAnimation.Read(entity) is { } clip) paths.UnionWith(clip.Frames);
            }
            foreach (var level in catalog) paths.UnionWith(SceneHud.Read(level).Images.Select(image => image.AssetPath));
            foreach (var asset in paths)
            {
                if (!ForgeSceneSprite2D.IsValidAssetPath(asset)) throw new InvalidDataException(asset);
                CopyGameFile(projectFolder, asset, Path.Combine(data, asset));
            }
            // Export exactly the graph-referenced local audio, not the entire authoring library.
            var audioPaths = graphs.Values.SelectMany(g => g.Compiled.AudioAssets).Distinct(StringComparer.Ordinal).ToArray();
            if (audioPaths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != audioPaths.Length ||
                audioPaths.Length > ProjectAudioAssets.MaxFiles)
                throw new InvalidDataException("Ambiguous or oversized exported audio catalog.");
            long audioBytes = 0;
            foreach (var asset in audioPaths)
            {
                using var input = ProjectAudioAssets.OpenGraphClip(projectFolder, asset);
                long expected = input.Length;
                if (expected is <= 0 or > ProjectForge.Audio.WaveClip.MaxFileBytes ||
                    (audioBytes += expected) > ProjectAudioAssets.MaxLibraryBytes)
                    throw new InvalidDataException("Export audio size limit exceeded.");
                string destination = Path.Combine(data, asset);
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                using var file = new FileStream(destination, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
                var buffer = new byte[65536];
                for (long remaining = expected; remaining > 0;)
                {
                    int count = (int)Math.Min(remaining, buffer.Length);
                    input.ReadExactly(buffer.AsSpan(0, count));
                    file.Write(buffer, 0, count);
                    remaining -= count;
                }
                if (input.ReadByte() != -1) throw new InvalidDataException("Audio changed during export.");
                _ = ProjectForge.Audio.WaveClip.Read(file);
            }
            File.WriteAllText(Path.Combine(data, "Project.forgeproj"),
                JsonSerializer.Serialize(project with { DefaultScene = scene.SceneId, AssetRoots = ["Assets"] }, JsonOptions));
            // UUID filenames avoid collisions when the active scene becomes Main in the exported project.
            foreach (var level in catalog)
            {
                string file = level.SceneId == scene.SceneId ? "Main.forgeScene" : $"{level.SceneId:N}.forgeScene";
                File.WriteAllText(Path.Combine(data, "Scenes", file), JsonSerializer.Serialize(level, JsonOptions));
            }
            foreach (var (sceneId, graph) in graphs)
            {
                string graphPath = Path.Combine(data, SceneGraphRelative(sceneId));
                Directory.CreateDirectory(Path.GetDirectoryName(graphPath)!);
                await File.WriteAllBytesAsync(graphPath, graph.Bytes).ConfigureAwait(false);
            }
            Directory.Move(staging, output);
            return Path.Combine(output, "Game.exe");
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }
}
