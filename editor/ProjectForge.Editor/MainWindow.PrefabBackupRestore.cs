using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open the revision picker for the selected template, independently of scene object selection.</summary>
    private async void OnRestorePrefabBackupClick(object? sender, RoutedEventArgs args) => await RestorePrefabBackupAsync();

    /// <summary>Choose and compare a backup, then restore confirmed exact bytes while preserving the previous revision.</summary>
    private async Task<bool> RestorePrefabBackupAsync()
    {
        if (_currentProject is not { } project || _selectedPrefabVersion is not (1 or 2) || PrefabFilesList.SelectedItem is not string file ||
            _saving || _switching || _confirming || _dragEntityId.HasValue || _marquee is not null) return false;
        var scene = _currentScene;
        bool ScopeMatches() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
            string.Equals(PrefabFilesList.SelectedItem as string, file, StringComparison.Ordinal);
        _confirming = true; IsEnabled = false;
        try
        {
            var backups = _projectService.ListPrefabBackups(project, file);
            if (backups.Length == 0) { SetStatus(EditorLocalization.Get("PrefabBackupEmpty")); return true; }
            IsEnabled = true;
            var chosen = await new PrefabBackupPickerWindow(file, backups).ShowDialog<PrefabBackupEntry?>(this);
            if (chosen is null) return false;
            if (!ScopeMatches()) { SetStatus(EditorLocalization.Get("ReplacePrefabStale")); return false; }
            IsEnabled = false;
            var plan = await _projectService.PreparePrefabBackupRestoreAsync(project, file, chosen.FileName);
            if (!ScopeMatches()) { SetStatus(EditorLocalization.Get("ReplacePrefabStale")); return false; }
            foreach (var member in plan.Revision.After.OrderedEntities()) ValidatePrefabAssets(project, member);
            if (!plan.Revision.Changed) { SetStatus(EditorLocalization.Get("PrefabBackupUnchanged")); return true; }
            IsEnabled = true;
            if (!await new PrefabSourceReplaceWindow(plan.Revision, chosen.FileName).ShowDialog<bool>(this)) return false;
            if (!ScopeMatches()) { SetStatus(EditorLocalization.Get("ReplacePrefabStale")); return false; }
            IsEnabled = false;
            foreach (var member in plan.Revision.After.OrderedEntities()) ValidatePrefabAssets(project, member);
            var backup = await _projectService.ApplyPrefabBackupRestoreAsync(project, plan);
            RefreshPrefabs(file);
            SetStatus(EditorLocalization.Format("PrefabBackupRestored", backup ?? ""));
            return true;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("PrefabBackupFailed"), error);
            return false;
        }
        finally { IsEnabled = true; _confirming = false; }
    }
}
