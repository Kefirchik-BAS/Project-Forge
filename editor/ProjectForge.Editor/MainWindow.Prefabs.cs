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
        InsertPrefabButton.IsEnabled = InsertLinkedPrefabButton.IsEnabled = RestorePrefabBackupButton.IsEnabled = PrefabFilesList.SelectedItem is string;
        RefreshPrefabReplacementAction();
    }

    /// <summary>Enables insertion only if a template was selected.</summary>
    private void OnPrefabSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        InsertPrefabButton.IsEnabled = InsertLinkedPrefabButton.IsEnabled = RestorePrefabBackupButton.IsEnabled = PrefabFilesList.SelectedItem is string;
        RefreshPrefabReplacementAction();
    }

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
        finally { IsEnabled = true; _switching = false; RefreshPrefabReplacementAction(); }
    }

    /// <summary>Handles insertion into the active scene.</summary>
    private async void OnInsertPrefabClick(object? sender, RoutedEventArgs e) => await InsertPrefabAsync();

    /// <summary>Explicitly insert a snapshot retaining its source UUID.</summary>
    private async void OnInsertLinkedPrefabClick(object? sender, RoutedEventArgs e) => await InsertPrefabAsync(true);

    /// <summary>Loads a fresh copy first, then appends it with a single undoable scene transaction.</summary>
    private async Task<bool> InsertPrefabAsync(bool linked = false)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene ||
            PrefabFilesList.SelectedItem is not string file ||
            _switching || _confirming || _saving || _dragEntityId.HasValue) return false;
        _switching = true;
        IsEnabled = false;
        try
        {
            var entity = linked ? await _projectService.InstantiateLinkedPrefabAsync(project, file)
                : await _projectService.InstantiatePrefabAsync(project, file);
            ValidatePrefabAssets(project, entity);
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene)) return false;
            var entities = scene.Entities.Append(entity).ToArray();
            if (linked) ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();
            _currentScene = scene with { Entities = entities };
            RefreshHierarchy(entity.Id);
            SetStatus(EditorLocalization.Get(linked ? "LinkedPrefabInserted" : "PrefabInserted"));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("PrefabFailed"), error);
            return false;
        }
        finally { IsEnabled = true; _switching = false; RefreshPrefabReplacementAction(); }
    }

    /// <summary>Verify the same project-local sprite and atlas dependencies used by normal insertion.</summary>
    private void ValidatePrefabAssets(ForgeProjectManifest project, ForgeSceneEntity entity)
    {
        if (ForgeSceneSprite2D.ReadAssetPath(entity) is { } path &&
            (!IsUsableSpriteAsset(path) || GetSpriteBitmap(path) is null))
            throw new InvalidDataException("Prefab sprite is unavailable.");
        SceneSpriteRegion.ValidateAssets(Path.GetDirectoryName(project.ProjectFilePath)!, [entity]);
        if (SceneAnimationLibrary.AllFrames(entity).Any(frame => !IsUsableSpriteAsset(frame)))
            throw new InvalidDataException("A prefab animation frame is unavailable.");
    }

    /// <summary>Resolve the exact selected linked object, excluding editing transitions and editor locks.</summary>
    private bool TryLinkedPrefabTarget(out ForgeProjectManifest project, out ForgeSceneManifest scene, out ForgeSceneEntity entity)
    {
        project = null!; scene = null!; entity = null!;
        if (_currentProject is not { } currentProject || _currentScene is not { } currentScene ||
            _selectedEntityId is not Guid id || _groupSelection.Length > 1 || _fixedObjects.Contains(id) ||
            _saving || _switching || _confirming || _dragEntityId.HasValue || _marquee is not null ||
            currentScene.Entities.FirstOrDefault(e => e.Id == id && e.PrefabInstance != null) is not { } current) return false;
        project = currentProject; scene = currentScene; entity = current;
        return true;
    }

    /// <summary>Refresh only inherited component groups from the uniquely resolved source and validate the whole scene before writing.</summary>
    private async void OnRefreshLinkedPrefabClick(object? sender, RoutedEventArgs args) => await RefreshLinkedPrefabAsync();

    /// <summary>Apply a single undoable refresh; missing or ambiguous sources leave materialized data untouched.</summary>
    private async Task<bool> RefreshLinkedPrefabAsync()
    {
        if (!TryLinkedPrefabTarget(out var project, out var scene, out var entity)) return false;
        _switching = true; IsEnabled = false;
        try
        {
            var result = await _projectService.RefreshLinkedPrefabAsync(project, entity);
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene) ||
                _selectedEntityId != entity.Id || _fixedObjects.Contains(entity.Id)) return false;
            if (ReferenceEquals(result.Entity, entity))
            {
                SetStatus(EditorLocalization.Format("LinkedPrefabUnchanged", result.SourceName, result.Overrides));
                return true;
            }
            ValidatePrefabAssets(project, result.Entity);
            var entities = scene.Entities.Select(e => e.Id == entity.Id ? result.Entity : e).ToArray();
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();
            _currentScene = scene with { Entities = entities };
            RefreshHierarchy(entity.Id, preserveFilter: true);
            SetStatus(EditorLocalization.Format("LinkedPrefabRefreshed", result.SourceName, result.Updated, result.Overrides));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("LinkedPrefabRefreshFailed"), error);
            return false;
        }
        finally { IsEnabled = true; _switching = false; RefreshPrefabReplacementAction(); }
    }

    /// <summary>Remove just the association, leaving the materialized object and all relationships intact.</summary>
    private void OnDetachLinkedPrefabClick(object? sender, RoutedEventArgs args)
    {
        if (!TryLinkedPrefabTarget(out _, out var scene, out var entity)) return;
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(e => e.Id == entity.Id ? PrefabInstanceRules.Detach(e) : e).ToArray() };
        RefreshHierarchy(entity.Id, preserveFilter: true);
        SetStatus(EditorLocalization.Get("LinkedPrefabDetached"));
    }

    /// <summary>Expose linked source identity and locally changed groups alongside the normal single-object inspector.</summary>
    private void UpdatePrefabInspector(ForgeSceneEntity? entity)
    {
        SavePrefabButton.IsEnabled = entity is not null && entity.ParentId is null &&
            _currentScene is not null && !_currentScene.Entities.Any(item => item.ParentId == entity.Id);
        RefreshPrefabReplacementAction();
        LinkedPrefabPanel.IsVisible = entity?.PrefabInstance is not null;
        bool editable = entity?.PrefabInstance is not null && !_fixedObjects.Contains(entity.Id);
        RefreshLinkedPrefabButton.IsEnabled = DetachLinkedPrefabButton.IsEnabled = editable;
        ResetPrefabOverridesButton.IsEnabled = false;
        if (entity?.PrefabInstance is not { } link) return;
        LinkedPrefabId.Text = link.PrefabId.ToString("D");
        int overrides = PrefabInstanceRules.CountOverrides(entity);
        LinkedPrefabOverrideStatus.Text = EditorLocalization.Format("LinkedPrefabOverrides", overrides);
        ResetPrefabOverridesButton.IsEnabled = editable && overrides > 0;
    }
}
