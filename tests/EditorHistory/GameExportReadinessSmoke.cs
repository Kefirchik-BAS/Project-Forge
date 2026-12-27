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
        File.WriteAllLines(manifest, ["nested/notice.txt"]);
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
        string asset = "Assets/Sprites/readiness.png", otherAsset = "Assets/Sprites/readiness-other.png";
        string spriteFolder = Directory.CreateDirectory(Path.Combine(directory, "Assets", "Sprites")).FullName;
        byte[] image = File.ReadAllBytes(Path.Combine("samples", "2D-Demo", "Assets", "Sprites", "crystal.png"));
        File.WriteAllBytes(Path.Combine(directory, asset), image);
        File.WriteAllBytes(Path.Combine(directory, otherAsset), image);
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
        File.WriteAllBytes(Path.Combine(directory, otherAsset), image);
        // Package path traversal and duplicate targets cannot pass the shared runtime manifest checks.
        File.WriteAllLines(manifest, ["../Project Forge.exe"]);
        var unsafeRuntime = await Scan(active);
        if (unsafeRuntime.CanExport || !unsafeRuntime.Issues.Any(i => i.Code == "EXPORT_RUNTIME_FILE"))
            throw new Exception("Unsafe runtime package path passed preflight.");
        File.WriteAllLines(manifest, ["nested/notice.txt", "NESTED/notice.txt"]);
        var duplicate = await Scan(active);
        if (duplicate.CanExport || !duplicate.Issues.Any(i => i.Code == "EXPORT_RUNTIME_MANIFEST"))
            throw new Exception("Duplicate runtime output passed preflight.");
        File.WriteAllLines(manifest, ["nested/notice.txt"]);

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

        ready = await Scan(active);
        var readyWindow = new GameExportReadinessWindow(_ => Task.FromResult(ready), true);
        var choiceTask = readyWindow.ShowDialog<GameExportReadinessDecision?>(this);
        Guid? selectedEntry;
        try
        {
            await Task.Delay(80);
            var next = Find<Button>(readyWindow, "ExportReadinessContinue");
            await Until(() => next.IsEnabled, "Ready preflight did not permit choosing destination.");
            var picker = Find<ComboBox>(readyWindow, "ExportReadinessEntry");
            if (!picker.IsEnabled || picker.Items.Count != 2 || picker.SelectedIndex != 0 ||
                picker.SelectedItem?.ToString()?.Contains(first.Name) != true)
                throw new Exception("Project default startup selection lost after preflight.");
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
        File.WriteAllBytes(Path.Combine(directory, asset), image);
        string executable = await ProjectService.ExportGameAsync(runtime, output, project, active, selectedEntry);
        string data = Path.Combine(Path.GetDirectoryName(executable)!, "Data");
        var exported = await _projectService.OpenAsync(Path.Combine(data, "Project.forgeproj"));
        var exportedStart = await _projectService.LoadMainSceneAsync(exported);
        if (exported.DefaultScene != second.SceneId || exportedStart.Entities.Length != 2 ||
            !File.Exists(Path.Combine(data, asset)) || !File.Exists(Path.Combine(data, otherAsset)) ||
            File.Exists(Path.Combine(data, "Prefabs", Path.GetFileName(prefab))) ||
            !File.Exists(Path.Combine(Path.GetDirectoryName(executable)!, "Editor", "nested", "notice.txt")))
            throw new Exception("Ready export omitted live snapshot, disabled asset, runtime file or chosen startup.");
        Unchanged();
    }
}
