using System.Text.Json;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool _exportFlowActive;

    /// <summary>Export all project scenes, retaining the reviewed active snapshot and offering explicit save/recheck or exact repair navigation.</summary>
    private async void OnExportGame(object? sender, RoutedEventArgs args)
    {
        if (_exportFlowActive||_saving||_switching||_confirming||_currentProject is not { } project || _currentScene is not { } scene || _dragEntityId.HasValue) return;
        _exportFlowActive=true;
        try
        {
            string root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
            while(true)
            {
                bool unsaved = HasChanges;
                var decision = await new GameExportReadinessWindow(token => ProjectService.InspectGameExportAsync(root,
                    project, scene, OperatingSystem.IsWindows(), token, prepareCSharp: !unsaved), unsaved,project.Name,scene.Name)
                    .ShowDialog<GameExportReadinessDecision?>(this);
                if (decision is null || !ReferenceEquals(_currentProject, project) ||
                    !ReferenceEquals(_currentScene, scene)) return;
                if(decision.SaveAndRecheck)
                {
                    // This is an explicit ordinary Save; a failed/conflicting write never approves or resumes export.
                    if(!unsaved||!HasChanges||!await SaveCurrentAsync()||HasChanges||
                        !ReferenceEquals(_currentProject,project)||!ReferenceEquals(_currentScene,scene))return;
                    continue;
                }
                if(decision.InspectionTarget is {} targetIssue)
                {
                    await NavigateInspectionTargetAsync(project,scene,targetIssue);
                    return;
                }
                if (decision.SpritePath is { } spritePath)
                {
                    await ShowSpriteAuditAsync(spritePath);
                    return;
                }
                if (decision.InspectProject)
                {
                    await ShowProjectInspectionAsync();
                    return;
                }
                if (decision.OpenCSharpEditor)
                {
                    await new ProjectCodeWindow(project, listNotice: decision.CodeLocation is null ? "BoundExportCodeList" : null,
                        exportLocation: decision.CodeLocation).ShowDialog(this);
                    return;
                }
                if (decision.Entry is not Guid entry) return;
                var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                {
                    Title = EditorLocalization.Get("ExportGame"), AllowMultiple = false
                });
                if (folders.FirstOrDefault() is not { } target) return;
                var parent = target.Path.LocalPath;
                if (!ReferenceEquals(_currentProject, project) || !ReferenceEquals(_currentScene, scene) || (decision.CSharpPlan is not null && HasChanges)) return;
                SetStatus(EditorLocalization.Get("ExportBusy"));
                GameExportCompletionReceipt? receipt=null;
                string output;
                _confirming=true;IsEnabled=false;
                try
                {
                    output=await Task.Run(() => ProjectService.ExportGameAsync(root,parent,project,scene,entry,decision.CSharpPlan,
                        completion:completed=>receipt=completed));
                }
                finally{_confirming=false;IsEnabled=true;}
                Log(output);
                SetStatus(EditorLocalization.Format("ExportDone", output));
                if(receipt is not null)await new GameExportSuccessWindow(receipt,OperatingSystem.IsWindows()).ShowDialog(this);
                return;
            }
        }
        catch (Exception ex) { ReportError(EditorLocalization.Get("ExportGame"), ex); }
        finally { _exportFlowActive=false;RefreshFirstProjectGuideContext(); }
    }
}

public sealed partial class ProjectService
{
    /// <summary>Copy a relative path under a trusted root only, never following links or replacing files.</summary>
    private static void CopyGameFile(string root, string relative, string destination, bool requireNonempty = false)
    {
        var path = ResolveGameFile(root, relative);
        if (requireNonempty && new FileInfo(path).Length <= 0)
            throw new InvalidDataException(EditorLocalization.Get("ExportReadinessRuntimeFile") + " · " + relative);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        File.Copy(path, destination);
        // Verify the actual copied runtime file as well, including a change after readiness.
        if (requireNonempty && new FileInfo(destination).Length <= 0)
            throw new InvalidDataException(EditorLocalization.Get("ExportReadinessRuntimeFile") + " · " + relative);
    }

    /// <summary>Copy a bounded referenced sprite into staging, then decode the actual copied bytes.
    /// A successful earlier readiness check is not permission to publish a changed or corrupted source.</summary>
    private static void CopyGameSprite(string root, string asset, string destination)
    {
        string source = ResolveGameFile(root, asset);
        string errorMessage = EditorLocalization.Get("ExportReadinessSpriteInvalid") + " · " + asset;
        using (var input = new FileStream(source, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            long length = input.Length;
            if (length <= 0 || length > SpriteImageValidation.MaxRuntimeFileBytes)
                throw new InvalidDataException(errorMessage);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            var buffer = new byte[64 * 1024];
            for (long remaining = length; remaining > 0;)
            {
                int count = (int)Math.Min(remaining, buffer.Length);
                input.ReadExactly(buffer.AsSpan(0, count));
                output.Write(buffer, 0, count);
                remaining -= count;
            }
            if (input.ReadByte() != -1) throw new IOException(errorMessage);
        }
        try { SpriteImageValidation.Validate(destination, SpriteImageValidation.MaxRuntimeFileBytes); }
        catch (Exception error) when (IsInspectionInputError(error))
        { throw new InvalidDataException(errorMessage, error); }
    }

#if FORGE_EDITOR_TEST
    internal static bool PreviousExportJsonTextForSmoke { get; set; }
    internal static bool MeasureExportJsonForSmoke { get; set; }
    internal static (long Bytes,double Milliseconds,int Files) ExportJsonWriteTotalsForSmoke { get; set; }
#endif

    /// <summary>Write the same UTF-8 JSON directly to an export staging file, without creating a complete UTF-16 string.</summary>
    private static void WriteGameJson<T>(string destination,T value)
    {
#if FORGE_EDITOR_TEST
        long before=0,tick=0;
        if(MeasureExportJsonForSmoke)
        {
            before=GC.GetAllocatedBytesForCurrentThread();
            tick=System.Diagnostics.Stopwatch.GetTimestamp();
        }
        if(PreviousExportJsonTextForSmoke)
            File.WriteAllText(destination,JsonSerializer.Serialize(value,JsonOptions));
        else
#endif
        {
            using var stream=new FileStream(destination,FileMode.Create,FileAccess.Write,FileShare.None);
            JsonSerializer.Serialize(stream,value,JsonOptions);
        }
#if FORGE_EDITOR_TEST
        if(MeasureExportJsonForSmoke)
        {
            var previous=ExportJsonWriteTotalsForSmoke;
            ExportJsonWriteTotalsForSmoke=(previous.Bytes+GC.GetAllocatedBytesForCurrentThread()-before,
                previous.Milliseconds+System.Diagnostics.Stopwatch.GetElapsedTime(tick).TotalMilliseconds,previous.Files+1);
        }
#endif
    }

    /// <summary>Stage only published runtime files and referenced sprites. Publish by a same-volume directory rename.</summary>
    internal static async Task<string> ExportGameAsync(string root, string parent, ForgeProjectManifest project, ForgeSceneManifest scene, Guid? startupSceneId = null, CSharpExportPlan? csharpPlan = null,Action<GameExportCompletionReceipt>? completion=null)
    {
        var catalog = await new ProjectService().LoadSceneCatalogAsync(project, scene).ConfigureAwait(false);
        var startId = startupSceneId ?? scene.SceneId;
        if(!catalog.Any(level=>level.SceneId==startId)) throw new InvalidDataException("The selected start scene is not part of the project.");
        ValidateSceneTransitions(catalog);
        if (SceneCSharpBehaviour.HasBindings(catalog))
        {
            if (csharpPlan is null) throw new InvalidOperationException(EditorLocalization.Get("BoundExportUnsupported"));
            await csharpPlan.RequireCurrentAsync().ConfigureAwait(false);
            if (project.ProjectId != csharpPlan.Reviewed.Project.ProjectId || project.SourceRevision != csharpPlan.Reviewed.Project.SourceRevision ||
                !csharpPlan.Reviewed.Scenes.Any(saved => saved.SceneId == scene.SceneId && CSharpExportPlan.SameScene(saved, scene)))
                throw new InvalidDataException(EditorLocalization.Get("BoundStale"));
            project = csharpPlan.Reviewed.Project; catalog = csharpPlan.Reviewed.Scenes;
        }
        else if (csharpPlan is not null) throw new InvalidDataException(EditorLocalization.Get("BoundStale"));
        var graphs = csharpPlan?.Reviewed.Graphs ?? await LoadSceneGraphsAsync(project, catalog).ConfigureAwait(false);
        foreach (var key in GamePhysicsBlockers(root, catalog))
            throw new InvalidOperationException(EditorLocalization.Get(key));
        // Re-read the actual runtime manifest and source catalogs even after a successful UI preflight.
        var runtimePaths = ReadGameRuntimeFiles(root);
        var spritePaths = GameSpritePaths(catalog);
        foreach (var (first, other) in GameSpriteCaseCollisions(spritePaths))
            throw new InvalidDataException(EditorLocalization.Get("ExportReadinessSpriteAmbiguous") + " · " + first + " · " + other);
        var meshPaths = GameMeshPaths(catalog);
        var audioPaths = GameAudioPaths(project, catalog, graphs);
        string projectFolder = Path.GetDirectoryName(project.ProjectFilePath)!;
        string staging = Path.Combine(parent, ".forge-export-" + Guid.NewGuid().ToString("N"));
        string output = Path.Combine(parent, "Game");
        for (int i = 2; Directory.Exists(output) || File.Exists(output); i++)
            output = Path.Combine(parent, $"Game-{i}");
        Directory.CreateDirectory(staging);
        try
        {
            CopyGameFile(root, "Project Forge.exe", Path.Combine(staging, "Game.exe"), requireNonempty: true);
            CopyGameFile(root, "Engine/forge_abi.dll", Path.Combine(staging, "Engine", "forge_abi.dll"), requireNonempty: true);
            if (File.Exists(Path.Combine(root, "box2d.txt")))
                CopyGameFile(root, "box2d.txt", Path.Combine(staging, "box2d.txt"), requireNonempty: true);
            if (File.Exists(Path.Combine(root,"jolt.txt")))
                CopyGameFile(root,"jolt.txt",Path.Combine(staging,"jolt.txt"), requireNonempty: true);
            foreach (var entry in runtimePaths)
                CopyGameFile(Path.Combine(root, "Editor"), entry, Path.Combine(staging, "Editor", entry), requireNonempty: true);
            var data = Path.Combine(staging, "Data");
            Directory.CreateDirectory(Path.Combine(data, "Scenes"));
            Directory.CreateDirectory(Path.Combine(data, "Assets", "Sprites"));
            foreach (var asset in spritePaths)
            {
                if (!ForgeSceneSprite2D.IsValidAssetPath(asset)) throw new InvalidDataException(asset);
                CopyGameSprite(projectFolder, asset, Path.Combine(data, asset));
            }
            // Export only scene-referenced OBJ position resources, including disabled instances.
            foreach(var asset in meshPaths)
            {
                _=ProjectMeshAssets.Read(projectFolder,asset);
                CopyGameFile(projectFolder,asset,Path.Combine(data,asset));
                _=ProjectMeshAssets.Read(data,asset);
            }
            // Export exactly the graph-referenced local audio and the material clips of explicit target entities.
            long audioBytes = 0;
            foreach (var asset in audioPaths)
            {
                using var input = ProjectAudioAssets.OpenGraphClip(projectFolder, asset);
                long expected = input.Length;
                CheckGameAudioLength(expected, ref audioBytes);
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
            WriteGameJson(Path.Combine(data, "Project.forgeproj"),
                project with { DefaultScene = startId, AssetRoots = ["Assets"], Materials = exportedMaterials });
            // UUID filenames avoid collisions when the selected startup scene becomes Main in the exported project.
            foreach (var level in catalog)
            {
                string file = level.SceneId == startId ? "Main.forgeScene" : $"{level.SceneId:N}.forgeScene";
                WriteGameJson(Path.Combine(data, "Scenes", file),level);
            }
            foreach (var (sceneId, graph) in graphs)
            {
                string graphPath = Path.Combine(data, SceneGraphRelative(sceneId));
                Directory.CreateDirectory(Path.GetDirectoryName(graphPath)!);
                await File.WriteAllBytesAsync(graphPath, graph.Bytes).ConfigureAwait(false);
            }
            if (csharpPlan is not null) await CSharpExportPackage.WriteAsync(data, csharpPlan, startId).ConfigureAwait(false);
            string executable=Path.Combine(output,"Game.exe");
            var receipt=completion is null?null:GameExportCompletionReceipt.Capture(staging,executable,csharpPlan is not null);
            Directory.Move(staging, output);
            if(receipt is not null)completion!(receipt);
            return executable;
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, true);
        }
    }
}
