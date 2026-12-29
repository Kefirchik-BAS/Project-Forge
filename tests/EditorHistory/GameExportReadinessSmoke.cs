using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise read-only export readiness, unrelated authoring files, stale inputs, true export and modal choices.</summary>
    private async Task VerifyExportReadinessAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 200; ++i) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }

        string runtime = Directory.CreateDirectory(Path.Combine(root.FullName, "ExportReadinessRuntime")).FullName;
        Directory.CreateDirectory(Path.Combine(runtime, "Engine"));
        Directory.CreateDirectory(Path.Combine(runtime, "Editor", "nested"));
        File.WriteAllText(Path.Combine(runtime, "Project Forge.exe"), "launcher fixture");
        File.WriteAllText(Path.Combine(runtime, "Engine", "forge_abi.dll"), "ABI fixture");
        string manifest = Path.Combine(runtime, "Engine", "runtime-files.txt");
        string runtimeFile = Path.Combine(runtime, "Editor", "nested", "notice.txt");
        // Official Windows manifests can use backslashes. Canonical output must still be a nested file.
        WriteRuntimeFixtureManifest(runtime, "nested\\notice.txt");
        File.WriteAllText(runtimeFile, "notice fixture");
        string output = Directory.CreateDirectory(Path.Combine(root.FullName, "ExportReadinessOutput")).FullName;
        var project = await _projectService.CreateAsync(root.FullName, "Export Readiness");
        var first = await _projectService.LoadMainSceneAsync(project);
        var second = await _projectService.CreateSceneAsync(project, "Следующая сцена");
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string prefab = Path.Combine(Directory.CreateDirectory(Path.Combine(directory, "Prefabs")).FullName, "not-exported.forgePrefab");
        File.WriteAllText(prefab, "damaged unused authoring prefab");
        if (!(await _projectService.InspectProjectAsync(project, second)).Issues.Any(issue => issue.Code == "PI_PREFAB_INVALID"))
            throw new Exception("Test authoring-only issue missing.");
        string asset = "Assets/Sprites/readiness.png", otherAsset = "Assets/Sprites/readiness-other.jpg";
        string spriteFolder = Directory.CreateDirectory(Path.Combine(directory, "Assets", "Sprites")).FullName;
        byte[] image = File.ReadAllBytes(Path.Combine("samples", "2D-Demo", "Assets", "Sprites", "crystal.png"));
        byte[] jpeg;
        using (var pixels = new SkiaSharp.SKBitmap(2, 2))
        {
            pixels.Erase(SkiaSharp.SKColors.Red);
            using var encoded = pixels.Encode(SkiaSharp.SKEncodedImageFormat.Jpeg, 90);
            jpeg = encoded.ToArray();
        }
        File.WriteAllBytes(Path.Combine(directory, asset), image);
        File.WriteAllBytes(Path.Combine(directory, otherAsset), jpeg);
        string unused = "Assets/Sprites/unused-damaged.png";
        File.WriteAllBytes(Path.Combine(directory, unused), []);
        var actor = ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Активный спрайт" }, asset);
        var disabled = ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Выключенный спрайт", Enabled = false }, otherAsset);
        var active = second with { Entities = [actor, disabled] };
        byte[] beforeScene = File.ReadAllBytes(second.SceneFilePath), beforeProject = File.ReadAllBytes(project.ProjectFilePath);
        byte[] beforePrefab = File.ReadAllBytes(prefab);
        async Task<GameExportReadiness> Scan(ForgeSceneManifest scene, bool platform = true) =>
            await ProjectService.InspectGameExportAsync(runtime, project, scene, platform);
        void Unchanged()
        {
            if (!File.ReadAllBytes(second.SceneFilePath).SequenceEqual(beforeScene) ||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(beforeProject) ||
                !File.ReadAllBytes(prefab).SequenceEqual(beforePrefab))
                throw new Exception("Preflight or export modified original authoring files.");
        }

        var ready = await Scan(active);
        if (!ready.CanExport || ready.IssueCount != 0 || ready.Scenes.Length != 2 || ready.Sprites != 2 ||
            ready.Audio != 0 || ready.Meshes != 0 || ready.Scenes.Single(s => s.Default).Id != first.SceneId ||
            ready.Scenes.Single(s => s.Active).Id != second.SceneId || Directory.EnumerateFileSystemEntries(output).Any())
            throw new Exception("Clean export readiness or authoring-only exclusion.");
        Unchanged();
        var unsupported = await Scan(active, false);
        if (unsupported.CanExport || !unsupported.Issues.Any(i => i.Code == "EXPORT_WINDOWS_PACKAGE") ||
            unsupported.HasProjectIssues || unsupported.Sprites != 2)
            throw new Exception("Unsupported package wrongly hid project validation.");

        // The original defect: a readable zero-byte ordinary sprite or non-image bytes used
        // to pass readiness and export, despite being impossible to display in the game.
        string sourceImage = Path.Combine(directory, asset);
        string disabledImage = Path.Combine(directory, otherAsset);
        byte[] invalidImage = "not an image"u8.ToArray();
        File.WriteAllBytes(sourceImage, []);
        File.WriteAllBytes(disabledImage, invalidImage);
        var corrupt = await Scan(active);
        if (corrupt.CanExport || !corrupt.HasProjectIssues || corrupt.HasInspectionIssues ||
            corrupt.IssueCount != 2 || corrupt.Issues.Count(i => i.Code == "EXPORT_SPRITE_INVALID") != 2 ||
            !corrupt.Issues.Any(i => i.Location == asset) || !corrupt.Issues.Any(i => i.Location == otherAsset))
            throw new Exception("Corrupt referenced PNG/JPEG was not diagnosed, or unused corrupt file blocked export.");
        var corruptWindow = new GameExportReadinessWindow(token =>
            ProjectService.InspectGameExportAsync(runtime, project, active, true, token), true);
        var corruptChoice = corruptWindow.ShowDialog<GameExportReadinessDecision?>(this);
        try
        {
            await Until(() => Find<TextBox>(corruptWindow, "ExportReadinessReport").Text?.Contains("EXPORT_SPRITE_INVALID", StringComparison.Ordinal) == true,
                "Actual corrupt image export report did not finish.");
            var next = Find<Button>(corruptWindow, "ExportReadinessContinue");
            var report = Find<TextBox>(corruptWindow, "ExportReadinessReport").Text ?? "";
            if (next.IsEnabled || Find<Button>(corruptWindow, "ExportReadinessInspect").IsEnabled ||
                !report.Contains(asset, StringComparison.Ordinal) || !report.Contains(otherAsset, StringComparison.Ordinal))
                throw new Exception("Corrupt image report lost the exact affected paths or offered an inaccurate action.");
            Click(next);
            if (!corruptWindow.IsVisible) throw new Exception("Corrupt image export continued.");
            CaptureTestWindow(corruptWindow, "export-readiness-corrupt-sprite");
            Click(Find<Button>(corruptWindow, "ExportReadinessCancel"));
            if (await corruptChoice is not null) throw new Exception("Corrupt image cancellation returned an export decision.");
        }
        finally { if (corruptWindow.IsVisible) corruptWindow.Close(); await corruptChoice; }
        if (new FileInfo(sourceImage).Length != 0 || !File.ReadAllBytes(disabledImage).SequenceEqual(invalidImage) ||
            Directory.EnumerateFileSystemEntries(output).Any())
            throw new Exception("Corrupt image preflight changed source files or created output.");
        Unchanged();
        File.WriteAllBytes(sourceImage, image);
        File.WriteAllBytes(disabledImage, jpeg);
        if (!(await Scan(active)).CanExport) throw new Exception("Valid PNG and JPEG did not pass the image checker.");

        // Runtime and all copied sprite dependencies are evaluated independently, including disabled entities.
        File.Delete(runtimeFile); File.Delete(Path.Combine(directory, asset)); File.Delete(Path.Combine(directory, otherAsset));
        var blocked = await Scan(active);
        if (blocked.CanExport || !blocked.HasProjectIssues ||
            blocked.Issues.Count(i => i.Code == "EXPORT_ASSET_MISSING") != 2 ||
            !blocked.Issues.Any(i => i.Code == "EXPORT_RUNTIME_FILE" && i.Location == "Editor/nested/notice.txt"))
            throw new Exception("Combined missing runtime and project dependencies were not diagnosed.");
        Unchanged();
        if (Directory.EnumerateFileSystemEntries(output).Any()) throw new Exception("Preflight created output.");

        var blockedWindow = new GameExportReadinessWindow(_ => Task.FromResult(blocked), true);
        var blockedChoice = blockedWindow.ShowDialog<GameExportReadinessDecision?>(this);
        try
        {
            await Task.Delay(80);
            await Until(() => Find<Button>(blockedWindow, "ExportReadinessInspect").IsEnabled, "Blocked modal did not show actionable inspection.");
            var next = Find<Button>(blockedWindow, "ExportReadinessContinue");
            if (next.IsEnabled || Find<TextBox>(blockedWindow, "ExportReadinessReport").Text?.Contains(asset) != true ||
                Find<TextBlock>(blockedWindow, "ExportReadinessUnsaved").IsVisible != true)
                throw new Exception("Blocked modal lost dependencies or unsaved snapshot note.");
            Click(next);
            if (!blockedWindow.IsVisible) throw new Exception("Blocked export continued.");
            CaptureTestWindow(blockedWindow, "export-readiness-blocked");
            Click(Find<Button>(blockedWindow, "ExportReadinessInspect"));
            if (await blockedChoice is not { InspectProject: true, Entry: null })
                throw new Exception("Inspection shortcut started export.");
        }
        finally { if (blockedWindow.IsVisible) blockedWindow.Close(); await blockedChoice; }

        File.WriteAllText(runtimeFile, "notice fixture");
        File.WriteAllBytes(Path.Combine(directory, asset), image);
        File.WriteAllBytes(Path.Combine(directory, otherAsset), jpeg);
        // Package path traversal and duplicate targets cannot pass the shared runtime manifest checks,
        // even if all mandatory managed files are present.
        File.WriteAllLines(manifest, StandaloneRuntimeManifest.RequiredCoreFiles.Append("../Project Forge.exe"));
        var unsafeRuntime = await Scan(active);
        if (unsafeRuntime.CanExport || !unsafeRuntime.Issues.Any(i => i.Code == "EXPORT_RUNTIME_MANIFEST"))
            throw new Exception("Unsafe runtime package path passed preflight.");
        File.WriteAllLines(manifest, StandaloneRuntimeManifest.RequiredCoreFiles.Concat(["nested/notice.txt", "NESTED/notice.txt"]));
        var duplicate = await Scan(active);
        if (duplicate.CanExport || !duplicate.Issues.Any(i => i.Code == "EXPORT_RUNTIME_MANIFEST"))
            throw new Exception("Duplicate runtime output passed preflight.");
        WriteRuntimeFixtureManifest(runtime, "nested/notice.txt");

        // The old Ready report accepted an empty or truncated list even though the source apphost
        // existed; the copied Game.exe then targeted a nonexistent Editor/ProjectForge.Editor.exe.
        async Task RejectManifest(byte[] bytes)
        {
            File.WriteAllBytes(manifest, bytes);
            var incomplete = await Scan(active);
            if (incomplete.CanExport || incomplete.HasProjectIssues ||
                !incomplete.Issues.Any(issue => issue.Code == "EXPORT_RUNTIME_MANIFEST"))
                throw new Exception("Incomplete or corrupt standalone runtime list passed readiness.");
            bool invalidRejected = false;
            try { _ = await ProjectService.ExportGameAsync(runtime, output, project, active); }
            catch (InvalidDataException) { invalidRejected = true; }
            if (!invalidRejected || !File.ReadAllBytes(manifest).SequenceEqual(bytes) ||
                !File.Exists(Path.Combine(runtime, "Editor", "ProjectForge.Editor.exe")) ||
                Directory.EnumerateFileSystemEntries(output).Any())
                throw new Exception("Invalid runtime list published a game or changed source.");
            Unchanged();
        }
        await RejectManifest([]);
        await RejectManifest("nested/notice.txt\n"u8.ToArray());
        await RejectManifest([0xff, 0x00]); // not valid UTF-8
        File.WriteAllLines(manifest, StandaloneRuntimeManifest.RequiredCoreFiles.Where(file => file != "ProjectForge.Editor.exe")
            .Append("nested/notice.txt"));
        await RejectManifest(File.ReadAllBytes(manifest));
        var incompleteWindow = new GameExportReadinessWindow(token =>
            ProjectService.InspectGameExportAsync(runtime, project, active, true, token), true);
        var incompleteChoice = incompleteWindow.ShowDialog<GameExportReadinessDecision?>(this);
        try
        {
            await Until(() => Find<TextBox>(incompleteWindow, "ExportReadinessReport").Text?.Contains("EXPORT_RUNTIME_MANIFEST", StringComparison.Ordinal) == true,
                "Actual incomplete runtime modal did not show the blocker.");
            var next = Find<Button>(incompleteWindow, "ExportReadinessContinue");
            if (next.IsEnabled || Find<Button>(incompleteWindow, "ExportReadinessInspect").IsEnabled)
                throw new Exception("Incomplete editor package permitted export or offered unrelated project inspection.");
            Click(next);
            if (!incompleteWindow.IsVisible) throw new Exception("Incomplete runtime export continued.");
            CaptureTestWindow(incompleteWindow, "export-readiness-incomplete-runtime");
            Click(Find<Button>(incompleteWindow, "ExportReadinessCancel"));
            if (await incompleteChoice is not null) throw new Exception("Incomplete runtime cancellation returned an export decision.");
        }
        finally { if (incompleteWindow.IsVisible) incompleteWindow.Close(); await incompleteChoice; }
        WriteRuntimeFixtureManifest(runtime, "nested/notice.txt");

        // Audio stays optional for the base package, but not for an installed backend or official release.
        string audioRuntime = Path.Combine(runtime, "Editor", "forge_audio.dll");
        string officialMarker = Path.Combine(runtime, "forge-build.txt");
        File.WriteAllText(officialMarker, "fixture");
        await RejectManifest(File.ReadAllBytes(manifest));
        File.Delete(officialMarker);
        File.WriteAllText(audioRuntime, "audio fixture");
        await RejectManifest(File.ReadAllBytes(manifest));
        WriteRuntimeFixtureManifest(runtime, "nested/notice.txt", "forge_audio.dll");
        if (!(await Scan(active)).CanExport) throw new Exception("Installed audio backend in manifest failed readiness.");
        File.Delete(audioRuntime);
        WriteRuntimeFixtureManifest(runtime, "nested/notice.txt");

        // A declared core file must be nonempty and a changed file after a valid report must still
        // fail actual packaging before any game directory is published.
        string core = Path.Combine(runtime, "Editor", "coreclr.dll");
        byte[] coreBytes = File.ReadAllBytes(core);
        if (!(await Scan(active)).CanExport) throw new Exception("Valid standalone core list did not pass readiness.");
        File.WriteAllBytes(core, []);
        var emptyCore = await Scan(active);
        if (emptyCore.CanExport || !emptyCore.Issues.Any(issue => issue.Code == "EXPORT_RUNTIME_FILE" && issue.Location == "Editor/coreclr.dll"))
            throw new Exception("Empty declared core runtime file passed readiness.");
        bool emptyCoreRejected = false;
        try { _ = await ProjectService.ExportGameAsync(runtime, output, project, active); }
        catch (InvalidDataException) { emptyCoreRejected = true; }
        if (!emptyCoreRejected || new FileInfo(core).Length != 0 || Directory.EnumerateFileSystemEntries(output).Any())
            throw new Exception("Empty core file was packaged or source changed.");
        File.WriteAllBytes(core, coreBytes);

        var dynamicActive = active with { Entities = [SceneBox2D.Write(actor, new SceneBox2D(16, 16, Dynamic: true)), disabled] };
        var physics = await Scan(dynamicActive);
        if (physics.CanExport || !physics.Issues.Any(i => i.Explanation == "PhysicsBuildRequired"))
            throw new Exception("Box2D requirement was not diagnosed.");
        var disabledPhysics = dynamicActive with { Entities = [dynamicActive.Entities[0] with { Enabled = false }, disabled] };
        if (!(await Scan(disabledPhysics)).CanExport)
            throw new Exception("Inactive physics was incorrectly treated as a missing solver requirement.");
        var invalidPortal = SceneBox2D.Write(actor, new SceneBox2D(16, 16, IsTrigger: true, TriggerAction: 7, TargetScene: Guid.NewGuid()));
        var portals = await Scan(active with { Entities = [invalidPortal, disabled] });
        if (portals.CanExport || !portals.Issues.Any(i => i.Code == "EXPORT_PORTALS"))
            throw new Exception("Invalid transition was not diagnosed.");
        var stale = await Scan(active with { SceneId = Guid.NewGuid() });
        if (stale.CanExport || !stale.HasProjectIssues || !stale.Issues.Any(i => i.Code == "EXPORT_SCENES"))
            throw new Exception("Stale active catalog incorrectly passed preflight.");
        // Invalid authored graph, but no writing of a substitute or deletion by the checker.
        string graph = Path.Combine(directory, ProjectService.SceneGraphRelative(second.SceneId));
        Directory.CreateDirectory(Path.GetDirectoryName(graph)!);
        File.WriteAllText(graph, "not a graph");
        byte[] invalidGraph = File.ReadAllBytes(graph);
        var graphBlocked = await Scan(active);
        if (graphBlocked.CanExport || !graphBlocked.HasProjectIssues || !File.ReadAllBytes(graph).SequenceEqual(invalidGraph))
            throw new Exception("Invalid graph preflight failed or changed graph.");
        File.Delete(graph);

        WriteRuntimeFixtureManifest(runtime, "nested\\notice.txt");
        ready = await Scan(active);
        var readyWindow = new GameExportReadinessWindow(token => ProjectService.InspectGameExportAsync(runtime, project, active, true, token), true);
        var choiceTask = readyWindow.ShowDialog<GameExportReadinessDecision?>(this);
        Guid? selectedEntry;
        try
        {
            await Task.Delay(80);
            var next = Find<Button>(readyWindow, "ExportReadinessContinue");
            await Until(() => next.IsEnabled, "Ready preflight did not permit choosing destination.");
            if (Find<TextBox>(readyWindow, "ExportReadinessReport").Text?.Contains(EditorLocalization.Get("ExportReadinessReadyHelp")) != true)
                throw new Exception("Ready export report omitted the full folder and fixed executable name guidance.");
            var picker = Find<ComboBox>(readyWindow, "ExportReadinessEntry");
            if (!picker.IsEnabled || picker.Items.Count != 2 || picker.SelectedIndex != 0 ||
                picker.SelectedItem?.ToString()?.Contains(first.Name) != true)
                throw new Exception("Project default startup selection lost after preflight.");
            picker.SelectedIndex = 1;
            // A fresh inspection must revoke the earlier report immediately and reflect actual repaired or missing files.
            var refresh = Find<Button>(readyWindow, "ExportReadinessRefresh");
            File.Delete(sourceImage);
            Click(refresh);
            if (next.IsEnabled || refresh.IsEnabled) throw new Exception("Stale export report was usable while rechecking");
            Click(next);
            if (!readyWindow.IsVisible) throw new Exception("Pending recheck allowed export");
            await Until(() => refresh.IsEnabled && Find<TextBox>(readyWindow, "ExportReadinessReport").Text?.Contains("EXPORT_ASSET_MISSING", StringComparison.Ordinal) == true,
                "Recheck did not observe missing asset");
            if (next.IsEnabled || picker.IsVisible) throw new Exception("Blocked recheck retained old scene approval");
            File.WriteAllBytes(sourceImage, image);
            Click(refresh);
            await Until(() => next.IsEnabled && refresh.IsEnabled, "Repaired asset did not pass recheck");
            if (picker.SelectedIndex != 0 || !picker.IsEnabled) throw new Exception("Recheck did not reset startup choice");
            picker.SelectedIndex = 1;
            CaptureTestWindow(readyWindow, "export-readiness-ready");
            Click(next);
            var choice = await choiceTask;
            if (choice is not { InspectProject: false, Entry: not null } || choice.Entry != second.SceneId)
                throw new Exception("Readiness selected wrong startup identity.");
            selectedEntry = choice.Entry;
        }
        finally { if (readyWindow.IsVisible) readyWindow.Close(); await choiceTask; }

        // Cancellation while scanning cannot accidentally enable, continue or publish.
        var scanEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationObserved = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var scanning = new GameExportReadinessWindow(async token =>
        {
            try { scanEntered.TrySetResult(true); await Task.Delay(Timeout.Infinite, token); return ready; }
            finally { cancellationObserved.TrySetResult(token.IsCancellationRequested); }
        }, false);
        var cancelled = scanning.ShowDialog<GameExportReadinessDecision?>(this);
        try
        {
            await scanEntered.Task.WaitAsync(TimeSpan.FromSeconds(5));
            var next = Find<Button>(scanning, "ExportReadinessContinue");
            Click(next);
            if (!scanning.IsVisible || next.IsEnabled) throw new Exception("Pending export check continued.");
            Click(Find<Button>(scanning, "ExportReadinessCancel"));
            if (await cancelled is not null || !await cancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5)))
                throw new Exception("Export scan cancellation was ignored.");
        }
        finally { if (scanning.IsVisible) scanning.Close(); await cancelled; }

        // A successful preflight is not a stale permission token: removing an asset must still fail actual export.
        File.Delete(Path.Combine(directory, asset));
        bool rejected = false;
        try { _ = await ProjectService.ExportGameAsync(runtime, output, project, active, selectedEntry); }
        catch (IOException) { rejected = true; }
        if (!rejected || Directory.EnumerateFileSystemEntries(output).Any())
            throw new Exception("Changed dependency escaped actual export validation or left partial output.");
        // A readable but corrupt replacement after Ready must also fail the actual packaging path.
        // Nonempty garbage specifically exercises decoding the actual staged copied bytes.
        foreach (byte[] corruptBytes in new[] { Array.Empty<byte>(), invalidImage })
        {
            File.WriteAllBytes(sourceImage, corruptBytes);
            bool invalidRejected = false;
            try { _ = await ProjectService.ExportGameAsync(runtime, output, project, active, selectedEntry); }
            catch (InvalidDataException error) when (error.Message.Contains(asset, StringComparison.Ordinal)) { invalidRejected = true; }
            if (!invalidRejected || Directory.EnumerateFileSystemEntries(output).Any() ||
                !File.ReadAllBytes(sourceImage).SequenceEqual(corruptBytes))
                throw new Exception("Actual export published a changed corrupt image or touched source.");
            Unchanged();
        }
        // Check the actual per-file bound as well; do not copy this oversized test file into staging.
        using (var oversized = File.Create(sourceImage))
            oversized.SetLength(SpriteImageValidation.MaxRuntimeFileBytes + 1);
        var tooLarge = await Scan(active);
        if (tooLarge.CanExport || !tooLarge.Issues.Any(i => i.Code == "EXPORT_SPRITE_INVALID" && i.Location == asset))
            throw new Exception("Oversized sprite passed readiness.");
        bool largeRejected = false;
        try { _ = await ProjectService.ExportGameAsync(runtime, output, project, active, selectedEntry); }
        catch (InvalidDataException error) when (error.Message.Contains(asset, StringComparison.Ordinal)) { largeRejected = true; }
        if (!largeRejected || Directory.EnumerateFileSystemEntries(output).Any() ||
            new FileInfo(sourceImage).Length != SpriteImageValidation.MaxRuntimeFileBytes + 1)
            throw new Exception("Actual export copied an oversized image or modified the source.");
        File.WriteAllBytes(sourceImage, image);
        string executable = await ProjectService.ExportGameAsync(runtime, output, project, active, selectedEntry);
        string data = Path.Combine(Path.GetDirectoryName(executable)!, "Data");
        var exported = await _projectService.OpenAsync(Path.Combine(data, "Project.forgeproj"));
        var exportedStart = await _projectService.LoadMainSceneAsync(exported);
        if (exported.DefaultScene != second.SceneId || exportedStart.Entities.Length != 2 ||
            !File.ReadAllBytes(Path.Combine(data, asset)).SequenceEqual(image) ||
            !File.ReadAllBytes(Path.Combine(data, otherAsset)).SequenceEqual(jpeg) ||
            File.Exists(Path.Combine(data, unused)) || new FileInfo(Path.Combine(directory, unused)).Length != 0 ||
            File.Exists(Path.Combine(data, "Prefabs", Path.GetFileName(prefab))) ||
            !File.ReadAllBytes(runtimeFile).SequenceEqual(File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(executable)!, "Editor", "nested", "notice.txt"))) ||
            StandaloneRuntimeManifest.RequiredCoreFiles.Any(file =>
                !File.ReadAllBytes(Path.Combine(runtime, "Editor", file)).SequenceEqual(
                    File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(executable)!, "Editor", file)))))
            throw new Exception("Ready export omitted live snapshot, disabled asset, required runtime file or chosen startup.");
        Unchanged();
    }
}
