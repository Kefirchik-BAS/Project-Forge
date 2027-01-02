using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Reject case-ambiguous Windows sprite output without dropping exact references or publishing files.</summary>
    private async Task VerifyExportSpriteCaseCollisionAsync(DirectoryInfo root)
    {
        string runtime = Directory.CreateDirectory(Path.Combine(root.FullName, "CaseCollisionRuntime")).FullName;
        Directory.CreateDirectory(Path.Combine(runtime, "Engine"));
        File.WriteAllText(Path.Combine(runtime, "Project Forge.exe"), "launcher fixture");
        File.WriteAllText(Path.Combine(runtime, "Engine", "forge_abi.dll"), "ABI fixture");
        WriteRuntimeFixtureManifest(runtime);
        string output = Directory.CreateDirectory(Path.Combine(root.FullName, "CaseCollisionOutput")).FullName;
        var project = await _projectService.CreateAsync(root.FullName, "Case collision sprites");
        var saved = await _projectService.LoadMainSceneAsync(project);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string upper = "Assets/Sprites/CaseProbe.png", lower = "Assets/Sprites/caseprobe.png";
        byte[] Png(SkiaSharp.SKColor color)
        {
            using var pixels = new SkiaSharp.SKBitmap(2, 2);
            pixels.Erase(color);
            using var encoded = pixels.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);
            return encoded.ToArray();
        }
        byte[] firstBytes = Png(SkiaSharp.SKColors.Red), secondBytes = Png(SkiaSharp.SKColors.Blue);
        string firstPath = Path.Combine(directory, upper), secondPath = Path.Combine(directory, lower);
        File.WriteAllBytes(firstPath, firstBytes);
        // Both actual distinct files on case-sensitive storage; on ordinary Windows
        // this is an alias spelling, which must also be rejected like mesh/audio.
        bool separateFiles = !File.Exists(secondPath);
        if (separateFiles) File.WriteAllBytes(secondPath, secondBytes);
        else secondBytes = firstBytes;
        byte[] beforeScene = File.ReadAllBytes(saved.SceneFilePath), beforeProject = File.ReadAllBytes(project.ProjectFilePath);
        var actor = ForgeSceneSprite2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "First sprite" }, upper);
        var other = new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Second sprite", Enabled = false };
        var baseline = saved with { Entities = [actor] };
        ForgeSceneManifest Hud(ForgeSceneManifest scene, string path) => SceneHud.Write(scene,
            new ProjectForge.GameUI.HudDocument { Version = 1, Texts = [], Images = [
                new ProjectForge.GameUI.HudImage { Id = Guid.NewGuid(), Text = "Icon",
                    AssetPath = path, Anchor = ProjectForge.GameUI.HudAnchor.TopLeft,
                    OffsetX = 0, OffsetY = 0, Width = 32, Height = 32, FontSize = 14, Color = "#FFFFFF" }] });
        ForgeSceneManifest Tile(ForgeSceneManifest scene, string path) =>
            new SceneTileMap(32, [new TileCell(0, 0, path)]).Write(scene);
        Task<GameExportReadiness> Scan(ForgeSceneManifest scene) =>
            ProjectService.InspectGameExportAsync(runtime, project, scene, true);
        var ordinary = baseline with { Entities = [actor, ForgeSceneSprite2D.Write(other, lower)] };
        var animated = baseline with { Entities = [actor, new SceneSpriteAnimation([lower], 6, true).Write(other)] };
        foreach (var ambiguous in new[] { ordinary, animated, Hud(baseline, lower), Tile(baseline, lower) })
        {
            var report = await Scan(ambiguous);
            var issue = report.Issues.SingleOrDefault(i => i.Code == "EXPORT_SPRITE_AMBIGUOUS");
            if (report.CanExport || !report.HasProjectIssues || report.HasInspectionIssues || report.Sprites != 2 ||
                report.IssueCount != 1 || issue is null ||
                issue.Explanation != "ExportReadinessSpriteAmbiguous" ||
                !issue.Location.Contains(upper, StringComparison.Ordinal) ||
                !issue.Location.Contains(lower, StringComparison.Ordinal))
                throw new Exception("Case-ambiguous ordinary/animation/HUD/tile sprite reference was not clearly blocked.");
        }
        bool refused = false;
        try { _ = await ProjectService.ExportGameAsync(runtime, output, project, ordinary); }
        catch (InvalidDataException error) when (error.Message.Contains(upper, StringComparison.Ordinal) &&
            error.Message.Contains(lower, StringComparison.Ordinal)) { refused = true; }
        if (!refused || Directory.EnumerateFileSystemEntries(output).Any())
            throw new Exception("Authoritative ambiguous sprite export published or staged output.");
        var normal = Tile(Hud(baseline with { Entities = [actor, new SceneSpriteAnimation([upper], 6, true).Write(other)] }, upper), upper);
        var clean = await Scan(normal);
        if (!clean.CanExport || clean.Sprites != 1 || clean.IssueCount != 0)
            throw new Exception("Exact duplicate sprite references did not remain deduplicated.");
        if (!File.ReadAllBytes(firstPath).SequenceEqual(firstBytes) ||
            !File.ReadAllBytes(secondPath).SequenceEqual(secondBytes) ||
            !File.ReadAllBytes(saved.SceneFilePath).SequenceEqual(beforeScene) ||
            !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(beforeProject) ||
            Directory.EnumerateFileSystemEntries(output).Any())
            throw new Exception("Sprite case collision checks changed the source project.");
        Console.WriteLine("Case-ambiguous sprite export: ordinary, animation, HUD and TileMap exact diagnostics, deduplication and no publication PASS");
    }

    /// <summary>Actual publication and success dialog, with injected desktop actions instead of executing a fixture.</summary>
    private async Task VerifyGameExportCompletionAsync(DirectoryInfo root)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string runtime=Directory.CreateDirectory(Path.Combine(root.FullName,"CompletionRuntime")).FullName;
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"launcher fixture");
        File.WriteAllText(Path.Combine(runtime,"Engine","forge_abi.dll"),"ABI fixture");
        WriteRuntimeFixtureManifest(runtime);
        string parent=Directory.CreateDirectory(Path.Combine(root.FullName,"CompletionOutput")).FullName;
        // Exact publication can choose a numbered folder; never infer the path from the project name.
        Directory.CreateDirectory(Path.Combine(parent,"Game"));
        var project=await _projectService.CreateAsync(root.FullName,"Completion game");
        var scene=await _projectService.LoadMainSceneAsync(project);
        byte[] source=File.ReadAllBytes(project.ProjectFilePath);
        GameExportCompletionReceipt? received=null;
        string executable=await ProjectService.ExportGameAsync(runtime,parent,project,scene,completion:receipt=>received=receipt);
        var receipt=received??throw new Exception("Export success did not capture publication receipt");
        string folder=Path.GetDirectoryName(executable)!;
        if(receipt.Executable!=Path.GetFullPath(executable)||receipt.Folder!=folder||!receipt.CanQuickLaunch||
            Path.GetFileName(folder)!="Game-2"||!File.Exists(executable))throw new Exception("Export completion selected wrong publication");
        int folderCalls=0,copyCalls=0,launchCalls=0;
        string? copied=null,opened=null,launched=null;
        GameExportSuccessWindow MakeDialog(GameExportCompletionReceipt value,bool platform=true)=>new(value,platform,
            p=>{folderCalls++;opened=p;return Task.FromResult(true);},p=>{copyCalls++;copied=p;return Task.FromResult(true);},
            p=>{launchCalls++;launched=p;});
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> done,string error){for(int i=0;i<200&&!done();i++)await Task.Delay(20);if(!done())throw new Exception(error);}
        var dialog=MakeDialog(receipt);
        var closed=dialog.ShowDialog(this);
        try
        {
            await Until(()=>dialog.IsVisible,"Export completion window did not open");
            var path=Find<TextBox>(dialog,"GameExportPublishedPath");var status=Find<TextBlock>(dialog,"GameExportSuccessStatus");
            var launch=Find<Button>(dialog,"GameExportLaunch");
            if(path.Text!=executable||!path.IsReadOnly||!launch.IsEnabled||folderCalls+copyCalls+launchCalls!=0)
                throw new Exception("Completion dialog opened wrong path or performed an automatic action");
            CaptureTestWindow(dialog,"game-export-completion");
            Click(Find<Button>(dialog,"GameExportCopyPath"));await Until(()=>copyCalls==1&&copied==executable,"Copy did not use exact published path");
            Click(Find<Button>(dialog,"GameExportOpenFolder"));await Until(()=>folderCalls==1&&opened==folder,"Open folder did not use exact published folder");
            Click(launch);await Until(()=>launchCalls==1&&launched==executable&&status.Text==L("GameExportLaunchRequested"),"Quick launch did not request exact executable");
            async Task Refuse(string reason)
            {
                Click(launch);await Until(()=>launch.IsEnabled&&status.Text==L("GameExportLaunchFailed"),reason);
                if(launchCalls!=1||!dialog.IsVisible)throw new Exception("Unsafe quick launch was invoked or export window discarded");
            }
            byte[] pristine=File.ReadAllBytes(executable),altered=pristine.ToArray();altered[0]^=1;File.WriteAllBytes(executable,altered);
            await Refuse("Changed executable was not rejected");File.WriteAllBytes(executable,pristine);
            string engine=Path.Combine(folder,"Engine","forge_abi.dll");var engineBytes=File.ReadAllBytes(engine);
            File.WriteAllText(engine,"changed");await Refuse("Changed executable dependency was not rejected");File.WriteAllBytes(engine,engineBytes);
            string extra=Path.Combine(folder,"extra.dll");File.WriteAllText(extra,"extra");await Refuse("Additional package file was not rejected");File.Delete(extra);
            string projectPath=Path.Combine(folder,"Data","Project.forgeproj");var projectBytes=File.ReadAllBytes(projectPath);
            File.Delete(projectPath);await Refuse("Missing package data was not rejected");File.WriteAllBytes(projectPath,projectBytes);
            // A nonregular replacement must fail without reading or executing it.
            File.Delete(executable);Directory.CreateDirectory(executable);await Refuse("Directory replacing launcher was not rejected");
            Directory.Delete(executable);
            bool linked=false;
            try{File.CreateSymbolicLink(executable,Path.Combine(runtime,"Project Forge.exe"));linked=true;}
            catch(Exception error)when(error is IOException or UnauthorizedAccessException or PlatformNotSupportedException){}
            if(linked)
            {
                try{await Refuse("Redirected launcher was not rejected");}
                finally{File.Delete(executable);}
            }
            File.WriteAllBytes(executable,pristine);
            Click(launch);await Until(()=>launchCalls==2&&status.Text==L("GameExportLaunchRequested"),"Restored exact package was not launchable");
            if(!source.SequenceEqual(File.ReadAllBytes(project.ProjectFilePath)))throw new Exception("Completion actions changed authored data");
        }
        finally{if(dialog.IsVisible)dialog.Close();await closed;}
        // C# packaging retains explicit export trust but does not permit the convenience launch.
        foreach(var value in new[]{GameExportCompletionReceipt.Capture(folder,executable,true),receipt})
        {
            int before=launchCalls;dialog=MakeDialog(value,platform:value.HasPackagedCSharp);
            closed=dialog.ShowDialog(this);
            try
            {
                var launch=Find<Button>(dialog,"GameExportLaunch");
                if(launch.IsEnabled||!Find<Button>(dialog,"GameExportOpenFolder").IsEnabled||!Find<Button>(dialog,"GameExportCopyPath").IsEnabled)
                    throw new Exception("Unsupported platform/C# quick launch was offered or folder/copy hidden");
                Click(launch);if(launchCalls!=before)throw new Exception("Unsupported quick launch callback executed");
            }
            finally{dialog.Close();await closed;}
        }
    }

    /// <summary>Exercise read-only export readiness, unrelated authoring files, stale inputs, true export and modal choices.</summary>
    private async Task VerifyExportReadinessAsync(DirectoryInfo root)
    {
        await VerifyExportSpriteCaseCollisionAsync(root);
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
            !corrupt.Issues.Any(i => i.Location == asset && i.SpritePath == asset) ||
            !corrupt.Issues.Any(i => i.Location == otherAsset && i.SpritePath == otherAsset))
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
            var spriteTargets = Find<ComboBox>(corruptWindow,"ExportReadinessSpriteTargets");
            var usesButton=Find<Button>(corruptWindow,"ExportReadinessSpriteUses");
            if(spriteTargets.Items.Count!=2||spriteTargets.SelectedIndex!=-1||usesButton.IsEnabled)
                throw new Exception("Blocked sprite repair did not require explicit typed choice.");
            Click(usesButton);
            if(!corruptWindow.IsVisible)throw new Exception("Unselected sprite repair closed the readiness window.");
            spriteTargets.SelectedItem=spriteTargets.Items.Cast<object>().Single(row=>row.ToString()!.EndsWith(" · "+asset,StringComparison.Ordinal));
            await Until(()=>usesButton.IsEnabled,"Exact corrupt sprite usage action unavailable.");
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
        // A later failure must not hide an earlier scene's exact compiler node (or vice versa).
        string firstGraph=Path.Combine(directory,ProjectService.SceneGraphRelative(first.SceneId));
        var semantic=MessageGraph("Ready");
        var badNode=semantic.Nodes.Single(n=>n.NodeTypeId==ProjectForge.VisualLogic.GraphNodeTypes.Message);
        semantic=semantic with{Nodes=semantic.Nodes.Select(n=>n.Id==badNode.Id?n with{
            Properties=new Dictionary<string,System.Text.Json.JsonElement>{{"text",System.Text.Json.JsonSerializer.SerializeToElement("")}}}:n).ToArray()};
        byte[] semanticBytes=ProjectForge.VisualLogic.GraphJson.Serialize(semantic);
        File.WriteAllBytes(firstGraph,semanticBytes);
        var graphBlocked = await Scan(active);
        var exactIssue=graphBlocked.Issues.SingleOrDefault(i=>i.InspectionTarget is {Kind:ProjectInspectionTargetKind.GraphNode} target&&target.SceneId==first.SceneId);
        if (graphBlocked.CanExport || !graphBlocked.HasProjectIssues || graphBlocked.Audio is not null ||
            exactIssue?.InspectionTarget is not {} exact||exact.ItemId!=badNode.Id||exact.Active||
            exact.GraphDigest!=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(semanticBytes))||
            !graphBlocked.Issues.Any(i=>i.InspectionTarget is {Kind:ProjectInspectionTargetKind.Scene} target&&target.SceneId==second.SceneId&&target.Active)||
            !File.ReadAllBytes(graph).SequenceEqual(invalidGraph)||!File.ReadAllBytes(firstGraph).SequenceEqual(semanticBytes))
            throw new Exception("Multi-scene graph readiness failed, hid a blocker or changed graph.");
        var blockedReview=new GameExportReadinessWindow(_=>Task.FromResult(graphBlocked),false,project.Name,active.Name);
        var blockedDecision=blockedReview.ShowDialog<GameExportReadinessDecision?>(this);
        try
        {
            var issues=Find<ListBox>(blockedReview,"ExportReadinessIssueRows");
            var openIssue=Find<Button>(blockedReview,"ExportReadinessOpenIssue");
            await Until(()=>issues.Items.OfType<GameExportIssue>().Any(i=>ReferenceEquals(i,exactIssue)),"Exact graph issue did not render.");
            issues.SelectedItem=exactIssue;
            await Until(()=>openIssue.IsEnabled,"Exact node navigation was unavailable.");
            Find<TextBox>(blockedReview,"ExportReadinessIssueSearch").Text="__not_current_issue__";
            await Until(()=>!openIssue.IsEnabled&&issues.SelectedItem is null,"Filtered diagnostics still authorize stale navigation.");
            Click(openIssue);
            if(!blockedReview.IsVisible)throw new Exception("A stale filtered issue opened a graph node.");
            Find<TextBox>(blockedReview,"ExportReadinessIssueSearch").Text="";
            await Until(()=>ReferenceEquals(issues.SelectedItem,exactIssue)&&openIssue.IsEnabled,"Issue filter did not restore the exact selected typed node.");
            Click(openIssue);
            if((await blockedDecision)?.InspectionTarget!=exact)throw new Exception("Export node repair lost its exact typed target.");
        }
        finally{if(blockedReview.IsVisible)blockedReview.Close();await blockedDecision;}
        var dirtyReview=new GameExportReadinessWindow(_=>Task.FromResult(graphBlocked),true,project.Name,active.Name);
        var dirtyDecision=dirtyReview.ShowDialog<GameExportReadinessDecision?>(this);
        try
        {
            var issues=Find<ListBox>(dirtyReview,"ExportReadinessIssueRows");
            await Until(()=>issues.Items.OfType<GameExportIssue>().Any(i=>ReferenceEquals(i,exactIssue)),"Dirty report did not render.");
            issues.SelectedItem=exactIssue;
            if(Find<Button>(dirtyReview,"ExportReadinessOpenIssue").IsEnabled||
                !Find<TextBlock>(dirtyReview,"ExportReadinessContext").Text!.Contains(EditorLocalization.Get("ExportReadinessDraftState")))
                throw new Exception("Dirty export report offered unsafe graph navigation or concealed draft state.");
            Click(Find<Button>(dirtyReview,"ExportReadinessSaveRecheck"));
            if((await dirtyDecision) is not {SaveAndRecheck:true,Entry:null}||
                !File.ReadAllBytes(second.SceneFilePath).SequenceEqual(beforeScene))
                throw new Exception("Save/recheck decision itself wrote scene bytes or approved export.");
        }
        finally{if(dirtyReview.IsVisible)dirtyReview.Close();await dirtyDecision;}
        File.Delete(firstGraph);File.Delete(graph);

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

        // The real File → Export entry offers targeted navigation even if unrelated authoring-only
        // prefab data is unreadable. Keep this isolated editor's active draft (and both files) intact.
        var savedActor=ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=actor.Name},asset);
        await _projectService.SaveSceneAsync(project,first with{Entities=[savedActor]});
        byte[] firstSaved=File.ReadAllBytes(first.SceneFilePath);
        File.WriteAllBytes(sourceImage,invalidImage);
        var host=new MainWindow();host.Opened-=host.RunSceneSmoke;host.Show();
        try
        {
            await host.ShowProjectAsync(await _projectService.OpenAsync(project.ProjectFilePath));
            if(!await host.SwitchSceneAsync(()=>_projectService.LoadSceneAsync(host._currentProject!,Path.GetFileName(second.SceneFilePath))))
                throw new Exception("Export sprite repair host failed to open exact second scene.");
            host.RememberScene();host._currentScene=host._currentScene! with{Entities=[actor,disabled]};
            var liveDraft=host._currentScene;host.RefreshHierarchy(disabled.Id);
            var menu=host.GetLogicalDescendants().OfType<MenuItem>().Single(item=>
                Equals(item.Header,EditorLocalization.Get("ExportGame")));
            menu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>host.OwnedWindows.OfType<GameExportReadinessWindow>().Any(w=>w.IsVisible),
                "Actual File Export did not open readiness.");
            var readiness=host.OwnedWindows.OfType<GameExportReadinessWindow>().Single(w=>w.IsVisible);
            var paths=Find<ComboBox>(readiness,"ExportReadinessSpriteTargets");
            var uses=Find<Button>(readiness,"ExportReadinessSpriteUses");
            await Until(()=>paths.Items.Cast<object>().Any(row=>row.ToString()!.EndsWith(" · "+asset,StringComparison.Ordinal)),
                "Actual corrupt export did not expose typed asset.");
            paths.SelectedItem=paths.Items.Cast<object>().Single(row=>row.ToString()!.EndsWith(" · "+asset,StringComparison.Ordinal));
            await Until(()=>uses.IsEnabled,"Actual corrupt sprite action unavailable.");
            Click(uses);
            await Until(()=>host.OwnedWindows.OfType<AssetAuditWindow>().Any(w=>w.IsVisible),
                "Export sprite usage did not open the existing audit.");
            var audit=host.OwnedWindows.OfType<AssetAuditWindow>().Single(w=>w.IsVisible);
            var resources=Find<ListBox>(audit,"AssetAuditList");
            var usageList=Find<ListBox>(audit,"SpriteUsageList");
            var openUsage=Find<Button>(audit,"SpriteUsageOpen");
            await Until(()=>resources.Items.Count==1&&usageList.Items.OfType<SpriteAssetUsage>().Count()==2,
                "Exact scoped export sprite audit lost live or saved use, or inspected unrelated authoring assets.");
            if(Find<TextBox>(audit,"AssetAuditDetail").Text?.StartsWith(asset,StringComparison.Ordinal)!=true||
                usageList.Items.OfType<SpriteAssetUsage>().Any(use=>use.Path!=asset))
                throw new Exception("Export audit inferred a different resource.");
            // Exercise the existing UUID search as an ordinary author would: narrow the virtualized
            // use list to one exact owning object, without assuming Windows realizes all rows at once.
            var usageSearch=Find<TextBox>(audit,"SpriteUsageSearch");
            usageSearch.Text=savedActor.Id.ToString("D");
            await Until(()=>usageList.Items.Count==1&&usageList.SelectedItem is SpriteAssetUsage denied&&
                denied.EntityId==savedActor.Id&&!openUsage.IsEnabled,"Dirty cross-scene export usage was offered.");
            var deniedUse=(SpriteAssetUsage)usageList.SelectedItem!;
            var deniedRows=usageList.ItemsSource;
            Click(openUsage);
            if(!audit.IsVisible||!ReferenceEquals(liveDraft,host._currentScene)||!host.HasChanges||
                !ReferenceEquals(deniedRows,usageList.ItemsSource)||!ReferenceEquals(deniedUse,usageList.SelectedItem))
                throw new Exception("Blocked cross-scene export usage changed the draft or rebuilt the list.");
            usageSearch.Text=actor.Id.ToString("D");
            await Until(()=>usageList.Items.Count==1&&usageList.SelectedItem is SpriteAssetUsage current&&
                current.EntityId==actor.Id&&current.SceneId==liveDraft!.SceneId&&openUsage.IsEnabled,
                "Exact active UUID search did not settle.");
            var activeUse=(SpriteAssetUsage)usageList.SelectedItem!;
            var exactRows=usageList.ItemsSource;
            // Delayed duplicate search/asset selection notifications must retain the exact projection and selection.
            usageSearch.RaiseEvent(new TextChangedEventArgs(TextBox.TextChangedEvent));
            resources.RaiseEvent(new SelectionChangedEventArgs(ListBox.SelectionChangedEvent,
                Array.Empty<object>(),Array.Empty<object>()));
            usageList.ScrollIntoView(activeUse);
            bool Hit(Control control)
            {
                var bounds=control.Bounds;
                return bounds.Width>10&&bounds.Height>10&&control.IsEffectivelyVisible&&
                    control.TranslatePoint(new Point(bounds.Width/2,bounds.Height/2),audit) is Point point&&
                    audit.InputHitTest(point) is Visual hit&&hit.GetSelfAndVisualAncestors().Contains(control);
            }
            bool ExactActiveUseReady()
            {
                audit.UpdateLayout();
                return ReferenceEquals(exactRows,usageList.ItemsSource)&&ReferenceEquals(activeUse,usageList.SelectedItem)&&
                    activeUse.SceneId==liveDraft!.SceneId&&activeUse.EntityId==actor.Id&&activeUse.Path==asset&&
                    usageList.ContainerFromItem(activeUse) is ListBoxItem { IsSelected:true } selectedRow&&Hit(selectedRow)&&
                    openUsage.IsEnabled&&Hit(openUsage);
            }
            string UsageState()
            {
                var selectedRow=usageList.ContainerFromItem(activeUse) as ListBoxItem;
                return $"query={usageSearch.Text}, rows={usageList.Items.Count}, same collection={ReferenceEquals(exactRows,usageList.ItemsSource)}, "+
                    $"selected={(usageList.SelectedItem as SpriteAssetUsage)?.EntityId}, target={activeUse.EntityId}, "+
                    $"container={selectedRow?.Bounds}, row selected={selectedRow?.IsSelected}, row hit={selectedRow is not null&&Hit(selectedRow)}, "+
                    $"button enabled={openUsage.IsEnabled}, button bounds={openUsage.Bounds}, button hit={Hit(openUsage)}, window={audit.Bounds}";
            }
            try { await Until(ExactActiveUseReady,"Exact active corrupt sprite use not realized, selected and hittable."); }
            catch(Exception error){throw new Exception($"{error.Message} {UsageState()}",error);}
            await Task.Delay(100);CaptureTestWindow(audit,"export-sprite-uses");
            if(!ExactActiveUseReady())throw new Exception("Exact active corrupt sprite selection did not remain stable after layout. "+UsageState());
            Click(openUsage);
            try
            {
                await Until(()=>!audit.IsVisible,"Confirmed exact active usage did not close the audit.");
                await Until(()=>!host._spriteAuditBusy&&host._selectedEntityId==actor.Id,
                    "Export usage did not navigate to exact current object.");
            }
            catch(Exception error)
            {
                throw new Exception($"{error.Message} Audit visible={audit.IsVisible}, busy={host._spriteAuditBusy}, owner enabled={host.IsEnabled}, "+
                    $"selected usage={(usageList.SelectedItem as SpriteAssetUsage)?.EntityId}, active scene={host._currentScene?.SceneId}, "+
                    $"selected object={host._selectedEntityId}, expected={actor.Id}, status={host.StatusText.Text}",error);
            }
            if(!ReferenceEquals(liveDraft,host._currentScene)||!host.HasChanges||!host.UndoMenu.IsEnabled||
                !File.ReadAllBytes(first.SceneFilePath).SequenceEqual(firstSaved)||
                !File.ReadAllBytes(sourceImage).SequenceEqual(invalidImage))
                throw new Exception("Export usage navigation wrote files, saved/discarded the draft or lost undo.");
            Unchanged();
            host.MoveHistory(false);
        }
        finally
        {
            foreach(var dialog in host.OwnedWindows.Where(window=>window.IsVisible).ToArray())dialog.Close();
            // The test owns this temporary host and draft; never save fixtures during cleanup.
            host._currentScene=host._savedScene;
            host.Close();
            File.WriteAllBytes(sourceImage,image);
        }
    }
}
