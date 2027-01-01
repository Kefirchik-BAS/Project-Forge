using Avalonia.Controls;
using Avalonia.Interactivity;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private int? _selectedPrefabVersion;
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
        RefreshPrefabFileActions();
    }

    /// <summary>Enables insertion only if a template was selected.</summary>
    private void OnPrefabSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        CancelPrefabPlacement();
        RefreshPrefabFileActions();
    }

    /// <summary>Describe the selected source kind and disable unsupported single-object actions for a branch.</summary>
    private void RefreshPrefabFileActions()
    {
        _selectedPrefabVersion = null;
        bool selected = PrefabFilesList.SelectedItem is string;
        if (_currentProject is { } project && PrefabFilesList.SelectedItem is string file)
            try { _selectedPrefabVersion = _projectService.ReadPrefabVersion(project, file); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or JsonException)
            { Log(error.Message); }
        InsertPrefabButton.IsEnabled = selected;
        InsertLinkedPrefabButton.IsEnabled = _selectedPrefabVersion == 1;
        PlacePrefabButton.IsEnabled = _selectedPrefabVersion is 1 or 2;
        PlaceLinkedPrefabButton.IsEnabled = _selectedPrefabVersion == 1;
        RestorePrefabBackupButton.IsEnabled = _selectedPrefabVersion is 1 or 2;
        PrefabKindText.IsVisible = selected;
        PrefabKindText.Text = EditorLocalization.Get(_selectedPrefabVersion switch
        { 1 => "PrefabSingleKind", 2 => "PrefabBranchKind", _ => "PrefabUnknownKind" });
        RefreshPrefabReplacementAction();
    }

    /// <summary>Refreshes the project template list without modifying scene history.</summary>
    private void OnRefreshPrefabsClick(object? sender, RoutedEventArgs e) =>
        RefreshPrefabs(PrefabFilesList.SelectedItem as string);

    /// <summary>Open a saved-source visual catalog, then use the existing exact placement operation.</summary>
    private async void OnPrefabCatalogClick(object? sender,RoutedEventArgs args)
    {
        if(!CanUseResources()||_currentProject is not {} project||_currentScene is not {} scene||
            _isPanning||_hierarchyDrag is not null||_dockPointer is not null||_brushStroke is not null||_eraseOperation is not null)return;
        PrefabCatalogChoice? choice=null;
        _confirming=true;
        try
        {
            var listing=await _projectService.ReadPrefabCatalogAsync(project);
            if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))return;
            var favorites=_resourceFavorites??=ResourceFavorites.ForProject(project.ProjectId);
            var catalog=new PrefabCatalogWindow(_projectService,project,listing,PrefabFilesList.SelectedItem as string,favorites);
            choice=await catalog.ShowDialog<PrefabCatalogChoice?>(this);
            if(catalog.FavoritesChanged&&ReferenceEquals(project,_currentProject))
            {
                _resourceDock?.RefreshFavorites();
                _floatingResourceBrowser?.Browser.RefreshFavorites();
            }
            if(choice is null)return;
            await _projectService.ConfirmPrefabCatalogPreviewAsync(project,choice.Review,choice.Action!=PrefabCatalogAction.Select);
            if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))return;
            RefreshPrefabs(choice.Review.Row.File);
            if(!Equals(PrefabFilesList.SelectedItem,choice.Review.Row.File))return;
        }
        catch(Exception error){ReportError(EditorLocalization.Get("PrefabCatalogStale"),error);return;}
        finally{_confirming=false;}
        if(choice is not null&&choice.Action!=PrefabCatalogAction.Select)
            await ArmPrefabPlacementAsync(choice.Action==PrefabCatalogAction.Linked,choice.Review);
    }

    /// <summary>Handles saving a selected standalone object as a reusable project asset.</summary>
    private async void OnSavePrefabClick(object? sender, RoutedEventArgs e) => await SavePrefabAsync();

    /// <summary>Explicitly save the selected parent and every descendant as one independent template.</summary>
    private async void OnSaveBranchPrefabClick(object? sender, RoutedEventArgs e) => await SavePrefabAsync(true);

    /// <summary>Writes the snapshot without requiring the scene itself to be saved.</summary>
    private async Task<bool> SavePrefabAsync(bool branch = false)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene ||
            _switching || _confirming || _saving || _dragEntityId.HasValue) return false;
        var entity = scene.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        if (entity is null || (branch ? !scene.Entities.Any(item => item.ParentId == entity.Id) :
            entity.ParentId.HasValue || scene.Entities.Any(item => item.ParentId == entity.Id))) return false;
        _switching = true;
        IsEnabled = false;
        try
        {
            var name = PrefabNameInput.Text?.Trim() ?? "";
            string file;
            if (branch)
            {
                foreach (var member in SceneHierarchy2D.Subtree(scene.Entities, entity.Id)) ValidatePrefabAssets(project, member);
                file = await _projectService.CreateBranchPrefabAsync(project, name, scene.Entities, entity.Id);
            }
            else
            {
                ValidatePrefabMaterial(project, entity);
                file = await _projectService.CreatePrefabAsync(project, name, entity);
            }
            RefreshPrefabs(file);
            PrefabNameInput.Text = "";
            SetStatus(EditorLocalization.Get(branch ? "PrefabBranchSaved" : "PrefabSaved"));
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

    /// <summary>Load and validate every member before appending the complete copy with one undoable scene transaction.</summary>
    private async Task<bool> InsertPrefabAsync(bool linked = false)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene ||
            PrefabFilesList.SelectedItem is not string file ||
            _switching || _confirming || _saving || _dragEntityId.HasValue) return false;
        CancelPrefabPlacement();
        _switching = true;
        IsEnabled = false;
        try
        {
            ForgeSceneEntity[] copies = linked ? [await _projectService.InstantiateLinkedPrefabAsync(project, file)]
                : await _projectService.InstantiatePrefabEntitiesAsync(project, file);
            foreach (var copy in copies) ValidatePrefabAssets(project, copy);
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene) ||
                !string.Equals(PrefabFilesList.SelectedItem as string, file, StringComparison.Ordinal)) return false;
            var entities = scene.Entities.Concat(copies).ToArray();
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();
            _currentScene = scene with { Entities = entities };
            RefreshHierarchy(copies.Single(copy => copy.ParentId is null).Id);
            SetStatus(copies.Length > 1 ? EditorLocalization.Format("PrefabBranchInserted", copies.Length) :
                EditorLocalization.Get(linked ? "LinkedPrefabInserted" : "PrefabInserted"));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("PrefabFailed"), error);
            return false;
        }
        finally { IsEnabled = true; _switching = false; RefreshPrefabReplacementAction(); }
    }

    /// <summary>Verify project-local sprite, material and atlas dependencies before any template edit is published.</summary>
    private void ValidatePrefabAssets(ForgeProjectManifest project, ForgeSceneEntity entity)
    {
        ValidatePrefabMaterial(project, entity);
        if (ForgeSceneSprite2D.ReadAssetPath(entity) is { } path &&
            (!IsUsableSpriteAsset(path) || GetSpriteBitmap(path) is null))
            throw new InvalidDataException("Prefab sprite is unavailable.");
        SceneSpriteRegion.ValidateAssets(Path.GetDirectoryName(project.ProjectFilePath)!, [entity]);
        if (SceneAnimationLibrary.AllFrames(entity).Any(frame => !IsUsableSpriteAsset(frame)))
            throw new InvalidDataException("A prefab animation frame is unavailable.");
    }

    /// <summary>Validate the stable project-local material ID without changing the saved fallback appearance.</summary>
    private static void ValidatePrefabMaterial(ForgeProjectManifest project, ForgeSceneEntity entity)
    {
        if (SceneMaterials.Read(entity) is Guid material && !project.Materials.Any(m => m.Id == material))
            throw new InvalidDataException(EditorLocalization.Get("PrefabMaterialMissing"));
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
        bool hasBranch = entity is not null && _currentScene is { } scene && scene.Entities.Any(item => item.ParentId == entity.Id);
        SaveBranchPrefabButton.IsVisible = hasBranch;
        if (hasBranch)
        {
            var members = SceneHierarchy2D.Subtree(_currentScene!.Entities, entity!.Id);
            SaveBranchPrefabButton.IsEnabled = members.Length <= ProjectService.MaxPrefabBranchEntities &&
                members.All(item => item.PrefabInstance is null);
        }
        else SaveBranchPrefabButton.IsEnabled = false;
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
