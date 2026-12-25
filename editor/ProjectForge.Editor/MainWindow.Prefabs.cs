using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Displays prefab assets shared by all scenes in the open project.</summary>
    private void RefreshPrefabs(string? selected = null)
    {
        string[] files = [];
        try
        {
            if (_currentProject is { } project) files = _projectService.ListPrefabFiles(project);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log(error.Message);
        }
        PrefabFilesList.ItemsSource = files;
        PrefabFilesList.SelectedItem = files.FirstOrDefault(file => file == selected);
        InsertPrefabButton.IsEnabled = PrefabFilesList.SelectedItem is string;
    }

    /// <summary>Enables insertion only if a template was selected.</summary>
    private void OnPrefabSelectionChanged(object? sender, SelectionChangedEventArgs e) =>
        InsertPrefabButton.IsEnabled = PrefabFilesList.SelectedItem is string;

    /// <summary>Refreshes the project template list without modifying scene history.</summary>
    private void OnRefreshPrefabsClick(object? sender, RoutedEventArgs e) =>
        RefreshPrefabs(PrefabFilesList.SelectedItem as string);

    /// <summary>Handles saving a selected standalone object as a reusable project asset.</summary>
    private async void OnSavePrefabClick(object? sender, RoutedEventArgs e) => await SavePrefabAsync();

    /// <summary>Writes the snapshot without requiring the scene itself to be saved.</summary>
    private async Task<bool> SavePrefabAsync()
    {
        if (_currentProject is not { } project || _currentScene is not { } scene ||
            _switching || _confirming || _saving || _dragEntityId.HasValue) return false;
        var entity = scene.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        if (entity is null || scene.Entities.Any(item => item.ParentId == entity.Id)) return false;
        _switching = true;
        IsEnabled = false;
        try
        {
            var name = PrefabNameInput.Text?.Trim() ?? "";
            var file = await _projectService.CreatePrefabAsync(project, name, entity);
            RefreshPrefabs(file);
            PrefabNameInput.Text = "";
            SetStatus(EditorLocalization.Get("PrefabSaved"));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("PrefabFailed"), error);
            return false;
        }
        finally { IsEnabled = true; _switching = false; }
    }

    /// <summary>Handles insertion into the active scene.</summary>
    private async void OnInsertPrefabClick(object? sender, RoutedEventArgs e) => await InsertPrefabAsync();

    /// <summary>Loads a fresh copy first, then appends it with a single undoable scene transaction.</summary>
    private async Task<bool> InsertPrefabAsync()
    {
        if (_currentProject is not { } project || _currentScene is not { } scene ||
            PrefabFilesList.SelectedItem is not string file ||
            _switching || _confirming || _saving || _dragEntityId.HasValue) return false;
        _switching = true;
        IsEnabled = false;
        try
        {
            var entity = await _projectService.InstantiatePrefabAsync(project, file);
            if (ForgeSceneSprite2D.ReadAssetPath(entity) is { } path &&
                (!IsUsableSpriteAsset(path) || GetSpriteBitmap(path) is null))
                throw new InvalidDataException("Prefab sprite is unavailable.");
            SceneSpriteRegion.ValidateAssets(Path.GetDirectoryName(project.ProjectFilePath)!,[entity]);
            if (SceneAnimationLibrary.AllFrames(entity).Any(frame => !IsUsableSpriteAsset(frame)))
                throw new InvalidDataException("A prefab animation frame is unavailable.");
            RememberScene();
            _currentScene = scene with { Entities = scene.Entities.Append(entity).ToArray() };
            RefreshHierarchy(entity.Id);
            SetStatus(EditorLocalization.Get("PrefabInserted"));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("PrefabFailed"), error);
            return false;
        }
        finally { IsEnabled = true; _switching = false; }
    }

    /// <summary>Disables template creation for parents and children until hierarchical prefabs are implemented.</summary>
    private void UpdatePrefabInspector(ForgeSceneEntity? entity) =>
        SavePrefabButton.IsEnabled = entity is not null && entity.ParentId is null &&
            _currentScene is not null && !_currentScene.Entities.Any(item => item.ParentId == entity.Id);
}
