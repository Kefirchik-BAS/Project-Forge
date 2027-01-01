using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private SceneCatalogRow[] _sceneRows = [];

    /// <summary>A display item identifies a scene by its stable direct file, never by its editable label.</summary>
    private sealed record SceneChoice(string File, string Label, Guid? Id)
    {
        public override string ToString() => Label;
    }

    /// <summary>Refresh metadata away from the UI thread, falling back to filenames for damaged scenes.</summary>
    private async Task RefreshSceneListAsync(bool preserveSelection = false, ForgeSceneManifest? freshlyLoadedStartup = null,
        StartupSceneCatalogReads? startupReads=null)
    {
        if (_currentProject is not { } project)
        {
            _sceneRows = [];
            ProjectScenesList.ItemsSource = Array.Empty<SceneChoice>();
            ProjectStartSceneText.Text = "";
            NewSceneNameInput.Text = "";
            return;
        }
        try
        {
            var rows = await Task.Run(() => _projectService.ReadSceneRowsAsync(project,freshlyLoadedStartup,startupReads));
            if (!ReferenceEquals(_currentProject, project)) return;
            _sceneRows = rows;
            ShowSceneChoices(preserveSelection);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            if (!ReferenceEquals(_currentProject, project)) return;
            _sceneRows = [];
            ProjectScenesList.ItemsSource = Array.Empty<SceneChoice>();
            Log(error.Message);
        }
    }

    /// <summary>Refresh labels without filesystem IO, including renamed dirty snapshots and startup marker.</summary>
    private void ShowSceneChoices(bool preserveSelection = true)
    {
        var active = _currentScene;
        var activeFile = Path.GetFileName(active?.SceneFilePath);
        var selectedFile = preserveSelection && ProjectScenesList.SelectedItem is SceneChoice selected ? selected.File : activeFile;
        var startId = _currentProject?.DefaultScene;
        var rows = _sceneRows.Select(row => active is not null && row.File == activeFile
            ? row with { Id = active.SceneId, Name = active.Name } : row).ToArray();
        // Keep file labels visible alongside editable names, since different scenes can share a name.
        var choices = rows.Select(row => new SceneChoice(row.File,
            (row.Id is not null && row.Id == startId ? "★ " : "") +
            (row.Name is { Length: > 0 } ? row.Name + " (" + row.File + ")" : row.File), row.Id)).ToArray();
        ProjectScenesList.ItemsSource = choices;
        ProjectScenesList.SelectedItem = choices.FirstOrDefault(row => row.File == selectedFile);
        var start = rows.FirstOrDefault(row => row.Id is not null && row.Id == startId);
        if (start is not null) ProjectStartSceneText.Text = (start.Name ?? start.File) + " (" + start.File + ")";
    }

    /// <summary>Rename the open scene as one undoable edit; a normal save persists the human-readable label.</summary>
    private void OnRenameSceneClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is not { } scene || _saving || _switching || _confirming ||
            _runtimeService is not null || _dragEntityId.HasValue) return;
        try
        {
            var next = ProjectService.RenameScene(scene, NewSceneNameInput.Text ?? "");
            if (ReferenceEquals(next, scene)) return;
            RememberScene();
            _currentScene = next;
            ShowSceneChoices();
            RefreshHierarchy(selectionIds: SelectedIds());
            NewSceneNameInput.Text = "";
            SetStatus(EditorLocalization.Format("SceneRenamed", next.Name));
        }
        catch (ArgumentException error) { SetStatus(EditorLocalization.Get("SceneRenameInvalid")); Log(error.Message); }
    }

    /// <summary>Switches to the selected scene only after the current edit has been saved or discarded.</summary>
    private async void OnOpenSceneClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || ProjectScenesList.SelectedItem is not SceneChoice choice ||
            choice.File == Path.GetFileName(_currentScene?.SceneFilePath)) return;
        await SwitchSceneAsync(() => _projectService.LoadSceneAsync(project, choice.File));
    }

    /// <summary>Make the selected scene the persistent project start without switching or saving the active edit.</summary>
    private async void OnSetStartSceneClick(object? sender, RoutedEventArgs args)
    {
        if (ProjectScenesList.SelectedItem is SceneChoice choice)
            await SetStartSceneChoiceAsync(choice);
    }

    /// <summary>One persistent startup assignment path for the scene list and the level map.</summary>
    private async Task<bool> SetStartSceneChoiceAsync(SceneChoice choice)
    {
        if (_currentProject is not { } project || !CanManageSceneMap()) return false;
        _switching = true;
        IsEnabled = false;
        try
        {
            await ProjectService.VerifyProjectRevisionAsync(project);
            var selected = await _projectService.LoadSceneAsync(project, choice.File);
            if (choice.Id is Guid expected && selected.SceneId != expected)
                throw new InvalidDataException(EditorLocalization.Get("SceneMapChanged"));
            var updated = await _projectService.SetDefaultSceneAsync(project, selected.SceneId);
            _currentProject = updated;
            _sceneRows = _sceneRows.Select(row => row.File == choice.File ? row with { Id = selected.SceneId, Name = selected.Name } : row).ToArray();
            ProjectStartSceneText.Text = selected.Name + " (" + choice.File + ")";
            ShowSceneChoices();
            SetStatus(EditorLocalization.Format("SceneStartChanged", selected.Name));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("SceneStartFailed"), error);
            return false;
        }
        finally
        {
            IsEnabled = true;
            _switching = false;
        }
    }

    /// <summary>Creates an additional empty scene after the current scene's unsaved-edit decision.</summary>
    private async void OnCreateSceneClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project) return;
        var name = NewSceneNameInput.Text?.Trim() ?? "";
        if (name.Length == 0) { SetStatus(EditorLocalization.Get("NewSceneName")); return; }
        if (await SwitchSceneAsync(() => _projectService.CreateSceneAsync(project, name)))
            NewSceneNameInput.Text = "";
    }

    /// <summary>Creates a copy of the selected saved scene under the supplied new name.</summary>
    private async void OnDuplicateSceneClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || ProjectScenesList.SelectedItem is not SceneChoice choice) return;
        var name = NewSceneNameInput.Text?.Trim() ?? "";
        if (name.Length == 0) { SetStatus(EditorLocalization.Get("NewSceneName")); return; }
        if (await SwitchSceneAsync(() => _projectService.DuplicateSceneAsync(project, choice.File, name)))
            NewSceneNameInput.Text = "";
    }

    /// <summary>Review and copy a saved scene while retaining the currently open scene, selection and edit history.</summary>
    private async void OnSceneCopyWithoutOpenClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } active ||
            ProjectScenesList.SelectedItem is not SceneChoice choice ||
            _saving || _switching || _confirming || _dragEntityId.HasValue || _marquee is not null ||
            _brushStroke is not null || _runtimeService is not null || _boundPreviewBusy || _bindingBusy) return;
        string name = NewSceneNameInput.Text?.Trim() ?? "";
        if (name.Length == 0) { SetStatus(EditorLocalization.Get("NewSceneName")); return; }
        if (choice.Id is not Guid expected || expected == Guid.Empty)
        { SetStatus(EditorLocalization.Get("SceneCopyChanged"), warning: true); return; }
        _confirming = true;
        try
        {
            IsEnabled = false;
            SceneCopyReview review;
            try { review = await _projectService.InspectSceneCopyAsync(project, choice.File, expected, name); }
            finally { IsEnabled = true; }
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(active, _currentScene)) return;
            var dialog = new Window
            {
                Title = EditorLocalization.Get("SceneCopyTitle"), Width = 530, Height = 300,
                MinWidth = 390, MinHeight = 250, WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var body = new StackPanel { Spacing = 10 };
            body.Children.Add(new SelectableTextBlock { Name = "SceneCopySource", Text = review.Scene.Name + " (" + choice.File + ")",
                TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
            body.Children.Add(new SelectableTextBlock { Name = "SceneCopyDestination", Text = EditorLocalization.Format("SceneCopyNewName", review.Name),
                TextWrapping = TextWrapping.Wrap });
            body.Children.Add(new TextBlock { Text = EditorLocalization.Format("SceneCopySummary",
                review.Scene.Entities.Length, EditorLocalization.Get(review.Graph is null ? "SceneCopyNoGraph" : "SceneCopyHasGraph")),
                TextWrapping = TextWrapping.Wrap });
            body.Children.Add(new TextBlock { Text = EditorLocalization.Get("SceneCopyHelp"), TextWrapping = TextWrapping.Wrap });
            if (active.SceneId == expected && HasChanges)
                body.Children.Add(new TextBlock { Name = "SceneCopyDirtyWarning", Text = EditorLocalization.Get("SceneCopyDirty"),
                    Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap });
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
            var cancel = new Button { Name = "SceneCopyCancel", Content = EditorLocalization.Get("Cancel"), IsCancel = true };
            var confirm = new Button { Name = "SceneCopyConfirm", Content = EditorLocalization.Get("SceneCopyApply") };
            cancel.Click += (_, _) => dialog.Close(false);
            confirm.Click += (_, _) => dialog.Close(true);
            buttons.Children.Add(cancel); buttons.Children.Add(confirm);
            var layout = new DockPanel { Margin = new Thickness(14), LastChildFill = true };
            DockPanel.SetDock(buttons, Dock.Bottom); buttons.Margin = new Thickness(0, 10, 0, 0);
            layout.Children.Add(buttons); layout.Children.Add(new ScrollViewer { Content = body }); dialog.Content = layout;
            dialog.Opened += (_, _) => cancel.Focus();
            if (await dialog.ShowDialog<bool>(this) != true) return;
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(active, _currentScene)) return;
            _switching = true; IsEnabled = false;
            try
            {
                var copy = await _projectService.DuplicateReviewedSceneAsync(project, review);
                // Refresh only catalog metadata: don't reset the scene, selection, history or camera.
                await RefreshSceneListAsync(preserveSelection: true);
                if (_resourceDock is { } dock) await dock.RefreshAsync();
                if (_floatingResourceBrowser is { } floating) await floating.Browser.RefreshAsync();
                NewSceneNameInput.Text = "";
                SetStatus(EditorLocalization.Format("SceneCopyDone", copy.Name));
            }
            finally { _switching = false; IsEnabled = true; }
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("SceneCopyFailed"), error); }
        finally { _confirming = false; }
    }

    /// <summary>Loads before switching, keeping the previous scene intact on cancellation or failure.</summary>
    private async Task<bool> SwitchSceneAsync(Func<Task<ForgeSceneManifest>> load, bool requireClean = false,
        bool preserveManagementSelectionOnFailure = false)
    {
        if (requireClean && HasChanges) { SetStatus(EditorLocalization.Get("InspectCrossSceneDirty")); return false; }
        if (_currentProject is null || !await CanLeaveAsync())
        { await RefreshSceneListAsync(preserveSelection: preserveManagementSelectionOnFailure); return false; }
        _switching = true;
        IsEnabled = false;
        try
        {
            var next = await load();
            StopRuntime();
            SceneCanvas.Children.Clear();
            ResetHistory();
            _savedScene = next;
            _savedSceneRevision = next.SourceRevision;
            _currentScene = next;
            _selectedEntityId = null;
            _cameraZoom = 1.0;
            _cameraOffset = new Point(0, 0);
            SceneHierarchySearch.Text = "";
            await RefreshSceneListAsync();
            RefreshHierarchy();
            RunPreviewButton.IsEnabled = true;
            SetStatus(EditorLocalization.Format("SceneOpened", next.Name));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("SceneOpenFailed"), error);
            await RefreshSceneListAsync(preserveSelection: preserveManagementSelectionOnFailure);
            return false;
        }
        finally
        {
            IsEnabled = true;
            _switching = false;
            RefreshFirstProjectGuideContext();
        }
    }
}
