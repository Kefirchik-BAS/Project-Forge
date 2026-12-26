using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Show the batch commands only when the corresponding scope has editable linked instances.</summary>
    private void RefreshPrefabBatchActions()
    {
        if (RefreshSelectedPrefabsButton is null || RefreshScenePrefabsButton is null) return;
        var selected = SelectedIds().ToHashSet();
        bool any = false, anySelected = false;
        foreach (var entity in _currentScene?.Entities ?? [])
        {
            if (entity.PrefabInstance is null || _fixedObjects.Contains(entity.Id)) continue;
            any = true;
            if (selected.Contains(entity.Id)) { anySelected = true; break; }
        }
        RefreshSelectedPrefabsButton.IsEnabled = anySelected;
        RefreshScenePrefabsButton.IsEnabled = any;
    }

    /// <summary>Preview an update for the selected linked instances only.</summary>
    private async void OnRefreshSelectedPrefabsClick(object? sender, RoutedEventArgs args) => await RefreshPrefabBatchAsync(false);
    /// <summary>Preview an update for all unlocked linked instances in the current scene.</summary>
    private async void OnRefreshScenePrefabsClick(object? sender, RoutedEventArgs args) => await RefreshPrefabBatchAsync(true);

    /// <summary>Prepare one exact scene proposal; preserve locked instances and independent objects.</summary>
    private async Task<bool> RefreshPrefabBatchAsync(bool wholeScene)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _saving || _switching ||
            _confirming || _dragEntityId.HasValue || _marquee is not null) return false;
        var selected = SelectedIds().ToHashSet();
        var scope = scene.Entities.Where(entity => wholeScene || selected.Contains(entity.Id)).ToArray();
        var links = scope.Where(entity => entity.PrefabInstance is not null).ToArray();
        var targets = links.Where(entity => !_fixedObjects.Contains(entity.Id)).Select(entity => entity.Id).ToHashSet();
        int locked = links.Length - targets.Count;
        if (targets.Count == 0) return false;
        bool ScopeMatches() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
            selected.SetEquals(SelectedIds()) && targets.SetEquals(links.Where(entity => !_fixedObjects.Contains(entity.Id)).Select(entity => entity.Id));
        _confirming = true; IsEnabled = false;
        try
        {
            var plan = await _projectService.PreparePrefabBatchRefreshAsync(project, scene, targets);
            if (!ScopeMatches()) { SetStatus(EditorLocalization.Get("PrefabBatchStale")); return false; }
            foreach (var row in plan.Rows.Where(row => row.Changed)) ValidatePrefabAssets(project, row.Result.Entity);
            if (plan.Changed == 0)
            {
                SetStatus(EditorLocalization.Format("PrefabBatchUnchanged", plan.Rows.Length, locked));
                return true;
            }
            IsEnabled = true;
            if (!await new PrefabBatchRefreshWindow(plan, locked, scope.Length - links.Length).ShowDialog<bool>(this)) return false;
            if (!ScopeMatches()) { SetStatus(EditorLocalization.Get("PrefabBatchStale")); return false; }
            IsEnabled = false;
            await _projectService.ConfirmPrefabBatchRevisionsAsync(project, plan);
            if (!ScopeMatches()) { SetStatus(EditorLocalization.Get("PrefabBatchStale")); return false; }
            foreach (var row in plan.Rows.Where(row => row.Changed)) ValidatePrefabAssets(project, row.Result.Entity);
            RememberScene();
            _currentScene = scene with { Entities = plan.Entities };
            RefreshHierarchy(preserveFilter: true, selectionIds: selected.ToArray());
            SetStatus(EditorLocalization.Format("PrefabBatchDone", plan.Changed, locked));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("PrefabBatchFailed"), error);
            return false;
        }
        finally { IsEnabled = true; _confirming = false; RefreshPrefabBatchActions(); }
    }
}
