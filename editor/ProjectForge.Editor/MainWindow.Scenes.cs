using Avalonia;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Shows existing scene files and indicates the currently open scene.</summary>
    private void RefreshSceneList()
    {
        if (_currentProject is null)
        {
            ProjectScenesList.ItemsSource = Array.Empty<string>();
            ProjectStartSceneText.Text = "";
            NewSceneNameInput.Text = "";
            return;
        }
        try
        {
            var files = _projectService.ListSceneFiles(_currentProject);
            ProjectScenesList.ItemsSource = files;
            ProjectScenesList.SelectedItem = files.FirstOrDefault(file =>
                file == Path.GetFileName(_currentScene?.SceneFilePath));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            ProjectScenesList.ItemsSource = Array.Empty<string>();
            Log(error.Message);
        }
    }

    /// <summary>Switches to the selected scene only after the current edit has been saved or discarded.</summary>
    private async void OnOpenSceneClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || ProjectScenesList.SelectedItem is not string file ||
            file == Path.GetFileName(_currentScene?.SceneFilePath)) return;
        await SwitchSceneAsync(() => _projectService.LoadSceneAsync(project, file));
    }

    /// <summary>Make the selected scene the persistent project start without switching or saving the active edit.</summary>
    private async void OnSetStartSceneClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || ProjectScenesList.SelectedItem is not string file ||
            _saving || _switching || _confirming || _dragEntityId.HasValue || _runtimeService is not null) return;
        _switching = true;
        IsEnabled = false;
        try
        {
            var selected = await _projectService.LoadSceneAsync(project, file);
            var updated = await _projectService.SetDefaultSceneAsync(project, selected.SceneId);
            _currentProject = updated;
            ProjectStartSceneText.Text = selected.Name + " (" + file + ")";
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
        if (_currentProject is not { } project || ProjectScenesList.SelectedItem is not string file) return;
        var name = NewSceneNameInput.Text?.Trim() ?? "";
        if (name.Length == 0) { SetStatus(EditorLocalization.Get("NewSceneName")); return; }
        if (await SwitchSceneAsync(() => _projectService.DuplicateSceneAsync(project, file, name)))
            NewSceneNameInput.Text = "";
    }

    /// <summary>Loads before switching, keeping the previous scene intact on cancellation or failure.</summary>
    private async Task<bool> SwitchSceneAsync(Func<Task<ForgeSceneManifest>> load)
    {
        if (_currentProject is null || !await CanLeaveAsync()) { RefreshSceneList(); return false; }
        _switching = true;
        IsEnabled = false;
        try
        {
            var next = await load();
            StopRuntime();
            SceneCanvas.Children.Clear();
            ResetHistory();
            _savedScene = next;
            _currentScene = next;
            _selectedEntityId = null;
            _cameraZoom = 1.0;
            _cameraOffset = new Point(0, 0);
            SceneHierarchySearch.Text = "";
            RefreshSceneList();
            RefreshHierarchy();
            RunPreviewButton.IsEnabled = true;
            SetStatus(EditorLocalization.Format("SceneOpened", next.Name));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("SceneOpenFailed"), error);
            RefreshSceneList();
            return false;
        }
        finally
        {
            IsEnabled = true;
            _switching = false;
        }
    }
}
