using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Find one independent source object for v1 or a complete unlocked branch for v2.</summary>
    private bool TryPrefabReplacementTarget(out ForgeProjectManifest project, out ForgeSceneManifest scene,
        out ForgeSceneEntity entity, out string file)
    {
        project = null!; scene = null!; entity = null!; file = "";
        if (_currentProject is not { } currentProject || _currentScene is not { } currentScene ||
            _selectedEntityId is not Guid id || _groupSelection.Length > 1 || _fixedObjects.Contains(id) ||
            _selectedPrefabVersion is not (1 or 2) || PrefabFilesList.SelectedItem is not string sourceFile ||
            currentScene.Entities.FirstOrDefault(e => e.Id == id && e.PrefabInstance is null) is not { } target) return false;
        bool hasChildren = currentScene.Entities.Any(e => e.ParentId == id);
        if (_selectedPrefabVersion == 1 && (hasChildren || target.ParentId.HasValue)) return false;
        if (_selectedPrefabVersion == 2)
        {
            if (!hasChildren) return false;
            var branch = SceneHierarchy2D.Subtree(currentScene.Entities, id);
            if (branch.Length > ProjectService.MaxPrefabBranchEntities ||
                branch.Any(member => member.PrefabInstance is not null || _fixedObjects.Contains(member.Id))) return false;
        }
        project = currentProject; scene = currentScene; entity = target; file = sourceFile;
        return true;
    }

    /// <summary>Expose replacement only for a suitable independent object/branch and a matching selected source format.</summary>
    private void RefreshPrefabReplacementAction()
    {
        if (ReplacePrefabSourceButton is not null)
            ReplacePrefabSourceButton.IsEnabled = TryPrefabReplacementTarget(out _, out _, out _, out _);
    }

    /// <summary>Reject changes to the chosen object, whole branch locks, scene or asset while the preview is open.</summary>
    private bool PrefabReplacementScopeMatches(ForgeProjectManifest project, ForgeSceneManifest scene,
        ForgeSceneEntity entity, string file, int version) =>
        _selectedPrefabVersion == version && TryPrefabReplacementTarget(out var nowProject, out var nowScene, out var nowEntity, out var nowFile) &&
        ReferenceEquals(project, nowProject) && ReferenceEquals(scene, nowScene) && ReferenceEquals(entity, nowEntity) &&
        string.Equals(nowFile, file, StringComparison.Ordinal);

    /// <summary>Launch the explicit source-file replacement preview.</summary>
    private async void OnReplacePrefabSourceClick(object? sender, RoutedEventArgs args) => await ReplacePrefabSourceAsync();

    /// <summary>Prepare, confirm and atomically replace an unchanged source; never modify a scene or automatically refresh instances.</summary>
    private async Task<bool> ReplacePrefabSourceAsync()
    {
        if (_saving || _switching || _confirming || _dragEntityId.HasValue || _marquee is not null ||
            !TryPrefabReplacementTarget(out var project, out var scene, out var entity, out var file)) return false;
        int version = _selectedPrefabVersion!.Value;
        var members = version == 2 ? SceneHierarchy2D.Subtree(scene.Entities, entity.Id) : [entity];
        _confirming = true;
        try
        {
            foreach (var member in members) ValidatePrefabAssets(project, member);
            var plan = version == 2 ? await _projectService.PrepareBranchPrefabReplacementAsync(project, file, scene.Entities, entity.Id)
                : await _projectService.PreparePrefabReplacementAsync(project, file, entity);
            if (!PrefabReplacementScopeMatches(project, scene, entity, file, version))
            {
                SetStatus(EditorLocalization.Get("ReplacePrefabStale"));
                return false;
            }
            if (!plan.Changed)
            {
                SetStatus(EditorLocalization.Get("ReplacePrefabUnchanged"));
                return true;
            }
            if (!await new PrefabSourceReplaceWindow(plan).ShowDialog<bool>(this)) return false;
            if (!PrefabReplacementScopeMatches(project, scene, entity, file, version))
            {
                SetStatus(EditorLocalization.Get("ReplacePrefabStale"));
                return false;
            }
            IsEnabled = false;
            foreach (var member in members) ValidatePrefabAssets(project, member);
            var backup = await _projectService.ApplyPrefabReplacementAsync(project, plan);
            RefreshPrefabs(file);
            SetStatus(EditorLocalization.Format("ReplacePrefabSaved", backup ?? ""));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("ReplacePrefabFailed"), error);
            return false;
        }
        finally
        {
            IsEnabled = true; _confirming = false;
            RefreshPrefabReplacementAction();
        }
    }
}
