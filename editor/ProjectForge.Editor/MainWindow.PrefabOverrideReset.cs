using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open a selective reset preview for the current linked instance.</summary>
    private async void OnResetPrefabOverridesClick(object? sender, RoutedEventArgs args) => await ResetPrefabOverridesAsync();

    /// <summary>Restore exactly the confirmed groups in one scene edit, protecting source revision, target and unrelated overrides.</summary>
    private async Task<bool> ResetPrefabOverridesAsync()
    {
        if (!TryLinkedPrefabTarget(out var project, out var scene, out var entity) ||
            PrefabInstanceRules.CountOverrides(entity) == 0) return false;
        bool ScopeMatches() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
            _selectedEntityId == entity.Id && _groupSelection.Length <= 1 && !_fixedObjects.Contains(entity.Id);
        _confirming = true; IsEnabled = false;
        try
        {
            var plan = await _projectService.PreparePrefabOverrideResetAsync(project, entity);
            if (!ScopeMatches()) { SetStatus(EditorLocalization.Get("PrefabBatchStale")); return false; }
            IsEnabled = true;
            var result = await new PrefabOverrideResetWindow(plan).ShowDialog<string[]?>(this);
            if (result is not { Length: > 0 }) return false;
            if (!ScopeMatches()) { SetStatus(EditorLocalization.Get("PrefabBatchStale")); return false; }
            IsEnabled = false;
            var updated = await _projectService.ApplyPrefabOverrideResetAsync(project, plan, result.ToHashSet(StringComparer.Ordinal));
            if (!ScopeMatches()) { SetStatus(EditorLocalization.Get("PrefabBatchStale")); return false; }
            ValidatePrefabAssets(project, updated);
            var entities = scene.Entities.Select(e => e.Id == entity.Id ? updated : e).ToArray();
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();
            _currentScene = scene with { Entities = entities };
            RefreshHierarchy(entity.Id, preserveFilter: true);
            SetStatus(EditorLocalization.Format("PrefabResetDone", result.Length, PrefabInstanceRules.CountOverrides(updated)));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("PrefabResetFailed"), error);
            return false;
        }
        finally { IsEnabled = true; _confirming = false; }
    }
}
