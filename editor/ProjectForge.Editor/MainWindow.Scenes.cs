using Avalonia;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private SceneCatalogRow[] _sceneRows = [];

    /// <summary>A display item identifies a scene by its stable direct file, never by its editable label.</summary>
    private sealed record SceneChoice(string File, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>Refresh metadata away from the UI thread, falling back to filenames for damaged scenes.</summary>
    private async Task RefreshSceneListAsync()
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
            var rows = await Task.Run(() => _projectService.ReadSceneRowsAsync(project));
            if (!ReferenceEquals(_currentProject, project)) return;
            _sceneRows = rows;
            ShowSceneChoices(false);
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
            (row.Name is { Length: > 0 } ? row.Name + " (" + row.File + ")" : row.File))).ToArray();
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
        if (_currentProject is not { } project || ProjectScenesList.SelectedItem is not SceneChoice choice ||
            _saving || _switching || _confirming || _dragEntityId.HasValue || _runtimeService is not null) return;
        _switching = true;
        IsEnabled = false;
        try
        {
            var selected = await _projectService.LoadSceneAsync(project, choice.File);
            var updated = await _projectService.SetDefaultSceneAsync(project, selected.SceneId);
            _currentProject = updated;
            _sceneRows = _sceneRows.Select(row => row.File == choice.File ? row with { Id = selected.SceneId, Name = selected.Name } : row).ToArray();
            ProjectStartSceneText.Text = selected.Name + " (" + choice.File + ")";
            ShowSceneChoices();
            SetStatus(EditorLocalization.Format("SceneStartChanged", selected.Name));
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("SceneStartFailed"), error);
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

    /// <summary>Loads before switching, keeping the previous scene intact on cancellation or failure.</summary>
    private async Task<bool> SwitchSceneAsync(Func<Task<ForgeSceneManifest>> load, bool requireClean = false)
    {
        if (requireClean && HasChanges) { SetStatus(EditorLocalization.Get("InspectCrossSceneDirty")); return false; }
        if (_currentProject is null || !await CanLeaveAsync()) { await RefreshSceneListAsync(); return false; }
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
            await RefreshSceneListAsync();
            return false;
        }
        finally
        {
            IsEnabled = true;
            _switching = false;
        }
    }
}
