using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private ForgeSceneManifest? _savedScene;
    private ForgeSceneManifest? _conflictedSavedScene;
    // The revision belongs to the last disk snapshot, not to the evolving immutable edit/undo records.
    private string? _savedSceneRevision;
    private ForgeSceneManifest? _activeScene;
    private bool _saving, _switching, _confirming, _closingApproved;

    // Edits create new snapshots. Undo restores the exact saved instance.
    private bool HasChanges => !ReferenceEquals(_activeScene, _savedScene);
    private ForgeSceneManifest? _currentScene
    {
        get => _activeScene;
        set
        {
            if (_prefabPlacement is not null && !ReferenceEquals(_activeScene, value)) CancelPrefabPlacement();
            _activeScene = value;
            UpdateWindowTitle();
        }
    }

    /// <summary>Marks the project title while its scene differs from the saved snapshot.</summary>
    private void UpdateWindowTitle()
    {
        Title = _currentProject is null ? "Project Forge" :
            $"{(HasChanges ? "* " : "")}{_currentProject.Name} — Project Forge";
        if (_runningBuild is int build) Title += $" · #{build}";
        RecoveryCopyMenu.IsEnabled = _currentProject is not null && _currentScene is not null && HasChanges;
        RecoveryExtractMenu.IsEnabled = _currentProject is not null;
        if (!ReferenceEquals(_conflictedSavedScene, _savedScene)) _conflictedSavedScene = null;
        RecoveryConflictButton.IsVisible = RecoveryCopyMenu.IsEnabled && _savedScene is not null &&
            ReferenceEquals(_conflictedSavedScene, _savedScene);
        RefreshCSharpBindingInspector(_currentScene?.Entities.FirstOrDefault(entity => entity.Id == _selectedEntityId));
    }

    /// <summary>Marks only the exact snapshot written to disk as saved.</summary>
    private async Task<bool> SaveCurrentAsync()
    {
        var project = _currentProject;
        var scene = _currentScene;
        var saved = _savedScene;
        if (_saving || project is null || scene is null || saved is null) return false;
        _saving = true;
        try
        {
            // Project settings (materials and startup scene) already persist when explicitly applied.
            // Ctrl+S only writes the active scene, after checking both source revisions.
            var revision = await _projectService.SaveSceneRevisionAsync(project, saved, scene, _savedSceneRevision);
            _savedSceneRevision = revision;
            _savedScene = scene;
            _conflictedSavedScene = null;
            UpdateWindowTitle();
            SetStatus(EditorLocalization.Format("SavedProjectName", project.Name));
            return !HasChanges;
        }
        catch (ForgeWriteConflictException error)
        {
            ReportError(EditorLocalization.Get("SaveFailed"), error);
            _conflictedSavedScene = saved;
            UpdateWindowTitle();
            if (HasChanges)
            {
                string hint = EditorLocalization.Get("RecoveryConflictHint");
                SetStatus($"{EditorLocalization.Get("SaveFailed")}: {error.Message} {hint}");
                Log(hint);
            }
            return false;
        }
        catch (Exception error)
        {
            ReportError(EditorLocalization.Get("SaveFailed"), error);
            return false;
        }
        finally { _saving = false; RefreshFirstProjectGuideContext(); }
    }

    /// <summary>Loads the replacement before tearing down the active scene.</summary>
    private async Task<ForgeProjectManifest?> SwitchAsync(Func<Task<ForgeProjectManifest>> load)
    {
        if (!await CanLeaveAsync()) return null;
        _switching = true;
        IsEnabled = false;
        try
        {
            var project = await load();
            await ShowProjectAsync(project);
            return _currentProject;
        }
        finally
        {
            IsEnabled = true;
            _switching = false;
        }
    }

    /// <summary>Defers closing until the choice and any pending write have completed.</summary>
    private async void OnEditorClosing(object? sender, WindowClosingEventArgs e)
    {
        if (e.Cancel) return;
        if (_saving || _switching || _confirming) { e.Cancel = true; return; }
        if (_closingApproved || !HasChanges) { StopRuntime(); return; }
        e.Cancel = true;
        if (!await CanLeaveAsync()) return;
        var approvedScene = _currentScene;
        Dispatcher.UIThread.Post(() =>
        {
            if (!ReferenceEquals(approvedScene, _currentScene)) return;
            _closingApproved = true;
            try { Close(); }
            finally { _closingApproved = false; }
        });
    }

    /// <summary>Defaults to cancel on Escape, dialog close or a failed save.</summary>
    private async Task<bool> CanLeaveAsync()
    {
        if (_saving || _switching || _confirming || _dragEntityId.HasValue) return false;
        if (!HasChanges || _currentProject is null) return true;
        _confirming = true;
        try
        {
            var dialog = new Window
            {
                Title = EditorLocalization.Get("PendingTitle"), Width = 530,
                SizeToContent = SizeToContent.Height, CanResize = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner,
                Background = new SolidColorBrush(Color.Parse("#303440"))
            };
            var panel = new StackPanel { Margin = new Thickness(22), Spacing = 22 };
            panel.Children.Add(new TextBlock
            {
                Text = EditorLocalization.Format("PendingPrompt", _currentProject.Name),
                Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap
            });
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10,
                HorizontalAlignment = HorizontalAlignment.Right };
            var cancel = new Button { Content = EditorLocalization.Get("Cancel"), IsCancel = true };
            var discard = new Button { Content = EditorLocalization.Get("SkipSave") };
            var save = new Button { Content = EditorLocalization.Get("SaveNow"), IsDefault = true };
            cancel.Click += (_, _) => dialog.Close(0);
            discard.Click += (_, _) => dialog.Close(1);
            save.Click += (_, _) => dialog.Close(2);
            row.Children.Add(cancel);
            row.Children.Add(discard);
            row.Children.Add(save);
            panel.Children.Add(row);
            dialog.Content = panel;
            var choice = await dialog.ShowDialog<int>(this);
            return choice == 1 || (choice == 2 && await SaveCurrentAsync());
        }
        finally { _confirming = false; }
    }
}
