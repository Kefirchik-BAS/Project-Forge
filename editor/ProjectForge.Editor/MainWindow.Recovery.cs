using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Preserve only the current unsaved scene, independently of any conflicted on-disk source.</summary>
    private async void OnSaveRecoveryCopyClick(object? sender, RoutedEventArgs args)
    {
        if (_saving || _switching || _confirming || _dragEntityId.HasValue || _isPanning ||
            _brushStroke is not null || _marquee is not null || !HasChanges || _currentProject is not { } project || _currentScene is not { } draft)
            return;
        var revision = _savedSceneRevision;
        // Suggest the project's containing directory, not its scene/assets folder; the user explicitly chooses the path.
        string? folder = Path.GetDirectoryName(Path.GetDirectoryName(project.ProjectFilePath));
        if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder))
            folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        _confirming = true;
        try
        {
            var dialog = new RecoveryCopyWindow(folder ?? "", async destination =>
            {
                if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(draft, _currentScene) ||
                    revision != _savedSceneRevision || !HasChanges)
                    throw new InvalidOperationException(EditorLocalization.Get("RecoveryMissingDraft"));
                return await ProjectService.SaveSceneRecoveryCopyAsync(project, draft, revision, destination);
            });
            await dialog.ShowDialog(this);
            if (dialog.WrittenPath is { } path)
            {
                var message = EditorLocalization.Format("RecoveryWrittenStatus", path);
                SetStatus(message);
                Log(message);
            }
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("RecoveryTitle"), error); }
        finally { _confirming = false; }
    }
    /// <summary>Read and extract an explicitly selected recovery file without saving, replacing, or navigating the active scene.</summary>
    private async void OnExtractRecoveryClick(object? sender, RoutedEventArgs args)
    {
        if (_saving || _switching || _confirming || _dragEntityId.HasValue || _isPanning ||
            _brushStroke is not null || _marquee is not null || _currentProject is not { } project) return;
        _confirming = true;
        try
        {
            var dialog = new RecoveryExtractWindow(project, () => ReferenceEquals(project, _currentProject));
            await dialog.ShowDialog(this);
            if (dialog.WrittenPath is { } path)
            {
                string message = EditorLocalization.Format("RecoveryExtractStatus", path);
                SetStatus(message); Log(message);
            }
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("RecoveryExtractTitle"), error); }
        finally { _confirming = false; }
    }
}
