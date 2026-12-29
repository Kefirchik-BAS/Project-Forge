using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text;
using ProjectForge.VisualLogic;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Race actual new-scene authoring in one project; exactly one authored UUID and file may win.</summary>
    private async Task VerifySceneNoReplaceAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Concurrent scene publication");
        for (int attempt = 0; attempt < 8; attempt++)
        {
            string name = $"Concurrent scene {attempt}";
            using var publicationBarrier = new Barrier(2);
            async Task<ForgeSceneManifest?> Publish()
            {
                if (!publicationBarrier.SignalAndWait(TimeSpan.FromSeconds(10)))
                    throw new Exception("Scene publication did not synchronize.");
                try { return await _projectService.CreateSceneAsync(project, name).ConfigureAwait(false); }
                catch (IOException) { return null; }
            }
            var firstWriter = Task.Factory.StartNew(Publish, TaskCreationOptions.LongRunning).Unwrap();
            var secondWriter = Task.Factory.StartNew(Publish, TaskCreationOptions.LongRunning).Unwrap();
            var published = (await Task.WhenAll(firstWriter, secondWriter)).OfType<ForgeSceneManifest>().ToArray();
            if (published.Length != 1)
                throw new Exception("Concurrent scene creation must publish exactly one scene.");
            var winner = published[0];
            var saved = await _projectService.LoadSceneAsync(project, Path.GetFileName(winner.SceneFilePath));
            if (saved.SceneId != winner.SceneId || saved.Name != name ||
                saved.SourceRevision != winner.SourceRevision ||
                saved.SourceRevision != Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(saved.SceneFilePath))) ||
                Directory.EnumerateFiles(Path.GetDirectoryName(saved.SceneFilePath)!, "*.tmp").Any())
                throw new Exception("Concurrent scene publication lost the winner bytes or leaked staging.");
        }
    }

    /// <summary>Exercise exact saved source revisions, stale editor writes, clean saves and explicit unsaved-edit decisions.</summary>
    private async Task VerifySaveRevisionsAsync(DirectoryInfo root)
    {
        await VerifySceneNoReplaceAsync(root);
        static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
        static byte[] Bytes(string path) => File.ReadAllBytes(path);
        static void AssertBytes(string path, byte[] expected, string message)
        {
            if (!Bytes(path).SequenceEqual(expected)) throw new Exception(message);
        }
        static async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 200; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(message);
        }
        void RenameDraft(string name)
        {
            RememberScene(); _currentScene = ProjectService.RenameScene(_currentScene!, name);
            ShowSceneChoices(); RefreshHierarchy();
        }

        var project = await _projectService.CreateAsync(root.FullName, "Save revision protection");
        var first = await _projectService.LoadMainSceneAsync(project);
        string manifest = project.ProjectFilePath, scenePath = first.SceneFilePath;
        if (project.SourceRevision != Hash(manifest) || first.SourceRevision != Hash(scenePath))
            throw new Exception("New project/scene revision was not captured from written bytes.");

        // A startup row may reuse its validated metadata only for the same current file bytes.
        // Compare both the ordinary path and the explicit fresh-snapshot path, including stale and invalid files.
        byte[] startupBytes = Bytes(scenePath);
        async Task<SceneCatalogRow[]> StartupRows()
        {
            var ordinary = await _projectService.ReadSceneRowsAsync(project);
            var fresh = await _projectService.ReadSceneRowsAsync(project, first);
            if (!ordinary.SequenceEqual(fresh) || first.SourceRevision != Convert.ToHexString(SHA256.HashData(startupBytes)))
                throw new Exception("Startup row revision optimization changed metadata or the acquired revision.");
            return fresh;
        }
        try
        {
            var unchanged = (await StartupRows()).Single();
            if (unchanged.Id != first.SceneId || unchanged.Name != first.Name)
                throw new Exception("Fresh startup row metadata was lost.");
            await _projectService.SaveSceneAsync(project, first with { Name = "Externally renamed startup" });
            if ((await StartupRows()).Single().Name != "Externally renamed startup")
                throw new Exception("Startup row blessed stale metadata after external rename.");
            File.WriteAllText(scenePath, "{invalid");
            var invalid = (await StartupRows()).Single();
            if (invalid.Id is not null || invalid.Name is not null)
                throw new Exception("Startup row reported a corrupt source as validated.");
            File.Delete(scenePath);
            if ((await StartupRows()).Length != 0)
                throw new Exception("Startup row retained a removed scene.");
            string startupRedirectTarget = Path.Combine(root.FullName, "startup-row-redirected.forgeScene");
            File.WriteAllBytes(startupRedirectTarget, startupBytes);
            bool startupLinked = false;
            try { File.CreateSymbolicLink(scenePath, startupRedirectTarget); startupLinked = true; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
            if (startupLinked && (await StartupRows()).Length != 0)
                throw new Exception("Startup row retained a redirected scene.");
            File.Delete(scenePath);
            File.Delete(startupRedirectTarget);
        }
        finally
        {
            if (File.Exists(scenePath)) File.Delete(scenePath);
            File.WriteAllBytes(scenePath, startupBytes);
        }
        if ((await StartupRows()).Single().Name != first.Name)
            throw new Exception("Startup row did not recover after restoration.");
        // Whitespace is legitimate source content and spans several streaming buffers.
        // Opening and clean Ctrl+S must neither normalize it nor rewrite the unchanged project manifest.
        File.AppendAllText(manifest, "\n   ");
        File.AppendAllText(scenePath, "\n" + new string(' ', 17000));
        byte[] manifestBytes = Bytes(manifest), firstBytes = Bytes(scenePath);
        await ShowProjectAsync(project);
        if (_currentProject?.SourceRevision != Hash(manifest) || _savedSceneRevision != Hash(scenePath) ||
            _currentScene?.SourceRevision != Hash(scenePath) || HasChanges)
            throw new Exception("Editor did not acquire the exact parsed disk revision.");
        if (!await SaveCurrentAsync() || HasChanges)
            throw new Exception("Clean checked save failed.");
        AssertBytes(manifest, manifestBytes, "Clean save rewrote project manifest.");
        AssertBytes(scenePath, firstBytes, "Clean save rewrote source formatting.");

        RenameDraft("First local edit");
        var firstDraft = _currentScene!;
        if (!HasChanges || !await SaveCurrentAsync() || HasChanges || !ReferenceEquals(_savedScene, firstDraft) ||
            _savedSceneRevision != Hash(scenePath) || (await _projectService.LoadMainSceneAsync(project)).Name != "First local edit")
            throw new Exception("Checked scene save did not mark the exact authored snapshot saved.");
        AssertBytes(manifest, manifestBytes, "Ordinary dirty scene save rewrote the project manifest.");
        if (File.ReadAllText(scenePath).Contains("source_revision", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Runtime-only revision leaked into scene JSON.");
        byte[] savedFirst = Bytes(scenePath);
        string savedRevision = _savedSceneRevision!;
        // Force a change after the temporary JSON has already been written, but before publication.
        // The real checked-write helper must reject it and clean only its staging file.
        string latePath = Path.Combine(root.FullName, "late-save-revision.forgeScene");
        File.WriteAllBytes(latePath, savedFirst);
        byte[] lateExternal = savedFirst.Concat(new byte[] { 10, 32, 32 }).ToArray();
        if (!await ProjectService.VerifyLateSaveConflictFixtureAsync(root.FullName, latePath, firstDraft,
                Hash(latePath), lateExternal))
            throw new Exception("Revision change during staging was not detected.");
        AssertBytes(latePath, lateExternal, "Late conflict overwrote the newly changed file.");
        if (Directory.EnumerateFiles(root.FullName, "late-save-revision.forgeScene.*.tmp").Any())
            throw new Exception("Late conflict left a staging file.");

        MoveHistory(false);
        if (!HasChanges) throw new Exception("Undo lost dirty state after checked save.");
        MoveHistory(true);
        if (HasChanges || !ReferenceEquals(_currentScene, firstDraft))
            throw new Exception("Redo did not restore saved snapshot identity.");

        // A second independent author writes the same UUID, same file. The editor must not overwrite those bytes.
        RenameDraft("Unsaved work from first editor");
        var retainedDraft = _currentScene!;
        var external = await _projectService.LoadMainSceneAsync(project);
        await _projectService.SaveSceneAsync(project, external with { Name = "External editor's work" });
        byte[] externalBytes = Bytes(scenePath);
        if (externalBytes.SequenceEqual(savedFirst) || await SaveCurrentAsync() ||
            !HasChanges || !ReferenceEquals(_currentScene, retainedDraft) || !ReferenceEquals(_savedScene, firstDraft) ||
            _savedSceneRevision != savedRevision ||
            StatusText.Text?.Contains(EditorLocalization.Get("SaveConflictScene"), StringComparison.Ordinal) != true)
            throw new Exception("Same-UUID external write was overwritten or hidden.");
        AssertBytes(scenePath, externalBytes, "Conflict changed the other editor's scene.");
        AssertBytes(manifest, manifestBytes, "Scene conflict rewrote the project.");
        CaptureEditorView("save-revision-conflict");
        if (Directory.EnumerateFiles(Path.GetDirectoryName(scenePath)!, "*.tmp").Any())
            throw new Exception("Conflict leaked a staging file.");
        MoveHistory(false);
        if (HasChanges || !ReferenceEquals(_currentScene, firstDraft))
            throw new Exception("Revision conflict corrupted undo.");
        MoveHistory(true);
        if (!HasChanges || !ReferenceEquals(_currentScene, retainedDraft))
            throw new Exception("Revision conflict corrupted redo.");

        // Selecting Save in the normal unsaved-changes dialog still fails safely and retains the draft.
        var second = await _projectService.CreateSceneAsync(project, "Other saved scene");
        async Task<bool> Navigate(string button)
        {
            var switching = SwitchSceneAsync(() => _projectService.LoadSceneAsync(project, Path.GetFileName(second.SceneFilePath)));
            await Until(() => OwnedWindows.Any(w => w.IsVisible && w.Title == EditorLocalization.Get("PendingTitle")),
                "Unsaved decision window did not appear.");
            var dialog = OwnedWindows.Single(w => w.IsVisible && w.Title == EditorLocalization.Get("PendingTitle"));
            dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(button))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return await switching.WaitAsync(TimeSpan.FromSeconds(10));
        }
        if (await Navigate("SaveNow") || !HasChanges || !ReferenceEquals(_currentScene, retainedDraft))
            throw new Exception("Failed checked save allowed switching and lost a draft.");
        if (await Navigate("Cancel") || !HasChanges || !ReferenceEquals(_currentScene, retainedDraft))
            throw new Exception("Cancel changed a conflicted draft.");
        AssertBytes(scenePath, externalBytes, "Switch/cancel overwrote external scene.");
        if (!await Navigate("SkipSave") || HasChanges || _currentScene?.SceneId != second.SceneId ||
            _savedSceneRevision != Hash(second.SceneFilePath))
            throw new Exception("Explicit discard did not open a new exact scene revision.");
        AssertBytes(scenePath, externalBytes, "Explicit discard changed disk scene.");

        // A checked save also detects an externally edited project manifest before touching either file.
        RenameDraft("Unsaved second scene");
        var secondDraft = _currentScene!;
        byte[] secondBytes = Bytes(second.SceneFilePath);
        var latestProject = await _projectService.OpenAsync(manifest);
        await _projectService.SaveAsync(latestProject with { Name = "External project settings" });
        byte[] externalManifest = Bytes(manifest);
        if (await SaveCurrentAsync() || !HasChanges || !ReferenceEquals(_currentScene, secondDraft) ||
            StatusText.Text?.Contains(EditorLocalization.Get("SaveConflictProject"), StringComparison.Ordinal) != true)
            throw new Exception("Stale project settings were silently overwritten.");
        AssertBytes(manifest, externalManifest, "Manifest conflict overwrote new project settings.");
        AssertBytes(second.SceneFilePath, secondBytes, "Manifest conflict wrote the scene.");
        MoveHistory(false); // clean in-memory snapshot
        if (HasChanges || await SaveCurrentAsync())
            throw new Exception("Clean save incorrectly blessed stale project bytes.");
        AssertBytes(manifest, externalManifest, "Clean save changed external project.");

        // Explicit manifest changes must retain a fresh source revision for the next ordinary save.
        var reopened = await _projectService.OpenAsync(manifest);
        await ShowProjectAsync(reopened);
        var currentProject = _currentProject!;
        var material = new ForgeMaterial { Id = Guid.NewGuid(), Name = "Revision material", Tint = "#AABBCC" };
        var changedProject = await ProjectService.SaveProjectRevisionAsync(currentProject,
            currentProject with { Materials = [material] });
        if (changedProject.SourceRevision != Hash(manifest) || File.ReadAllText(manifest).Contains("source_revision", StringComparison.OrdinalIgnoreCase))
            throw new Exception("Explicit project settings did not acquire their actual revision.");
        bool staleManifestRejected = false;
        byte[] currentManifestBytes = Bytes(manifest);
        try { _ = await ProjectService.SaveProjectRevisionAsync(currentProject, currentProject with { Name = "Stale edit" }); }
        catch (ForgeWriteConflictException error) when (error.Explanation == "SaveConflictProject") { staleManifestRejected = true; }
        if (!staleManifestRejected) throw new Exception("Stale explicit settings write succeeded.");
        AssertBytes(manifest, currentManifestBytes, "Stale explicit settings write replaced manifest.");

        await ShowProjectAsync(changedProject);
        var updatedStart = await _projectService.SetDefaultSceneAsync(_currentProject!, second.SceneId);
        if (updatedStart.SourceRevision != Hash(manifest) || updatedStart.DefaultScene != second.SceneId ||
            !updatedStart.Materials.SequenceEqual(changedProject.Materials))
            throw new Exception("Startup setting did not preserve materials and fresh manifest revision.");
        await ShowProjectAsync(updatedStart);
        RenameDraft("Second scene saved after startup edit");
        currentManifestBytes = Bytes(manifest);
        if (!await SaveCurrentAsync() || HasChanges || _savedSceneRevision != Hash(second.SceneFilePath))
            throw new Exception("Ordinary save was blocked after explicit startup/material change.");
        AssertBytes(manifest, currentManifestBytes, "Post-startup scene save rewrote the manifest.");

        // Newly created scenes have a revision even before reopening them through the catalog.
        if (!await SwitchSceneAsync(() => _projectService.CreateSceneAsync(_currentProject!, "Fresh scene")) ||
            _savedSceneRevision != Hash(_currentScene!.SceneFilePath))
            throw new Exception("Fresh scene did not acquire its saved revision.");
        RenameDraft("Fresh scene edited");
        if (!await SaveCurrentAsync() || HasChanges)
            throw new Exception("Fresh scene checked save failed.");

        // A redirected scene must not overwrite a target file. This fixture stays entirely inside the test directory.
        string livePath = _currentScene!.SceneFilePath;
        string redirected = Path.Combine(root.FullName, "revision-target-" + Guid.NewGuid().ToString("N") + ".forgeScene");
        byte[] liveBytes = Bytes(livePath);
        File.WriteAllBytes(redirected, liveBytes);
        bool linked = false;
        try
        {
            File.Delete(livePath);
            try { File.CreateSymbolicLink(livePath, redirected); linked = true; }
            catch (Exception error) when (OperatingSystem.IsWindows() && error is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
            {
                // Windows runners can lack Developer Mode / symlink privilege; the portable Linux probe covers this branch.
                File.WriteAllBytes(livePath, liveBytes);
            }
            if (linked)
            {
                RenameDraft("Never follow redirected scene");
                if (await SaveCurrentAsync() || !HasChanges ||
                    (File.GetAttributes(livePath) & FileAttributes.ReparsePoint) == 0)
                    throw new Exception("Checked save accepted a redirected source.");
                AssertBytes(redirected, liveBytes, "Checked save touched redirected target.");
                MoveHistory(false);
            }
        }
        finally
        {
            if (linked) { File.Delete(livePath); File.WriteAllBytes(livePath, liveBytes); }
            File.Delete(redirected);
        }
        if (HasChanges) throw new Exception("Save revision fixture left dirty editor state.");
        CaptureEditorView("save-revision-protection");
        await VerifyRecoveryCopyAsync(root);
        await VerifyRecoveryExtractionAsync(root);
    }

    /// <summary>A conflicted in-memory scene can be explicitly preserved, without blessing or modifying either source.</summary>
    private async Task VerifyRecoveryCopyAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(message);
        }
        static void SameFile(string path, byte[] bytes, string message)
        {
            if (!File.ReadAllBytes(path).SequenceEqual(bytes)) throw new Exception(message);
        }

        string copies = Directory.CreateDirectory(Path.Combine(root.FullName, "Recovery copies")).FullName;
        var project = await _projectService.CreateAsync(root.FullName, "Копия черновика");
        await ShowProjectAsync(project);
        var owner = _currentProject!;
        var saved = _savedScene!;
        string scenePath = saved.SceneFilePath, manifestPath = owner.ProjectFilePath;
        string? revision = _savedSceneRevision, projectRevision = owner.SourceRevision;
        if (RecoveryCopyMenu.IsEnabled || RecoveryConflictButton.IsVisible || HasChanges)
            throw new Exception("Recovery action available without an unsaved draft.");

        OnAddObjectClick(this, new RoutedEventArgs());
        RememberScene();
        var entity = _currentScene!.Entities.Single();
        _currentScene = ProjectService.RenameScene(SceneCheckpointAutosave.Write(_currentScene with
        {
            Entities = [ForgeSceneTransform2D.Write(entity with { Name = "Несохранённый объект" }, new(12.25, -5, 37, 1.5, 2))]
        }, true), "Несохранённая сцена");
        RefreshHierarchy(entity.Id);
        var draft = _currentScene!;
        if (!HasChanges || !RecoveryCopyMenu.IsEnabled || RecoveryConflictButton.IsVisible)
            throw new Exception("Proactive recovery entry or conflict-only shortcut state.");
        byte[] manifestBytes = File.ReadAllBytes(manifestPath);
        await _projectService.SaveSceneAsync(project, saved with { Name = "External author version" });
        byte[] externalBytes = File.ReadAllBytes(scenePath);

        if (await SaveCurrentAsync() || !HasChanges || !ReferenceEquals(_currentScene, draft) ||
            !RecoveryConflictButton.IsVisible || StatusText.Text?.Contains(EditorLocalization.Get("RecoveryConflictHint")) != true)
            throw new Exception("Scene conflict did not expose a recoverable draft.");
        CaptureEditorView("save-recovery-conflict");

        async Task<RecoveryCopyWindow> Open(bool shortcut)
        {
            if (shortcut) Click(RecoveryConflictButton);
            else RecoveryCopyMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(() => OwnedWindows.OfType<RecoveryCopyWindow>().Any(w => w.IsVisible), "Recovery dialog did not open.");
            return OwnedWindows.OfType<RecoveryCopyWindow>().Single(w => w.IsVisible);
        }
        async Task CloseDialog(RecoveryCopyWindow window)
        {
            Click(Find<Button>(window, "RecoveryCopyClose"));
            await Until(() => !window.IsVisible && !_confirming, "Recovery dialog did not close.");
        }

        var dialog = await Open(shortcut: true);
        if (dialog.Title != EditorLocalization.Get("RecoveryTitle") ||
            !Find<TextBox>(dialog, "RecoveryCopyPath").Text!.EndsWith(ProjectService.RecoveryExtension, StringComparison.OrdinalIgnoreCase))
            throw new Exception("Recovery dialog did not offer a localized unique destination.");
        await CloseDialog(dialog);
        if (Directory.EnumerateFiles(copies).Any() ||
            Directory.EnumerateFiles(root.FullName, "*" + ProjectService.RecoveryExtension).Any() ||
            !ReferenceEquals(_currentScene, draft) || !HasChanges)
            throw new Exception("Cancelling recovery wrote a file or discarded the draft.");

        dialog = await Open(shortcut: false);
        var input = Find<TextBox>(dialog, "RecoveryCopyPath");
        var save = Find<Button>(dialog, "RecoveryCopySave");
        var message = Find<TextBlock>(dialog, "RecoveryCopyMessage");
        async Task Reject(string path, string expected)
        {
            input.Text = path;
            Click(save);
            await Until(() => save.IsEnabled && message.Text?.Contains(EditorLocalization.Get(expected), StringComparison.Ordinal) == true,
                "Invalid recovery destination accepted or wrong error: " + message.Text);
            if (!dialog.IsVisible || dialog.WrittenPath is not null || !ReferenceEquals(_currentScene, draft) || !HasChanges)
                throw new Exception("Recovery failure discarded the draft or closed the dialog.");
        }

        await Reject("relative" + ProjectService.RecoveryExtension, "RecoveryInvalidPath");
        await Reject(Path.Combine(copies, "missing", "draft" + ProjectService.RecoveryExtension), "RecoveryMissingDirectory");
        await Reject(Path.Combine(Path.GetDirectoryName(manifestPath)!, "inside" + ProjectService.RecoveryExtension), "RecoveryOutsideProject");
        await Reject(scenePath, "RecoveryInvalidPath");

        string collision = Path.Combine(copies, "existing" + ProjectService.RecoveryExtension);
        File.WriteAllBytes(collision, [1, 2, 3, 4]);
        await Reject(collision, "RecoveryAlreadyExists");
        SameFile(collision, [1, 2, 3, 4], "Recovery overwrote a pre-existing file.");

        // Check a redirected intermediate directory, not just a redirected final filename.
        string physical = Directory.CreateDirectory(Path.Combine(copies, "physical", "nested")).FullName;
        string link = Path.Combine(copies, "redirect");
        bool linked = false;
        try
        {
            try { Directory.CreateSymbolicLink(link, Path.GetDirectoryName(physical)!); linked = true; }
            catch (Exception error) when (OperatingSystem.IsWindows() && error is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
            if (linked)
            {
                await Reject(Path.Combine(link, "nested", "unsafe" + ProjectService.RecoveryExtension), "RecoveryUnsafeDirectory");
                if (Directory.EnumerateFiles(physical).Any()) throw new Exception("Recovery wrote through a redirected parent.");
            }
        }
        finally { if (linked) Directory.Delete(link); }

        // A callback that became stale while the modal was open must not save a different draft.
        string stale = Path.Combine(copies, "stale" + ProjectService.RecoveryExtension);
        _currentScene = draft with { Name = "Another draft while modal open" };
        input.Text = stale; Click(save);
        await Until(() => save.IsEnabled && message.Text?.Contains(EditorLocalization.Get("RecoveryMissingDraft"), StringComparison.Ordinal) == true,
            "Stale recovery dialog wrote a different draft.");
        if (File.Exists(stale)) throw new Exception("Stale modal created a recovery file.");
        _currentScene = draft;

        string destination = Path.Combine(copies, "Мой черновик" + ProjectService.RecoveryExtension);
        var before = DateTimeOffset.UtcNow;
        input.Text = destination;
        Click(save);
        await Until(() => dialog.WrittenPath == destination && input.IsReadOnly && !save.IsEnabled, "Recovery copy not written.");
        if (message.Text != EditorLocalization.Get("RecoveryWrittenMessage"))
            throw new Exception("Recovery success did not explain that the source remains unsaved.");
        CaptureTestWindow(dialog, "save-recovery-copy");
        var copyPath = Find<Button>(dialog, "RecoveryCopyPathAction");
        if (!copyPath.IsVisible || !copyPath.IsEnabled) throw new Exception("Recovery path copy action unavailable.");
        Click(copyPath);
        await Until(() => copyPath.IsEnabled && (message.Text == EditorLocalization.Get("RecoveryPathCopied") ||
            message.Text == EditorLocalization.Get("RecoveryPathCopyFallback")), "Recovery path copy did not finish.");
        // Verify the exact value with the process-local Headless clipboard. A Windows system clipboard
        // is shared with other processes, so only check the action outcome and selectable fallback there.
        if (!OperatingSystem.IsWindows() && message.Text == EditorLocalization.Get("RecoveryPathCopied") &&
            dialog.Clipboard is { } clipboard && await clipboard.TryGetTextAsync() != destination)
            throw new Exception("Recovery path action copied the wrong value.");
        if (message.Text == EditorLocalization.Get("RecoveryPathCopyFallback") && Math.Abs(input.SelectionEnd - input.SelectionStart) != destination.Length)
            throw new Exception("Recovery path fallback did not select the path.");
        byte[] copyBytes = File.ReadAllBytes(destination);
        using (var json = JsonDocument.Parse(copyBytes))
        {
            var record = json.RootElement;
            var expected = JsonSerializer.SerializeToElement(draft, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower });
            var created = record.GetProperty("created_utc").GetDateTimeOffset();
            if (record.GetProperty("format").GetString() != "forge-scene-recovery" ||
                record.GetProperty("schema_version").GetInt32() != 1 ||
                record.GetProperty("project_id").GetGuid() != owner.ProjectId ||
                record.GetProperty("project_name").GetString() != owner.Name ||
                record.GetProperty("scene_id").GetGuid() != draft.SceneId ||
                record.GetProperty("scene_name").GetString() != draft.Name ||
                record.GetProperty("source_scene_file").GetString() != Path.GetFileName(scenePath) ||
                record.GetProperty("base_project_sha256").GetString() != projectRevision ||
                record.GetProperty("base_scene_sha256").GetString() != revision ||
                created < before || created > DateTimeOffset.UtcNow || created.Offset != TimeSpan.Zero ||
                !JsonElement.DeepEquals(expected, record.GetProperty("scene")) ||
                record.GetProperty("scene").TryGetProperty("scene_file_path", out _) ||
                record.GetProperty("scene").TryGetProperty("source_revision", out _))
                throw new Exception("Recovery did not preserve the exact scene JSON and source metadata.");
        }
        // Window-manager close after a successful write still reports the saved location.
        dialog.Close();
        await Until(() => !dialog.IsVisible && !_confirming, "Completed recovery window could not close.");
        if (StatusText.Text?.Contains(destination, StringComparison.Ordinal) != true ||
            !ReferenceEquals(_currentScene, draft) || !ReferenceEquals(_savedScene, saved) ||
            _savedSceneRevision != revision || !HasChanges || !UndoMenu.IsEnabled || !RecoveryConflictButton.IsVisible ||
            !Title!.StartsWith("* ", StringComparison.Ordinal))
            throw new Exception("Recovery marked the conflicted scene saved or changed its history.");
        SameFile(scenePath, externalBytes, "Recovery changed external scene bytes.");
        SameFile(manifestPath, manifestBytes, "Recovery changed project manifest.");
        // Two independent writes to the same new name cannot both publish. The losing write leaves no staging file.
        string concurrent = Path.Combine(copies, "concurrent" + ProjectService.RecoveryExtension);
        async Task<string?> Race(ForgeSceneManifest candidate)
        {
            try { await ProjectService.SaveSceneRecoveryCopyAsync(owner, candidate, revision, concurrent); return candidate.Name; }
            catch (IOException) { return null; }
        }
        var winners = await Task.WhenAll(Race(draft with { Name = "Writer A" }), Race(draft with { Name = "Writer B" }));
        using (var published = JsonDocument.Parse(File.ReadAllBytes(concurrent)))
            if (winners.Count(winner => winner is not null) != 1 ||
                published.RootElement.GetProperty("scene").GetProperty("name").GetString() != winners.Single(winner => winner is not null))
                throw new Exception("Concurrent recovery publications replaced one another.");
        if (Directory.EnumerateFiles(copies, "*.tmp", SearchOption.AllDirectories).Any())
            throw new Exception("Recovery left staging files.");
        MoveHistory(false);
        if (ReferenceEquals(_currentScene, draft)) throw new Exception("Recovery changed undo history.");
        MoveHistory(true);
        if (!ReferenceEquals(_currentScene, draft) || await SaveCurrentAsync())
            throw new Exception("Recovery changed redo history or blessed a stale revision.");
        SameFile(scenePath, externalBytes, "Ordinary save after recovery overwrote external scene.");

        // The second conflict is in the manifest, and the original scene no longer exists.
        // A recovery copy must still work without reading either source or recreating a missing source.
        var latest = await _projectService.OpenAsync(manifestPath);
        await _projectService.SaveAsync(latest with { Name = "External manifest version" });
        byte[] externalManifest = File.ReadAllBytes(manifestPath);
        File.Delete(scenePath);
        if (await SaveCurrentAsync() || !RecoveryConflictButton.IsVisible || !ReferenceEquals(_currentScene, draft))
            throw new Exception("Manifest or missing scene conflict did not retain the draft.");
        try
        {
            EditorLocalization.Apply("en");
            dialog = await Open(shortcut: true);
            if (dialog.Title != "Scene draft recovery copy" || Find<Button>(dialog, "RecoveryCopySave").Content?.ToString() != "Save copy")
                throw new Exception("Recovery dialog English localization missing.");
            string second = Path.Combine(copies, "second" + ProjectService.RecoveryExtension);
            Find<TextBox>(dialog, "RecoveryCopyPath").Text = second;
            Click(Find<Button>(dialog, "RecoveryCopySave"));
            await Until(() => dialog.WrittenPath == second, "Missing-source recovery did not complete.");
            await CloseDialog(dialog);
            if (File.Exists(scenePath) || !HasChanges || !ReferenceEquals(_currentScene, draft))
                throw new Exception("Recovery recreated a missing scene or discarded the draft.");
            SameFile(manifestPath, externalManifest, "Recovery overwrote external manifest.");
            SameFile(destination, copyBytes, "A later recovery changed the earlier copy.");
        }
        finally { EditorLocalization.Apply("ru"); File.WriteAllBytes(scenePath, externalBytes); }

        // Test fixture intentionally reopens the other author's version. No dirty/conflict action leaks to it.
        await ShowProjectAsync(project);
        if (HasChanges || RecoveryCopyMenu.IsEnabled || RecoveryConflictButton.IsVisible ||
            _currentScene?.Name != "External author version")
            throw new Exception("Recovery state leaked into a reopened scene.");
        Console.WriteLine("Draft recovery: actual conflict, menu/shortcut, cancel, invalid/redirected/existing destination, exact JSON, no-overwrite, undo/redo, missing source and RU/EN PASS");
    }
    /// <summary>Inspect a real recovery envelope and publish only its exact nested scene; never touch the original project.</summary>
    private async Task VerifyRecoveryExtractionAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string message)
        {
            for (int i = 0; i < 250; i++) { if (done()) return; await Task.Delay(20); }
            throw new Exception(message);
        }
        static void SameFile(string path, byte[] expected)
        {
            if (!File.ReadAllBytes(path).SequenceEqual(expected)) throw new Exception("Recovery extraction changed source: " + path);
        }

        string copies = Directory.CreateDirectory(Path.Combine(root.FullName, "Extraction copies")).FullName;
        var project = await _projectService.CreateAsync(root.FullName, "Recovery extraction");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var entity = new SceneSpritePresentation(80, 50, 0).Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Graph-owned entity" }, new(10, 20, 0, 1, 1)));
        await _projectService.SaveSceneAsync(project, scene with { Entities = [entity] });
        scene = await _projectService.LoadMainSceneAsync(project);
        var graph = SceneGraphDraft.Create("Recovery binding fixture", [], sceneEntities: ProjectService.GraphEntities(scene));
        var start = graph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var messageNode = graph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var opacity = graph.AddNode(GraphNodeTypes.SetOpacity, 240, 40);
        graph.SetProperties(opacity, "", entity.Id, 0);
        graph.Connect(start, "out", opacity); graph.Connect(opacity, "out", messageNode);
        await ProjectService.SaveSceneGraphAsync(project, scene, graph.Document, null);
        string manifest = project.ProjectFilePath, scenePath = scene.SceneFilePath;
        string graphPath = Path.Combine(Path.GetDirectoryName(manifest)!, ProjectService.SceneGraphRelative(scene.SceneId));
        byte[] manifestBytes = File.ReadAllBytes(manifest), graphBytes = File.ReadAllBytes(graphPath);
        var draft = SceneCheckpointAutosave.Write(scene with { Name = "Recovered scene", Entities = [] }, true);
        string recoveryPath = Path.Combine(copies, "draft" + ProjectService.RecoveryExtension);
        await ProjectService.SaveSceneRecoveryCopyAsync(project, draft, scene.SourceRevision, recoveryPath);
        // Same UUID, new source bytes, and a real existing graph bound to the entity missing in the recovered draft.
        await _projectService.SaveSceneAsync(project, scene with { Name = "External scene version" });
        byte[] externalBytes = File.ReadAllBytes(scenePath);
        await ShowProjectAsync(project);
        var active = _currentProject!;
        var activeScene = _currentScene!;
        string? activeRevision = _savedSceneRevision;
        if (!RecoveryExtractMenu.IsEnabled || HasChanges) throw new Exception("Extraction unavailable on a clean open project.");
        byte[] recoveryBytes = File.ReadAllBytes(recoveryPath);
        using var envelope = JsonDocument.Parse(recoveryBytes);
        byte[] exactScene = Encoding.UTF8.GetBytes(envelope.RootElement.GetProperty("scene").GetRawText());

        async Task<RecoveryExtractWindow> Open()
        {
            RecoveryExtractMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(() => OwnedWindows.OfType<RecoveryExtractWindow>().Any(w => w.IsVisible), "Recovery extraction dialog unavailable.");
            return OwnedWindows.OfType<RecoveryExtractWindow>().Single(w => w.IsVisible);
        }
        async Task CloseDialog(RecoveryExtractWindow dialog)
        {
            Click(Find<Button>(dialog, "RecoveryExtractClose"));
            await Until(() => !dialog.IsVisible && !_confirming, "Recovery extraction dialog did not close.");
        }
        async Task Inspect(RecoveryExtractWindow dialog, string source, bool allowed)
        {
            var field = Find<TextBox>(dialog, "RecoveryExtractSource");
            var feedback = Find<TextBlock>(dialog, "RecoveryExtractMessage");
            string expected = EditorLocalization.Get(allowed ? "RecoveryExtractReady" : "RecoveryExtractBlocked");
            field.Text = source;
            Click(Find<Button>(dialog, "RecoveryExtractInspect"));
            try { await Until(() => feedback.Text == expected, "Recovery inspection did not provide the expected identity result."); }
            catch (Exception error) { throw new Exception($"Recovery inspection result was '{feedback.Text}', expected '{expected}'.", error); }
            // Deterministically replay the platform-dependent notification order: the actual source
            // has not changed, but its delayed TextChanged arrives after the async result.
            field.RaiseEvent(new TextChangedEventArgs(TextBox.TextChangedEvent));
            if (feedback.Text != expected)
                throw new Exception("A same-text delayed notification erased the recovery inspection result.");
        }

        var dialog = await Open();
        var output = Find<TextBox>(dialog, "RecoveryExtractOutput");
        var extract = Find<Button>(dialog, "RecoveryExtractSave");
        if (output.IsEnabled || extract.IsEnabled) throw new Exception("Extraction enabled before inspection.");
        await Inspect(dialog, recoveryPath, true);
        string summary = Find<TextBox>(dialog, "RecoveryExtractSummary").Text!;
        var comparisonLabel = Find<TextBlock>(dialog, "RecoveryExtractComparison");
        if (!comparisonLabel.IsVisible || comparisonLabel.Text?.Contains(EditorLocalization.Get("RecoveryExtractDifferent")) != true ||
            !comparisonLabel.Text.Contains(EditorLocalization.Get("RecoveryExtractSame")) ||
            !summary.Contains(scene.SceneId.ToString("D")) || !summary.Contains(project.ProjectId.ToString("D")) ||
            !summary.Contains(scene.SourceRevision!) || !summary.Contains(activeRevision!) ||
            !summary.Contains(EditorLocalization.Get("RecoveryExtractDifferent")) ||
            !Find<TextBlock>(dialog, "RecoveryExtractWarnings").Text!.Contains(EditorLocalization.Get("RecoveryExtractGraphWarning")) || extract.IsEnabled)
            throw new Exception("Recovery comparison omitted source identities, digests, graph warning, or approval gate.");
        CaptureTestWindow(dialog, "recovery-extract-inspection");
        await CloseDialog(dialog);
        if (Directory.EnumerateFiles(copies, "*.forgeScene").Any() || !ReferenceEquals(activeScene, _currentScene))
            throw new Exception("Inspection/cancel extracted a file or changed the editor.");

        dialog = await Open();
        output = Find<TextBox>(dialog, "RecoveryExtractOutput");
        extract = Find<Button>(dialog, "RecoveryExtractSave");
        var acknowledge = Find<CheckBox>(dialog, "RecoveryExtractAcknowledge");
        var feedback = Find<TextBlock>(dialog, "RecoveryExtractMessage");
        await Inspect(dialog, recoveryPath, true);
        var sourceField = Find<TextBox>(dialog, "RecoveryExtractSource");
        string wrongSourceOutput = Path.Combine(copies, "wrong-source.forgeScene");
        output.Text = wrongSourceOutput; acknowledge.IsChecked = true;
        sourceField.RaiseEvent(new TextChangedEventArgs(TextBox.TextChangedEvent));
        if (acknowledge.IsChecked != true || !extract.IsEnabled)
            throw new Exception("A delayed same-text notification revoked valid recovery approval.");
        // The text setter can precede TextChanged. Even a direct click may not export the previously
        // approved envelope under a newly typed source path.
        sourceField.Text = Path.Combine(copies, "different" + ProjectService.RecoveryExtension);
        Click(extract);
        await Until(() => !extract.IsEnabled && acknowledge.IsChecked != true, "Changed source retained its prior recovery approval.");
        if (dialog.WrittenPath is not null || File.Exists(wrongSourceOutput))
            throw new Exception("A changed source extracted the older approved envelope.");
        await Inspect(dialog, recoveryPath, true);
        string forbidden = Path.Combine(Path.GetDirectoryName(manifest)!, "Scenes", "forbidden.forgeScene");
        output.Text = forbidden; acknowledge.IsChecked = true; Click(extract);
        await Until(() => feedback.Text?.Contains(EditorLocalization.Get("RecoveryOutsideProject")) == true, "Extraction accepted a project path.");
        if (File.Exists(forbidden)) throw new Exception("Extraction wrote inside the source project.");

        await Inspect(dialog, recoveryPath, true);
        string staleOutput = Path.Combine(copies, "stale.forgeScene");
        output.Text = staleOutput; acknowledge.IsChecked = true;
        // Exact bytes change, even though the envelope's semantic contents are unchanged.
        File.AppendAllText(recoveryPath, "\n ");
        recoveryBytes = File.ReadAllBytes(recoveryPath);
        Click(extract);
        await Until(() => feedback.Text?.Contains(EditorLocalization.Get("RecoveryExtractChanged")) == true, "Changed recovery file was not rejected.");
        if (File.Exists(staleOutput) || extract.IsEnabled) throw new Exception("Stale extraction published or retained old approval.");

        await Inspect(dialog, recoveryPath, true);
        string destination = Path.Combine(copies, "Извлечённая сцена.forgeScene");
        output.Text = destination; acknowledge.IsChecked = true; Click(extract);
        await Until(() => dialog.WrittenPath == destination && output.IsReadOnly, "Exact scene extraction did not complete.");
        if (!output.IsEnabled) throw new Exception("Extracted path cannot be selected/copied.");
        CaptureTestWindow(dialog, "recovery-extract-success");
        await CloseDialog(dialog);
        SameFile(destination, exactScene);
        SameFile(manifest, manifestBytes); SameFile(scenePath, externalBytes); SameFile(graphPath, graphBytes); SameFile(recoveryPath, recoveryBytes);
        if (!ReferenceEquals(activeScene, _currentScene) || _savedSceneRevision != activeRevision || HasChanges ||
            StatusText.Text?.Contains(destination, StringComparison.Ordinal) != true)
            throw new Exception("Extraction altered the editor or failed to report the new path.");

        // Actual service checks: mismatched projects / scenes, malformed and oversized documents, stale graph and no-overwrite publication.
        var valid = await ProjectService.InspectRecoveryAsync(active, recoveryPath);
        if (!valid.CanExtract || !valid.Warnings.Contains("RecoveryExtractGraphWarning"))
            throw new Exception("Recovery graph binding check was bypassed.");
        var other = await _projectService.CreateAsync(root.FullName, "Other recovery project");
        if ((await ProjectService.InspectRecoveryAsync(other, recoveryPath)).CanExtract)
            throw new Exception("Recovery was accepted against a different project UUID.");
        var replacement = JsonNode.Parse(externalBytes)!;
        replacement["scene_id"] = Guid.NewGuid().ToString();
        File.WriteAllText(scenePath, replacement.ToJsonString());
        try
        {
            if ((await ProjectService.InspectRecoveryAsync(active, recoveryPath)).CanExtract)
                throw new Exception("Recovery accepted a replaced source scene UUID.");
        }
        finally { File.WriteAllBytes(scenePath, externalBytes); }

        async Task RejectInput(string path)
        {
            bool refused = false;
            try { _ = await ProjectService.InspectRecoveryAsync(active, path); }
            catch (Exception error) when (error is IOException or InvalidDataException or JsonException or ArgumentException or InvalidOperationException)
            { refused = true; }
            if (!refused) throw new Exception("Invalid recovery input accepted.");
        }
        string invalid = Path.Combine(copies, "invalid" + ProjectService.RecoveryExtension);
        var malformed = JsonNode.Parse(recoveryBytes)!;
        malformed["scene_id"] = Guid.NewGuid().ToString();
        File.WriteAllText(invalid, malformed.ToJsonString());
        await RejectInput(invalid);
        File.WriteAllText(invalid, "{\"format\":\"forge-scene-recovery\"," + Encoding.UTF8.GetString(recoveryBytes)[1..]);
        await RejectInput(invalid);
        using (var large = new FileStream(invalid, FileMode.Create, FileAccess.Write))
            large.SetLength(ProjectService.RecoveryReadLimit + 1L);
        await RejectInput(invalid);
        File.Delete(invalid);

        string existing = Path.Combine(copies, "existing.forgeScene");
        File.WriteAllBytes(existing, [9, 8, 7]);
        async Task RejectOutput(RecoveryExtractPreview preview, string path)
        {
            bool refused = false;
            try { _ = await ProjectService.ExtractRecoverySceneAsync(active, preview, path); }
            catch (IOException) { refused = true; }
            if (!refused) throw new Exception("Unsafe or stale extraction published.");
        }
        await RejectOutput(valid, existing); SameFile(existing, [9, 8, 7]);
        string changedGraphOutput = Path.Combine(copies, "graph-stale.forgeScene");
        File.AppendAllText(graphPath, "\n ");
        byte[] changedGraph = File.ReadAllBytes(graphPath);
        await RejectOutput(valid, changedGraphOutput);
        if (File.Exists(changedGraphOutput)) throw new Exception("Changed graph revision was ignored.");
        SameFile(graphPath, changedGraph);
        var latest = await ProjectService.InspectRecoveryAsync(active, recoveryPath);
        string concurrent = Path.Combine(copies, "concurrent.forgeScene");
        async Task<bool> Race()
        {
            try { await ProjectService.ExtractRecoverySceneAsync(active, latest, concurrent); return true; }
            catch (IOException) { return false; }
        }
        var winners = await Task.WhenAll(Race(), Race());
        if (winners.Count(w => w) != 1) throw new Exception("Concurrent extraction overwrote a file.");
        SameFile(concurrent, exactScene);

        // Exercise the underlying publication with different payloads and a synchronized race.
        // The losing staging file must remain intact for its caller's ordinary cleanup.
        for (int attempt = 0; attempt < 16; attempt++)
        {
            string firstStage = Path.Combine(copies, $"первый-{attempt}.tmp");
            string secondStage = Path.Combine(copies, $"второй-{attempt}.tmp");
            string published = Path.Combine(copies, $"результат-{attempt}.forgeScene");
            byte[] firstPayload = [1, 2, 3], secondPayload = [4, 5, 6];
            File.WriteAllBytes(firstStage, firstPayload);
            File.WriteAllBytes(secondStage, secondPayload);
            using var publicationStartBarrier = new Barrier(2);
            bool Publish(string stage)
            {
                if (!publicationStartBarrier.SignalAndWait(TimeSpan.FromSeconds(10)))
                    throw new Exception("Publication race did not synchronize.");
                try { ProjectForge.Gameplay.AtomicFilePublication.MoveNoReplace(stage, published); return true; }
                catch (IOException) { return false; }
            }
            var firstWriter = Task.Factory.StartNew(() => Publish(firstStage), TaskCreationOptions.LongRunning);
            var secondWriter = Task.Factory.StartNew(() => Publish(secondStage), TaskCreationOptions.LongRunning);
            var publishedWinners = await Task.WhenAll(firstWriter, secondWriter);
            if (publishedWinners.Count(w => w) != 1)
                throw new Exception("Atomic publication admitted zero or two writers.");
            string winningStage = publishedWinners[0] ? firstStage : secondStage;
            string losingStage = publishedWinners[0] ? secondStage : firstStage;
            if (File.Exists(winningStage))
                throw new Exception("Published staging name remained.");
            SameFile(published, publishedWinners[0] ? firstPayload : secondPayload);
            SameFile(losingStage, publishedWinners[0] ? secondPayload : firstPayload);
            File.Delete(losingStage);
            File.Delete(published);
        }

        // A missing scene remains recoverable as a standalone file; no automatic destination is recreated.
        File.Delete(scenePath);
        try
        {
            var missing = await ProjectService.InspectRecoveryAsync(active, recoveryPath);
            if (!missing.CanExtract || !missing.Warnings.Contains("RecoveryExtractSceneUnavailable"))
                throw new Exception("Missing original scene could not be preserved.");
            string missingOutput = Path.Combine(copies, "missing-source.forgeScene");
            await ProjectService.ExtractRecoverySceneAsync(active, missing, missingOutput);
            SameFile(missingOutput, exactScene);
            if (File.Exists(scenePath)) throw new Exception("Extraction recreated the original scene.");
        }
        finally { File.WriteAllBytes(scenePath, externalBytes); }

        // A destination directory reparse point cannot be followed even if its target is in the test fixture.
        string physical = Directory.CreateDirectory(Path.Combine(copies, "physical")).FullName;
        string link = Path.Combine(copies, "redirect");
        bool linked = false;
        try
        {
            try { Directory.CreateSymbolicLink(link, physical); linked = true; }
            catch (Exception error) when (OperatingSystem.IsWindows() && error is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
            if (linked)
            {
                string linkedSource = Path.Combine(physical, "link" + ProjectService.RecoveryExtension);
                File.WriteAllBytes(linkedSource, recoveryBytes);
                await RejectInput(Path.Combine(link, Path.GetFileName(linkedSource)));
                latest = await ProjectService.InspectRecoveryAsync(active, recoveryPath);
                await RejectOutput(latest, Path.Combine(link, "unsafe.forgeScene"));
                if (Directory.EnumerateFiles(physical, "*.forgeScene").Any())
                    throw new Exception("Extraction followed a redirected destination.");
            }
        }
        finally { if (linked) Directory.Delete(link); }

        // English dialog and visible mismatch, not just translated dictionary entries.
        await ShowProjectAsync(other);
        try
        {
            EditorLocalization.Apply("en");
            dialog = await Open();
            await Inspect(dialog, recoveryPath, false);
            if (dialog.Title != "Extract scene draft" ||
                Find<Button>(dialog, "RecoveryExtractSave").Content?.ToString() != "Extract scene" ||
                !Find<TextBlock>(dialog, "RecoveryExtractWarnings").Text!.Contains(EditorLocalization.Get("RecoveryExtractWrongProject")) ||
                Find<Button>(dialog, "RecoveryExtractSave").IsEnabled)
                throw new Exception("Recovery extraction English/mismatch workflow failed.");
            await CloseDialog(dialog);
        }
        finally { EditorLocalization.Apply("ru"); }

        SameFile(manifest, manifestBytes); SameFile(scenePath, externalBytes); SameFile(graphPath, changedGraph); SameFile(recoveryPath, recoveryBytes);
        if (Directory.EnumerateFiles(copies, "*.tmp", SearchOption.AllDirectories).Any())
            throw new Exception("Recovery extraction left a staging file.");
        Console.WriteLine("Recovery extraction: actual inspection, UUID/revisions, graph warning, cancel/approval, no-overwrite/stale/symlink, exact JSON, missing source and RU/EN PASS");
    }

}

public sealed partial class ProjectService
{
    /// <summary>Test-only deterministic source change between staged serialization and the actual final revision check.</summary>
    internal static async Task<bool> VerifyLateSaveConflictFixtureAsync(string root, string path,
        ForgeSceneManifest draft, string revision, byte[] externalBytes)
    {
        try
        {
            _ = await WriteJsonRevisionAsync(root, path, draft, revision, "SaveConflictScene",
                () => File.WriteAllBytesAsync(path, externalBytes));
        }
        catch (ForgeWriteConflictException error) when (error.Explanation == "SaveConflictScene")
        { return true; }
        return false;
    }
}
