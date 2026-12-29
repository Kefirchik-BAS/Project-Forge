using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Only temporary fixtures: cancel, replace a confirmed project before deletion, reject changed bytes and unsafe paths, then explicitly delete the exact fixture.</summary>
    private async Task VerifyRecentDeletionGuardAsync()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; ++i) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var temp = Directory.CreateTempSubdirectory("ForgeRecentDelete-");
        var project = await _projectService.CreateAsync(temp.FullName, "Confirmed");
        var replacement = await _projectService.CreateAsync(temp.FullName, "Replacement");
        string folder = Path.GetDirectoryName(project.ProjectFilePath)!;
        string spare = Path.Combine(temp.FullName, "Original");
        string sentinel = Path.Combine(folder, "user-work.txt");
        File.WriteAllText(sentinel, "original work");
        Window? dialog = null;
        void Select(RecentProjectEntry item)
        {
            _recentProjectItems.Add(item); RecentProjectsList.SelectedItem = item;
        }
        RecentProjectEntry Known(ForgeProjectManifest p) =>
            new(p.Name, p.ProjectFilePath, DateTime.UtcNow, p.ProjectId);
        async Task OpenClaim(RecentProjectEntry item)
        {
            Select(item); Click(DeleteRecentProjectButton);
            await Until(() => OwnedWindows.Any(w => w.Title == EditorLocalization.Get("DeleteProjectTitle") && w.IsVisible), "Delete confirmation did not open.");
            dialog = OwnedWindows.Single(w => w.Title == EditorLocalization.Get("DeleteProjectTitle") && w.IsVisible);
            if (dialog.GetVisualDescendants().OfType<TextBlock>().Single(x => x.Name == "DeleteProjectPath").Text != Path.GetDirectoryName(item.ProjectFilePath))
                throw new Exception("Delete confirmation did not show the exact directory path.");
        }
        async Task FinishDialog(string button)
        {
            Click(dialog!.GetVisualDescendants().OfType<Button>().Single(x => x.Name == button));
            await Until(() => !dialog!.IsVisible && !_deletingRecent && IsEnabled, "Delete confirmation did not finish.");
            dialog = null;
        }
        async Task Reject(RecentProjectEntry item, string key)
        {
            Select(item); Click(DeleteRecentProjectButton);
            await Until(() => !_deletingRecent && WelcomeStatusArea.IsVisible &&
                WelcomeStatusText.Text!.Contains(EditorLocalization.Get(key), StringComparison.Ordinal), "Unsafe recent deletion had no localized warning.");
            if (OwnedWindows.Any(w => w.Title == EditorLocalization.Get("DeleteProjectTitle") && w.IsVisible))
                throw new Exception("Unsafe recent deletion opened destructive confirmation.");
        }
        try
        {
            // Old entries deliberately require a real successful reopen; reopening records the exact identity.
            var legacy = new RecentProjectEntry(project.Name, project.ProjectFilePath, DateTime.UtcNow);
            await Reject(legacy, "DeleteProjectReopen");
            Select(legacy);
            Click(OpenRecentProjectButton);
            await Until(() => !_switching && _currentProject?.ProjectId == project.ProjectId,
                "Legacy recent did not open through the launcher button.");
            if (_currentProject?.ProjectId != project.ProjectId ||
                _recentProjects.Load().Single(x => x.ProjectFilePath == project.ProjectFilePath).ProjectId != project.ProjectId)
                throw new Exception("Reopening legacy recent project did not persist its UUID.");
            OnCloseProjectClick(this, new RoutedEventArgs());
            await Until(() => _currentProject is null && WelcomePanel.IsVisible, "Reopened fixture did not return to the launcher.");
            await Reject(Known(project) with { ProjectId = replacement.ProjectId }, "DeleteProjectChanged");

            // The UUID is a stable identity, not a byte revision: normal saved edits may change the manifest.
            File.AppendAllText(project.ProjectFilePath, "\n");
            Select(Known(project));
            Click(OpenRecentProjectButton);
            await Until(() => !_switching && _currentProject?.ProjectId == project.ProjectId,
                "Same project UUID no longer reopened after the manifest changed.");
            OnCloseProjectClick(this, new RoutedEventArgs());
            await Until(() => _currentProject is null && WelcomePanel.IsVisible, "Known project did not return to the launcher.");

            // Moving a project away and creating another at its former path must not silently retarget
            // the existing recent shortcut, even when both manifests and startup scenes are valid.
            string replacementFolder = Path.GetDirectoryName(replacement.ProjectFilePath)!;
            var recent = _recentProjects.Load().Single(x => x.ProjectFilePath == project.ProjectFilePath);
            byte[] originalManifest = File.ReadAllBytes(project.ProjectFilePath);
            byte[] originalScene = File.ReadAllBytes(Path.Combine(folder, "Scenes", "Main.forgeScene"));
            byte[] replacementManifest = File.ReadAllBytes(replacement.ProjectFilePath);
            byte[] replacementScene = File.ReadAllBytes(Path.Combine(replacementFolder, "Scenes", "Main.forgeScene"));
            Directory.Move(folder, spare);
            Directory.Move(replacementFolder, folder);
            foreach (string language in new[] { "ru", "en" })
            {
                EditorLocalization.Apply(language);
                var recentsBefore = _recentProjects.Load().ToArray();
                Select(recent);
                Click(OpenRecentProjectButton);
                await Until(() => !_switching && (_currentProject is not null || WelcomeStatusArea.IsVisible),
                    "Stale recent open did not finish.");
                if (_currentProject is not null || !WelcomePanel.IsVisible ||
                    !WelcomeStatusText.Text!.Contains(EditorLocalization.Get("RecentProjectIdentityChanged"), StringComparison.Ordinal) ||
                    !_recentProjects.Load().SequenceEqual(recentsBefore) ||
                    !File.ReadAllBytes(Path.Combine(spare, "Project.forgeproj")).SequenceEqual(originalManifest) ||
                    !File.ReadAllBytes(Path.Combine(spare, "Scenes", "Main.forgeScene")).SequenceEqual(originalScene) ||
                    !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(replacementManifest) ||
                    !File.ReadAllBytes(Path.Combine(folder, "Scenes", "Main.forgeScene")).SequenceEqual(replacementScene))
                    throw new Exception("Stale recent open selected the replacement, changed recents/files, or failed to warn.");
                await Until(() => WelcomeStatusArea.Bounds.Height > 0 && WelcomeStatusText.Bounds.Height > 0,
                    "Stale recent open warning did not lay out visibly.");
                await Task.Delay(150);
                CaptureTestWindow(this, "launcher-stale-recent-open-" + language);
            }
            // This is the exact path handler invoked after the explicit platform file picker returns.
            // Unlike a recent shortcut, an explicit choice deliberately accepts the new project UUID.
            await OpenProjectPathAsync(project.ProjectFilePath);
            if (_currentProject?.ProjectId != replacement.ProjectId ||
                _recentProjects.Load().Single(x => x.ProjectFilePath == project.ProjectFilePath).ProjectId != replacement.ProjectId)
                throw new Exception("Explicit project selection could not intentionally open the new UUID.");
            OnCloseProjectClick(this, new RoutedEventArgs());
            await Until(() => _currentProject is null && WelcomePanel.IsVisible, "Replacement did not close normally.");
            Directory.Move(folder, replacementFolder);
            Directory.Move(spare, folder);
            _recentProjects.Add(project.Name, project.ProjectFilePath, project.ProjectId);
            RefreshRecentProjects();
            EditorLocalization.Apply("ru");

            await OpenClaim(Known(project));
            await Task.Delay(150);
            CaptureTestWindow(dialog!, "launcher-confirm-delete-path");
            await FinishDialog("DeleteProjectCancel");
            if (!File.Exists(sentinel)) throw new Exception("Cancel removed fixture files.");

            // Whole different project at the same path while the user is deciding.
            await OpenClaim(Known(project));
            Directory.Move(folder, spare);
            Directory.Move(Path.GetDirectoryName(replacement.ProjectFilePath)!, folder);
            string newerWork = Path.Combine(folder, "new-owner-work.txt");
            File.WriteAllText(newerWork, "replacement work");
            await FinishDialog("DeleteProjectConfirm");
            if (!File.Exists(newerWork) || !File.Exists(Path.Combine(spare, "user-work.txt")) ||
                !WelcomeStatusText.Text!.Contains(EditorLocalization.Get("DeleteProjectChanged"), StringComparison.Ordinal))
                throw new Exception("Confirmed deletion removed a replacement project or failed to warn.");
            Directory.Move(folder, Path.GetDirectoryName(replacement.ProjectFilePath)!);
            Directory.Move(spare, folder);

            // Same UUID, changed manifest digest: an existing confirmation no longer applies.
            EditorLocalization.Apply("en");
            await OpenClaim(Known(project));
            byte[] before = File.ReadAllBytes(project.ProjectFilePath);
            File.AppendAllText(project.ProjectFilePath, "\n");
            await FinishDialog("DeleteProjectConfirm");
            await Until(() => WelcomeStatusArea.Bounds.Height > 0 && WelcomeStatusText.Bounds.Height > 0,
                "Stale-delete warning did not lay out visibly.");
            await Task.Delay(150);
            CaptureTestWindow(this, "launcher-stale-delete-en");
            if (!File.Exists(sentinel) || File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(before) ||
                !WelcomeStatusText.Text!.Contains(EditorLocalization.Get("DeleteProjectChanged"), StringComparison.Ordinal))
                throw new Exception("Changed manifest revision was deleted or English notice was missing.");
            EditorLocalization.Apply("ru");

            // A redirected ancestor is never a deletable path. Windows may disallow creation of test symlinks.
            string redirect = Path.Combine(temp.FullName, "Redirect");
            bool linked = false;
            try { Directory.CreateSymbolicLink(redirect, folder); linked = true; }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or PlatformNotSupportedException) { }
            if (linked)
            {
                try { await Reject(Known(project) with { ProjectFilePath = Path.Combine(redirect, "Project.forgeproj") }, "DeleteProjectChanged"); }
                finally { Directory.Delete(redirect); }
            }
            if (!File.Exists(sentinel)) throw new Exception("Redirected deletion modified the real project.");
            if (linked)
            {
                // Refuse nested external redirects, including one introduced while confirmation is open.
                string nested = Path.Combine(folder, "External");
                string externalSentinel = Path.Combine(Path.GetDirectoryName(replacement.ProjectFilePath)!, "outside-work.txt");
                File.WriteAllText(externalSentinel, "outside work");
                Directory.CreateSymbolicLink(nested, Path.GetDirectoryName(replacement.ProjectFilePath)!);
                try { await Reject(Known(project), "DeleteProjectChanged"); }
                finally { Directory.Delete(nested); }
                await OpenClaim(Known(project));
                Directory.CreateSymbolicLink(nested, Path.GetDirectoryName(replacement.ProjectFilePath)!);
                try
                {
                    await FinishDialog("DeleteProjectConfirm");
                    if (!File.Exists(externalSentinel) || !File.Exists(sentinel) ||
                        !WelcomeStatusText.Text!.Contains(EditorLocalization.Get("DeleteProjectChanged"), StringComparison.Ordinal))
                        throw new Exception("A new nested redirect was not safely rejected after confirmation.");
                }
                finally { Directory.Delete(nested); }
            }

            await OpenClaim(Known(project));
            await FinishDialog("DeleteProjectConfirm");
            if (Directory.Exists(folder) || !File.Exists(replacement.ProjectFilePath) ||
                _recentProjects.Load().Any(x => x.ProjectFilePath == project.ProjectFilePath))
                throw new Exception("Exact authorized fixture deletion did not remove only its own folder and shortcut.");
        }
        finally
        {
            dialog?.Close(false);
            _recentProjects.Remove(project.ProjectFilePath);
            RefreshRecentProjects();
            EditorLocalization.Apply("ru");
            temp.Delete(true);
        }
    }

    /// <summary>Exercise the actual welcome catalog and launcher outcome, including unavailable and cancelled drafts.</summary>
    /// <summary>Exercise the curated route through the actual launcher without creating or changing any project.</summary>
    private async Task VerifyFirstProjectRecommendationsAsync()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; ++i) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }

        var originalSelection = ProjectTemplateChoice.SelectedItem;
        string? originalName = ProjectNameInput.Text;
        bool questEnabled = TemplateQuestLabOption.IsEnabled, demoEnabled = TemplateDemoOption.IsEnabled,
            dialogueEnabled = TemplateDialogueLabOption.IsEnabled, relayEnabled = TemplateTimedRelayOption.IsEnabled;
        ProjectTemplateBrowserWindow? modal = null;
        try
        {
            // Fixed local availability fixture; missing starters must not appear as recommendations.
            TemplateQuestLabOption.IsEnabled = true;
            TemplateDemoOption.IsEnabled = false;
            TemplateDialogueLabOption.IsEnabled = true;
            TemplateTimedRelayOption.IsEnabled = true;
            EditorLocalization.Apply("ru");
            ProjectTemplateChoice.SelectedItem = TemplateEmptyOption;
            ProjectNameInput.Text = "Моя первая игра";
            RefreshTemplateSummary();
            if (ProjectTemplateSummary.Text?.Contains(EditorLocalization.Get("TemplateFirstLauncherHint")) != true)
                throw new Exception("Launcher did not guide a new author to the catalog.");

            async Task Open()
            {
                Click(BrowseProjectTemplates);
                await Until(() => OwnedWindows.OfType<ProjectTemplateBrowserWindow>().Any(w => w.IsVisible), "First-project catalog did not open.");
                modal = OwnedWindows.OfType<ProjectTemplateBrowserWindow>().Single(w => w.IsVisible);
            }

            await Open();
            var list = Find<ListBox>(modal!, "TemplateCatalogList");
            var category = Find<ComboBox>(modal!, "TemplateCatalogCategory");
            var search = Find<TextBox>(modal!, "TemplateCatalogSearch");
            var choose = Find<Button>(modal!, "TemplateCatalogChoose");
            var steps = Find<TextBlock>(modal!, "TemplateCatalogFirstSteps");
            string[] Expected = ["TemplateQuestLabOption", "TemplateDialogueLabOption", "TemplateTimedRelayOption", "TemplateEmptyOption"];
            await Until(() => list.Items.OfType<ProjectTemplateEntry>().Select(row => row.Id).SequenceEqual(Expected),
                "Default catalog did not show only the available curated 2D starters in order.");
            if (category.SelectedItem?.ToString() != EditorLocalization.Get("TemplateCatalogRecommended") ||
                list.SelectedItem is not ProjectTemplateEntry { Id: "TemplateEmptyOption" })
                throw new Exception("Curated view did not preserve the current template.");
            list.SelectedItem = list.Items.OfType<ProjectTemplateEntry>().First();
            await Until(() => steps.IsVisible && steps.Text?.Contains("F5") == true && steps.Text.Contains("без C#"),
                "Recommended quest omitted the first-project guidance.");
            modal!.Width = modal.MinWidth; modal.Height = modal.MinHeight;
            await Until(() => steps.Bounds.Height > 0 && choose.Bounds.Height > 0, "Compact starter catalog did not lay out.");
            await Task.Delay(100);
            CaptureTestWindow(modal, "project-template-recommended");
            search.Text = "camera";
            await Until(() => category.SelectedItem?.ToString() == EditorLocalization.Get("TemplateCatalogAll") &&
                list.Items.OfType<ProjectTemplateEntry>().Any(row => row.Id == "TemplateCameraOption"),
                "Searching from recommendations did not expose other categories.");
            category.SelectedItem = category.Items.Cast<object>().Single(item =>
                item.ToString() == EditorLocalization.Get("TemplateCatalogRecommended"));
            await Until(() => list.Items.Count == 0 && !choose.IsEnabled, "Explicit recommendations filter leaked other categories.");
            category.SelectedItem = category.Items.Cast<object>().Single(item =>
                item.ToString() == EditorLocalization.Get("TemplateCatalogAll"));
            search.Text = "";
            await Until(() => list.Items.Count == ProjectTemplateChoice.Items.Count &&
                list.Items.OfType<ProjectTemplateEntry>().Any(row => row.Id == "TemplateDemoOption" && !row.Available) &&
                list.Items.OfType<ProjectTemplateEntry>().Any(row => row.Category == ProjectTemplateCategory.Experimental3D),
                "All categories did not retain unavailable/experimental options.");
            Click(Find<Button>(modal, "TemplateCatalogCancel"));
            await Until(() => !modal.IsVisible && IsEnabled, "Cancel did not return to the launcher.");
            if (ProjectTemplateChoice.SelectedItem != TemplateEmptyOption || ProjectNameInput.Text != "Моя первая игра" || _currentProject is not null)
                throw new Exception("Recommendation/cancel changed the launcher or created a project.");

            await Open();
            list = Find<ListBox>(modal!, "TemplateCatalogList");
            list.SelectedItem = list.Items.OfType<ProjectTemplateEntry>().First();
            Click(Find<Button>(modal!, "TemplateCatalogChoose"));
            await Until(() => ProjectTemplateChoice.SelectedItem == TemplateQuestLabOption && IsEnabled,
                "Recommendation did not select the exact existing template option.");
            if (_currentProject is not null || ProjectNameInput.Text != "Моя первая игра")
                throw new Exception("Selecting a recommendation created a project or changed its name.");

            EditorLocalization.Apply("en");
            await Open();
            list = Find<ListBox>(modal!, "TemplateCatalogList");
            steps = Find<TextBlock>(modal!, "TemplateCatalogFirstSteps");
            if (list.SelectedItem is not ProjectTemplateEntry { Id: "TemplateQuestLabOption" } ||
                !steps.IsVisible || steps.Text?.Contains("without C#") != true)
                throw new Exception("English recommendations did not preserve exact selection and guidance.");
            Click(Find<Button>(modal!, "TemplateCatalogCancel"));
            await Until(() => !modal!.IsVisible && IsEnabled, "English catalog cancel did not return.");
        }
        finally
        {
            if (modal is { IsVisible: true }) modal.Close();
            TemplateQuestLabOption.IsEnabled = questEnabled;
            TemplateDemoOption.IsEnabled = demoEnabled;
            TemplateDialogueLabOption.IsEnabled = dialogueEnabled;
            TemplateTimedRelayOption.IsEnabled = relayEnabled;
            ProjectTemplateChoice.SelectedItem = originalSelection;
            ProjectNameInput.Text = originalName;
            EditorLocalization.Apply("ru");
            RefreshTemplateSummary();
        }
    }

    /// <summary>Use the actual creation continuation and non-modal guide against a temporary generated QuestLab.</summary>
    private async Task VerifyFirstProjectEditorGuideAsync()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; ++i) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var root = Directory.CreateTempSubdirectory("ForgeFirstEditorGuide-");
        string? originalName = ProjectNameInput.Text;
        var originalSelection = ProjectTemplateChoice.SelectedItem;
        try
        {
            EditorLocalization.Apply("ru");
            Click(FirstProjectHelp);
            await Until(() => _firstProjectGuide is { IsVisible: true }, "Launcher guide did not open.");
            var guide = _firstProjectGuide!;
            var list = Find<ListBox>(guide, "EditorHelpTopics");
            if (list.SelectedItem as string != "GettingStartedCreate")
                throw new Exception("Launcher guide did not begin at creation.");
            // The folder picker is OS-owned. Exercise its real successful continuation using a private local fixture.
            var project = await OpenCreatedProjectAsync(() => _projectService.CreateFromTemplateAsync(root.FullName,
                "Первый проект", Path.GetFullPath("samples/2D-Demo"), questLab: true), "TemplateQuestLabOption")
                ?? throw new Exception("Starter creation failed.");
            var scene = _currentScene ?? throw new Exception("Starter scene missing.");
            var sample = scene.Entities.Single(entity => ForgeSceneSprite2D.ReadAssetPath(entity) == "Assets/Sprites/crystal.png" &&
                ForgeSceneTransform2D.Read(entity).PositionX == -205);
            var otherSample = scene.Entities.First(entity => entity.Id != sample.Id && entity.Name == sample.Name);
            byte[] originalScene = File.ReadAllBytes(scene.SceneFilePath);
            byte[] originalProject = File.ReadAllBytes(project.ProjectFilePath);
            await Until(() => ReferenceEquals(_firstProjectGuide, guide) && list.SelectedItem as string == "GettingStartedEdit" &&
                Find<Border>(guide, "EditorHelpContext").IsVisible, "Existing guide did not continue into the new editor.");
            var action = Find<Button>(guide, "EditorHelpContextAction");
            var context = Find<TextBlock>(guide, "EditorHelpContextText");
            if (!IsEnabled || !action.IsEnabled || context.Text?.Contains(sample.Id.ToString()) != true ||
                context.Text.Contains(project.Name) != true)
                throw new Exception("Guide did not show the actual sample and active project.");
            RefreshHierarchy(otherSample.Id);
            Click(action);
            if (_selectedEntityId != sample.Id || !ReferenceEquals(_currentScene, scene) || HasChanges || UndoMenu.IsEnabled ||
                !originalScene.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
                !originalProject.SequenceEqual(File.ReadAllBytes(project.ProjectFilePath)))
                throw new Exception("Guide did not navigate only to the unique original sample.");
            // Reuse ordinary editor protection and exercise an actual user-authored transform/undo.
            Click(LockButton);
            await Until(() => !action.IsEnabled && _fixedObjects.Contains(sample.Id), "Locked sample remained actionable.");
            RefreshHierarchy(otherSample.Id);
            Click(action);
            if (_selectedEntityId != otherSample.Id || !_fixedObjects.Contains(sample.Id))
                throw new Exception("Guide bypassed editor lock.");
            RefreshHierarchy(sample.Id);
            Click(LockButton);
            Click(VisibilityButton);
            await Until(() => !action.IsEnabled && _hiddenObjects.Contains(sample.Id), "Hidden sample remained actionable.");
            Click(VisibilityButton);
            await Until(() => action.IsEnabled && !_hiddenObjects.Contains(sample.Id), "Guide did not update after unhide.");
            TransformXInput.Text = "-195";
            OnApplyTransformClick(this, new RoutedEventArgs());
            if (!HasChanges || !UndoMenu.IsEnabled || ForgeSceneTransform2D.Read(_currentScene!.Entities.Single(e => e.Id == sample.Id)).PositionX != -195)
                throw new Exception("Normal guide exercise did not create its own undoable author edit.");
            guide.RefreshContext?.Invoke();
            if (context.Text?.Contains("-195") != true) throw new Exception("Guide context did not show the real edited position.");
            // The Play step launches ordinary F5 against the current draft; editor-only lock/hide flags
            // do not change the game or get cleared by the guide. Stop is the ordinary toolbar command.
            var draft = _currentScene;
            Click(LockButton); Click(VisibilityButton);
            guide.NavigateTopic?.Invoke("GettingStartedPlay");
            if (!action.IsEnabled || action.Content as string != EditorLocalization.Get("HelpQuestRunPreview") ||
                context.Text?.Contains(EditorLocalization.Get("HelpQuestPlayDirty")) != true)
                throw new Exception("Play guide did not describe the current unsaved draft.");
            Click(action);
            await Until(() => _runtimeService is not null && _runtimePreview is { IsVisible: true } &&
                action.Content as string == EditorLocalization.Get("HelpQuestStopPreview"), "Guide F5 did not open the ordinary runtime.");
            if (_runtimeService!.CaptureSnapshot().Single(e => e.Id == sample.Id).Transform.PositionX != -195 ||
                !ReferenceEquals(_currentScene, draft) || !_fixedObjects.Contains(sample.Id) || !_hiddenObjects.Contains(sample.Id))
                throw new Exception("F5 ignored the authored draft or changed editor-only protection.");
            Click(PauseRuntimeButton);
            await Until(() => _runtimePaused && context.Text?.Contains(EditorLocalization.Get("HelpQuestPreviewPaused")) == true,
                "Guide did not track the ordinary F7 pause state.");
            await Task.Delay(100);
            CaptureTestWindow(guide, "first-project-guide-play-paused");
            Click(action);
            await Until(() => _runtimeService is null && _runtimePreview is null &&
                action.Content as string == EditorLocalization.Get("HelpQuestRunPreview"), "Guide stop did not end the runtime.");
            if (!ReferenceEquals(_currentScene, draft) || !HasChanges || !UndoMenu.IsEnabled ||
                !_fixedObjects.Contains(sample.Id) || !_hiddenObjects.Contains(sample.Id) ||
                !originalScene.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
                !originalProject.SequenceEqual(File.ReadAllBytes(project.ProjectFilePath)))
                throw new Exception("Guide play/stop persisted the draft or modified the source.");
            Click(VisibilityButton); Click(LockButton);
            guide.NavigateTopic?.Invoke("GettingStartedExport");
            if (action.IsEnabled || context.Text?.Contains(EditorLocalization.Get("HelpQuestExportDirty")) != true)
                throw new Exception("Dirty guide export did not explain saving first.");
            Click(action);
            if (OwnedWindows.OfType<GameExportReadinessWindow>().Any(w => w.IsVisible))
                throw new Exception("Dirty guide export bypassed its save guard.");
            guide.NavigateTopic?.Invoke("GettingStartedEdit");
            MoveHistory(false);
            if (HasChanges || UndoMenu.IsEnabled || !originalScene.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
                throw new Exception("Exercise undo did not restore the clean authored scene.");
            guide.RefreshContext?.Invoke();
            await Task.Delay(100);
            CaptureTestWindow(guide, "first-project-editor-context");
            guide.Close();
            OnFirstProjectHelpClick(this, new RoutedEventArgs());
            await Until(() => _firstProjectGuide is { IsVisible: true }, "Guide did not reopen.");
            guide = _firstProjectGuide!;
            if (Find<ListBox>(guide, "EditorHelpTopics").SelectedItem as string != "GettingStartedEdit")
                throw new Exception("Reopened guide restarted creation instead of editing.");
            // Reapply the authored change and explicitly save using the normal editor command.
            MoveHistory(true);
            guide.NavigateTopic?.Invoke("GettingStartedExport");
            if (Find<Button>(guide, "EditorHelpContextAction").IsEnabled)
                throw new Exception("Redo left export enabled with a dirty draft.");
            OnSaveProjectClick(this, new RoutedEventArgs());
            await Until(() => !HasChanges && !_saving && Find<Button>(guide, "EditorHelpContextAction").IsEnabled,
                "Ordinary save did not update guide export readiness.");
            byte[] savedScene = File.ReadAllBytes(scene.SceneFilePath);
            if (originalScene.SequenceEqual(savedScene)) throw new Exception("Explicit save did not persist the authored exercise.");
            await Task.Delay(100);
            CaptureTestWindow(guide, "first-project-guide-export-ready");
            Click(Find<Button>(guide, "EditorHelpContextAction"));
            await Until(() => OwnedWindows.OfType<GameExportReadinessWindow>().Any(w => w.IsVisible),
                "Guide did not open the normal export readiness window.");
            var readiness = OwnedWindows.OfType<GameExportReadinessWindow>().Single(w => w.IsVisible);
            Click(Find<Button>(readiness, "ExportReadinessCancel"));
            await Until(() => !readiness.IsVisible && IsEnabled, "Export cancel did not return to the editor.");
            if (!savedScene.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
                !originalProject.SequenceEqual(File.ReadAllBytes(project.ProjectFilePath)) || HasChanges)
                throw new Exception("Guide readiness/cancel changed the saved project.");
            guide.NavigateTopic?.Invoke("GettingStartedEdit");
            var foreignScene = await _projectService.CreateSceneAsync(project, "Other");
            if (!await SwitchSceneAsync(() => Task.FromResult(foreignScene)))
                throw new Exception("Fixture scene did not switch.");
            guide.RefreshContext?.Invoke();
            if (Find<Button>(guide, "EditorHelpContextAction").IsEnabled ||
                Find<TextBlock>(guide, "EditorHelpContextText").Text != EditorLocalization.Get("HelpQuestContextMissing"))
                throw new Exception("Guide action stayed available in another scene.");
            guide.NavigateTopic?.Invoke("GettingStartedPlay");
            if (Find<Button>(guide, "EditorHelpContextAction").IsEnabled)
                throw new Exception("Guide allowed preview of a different scene.");
            guide.NavigateTopic?.Invoke("GettingStartedExport");
            if (Find<Button>(guide, "EditorHelpContextAction").IsEnabled)
                throw new Exception("Guide allowed export of a different scene.");
            EditorLocalization.Apply("en");
            guide.Close();
            OnFirstProjectHelpClick(this, new RoutedEventArgs());
            await Until(() => _firstProjectGuide is { IsVisible: true }, "English guide missing.");
            guide = _firstProjectGuide!;
            // Return to the exact original scene; selecting a different scene never changes its own selection.
            if (!await SwitchSceneAsync(() => _projectService.LoadSceneAsync(project, Path.GetFileName(scene.SceneFilePath))))
                throw new Exception("Fixture could not return to starter scene.");
            guide.NavigateTopic?.Invoke("GettingStartedEdit");
            if (Find<TextBlock>(guide, "EditorHelpContextText").Text?.Contains("Your project:") != true ||
                !Find<Button>(guide, "EditorHelpContextAction").IsEnabled)
                throw new Exception("English guide did not restore the exact original scene context.");
            guide.NavigateTopic?.Invoke("GettingStartedPlay");
            if (Find<Button>(guide, "EditorHelpContextAction").Content as string != "Play game (F5)" ||
                !Find<Button>(guide, "EditorHelpContextAction").IsEnabled)
                throw new Exception("English guide play command missing.");
            guide.NavigateTopic?.Invoke("GettingStartedExport");
            if (Find<Button>(guide, "EditorHelpContextAction").Content as string != "Open export readiness check…" ||
                !Find<Button>(guide, "EditorHelpContextAction").IsEnabled)
                throw new Exception("English guide export command missing.");
            // A successfully opened unrelated project discards the route, even with the guide still open.
            var other = await _projectService.CreateAsync(root.FullName, "Other project");
            await ShowProjectAsync(other);
            if (Find<Border>(guide, "EditorHelpContext").IsVisible || Find<Button>(guide, "EditorHelpContextAction").IsEnabled)
                throw new Exception("Guide leaked the old project's object action into a replacement project.");
        }
        finally
        {
            StopRuntime();
            foreach (var readiness in OwnedWindows.OfType<GameExportReadinessWindow>().ToArray())
                if (readiness.IsVisible) readiness.Close();
            if (_firstProjectGuide is { IsVisible: true } guide) guide.Close();
            if (_currentProject is not null)
            {
                if (HasChanges) { _currentScene = _savedScene; ResetHistory(); }
                OnCloseProjectClick(this, new RoutedEventArgs());
                await Until(() => _currentProject is null && WelcomePanel.IsVisible, "Guide fixture did not close.");
            }
            root.Delete(true);
            ProjectTemplateChoice.SelectedItem = originalSelection;
            ProjectNameInput.Text = originalName;
            EditorLocalization.Apply("ru");
            RefreshTemplateSummary();
        }
    }

    /// <summary>Exercise the actual fresh recommended routes without guessing objects by translated names.</summary>
    private async Task VerifyRecommendedStarterRoutesAsync()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; ++i) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var root = Directory.CreateTempSubdirectory("ForgeRecommendedRoutes-");
        string? originalName = ProjectNameInput.Text;
        var originalSelection = ProjectTemplateChoice.SelectedItem;
        string template = Path.GetFullPath("samples/2D-Demo");
        try
        {
            EditorLocalization.Apply("ru");
            async Task<(ForgeProjectManifest Project, ForgeSceneManifest Scene, EditorHelpWindow Guide)> Open(
                string id, string name, Func<Task<ForgeProjectManifest>> create, DialogueLabCopy? copy = null)
            {
                var project = await OpenCreatedProjectAsync(create, id, copy) ?? throw new Exception("Starter creation failed: " + name);
                await Until(() => _firstProjectGuide is { IsVisible: true } && _firstProjectScope?.Route.OptionId == id,
                    "Exact recommended starter route did not open: " + name);
                var guide = _firstProjectGuide!;
                if (Find<ListBox>(guide, "EditorHelpTopics").SelectedItem as string != "GettingStartedEdit")
                    throw new Exception("Starter route did not continue at Edit: " + name);
                return (project, _currentScene!, guide);
            }
            void CheckTarget(ForgeSceneManifest scene, EditorHelpWindow guide, Guid expected)
            {
                var action = Find<Button>(guide, "EditorHelpContextAction");
                if (!action.IsEnabled || _firstProjectScope?.TargetId != expected ||
                    Find<TextBlock>(guide, "EditorHelpContextText").Text?.Contains(expected.ToString()) != true)
                    throw new Exception("Starter route did not bind the exact intended object.");
                byte[] original = File.ReadAllBytes(scene.SceneFilePath);
                Click(action);
                if (_selectedEntityId != expected || HasChanges || UndoMenu.IsEnabled || !ReferenceEquals(_currentScene, scene) ||
                    !original.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
                    throw new Exception("Starter guide mutated the scene or selected an unrelated object.");
            }
            string Description(EditorHelpWindow guide, string topic)
            {
                guide.NavigateTopic?.Invoke(topic);
                return Find<TextBlock>(guide, "EditorHelpDescription").Text!;
            }
            var demo = await Open("TemplateDemoOption", "Demo", () => _projectService.CreateFromTemplateAsync(root.FullName, "Demo", template));
            CheckTarget(demo.Scene, demo.Guide, Guid.Parse("29658894-0f89-5a96-ba27-cedad9b5b47b"));
            if (!Description(demo.Guide, "GettingStartedPlay").Contains("готового задания и победы нет") ||
                !Description(demo.Guide, "GettingStartedLogic").Contains("площадка", StringComparison.OrdinalIgnoreCase))
                throw new Exception("Demo route incorrectly described a finished quest.");
            await Task.Delay(80); CaptureTestWindow(demo.Guide, "first-project-demo-guide");

            var copy = DialogueLabCopy.Default() with { Speaker = "Наставник", Welcome = "Мой первый диалог", LeftLine = "Моя левая тропа" };
            var dialogue = await Open("TemplateDialogueLabOption", "Dialogue", () =>
                _projectService.CreateFromTemplateAsync(root.FullName, "Dialogue", template, dialogueLab: true, dialogueCopy: copy), copy);
            Guid crystal = dialogue.Scene.Entities.Single(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/crystal.png" &&
                ForgeSceneTransform2D.Read(e).PositionX == -145).Id;
            CheckTarget(dialogue.Scene, dialogue.Guide, crystal);
            if (!Description(dialogue.Guide, "GettingStartedPlay").Contains("1/2") ||
                !Description(dialogue.Guide, "GettingStartedLogic").Contains("ваших реплик"))
                throw new Exception("Dialogue guide did not describe its own route and custom lines.");
            Description(dialogue.Guide, "GettingStartedPlay");
            var action = Find<Button>(dialogue.Guide, "EditorHelpContextAction");
            Click(action);
            await Until(() => _runtimeService is not null && _runtimePreview is { IsVisible: true } &&
                action.Content as string == EditorLocalization.Get("HelpQuestStopPreview"), "Dialogue guide did not launch F5.");
            var world = _runtimeService!;
            Click(PauseRuntimeButton);
            if (!world.Hud.Texts.Any(text => text.Text == copy.Welcome))
                throw new Exception("Dialogue preview did not use authored custom text.");
            // The real preview has keyboard focus before the user chooses the branch.
            world.SetPreviewFocus(true);
            if (!world.SetGraphKey("1", true)) throw new Exception("Dialogue preview did not accept the choice key.");
            OnStepRuntimeClick(this, new RoutedEventArgs());
            world.SetGraphKey("1", false);
            if (!world.Hud.Texts.Any(text => text.Text == copy.LeftLine))
                throw new Exception("Representative dialogue route did not respond to its first choice.");
            Click(action);
            await Until(() => _runtimeService is null && action.Content as string == EditorLocalization.Get("HelpQuestRunPreview"),
                "Dialogue guide did not stop its native preview.");
            if (!ReferenceEquals(_currentScene, dialogue.Scene) || HasChanges)
                throw new Exception("Dialogue guide preview changed the authored scene.");

            var interaction = DialogueLabCopy.Default() with { Proximity = true, InteractionKey = "E" };
            var near = await Open("TemplateDialogueLabOption", "Dialogue near", () =>
                _projectService.CreateFromTemplateAsync(root.FullName, "Dialogue near", template, dialogueLab: true, dialogueCopy: interaction), interaction);
            Guid nearCrystal = near.Scene.Entities.Single(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/crystal.png" &&
                ForgeSceneTransform2D.Read(e).PositionX == -145).Id;
            CheckTarget(near.Scene, near.Guide, nearCrystal);
            if (!Description(near.Guide, "GettingStartedPlay").Contains("нажмите E, как было настроено") ||
                StarterGuideRoute.Create("TemplateDialogueLabOption", interaction with { InteractionKey = null })!
                    .Description("GettingStartedPlay")?.Key != "HelpStarterDialogueProximityPlay")
                throw new Exception("Dialogue interaction/proximity guide ignored the chosen mode.");
            await Task.Delay(80); CaptureTestWindow(near.Guide, "first-project-dialogue-guide");

            EditorLocalization.Apply("en");
            near.Guide.Close();
            var relay = await Open("TemplateTimedRelayOption", "Relay", () =>
                _projectService.CreateFromTemplateAsync(root.FullName, "Relay", template, timedRelay: true));
            Guid lamp = relay.Scene.Entities.Single(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/beacon.png" &&
                ForgeSceneTransform2D.Read(e) is { PositionX: 250, PositionY: -25 }).Id;
            CheckTarget(relay.Scene, relay.Guide, lamp);
            if (!Description(relay.Guide, "GettingStartedPlay").Contains("within six seconds") ||
                !Description(relay.Guide, "GettingStartedLogic").Contains("timer-start message") ||
                !Description(relay.Guide, "GettingStartedExport").Contains("Keep the executable named Game.exe"))
                throw new Exception("English timed relay guide used incorrect controls/goal/export.");
            await Task.Delay(80); CaptureTestWindow(relay.Guide, "first-project-relay-guide-en");

            var empty = await Open("TemplateEmptyOption", "Empty", () => _projectService.CreateAsync(root.FullName, "Empty"));
            var emptyEdit = Description(empty.Guide, "GettingStartedEdit");
            if (_firstProjectScope?.TargetId is not null || Find<Border>(empty.Guide, "EditorHelpContext").IsVisible ||
                !emptyEdit.Contains("square, circle or diamond") || !emptyEdit.Contains("Add gameplay separately.") ||
                !Description(empty.Guide, "GettingStartedPlay").Contains("no complete game"))
                throw new Exception("Empty route suggested a fabricated exercise or complete game.");
            // Reopening an identical known project is not creation and must not guess a new route.
            await ShowProjectAsync(demo.Project);
            if (_firstProjectScope is not null || Find<Border>(empty.Guide, "EditorHelpContext").IsVisible)
                throw new Exception("Reopening a known name/path silently attached an onboarding route.");
        }
        finally
        {
            StopRuntime();
            if (_firstProjectGuide is { IsVisible: true } guide) guide.Close();
            if (_currentProject is not null)
            {
                OnCloseProjectClick(this, new RoutedEventArgs());
                await Until(() => _currentProject is null && WelcomePanel.IsVisible, "Recommended starter fixture did not close.");
            }
            root.Delete(true);
            ProjectTemplateChoice.SelectedItem = originalSelection;
            ProjectNameInput.Text = originalName;
            EditorLocalization.Apply("ru");
            RefreshTemplateSummary();
        }
    }

    /// <summary>Fresh expedition routes use actual scene/graph identity and ordinary guide commands.</summary>
    private async Task VerifyExpeditionStarterGuidesAsync()
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 250; ++i) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }
        var root = Directory.CreateTempSubdirectory("ForgeExpeditionGuide-");
        string template = Path.GetFullPath("samples/2D-Demo");
        var oldSelection = ProjectTemplateChoice.SelectedItem;
        string? oldName = ProjectNameInput.Text;
        try
        {
            EditorLocalization.Apply("ru");
            if (ProjectTemplateCatalog.FirstProjectGuide("TemplateBranchExpeditionOption") != "TemplateFirstBranchExpedition" ||
                ProjectTemplateCatalog.FirstProjectGuide("TemplateExpeditionPassOption") != "TemplateFirstExpeditionPass" ||
                ProjectTemplateCatalog.Recommended([ProjectTemplateCatalog.Describe("TemplateBranchExpeditionOption", "Branch", true),
                    ProjectTemplateCatalog.Describe("TemplateExpeditionPassOption", "Pass", true)]).Length != 0)
                throw new Exception("Advanced expedition guidance crowded the introductory shortlist.");
            async Task<(ForgeProjectManifest Project, ForgeSceneManifest Camp, EditorHelpWindow Guide)> Open(string option, bool branch)
            {
                var created = await OpenCreatedProjectAsync(() => _projectService.CreateFromTemplateAsync(root.FullName,
                    branch ? "Branch guide" : "Pass guide", template, branchExpedition: branch, expeditionPass: !branch), option);
                if (created is null) throw new Exception("Expedition guide project creation failed");
                await Until(() => _firstProjectScope?.Route.OptionId == option && _firstProjectGuide is { IsVisible: true },
                    "Fresh expedition contextual guide did not open.");
                return (created, _currentScene!, _firstProjectGuide!);
            }
            string Description(EditorHelpWindow guide, string topic)
            {
                guide.NavigateTopic?.Invoke(topic);
                return Find<TextBlock>(guide, "EditorHelpDescription").Text!;
            }
            void CheckGuideRobot(ForgeSceneManifest scene, EditorHelpWindow guide)
            {
                Guid expected = scene.Entities.Single(entity => ForgeSceneSprite2D.ReadAssetPath(entity) == "Assets/Sprites/robot-02.png" &&
                    ForgeSceneTransform2D.Read(entity) is { PositionX: -175, PositionY: 0 }).Id;
                var action = Find<Button>(guide, "EditorHelpContextAction");
                if (_firstProjectScope?.TargetId != expected || !action.IsEnabled ||
                    Find<TextBlock>(guide, "EditorHelpContextText").Text?.Contains(expected.ToString("D")) != true)
                    throw new Exception("Expedition guide robot identity was not exact.");
                Click(action);
                if (_selectedEntityId != expected || !ReferenceEquals(scene,_currentScene) || HasChanges || UndoMenu.IsEnabled)
                    throw new Exception("Expedition guide changed the source scene while locating its robot.");
            }
            var branch = await Open("TemplateBranchExpeditionOption", true);
            CheckGuideRobot(branch.Camp, branch.Guide);
            var catalog = await _projectService.LoadSceneCatalogAsync(branch.Project, branch.Camp);
            var garden = catalog.Single(scene => scene.Name == EditorLocalization.Get("BranchExpeditionGarden"));
            var tower = catalog.Single(scene => scene.Name == EditorLocalization.Get("BranchExpeditionTower"));
            if (_firstProjectScope?.BranchScenes is not { Length: 2 } routes ||
                routes[0].Choice != 1 || routes[0].Id != garden.SceneId || routes[0].File != Path.GetFileName(garden.SceneFilePath) ||
                routes[1].Choice != 2 || routes[1].Id != tower.SceneId || routes[1].File != Path.GetFileName(tower.SceneFilePath))
                throw new Exception("Expedition guide did not capture exact authored branch destinations.");
            byte[] original = File.ReadAllBytes(branch.Camp.SceneFilePath);
            var graph = await ProjectService.ReadSceneGraphSourceAsync(branch.Project, branch.Camp)
                ?? throw new Exception("Expedition authored graph missing.");
            var changed = graph.Document with { Nodes = graph.Document.Nodes.Where(n => n.NodeTypeId != ProjectForge.VisualLogic.GraphNodeTypes.ChangeScene).ToArray() };
            if (_firstProjectScope.Route.ResolveBranchScenes(branch.Camp,changed,_sceneRows) is not null)
                throw new Exception("Expedition guide guessed destinations from a broken graph.");
            var logic = Description(branch.Guide, "GettingStartedLogic");
            var context = Find<TextBlock>(branch.Guide, "EditorHelpContextText").Text!;
            var action = Find<Button>(branch.Guide, "EditorHelpContextAction");
            if (!logic.Contains("Route.Choice") || !logic.Contains("Route.Crystals") || !logic.Contains("Route.Power") ||
                !context.Contains(garden.SceneId.ToString("D")) || !context.Contains(tower.SceneId.ToString("D")) ||
                !context.Contains(Path.GetFileName(garden.SceneFilePath)) || !context.Contains(Path.GetFileName(tower.SceneFilePath)) ||
                !action.IsEnabled)
                throw new Exception("Expedition logic guide omitted exact created scene references.");
            await Task.Delay(100); CaptureTestWindow(branch.Guide,"first-project-branch-expedition-logic");
            Click(action);
            await Until(() => OwnedWindows.OfType<SceneConnectionsWindow>().Any(w=>w.IsVisible), "Guide did not open the live scene map.");
            var map = OwnedWindows.OfType<SceneConnectionsWindow>().Single(w=>w.IsVisible);
            try
            {
                var links = Find<ListBox>(map,"ConnectionList").Items.Cast<object>().Select(item=>item.ToString() ?? "").ToArray();
                if (!links.Any(link=>link.Contains(garden.Name) && link.Contains(Path.GetFileName(garden.SceneFilePath))) ||
                    !links.Any(link=>link.Contains(tower.Name) && link.Contains(Path.GetFileName(tower.SceneFilePath))))
                    throw new Exception("Live scene map did not show both actual expedition destinations.");
            }
            finally { map.Close(null); }
            await Until(()=>!_starterGuideMapPending, "Scene map action did not return to guide.");
            if (!ReferenceEquals(branch.Camp,_currentScene) || HasChanges || UndoMenu.IsEnabled)
                throw new Exception("Guide scene map mutated or switched the source scene.");

            var play = Description(branch.Guide,"GettingStartedPlay");
            if (!play.Contains("1 или «Сад»") || !play.Contains("2 или «Башня»") || !play.Contains("два кристалла") ||
                !play.Contains("E или «Энергия»"))
                throw new Exception("Branch expedition controls did not describe both actual routes.");
            action = Find<Button>(branch.Guide,"EditorHelpContextAction");
            Click(action);
            await Until(()=>_runtimeService is not null && _runtimePreview is { IsVisible: true } &&
                action.Content as string == EditorLocalization.Get("HelpQuestStopPreview"), "Branch guide did not start native F5 in camp.");
            if (!_runtimeService!.Hud.Buttons.Any(b=>b.Text == EditorLocalization.Get("BranchExpeditionGardenButton")) ||
                !_runtimeService.Hud.Buttons.Any(b=>b.Text == EditorLocalization.Get("BranchExpeditionTowerButton")))
                throw new Exception("Branch guide F5 did not contain both authored route buttons.");
            await Task.Delay(100); CaptureTestWindow(branch.Guide,"first-project-branch-expedition-play");
            Click(action);
            await Until(()=>_runtimeService is null && action.Content as string == EditorLocalization.Get("HelpQuestRunPreview"),
                "Branch guide did not stop its native preview.");
            string export=Description(branch.Guide,"GettingStartedExport");
            if (!export.Contains("лагерь как начальную сцену") || !export.Contains("Game.exe") || !export.Contains("автослот"))
                throw new Exception("Branch guide export omitted startup scene or standalone progress.");
            if (!original.SequenceEqual(File.ReadAllBytes(branch.Camp.SceneFilePath)) ||
                !(await ProjectService.ReadSceneGraphSourceAsync(branch.Project,branch.Camp))!.Bytes.SequenceEqual(graph.Bytes) ||
                !ReferenceEquals(branch.Camp,_currentScene) || HasChanges)
                throw new Exception("Expedition guidance rewrote the authored scene or graph.");
            if (!await SwitchSceneAsync(()=>_projectService.LoadSceneAsync(branch.Project,Path.GetFileName(garden.SceneFilePath))))
                throw new Exception("Could not explicitly open the generated garden.");
            Description(branch.Guide,"GettingStartedPlay");
            if (Find<Button>(branch.Guide,"EditorHelpContextAction").IsEnabled || _currentScene?.SceneId != garden.SceneId)
                throw new Exception("Expedition guide tried to run from the wrong scene.");
            await ShowProjectAsync(branch.Project);
            if (_firstProjectScope is not null || Find<Border>(branch.Guide,"EditorHelpContext").IsVisible)
                throw new Exception("Reopening an expedition silently reattached its fresh guide.");

            var pass = await Open("TemplateExpeditionPassOption", false);
            CheckGuideRobot(pass.Camp,pass.Guide);
            if (_firstProjectScope?.BranchScenes is not null ||
                !Description(pass.Guide,"GettingStartedPlay").Contains("«Говорить» три раза") ||
                !Description(pass.Guide,"GettingStartedLogic").Contains("Expedition.Samples"))
                throw new Exception("Expedition pass used the branching expedition instructions.");
            EditorLocalization.Apply("en"); pass.Guide.RefreshRoute?.Invoke();
            if (!Description(pass.Guide,"GettingStartedPlay").Contains("E or Talk three times") ||
                !Description(pass.Guide,"GettingStartedExport").Contains("Both scenes") ||
                !Description(pass.Guide,"GettingStartedExport").Contains("choose camp as the startup scene"))
                throw new Exception("English expedition pass guidance omitted its own route/export.");
            await Task.Delay(100); CaptureTestWindow(pass.Guide,"first-project-expedition-pass-en");
        }
        finally
        {
            StopRuntime();
            foreach (var map in OwnedWindows.OfType<SceneConnectionsWindow>().ToArray())
                if (map.IsVisible) map.Close(null);
            if (_firstProjectGuide is { IsVisible: true } guide) guide.Close();
            if (_currentProject is not null)
            {
                OnCloseProjectClick(this,new RoutedEventArgs());
                await Until(()=>_currentProject is null && WelcomePanel.IsVisible,"Expedition guide fixture did not close.");
            }
            root.Delete(true);
            ProjectTemplateChoice.SelectedItem = oldSelection; ProjectNameInput.Text = oldName;
            EditorLocalization.Apply("ru"); RefreshTemplateSummary();
        }
    }

    private async Task VerifyProjectTemplateCatalogAsync()
    {
        await VerifyFirstProjectRecommendationsAsync();
        await VerifyFirstProjectEditorGuideAsync();
        await VerifyRecommendedStarterRoutesAsync();
        await VerifyExpeditionStarterGuidesAsync();
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 100; ++i) { if (done()) return; await Task.Delay(20); }
            throw new Exception(error);
        }

        bool contactEnabled = TemplateContactOption.IsEnabled, sessionEnabled = TemplateSessionLabOption.IsEnabled,
            userCSharpEnabled = TemplateUserCSharpLabOption.IsEnabled;
        bool demoEnabled = TemplateDemoOption.IsEnabled, questEnabled = TemplateQuestLabOption.IsEnabled,
            dialogueEnabled = TemplateDialogueLabOption.IsEnabled, relayEnabled = TemplateTimedRelayOption.IsEnabled;
        var originalSelection = ProjectTemplateChoice.SelectedItem;
        string? originalName = ProjectNameInput.Text;
        ProjectTemplateBrowserWindow? modal = null;
        try
        {
            // Control availability explicitly so both full and minimal editor packages cover the same UI branch.
            TemplateContactOption.IsEnabled = false;
            TemplateSessionLabOption.IsEnabled = true;
            TemplateUserCSharpLabOption.IsEnabled = true;
            ProjectTemplateChoice.SelectedItem = TemplateEmptyOption;
            ProjectNameInput.Text = "Каталог-шаблон-тест";
            EditorLocalization.Apply("ru");
            RefreshTemplateSummary();
            // The first-project route must report validation/open failures on the launcher itself,
            // where the editor console and status bar are intentionally invisible.
            ProjectNameInput.Text = "";
            OnNewProjectClick(this, new RoutedEventArgs());
            await Until(() => WelcomeStatusArea.IsVisible &&
                WelcomeStatusText.Text == "Сначала укажите название проекта.", "Blank project name was not visible on the launcher.");
            if (!WelcomePanel.IsVisible || StatusBarBorder.IsVisible || _currentProject is not null)
                throw new Exception("Launcher validation unexpectedly opened the editor.");
            await Until(() => WelcomeStatusArea.Bounds.Height > 0 && WelcomeStatusText.Bounds.Height > 0 &&
                WelcomeStatusArea.TranslatePoint(default, this) is { } point && point.Y >= 0 &&
                point.Y + WelcomeStatusArea.Bounds.Height <= Bounds.Height + .5, "Launcher notice did not lay out visibly.");
            await Task.Delay(150);
            CaptureTestWindow(this, "launcher-project-name-error");
            ProjectNameInput.Text = "Каталог-шаблон-тест";
            await Until(() => !WelcomeStatusArea.IsVisible && WelcomeStatusText.Text == "", "Editing the project name left a stale notice.");

            // Nonempty but nonportable names must be rejected before the platform folder picker.
            // Rapid input + Create and delayed TextChanged must retain the exact visible error.
            var create = this.GetVisualDescendants().OfType<Button>().Single(button =>
                button.Content as string == EditorLocalization.Get("ButtonCreate"));
            foreach (string invalid in new[] { "CON", "Миссия.", "путь/игра", "COM¹.txt" })
            {
                ProjectNameInput.Text = invalid;
                Click(create);
                if (!WelcomeStatusArea.IsVisible || WelcomeStatusText.Text != EditorLocalization.Get("LauncherProjectInvalidName") ||
                    !WelcomePanel.IsVisible || _currentProject is not null)
                    throw new Exception("Invalid nonempty project name did not fail before the folder picker: " + invalid);
                await Task.Delay(150);
                if (!WelcomeStatusArea.IsVisible || WelcomeStatusText.Text != EditorLocalization.Get("LauncherProjectInvalidName"))
                    throw new Exception("Delayed project-name notification cleared its own validation notice.");
            }
            await Until(() => WelcomeStatusArea.Bounds.Height > 0 && WelcomeStatusArea.TranslatePoint(default, this) is { } point &&
                point.Y >= 0 && point.Y + WelcomeStatusArea.Bounds.Height <= Bounds.Height + .5,
                "Invalid nonempty project-name notice was not visible.");
            CaptureTestWindow(this, "launcher-portable-name-error");
            ProjectNameInput.Text = "Моя миссия 2D";
            await Until(() => !WelcomeStatusArea.IsVisible, "Correcting invalid project name left a stale notice.");
            ProjectService.ValidateNewProjectName(ProjectNameInput.Text!);

            // The identical portable guard is applied by both direct authoring APIs, even on Linux.
            // The template path is intentionally empty: validation must occur before reading it.
            var nameRoot = Directory.CreateTempSubdirectory("ForgeLauncherPortableNames-");
            try
            {
                foreach (string invalid in new[] { "CON", "nul.txt", "LPT9", "COM¹.txt", "CON .txt", "Mission.",
                    "Mission ", "A\nB", "a/b", new string('x', 81) })
                {
                    bool emptyRejected = false, templateRejected = false;
                    try { await _projectService.CreateAsync(nameRoot.FullName, invalid); }
                    catch (ArgumentException) { emptyRejected = true; }
                    try { await _projectService.CreateFromTemplateAsync(nameRoot.FullName, invalid, nameRoot.FullName); }
                    catch (ArgumentException) { templateRejected = true; }
                    if (!emptyRejected || !templateRejected || nameRoot.EnumerateFileSystemInfos().Any())
                        throw new Exception("Project creation paths disagree or wrote an invalid directory: " + invalid);
                }
            }
            finally { nameRoot.Delete(true); }

            if (LauncherProjectErrorKey(new System.Text.Json.JsonException()) != "LauncherProjectBadJson" ||
                LauncherProjectErrorKey(new InvalidDataException()) != "LauncherProjectInvalidData" ||
                LauncherProjectErrorKey(new FileNotFoundException()) != "LauncherProjectMissingFile" ||
                LauncherProjectErrorKey(new UnauthorizedAccessException()) != "LauncherProjectNoAccess" ||
                LauncherProjectErrorKey(new InvalidOperationException()) is not null)
                throw new Exception("Launcher project error summaries did not keep known and unknown failures distinct.");

            var invalidProject = Directory.CreateTempSubdirectory("ForgeLauncherOpen-");
            try
            {
                string manifest = Path.Combine(invalidProject.FullName, "Project.forgeproj");
                byte[] invalidBytes = "not a project"u8.ToArray();
                File.WriteAllBytes(manifest, invalidBytes);
                var brokenRecent = new RecentProjectEntry("Повреждённый проект", manifest, DateTime.UtcNow);
                _recentProjectItems.Add(brokenRecent); RecentProjectsList.SelectedItem = brokenRecent;
                await OpenRecentProjectAsync();
                await Until(() => WelcomeStatusArea.IsVisible &&
                    WelcomeStatusText.Text == $"{EditorLocalization.Get("CouldNotOpenRecent")}. {EditorLocalization.Get("LauncherProjectBadJson")}",
                    "Failed recent open did not show a friendly localized launcher error.");
                if (_currentProject is not null || !File.ReadAllBytes(manifest).SequenceEqual(invalidBytes) ||
                    StatusText.Text == WelcomeStatusText.Text || !OutputTextBox.Text!.Contains(StatusText.Text!, StringComparison.Ordinal))
                    throw new Exception("Failed recent open changed the project or discarded technical diagnostics.");
                await Until(() => WelcomeStatusArea.Bounds.Height > 0 && WelcomeStatusText.Bounds.Height > 0 &&
                    WelcomeStatusArea.TranslatePoint(default, this) is { } point && point.Y >= 0 &&
                    point.Y + WelcomeStatusArea.Bounds.Height <= Bounds.Height + .5, "Launcher notice did not lay out visibly.");
                await Task.Delay(150);
                CaptureTestWindow(this, "launcher-project-open-error");
                EditorLocalization.Apply("en");
                _recentProjectItems.Add(brokenRecent); RecentProjectsList.SelectedItem = brokenRecent;
                await OpenRecentProjectAsync();
                await Until(() => WelcomeStatusArea.IsVisible &&
                    WelcomeStatusText.Text == $"{EditorLocalization.Get("CouldNotOpenRecent")}. {EditorLocalization.Get("LauncherProjectBadJson")}",
                    "Failed recent open did not show the English summary.");
                if (StatusText.Text == WelcomeStatusText.Text || !File.ReadAllBytes(manifest).SequenceEqual(invalidBytes))
                    throw new Exception("English error discarded technical diagnostics or changed the project.");
                await Task.Delay(150);
                CaptureTestWindow(this, "launcher-project-open-error-en");
            }
            finally
            {
                invalidProject.Delete(true);
                RefreshRecentProjects();
                EditorLocalization.Apply("ru");
            }
            await VerifyRecentDeletionGuardAsync();
            EditorLocalization.Apply("en");
            ProjectNameInput.Text = "";
            await Task.Delay(60);
            OnNewProjectClick(this, new RoutedEventArgs());
            await Until(() => WelcomeStatusArea.IsVisible &&
                WelcomeStatusText.Text == "Enter a project name first.", "Launcher error did not localize to English.");
            ProjectNameInput.Text = "AUX.txt";
            create = this.GetVisualDescendants().OfType<Button>().Single(button =>
                button.Content as string == EditorLocalization.Get("ButtonCreate"));
            Click(create);
            await Task.Delay(150);
            if (!WelcomeStatusArea.IsVisible || WelcomeStatusText.Text != EditorLocalization.Get("LauncherProjectInvalidName") ||
                !WelcomeStatusText.Text!.Contains("reserved Windows names", StringComparison.Ordinal))
                throw new Exception("Nonempty project name error was not localized to English.");
            CaptureTestWindow(this, "launcher-portable-name-error-en");
            EditorLocalization.Apply("ru");
            ProjectNameInput.Text = "Каталог-шаблон-тест";
            await Until(() => !WelcomeStatusArea.IsVisible, "English notice persisted after new input.");
            Click(FirstProjectHelp);
            await Until(() => OwnedWindows.Any(w => w.Title == EditorLocalization.Get("HelpTitle") && w.IsVisible), "First-project help did not open.");
            var guide = OwnedWindows.Single(w => w.Title == EditorLocalization.Get("HelpTitle") && w.IsVisible);
            try
            {
                var guideSearch = Find<TextBox>(guide, "EditorHelpSearch");
                var guideList = Find<ListBox>(guide, "EditorHelpTopics");
                var guideTitle = Find<TextBlock>(guide, "EditorHelpTopicTitle");
                var guideText = Find<TextBlock>(guide, "EditorHelpDescription");
                var guideScroll = Find<ScrollViewer>(guide, "EditorHelpScroll");
                var previous = Find<Button>(guide, "EditorHelpPrevious");
                var next = Find<Button>(guide, "EditorHelpNext");
                var progress = Find<TextBlock>(guide, "EditorHelpProgress");
                if (guideList.SelectedItem as string != "GettingStartedCreate" ||
                    guideText.Text?.Contains(EditorLocalization.Get("TemplateQuestLab")) != true ||
                    previous.IsEnabled || !next.IsEnabled || !IsEnabled)
                    throw new Exception("Getting-started help did not open on the first step of a usable non-modal route.");
                Click(FirstProjectHelp);
                if (OwnedWindows.Count(w => w.Title == EditorLocalization.Get("HelpTitle") && w.IsVisible) != 1)
                    throw new Exception("Repeated help action opened a second guide.");
                // The user can keep the guide open and edit the launcher without changing the guide.
                ProjectNameInput.Text = "Моя миссия";
                if (guideList.SelectedItem as string != "GettingStartedCreate" || !guide.IsVisible)
                    throw new Exception("Editing the launcher closed or changed the guide.");
                ProjectNameInput.Text = "Каталог-шаблон-тест";
                guide.Width = guide.MinWidth; guide.Height = guide.MinHeight;
                await Until(() => guideScroll.Extent.Height > guideScroll.Viewport.Height && guideScroll.Viewport.Width > 200,
                    "Compact guide left no readable scroll viewport.");
                guideScroll.Offset = new Avalonia.Vector(0, guideScroll.Extent.Height);
                await Until(() => guideScroll.Offset.Y > 0, "Compact guide did not scroll.");
                Click(next);
                await Until(() => guideList.SelectedItem as string == "GettingStartedEdit" && guideScroll.Offset.Y == 0,
                    "Next step did not open edit instructions at the top.");
                if (guideText.Text?.Contains(EditorLocalization.Get("ButtonApplyTransform")) != true || guideText.Text.Contains("Ctrl+S") != true)
                    throw new Exception("Edit guide omitted the actual transform/save actions.");
                await Task.Delay(60);
                CaptureTestWindow(guide, "first-project-guide-compact");
                Click(previous);
                await Until(() => guideList.SelectedItem as string == "GettingStartedCreate", "Back did not return to first step.");
                Click(next); Click(next);
                await Until(() => guideList.SelectedItem as string == "GettingStartedPlay", "F5 should follow editing.");
                if (guideText.Text?.Contains(EditorLocalization.Get("QuestLabDeliver")) != true || guideText.Text.Contains("В F5: F7") != true ||
                    guideText.Text.Contains("В самостоятельной игре Esc") != true)
                    throw new Exception("QuestLab F5 guidance is missing exact controls.");
                Click(next);
                await Until(() => guideList.SelectedItem as string == "GettingStartedLogic", "Graph step missing.");
                if (guideText.Text?.Contains(EditorLocalization.Get("GraphFindGo")) != true ||
                    guideText.Text.Contains(EditorLocalization.Get("GraphCheck")) != true)
                    throw new Exception("Graph guide omitted exact find and validation actions.");
                Click(next);
                await Until(() => guideList.SelectedItem as string == "GettingStartedExport" && !next.IsEnabled,
                    "Export is not the final step of the no-SDK route.");
                if (guideText.Text?.Contains("Data") != true || guideText.Text.Contains(EditorLocalization.Get("ExportContinue")) != true ||
                    guideText.Text.Contains("Не переименовывайте Game.exe") != true)
                    throw new Exception("Export guide omitted the full folder or readiness workflow.");
                guideSearch.Text = "Collect and deliver quest";
                await Until(() => guideList.Items.Cast<string>().Contains("GettingStartedCreate"), "English search failed in Russian help.");
                guideSearch.Text = "Game.exe";
                await Until(() => guideList.Items.Cast<string>().Contains("GettingStartedExport"), "Export guide search failed.");
                guideSearch.Text = "not-a-help-topic-1234";
                await Until(() => guideList.Items.Count == 0 && guideTitle.Text == EditorLocalization.Get("HelpNoResults") &&
                    guideText.Text == "" && progress.Text == "" && !next.IsEnabled && !previous.IsEnabled, "Empty help search left stale details/navigation.");
                guideSearch.Text = "";
                await Until(() => guideList.Items.Count > 10, "Help search did not restore topics.");
                guideList.SelectedItem = "GettingStartedCSharpAssign";
                await Until(() => guideText.Text?.Contains(EditorLocalization.Get("BoundAssign")) == true, "Optional C# assignment guidance missing.");
                if (previous.IsEnabled || !next.IsEnabled || guideText.Text?.Contains(".NET SDK 10") != true ||
                    guideText.Text.Contains(EditorLocalization.Get("CodeCheck")) != true)
                    throw new Exception("Optional C# path omitted local checking or is mixed with no-SDK route.");
                Click(next);
                await Until(() => guideList.SelectedItem as string == "GettingStartedCSharpRun", "Optional C# run step missing.");
                if (next.IsEnabled || guideText.Text?.Contains(EditorLocalization.Get("BoundRun")) != true ||
                    guideText.Text.Contains(EditorLocalization.Get("BoundExportTrust").TrimEnd('.')) != true ||
                    guideText.Text.Contains("НЕ песочница") != true)
                    throw new Exception("C# guide omitted execution/export consent or sandbox warning.");
                guide.Width = 740; guide.Height = 490;
                await Task.Delay(60);
                CaptureTestWindow(guide, "first-project-guide-csharp");
                guideList.SelectedItem = "GettingStartedCreate";
                await Task.Delay(60);
                CaptureTestWindow(guide, "first-project-guide");
            }
            finally { guide.Close(); }
            if (_currentProject is not null || ProjectNameInput.Text != "Каталог-шаблон-тест" || ProjectTemplateChoice.SelectedItem != TemplateEmptyOption || EditorLocalization.Get("HierarchyNewObject") != "Объект")
                throw new Exception("Opening or searching the guide changed the launcher.");
            var entries = TemplateCatalogEntries();
            if (entries.Length != ProjectTemplateChoice.Items.Count ||
                entries.Select(row => row.Id).Distinct().Count() != entries.Length ||
                entries.Any(row => row.Category == ProjectTemplateCategory.Other) ||
                ProjectTemplateSummary.Text?.Contains("Пустая сцена", StringComparison.Ordinal) != true)
                throw new Exception("Template metadata is incomplete or launcher summary is stale.");
            if (!ProjectTemplateCatalog.Filter(entries, null, false, "session numbers").Any(row => row.Id == "TemplateSessionLabOption") ||
                ProjectTemplateCatalog.Filter(entries, ProjectTemplateCategory.Physics, true, "contacts").Any(row => row.Id == "TemplateContactOption"))
                throw new Exception("Bilingual or availability filtering failed.");

            async Task<ProjectTemplateBrowserWindow> Open()
            {
                Click(BrowseProjectTemplates);
                await Until(() => OwnedWindows.OfType<ProjectTemplateBrowserWindow>().Any(w => w.IsVisible), "Template catalog did not open.");
                return OwnedWindows.OfType<ProjectTemplateBrowserWindow>().Single(w => w.IsVisible);
            }

            modal = await Open();
            var list = Find<ListBox>(modal, "TemplateCatalogList");
            var search = Find<TextBox>(modal, "TemplateCatalogSearch");
            var category = Find<ComboBox>(modal, "TemplateCatalogCategory");
            var only = Find<CheckBox>(modal, "TemplateCatalogAvailableOnly");
            var choose = Find<Button>(modal, "TemplateCatalogChoose");
            search.Text = "no-possible-template-12345";
            await Until(() => list.Items.Count == 0 && !choose.IsEnabled, "An empty catalog search permitted selection.");
            search.Text = "";
            category.SelectedItem = category.Items.Cast<object>().Single(item =>
                item.ToString() == EditorLocalization.Get("TemplateCatalogPhysics"));
            await Until(() => list.Items.Count > 0 && list.Items.OfType<ProjectTemplateEntry>().All(row => row.Category == ProjectTemplateCategory.Physics),
                "Template category filter did not apply.");
            list.SelectedItem = list.Items.OfType<ProjectTemplateEntry>().Single(row => row.Id == "TemplateContactOption");
            if (choose.IsEnabled || Find<TextBlock>(modal, "TemplateCatalogAvailability").Text?.Contains("Box2D", StringComparison.Ordinal) != true)
                throw new Exception("Missing physics template was not explained or blocked.");
            Click(choose);
            if (!modal.IsVisible) throw new Exception("Disabled template closed the catalog.");
            only.IsChecked = true;
            await Until(() => list.Items.OfType<ProjectTemplateEntry>().All(row => row.Available), "Available-only template filter failed.");
            Click(Find<Button>(modal, "TemplateCatalogCancel"));
            await Until(() => !modal.IsVisible, "Cancel did not close the catalog.");
            if (ProjectTemplateChoice.SelectedItem != TemplateEmptyOption || ProjectNameInput.Text != "Каталог-шаблон-тест" || _currentProject is not null)
                throw new Exception("Cancelled template browse modified the project launcher.");

            // The minimal editor build has no bundled starter assets. Recommendations can already
            // contain exactly one row (Empty), so a count-only wait may succeed before TextChanged.
            TemplateDemoOption.IsEnabled = TemplateQuestLabOption.IsEnabled =
                TemplateDialogueLabOption.IsEnabled = TemplateTimedRelayOption.IsEnabled = false;
            modal = await Open();
            list = Find<ListBox>(modal, "TemplateCatalogList");
            await Until(() => list.Items.OfType<ProjectTemplateEntry>().Select(row => row.Id).SequenceEqual(["TemplateEmptyOption"]),
                "Minimal recommendation fixture did not start with the one Empty row.");
            Find<TextBox>(modal, "TemplateCatalogSearch").Text = "session numbers";
            await Until(() => list.Items.OfType<ProjectTemplateEntry>().Select(row => row.Id).SequenceEqual(["TemplateSessionLabOption"]) &&
                list.SelectedItem is ProjectTemplateEntry { Id: "TemplateSessionLabOption" } &&
                Find<Button>(modal, "TemplateCatalogChoose").IsEnabled,
                "English search did not settle on the exact Session template in the one-row fixture.");
            if (ProjectTemplateChoice.SelectedItem != TemplateEmptyOption ||
                ProjectNameInput.Text != "Каталог-шаблон-тест" || _currentProject is not null)
                throw new Exception("Template draft selection modified launcher before confirmation.");
            CaptureTestWindow(modal, "project-template-catalog");
            Click(Find<Button>(modal, "TemplateCatalogChoose"));
            await Until(() => ProjectTemplateChoice.SelectedItem == TemplateSessionLabOption, "Selected template did not return by identity.");
            if (ProjectNameInput.Text != "Каталог-шаблон-тест" || _currentProject is not null ||
                ProjectTemplateSummary.Text?.Contains("визуальный граф", StringComparison.Ordinal) != true)
                throw new Exception("Confirming template changed the project name or created a project.");
            EditorLocalization.Apply("en");
            RefreshTemplateSummary();
            if (ProjectTemplateSummary.Text?.Contains("visual graph", StringComparison.Ordinal) != true)
                throw new Exception("Template description did not localize.");
            Click(FirstProjectHelp);
            await Until(() => OwnedWindows.Any(w => w.Title == EditorLocalization.Get("HelpTitle") && w.IsVisible), "English guide did not open.");
            guide = OwnedWindows.Single(w => w.Title == EditorLocalization.Get("HelpTitle") && w.IsVisible);
            try
            {
                var guideList = Find<ListBox>(guide, "EditorHelpTopics");
                var guideText = Find<TextBlock>(guide, "EditorHelpDescription");
                if (guideText.Text?.Contains(EditorLocalization.Get("TemplateQuestLab")) != true ||
                    EditorLocalization.Get("HierarchyNewObject") != "Object")
                    throw new Exception("English guide or hierarchy label is not localized.");
                Find<TextBox>(guide, "EditorHelpSearch").Text = "Сбор и сдача задания";
                await Until(() => guideList.Items.Cast<string>().Contains("GettingStartedCreate"), "Russian search failed in English help.");
                Find<TextBox>(guide, "EditorHelpSearch").Text = "";
                await Until(() => guideList.Items.Count > 10, "English search did not reset.");
                guideList.SelectedItem = "GettingStartedPlay";
                await Until(() => guideText.Text?.Contains("In F5: F7") == true &&
                    guideText.Text.Contains("In the standalone game, Esc") == true, "English game/preview pause instructions missing.");
                guideList.SelectedItem = "GettingStartedExport";
                await Until(() => guideText.Text?.Contains("Keep the executable named Game.exe") == true &&
                    guideText.Text.Contains("rename the entire game folder") == true, "English fixed executable name guidance missing.");
                guideList.SelectedItem = "GettingStartedCSharpRun";
                await Until(() => guideText.Text?.Contains("not a security sandbox", StringComparison.OrdinalIgnoreCase) == true ||
                    guideText.Text?.Contains("nor Game.exe is a security sandbox") == true, "English sandbox warning missing.");
                Click(Find<Button>(guide, "EditorHelpClose"));
                await Until(() => !guide.IsVisible, "English Close did not close the guide.");
            }
            finally { if (guide.IsVisible) guide.Close(); }
            modal = await Open();
            Find<TextBox>(modal, "TemplateCatalogSearch").Text = "лабиринт";
            await Until(() => Find<ListBox>(modal, "TemplateCatalogList").Items.OfType<ProjectTemplateEntry>().Any(row => row.Id == "TemplateTileMapOption"),
                "Russian search failed in English editor.");
            Click(Find<Button>(modal, "TemplateCatalogCancel"));
            await Until(() => !modal.IsVisible, "English cancel failed.");
            modal = await Open();
            list = Find<ListBox>(modal, "TemplateCatalogList");
            Find<TextBox>(modal, "TemplateCatalogSearch").Text = "local C# SDK";
            await Until(() => list.Items.OfType<ProjectTemplateEntry>().Select(row => row.Id).SequenceEqual(["TemplateUserCSharpLabOption"]) &&
                list.SelectedItem is ProjectTemplateEntry { Id: "TemplateUserCSharpLabOption" } &&
                Find<Button>(modal, "TemplateCatalogChoose").IsEnabled, "Local C# example is not discoverable from catalog.");
            if (ProjectTemplateChoice.SelectedItem != TemplateSessionLabOption)
                throw new Exception("Local C# catalog results changed the launcher before confirmation.");
            Click(Find<Button>(modal, "TemplateCatalogChoose"));
            await Until(() => ProjectTemplateChoice.SelectedItem == TemplateUserCSharpLabOption,
                "Local C# template selection did not return by identity.");
            if (_currentProject is not null || ProjectNameInput.Text != "Каталог-шаблон-тест" ||
                ProjectTemplateSummary.Text?.Contains("consent", StringComparison.OrdinalIgnoreCase) != true)
                throw new Exception("Local C# selection omitted consent guidance or created a project.");
        }
        finally
        {
            if (modal is { IsVisible: true }) modal.Close();
            TemplateContactOption.IsEnabled = contactEnabled;
            TemplateSessionLabOption.IsEnabled = sessionEnabled;
            TemplateUserCSharpLabOption.IsEnabled = userCSharpEnabled;
            TemplateDemoOption.IsEnabled = demoEnabled;
            TemplateQuestLabOption.IsEnabled = questEnabled;
            TemplateDialogueLabOption.IsEnabled = dialogueEnabled;
            TemplateTimedRelayOption.IsEnabled = relayEnabled;
            ProjectTemplateChoice.SelectedItem = originalSelection;
            ProjectNameInput.Text = originalName;
            EditorLocalization.Apply("ru");
            RefreshTemplateSummary();
        }
    }
}
