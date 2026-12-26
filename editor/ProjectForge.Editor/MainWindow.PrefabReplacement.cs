using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Find a single unlocked independent object and an explicitly selected source asset.</summary>
    private bool TryPrefabReplacementTarget(out ForgeProjectManifest project, out ForgeSceneManifest scene,
        out ForgeSceneEntity entity, out string file)
    {
        project = null!; scene = null!; entity = null!; file = "";
        if (_currentProject is not { } currentProject || _currentScene is not { } currentScene ||
            _selectedEntityId is not Guid id || _groupSelection.Length > 1 || _fixedObjects.Contains(id) ||
            _selectedPrefabVersion != 1 || PrefabFilesList.SelectedItem is not string sourceFile ||
            currentScene.Entities.FirstOrDefault(e => e.Id == id && e.ParentId is null && e.PrefabInstance is null) is not { } target ||
            currentScene.Entities.Any(e => e.ParentId == id)) return false;
        project = currentProject; scene = currentScene; entity = target; file = sourceFile;
        return true;
    }

    /// <summary>Expose replacement only for a suitable independent object and selected existing template.</summary>
    private void RefreshPrefabReplacementAction()
    {
        if (ReplacePrefabSourceButton is not null)
            ReplacePrefabSourceButton.IsEnabled = TryPrefabReplacementTarget(out _, out _, out _, out _);
    }

    /// <summary>Reject changes to the chosen object, scene or asset while the preview is open.</summary>
    private bool PrefabReplacementScopeMatches(ForgeProjectManifest project, ForgeSceneManifest scene,
        ForgeSceneEntity entity, string file) =>
        ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
        _selectedEntityId == entity.Id && _groupSelection.Length <= 1 && !_fixedObjects.Contains(entity.Id) &&
        string.Equals(PrefabFilesList.SelectedItem as string, file, StringComparison.Ordinal);

    /// <summary>Launch the explicit source-file replacement preview.</summary>
    private async void OnReplacePrefabSourceClick(object? sender, RoutedEventArgs args) => await ReplacePrefabSourceAsync();

    /// <summary>Prepare, confirm and atomically replace an unchanged source; never modify a scene or automatically refresh instances.</summary>
    private async Task<bool> ReplacePrefabSourceAsync()
    {
        if (_saving || _switching || _confirming || _dragEntityId.HasValue || _marquee is not null ||
            !TryPrefabReplacementTarget(out var project, out var scene, out var entity, out var file)) return false;
        _confirming = true;
        try
        {
            ValidatePrefabAssets(project, entity);
            var plan = await _projectService.PreparePrefabReplacementAsync(project, file, entity);
            if (!PrefabReplacementScopeMatches(project, scene, entity, file))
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
            if (!PrefabReplacementScopeMatches(project, scene, entity, file))
            {
                SetStatus(EditorLocalization.Get("ReplacePrefabStale"));
                return false;
            }
            IsEnabled = false;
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
