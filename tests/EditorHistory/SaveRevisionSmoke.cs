using System.Security.Cryptography;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise exact saved source revisions, stale editor writes, clean saves and explicit unsaved-edit decisions.</summary>
    private async Task VerifySaveRevisionsAsync(DirectoryInfo root)
    {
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
