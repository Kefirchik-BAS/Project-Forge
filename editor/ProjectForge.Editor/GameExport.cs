using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Export all project scenes, keeping the active editor snapshot and choosing an independent entry scene, without modifying the source project.</summary>
    private async void OnExportGame(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _dragEntityId.HasValue) return;
        try
        {
            string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
            if (!OperatingSystem.IsWindows() || !File.Exists(Path.Combine(root, "Engine", "runtime-files.txt")))
                throw new InvalidOperationException(EditorLocalization.Get("ExportRequiresWindows"));
            var levels = await _projectService.LoadSceneCatalogAsync(project, scene);
            Guid? startupScene = project.DefaultScene;
            if (levels.Length > 1)
                startupScene = await new GameStartSceneWindow(levels, project.DefaultScene, scene.SceneId).ShowDialog<Guid?>(this);
            if (startupScene is not Guid entry || !ReferenceEquals(_currentProject, project) ||
                !ReferenceEquals(_currentScene, scene)) return;
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = EditorLocalization.Get("ExportGame"), AllowMultiple = false
            });
            if (folders.FirstOrDefault() is not { } target) return;
            var parent = target.Path.LocalPath;
            if (!ReferenceEquals(_currentProject, project) || !ReferenceEquals(_currentScene, scene)) return;
            SetStatus(EditorLocalization.Get("ExportBusy"));
            string output = await Task.Run(() => ProjectService.ExportGameAsync(root, parent, project, scene, entry));
            Log(output);
            SetStatus(EditorLocalization.Format("ExportDone", output));
        }
        catch (Exception ex) { ReportError(EditorLocalization.Get("ExportGame"), ex); }
    }
}

/// <summary>Choose the first exported scene independently of the scene currently being edited.</summary>
internal sealed class GameStartSceneWindow : Window
{
    internal GameStartSceneWindow(ForgeSceneManifest[] levels, Guid? projectDefault, Guid active)
    {
        if(levels.Length==0 || !levels.Any(level=>level.SceneId==projectDefault))
            throw new InvalidDataException("Missing project start scene.");
        var ordered=levels.OrderByDescending(level=>level.SceneId==projectDefault).ThenBy(level=>level.Name,StringComparer.CurrentCulture).ToArray();
        string Label(ForgeSceneManifest level) => level.Name + " (" + Path.GetFileName(level.SceneFilePath) + ")" +
            (level.SceneId==projectDefault ? " · "+EditorLocalization.Get("ExportProjectStart") : "") +
            (level.SceneId==active ? " · "+EditorLocalization.Get("ExportActiveScene") : "");
        Title=EditorLocalization.Get("ExportStartScene"); Width=530; MinWidth=420; Height=230; CanResize=false;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=new ComboBox { Name="ExportStartSceneChoice",ItemsSource=ordered.Select(Label).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch };
        var confirm=new Button { Name="ExportStartSceneContinue",Content=EditorLocalization.Get("ExportContinue"),IsDefault=true };
        var cancel=new Button { Name="ExportStartSceneCancel",Content=EditorLocalization.Get("Cancel"),IsCancel=true };
        confirm.Click+=(_,_)=>{ int index=choices.SelectedIndex; if(index>=0 && index<ordered.Length) Close((Guid?)ordered[index].SceneId); };
        cancel.Click+=(_,_)=>Close(null);
        Content=new StackPanel { Margin=new Thickness(16),Spacing=12,Children={
            new TextBlock { Text=EditorLocalization.Get("ExportStartHelp"),TextWrapping=TextWrapping.Wrap },
            choices,
            new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=10,Children={cancel,confirm} }
        }};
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
    internal static async Task<string> ExportGameAsync(string root, string parent, ForgeProjectManifest project, ForgeSceneManifest scene, Guid? startupSceneId = null)
    {
        var catalog = await new ProjectService().LoadSceneCatalogAsync(project, scene).ConfigureAwait(false);
        var startId = startupSceneId ?? scene.SceneId;
        if(!catalog.Any(level=>level.SceneId==startId)) throw new InvalidDataException("The selected start scene is not part of the project.");
        ValidateSceneTransitions(catalog);
        var graphs = await LoadSceneGraphsAsync(project, catalog).ConfigureAwait(false);
        if (!File.Exists(Path.Combine(root, "box2d.txt")) &&
            catalog.SelectMany(level => level.Entities).Any(e => e.Enabled &&
                SceneBox2D.Read(e) is { Dynamic: true } or { Moving: true } or { OneWay: true }))
            throw new InvalidOperationException(EditorLocalization.Get("PhysicsBuildRequired"));
        if (!File.Exists(Path.Combine(root,"jolt.txt")) &&
            catalog.SelectMany(ScenePrimitives3D.Read).Any(p=>p.Enabled && p.Body.HasValue))
            throw new InvalidOperationException(EditorLocalization.Get("Scene3DPhysicsUnavailable"));
        if(catalog.SelectMany(ScenePrimitives3D.Read).Any(p=>p.Enabled && p.Body is {HasMotionExtension:true}) &&
            EngineRuntimeService.QueryNativeAbiMinor()<18)
            throw new InvalidOperationException(EditorLocalization.Get("Scene3DPhysicsMotionUnavailable"));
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
            if (File.Exists(Path.Combine(root,"jolt.txt")))
                CopyGameFile(root,"jolt.txt",Path.Combine(staging,"jolt.txt"));
            foreach (var entry in File.ReadLines(Path.Combine(root, "Engine", "runtime-files.txt")))
                CopyGameFile(Path.Combine(root, "Editor"), entry, Path.Combine(staging, "Editor", entry));
            var data = Path.Combine(staging, "Data");
            Directory.CreateDirectory(Path.Combine(data, "Scenes"));
            Directory.CreateDirectory(Path.Combine(data, "Assets", "Sprites"));
            var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
            foreach (var asset in paths)
            {
                if (!ForgeSceneSprite2D.IsValidAssetPath(asset)) throw new InvalidDataException(asset);
                CopyGameFile(projectFolder, asset, Path.Combine(data, asset));
            }
            // Export only scene-referenced OBJ position resources, including disabled instances.
            var meshPaths=catalog.SelectMany(level=>ScenePrimitives3D.Read(level)).Select(p=>p.AssetPath).OfType<string>()
                .Distinct(StringComparer.Ordinal).ToArray();
            if(meshPaths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=meshPaths.Length)
                throw new InvalidDataException("Ambiguous mesh asset paths.");
            foreach(var asset in meshPaths)
            {
                _=ProjectMeshAssets.Read(projectFolder,asset);
                CopyGameFile(projectFolder,asset,Path.Combine(data,asset));
                _=ProjectMeshAssets.Read(data,asset);
            }
            // Export exactly the graph-referenced local audio and the material clips of explicit target entities.
            var audioPaths = catalog.SelectMany(level => graphs.TryGetValue(level.SceneId, out var graph)
                ? ProjectAudioAssets.GraphClipPaths(graph.Compiled, SceneMaterials.AudioVoices(level.Entities, project.Materials, graph.Compiled).Values.Select(v => v.AssetPath))
                : []).Distinct(StringComparer.Ordinal).ToArray();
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
            // The runtime manifest must not advertise missing, deliberately excluded authoring clips.
            // Retain every material identity and appearance; only unexported sound presets are removed from the copy.
            var exportedAudio = audioPaths.ToHashSet(StringComparer.Ordinal);
            var exportedMaterials = project.Materials.Select(material => material.Sound is { } sound && !exportedAudio.Contains(sound.AssetPath)
                ? material with { Sound = null } : material).ToArray();
            File.WriteAllText(Path.Combine(data, "Project.forgeproj"),
                JsonSerializer.Serialize(project with { DefaultScene = startId, AssetRoots = ["Assets"], Materials = exportedMaterials }, JsonOptions));
            // UUID filenames avoid collisions when the selected startup scene becomes Main in the exported project.
            foreach (var level in catalog)
            {
                string file = level.SceneId == startId ? "Main.forgeScene" : $"{level.SceneId:N}.forgeScene";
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
