using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool _dependencySearchBusy;
    private async void OnDependencySearchClick(object? sender, RoutedEventArgs args) => await ShowDependencySearchAsync();

    /// <summary>Take an immutable project/scene snapshot, scan outside the UI thread, and discard results on authoring transitions.</summary>
    private async Task ShowDependencySearchAsync()
    {
        if (_dependencySearchBusy || !CanUseResources() || _currentProject is not {} project) return;
        var active = _currentScene;
        _dependencySearchBusy = true;
        SetStatus(EditorLocalization.Get("ResourceLoading"));
        try
        {
            var snapshot = await Task.Run(() => _projectService.InspectDependenciesAsync(project, active));
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(active, _currentScene) || !CanUseResources()) return;
            SetStatus(EditorLocalization.Get("DependencyTitle"));
            await new DependencySearchWindow(snapshot).ShowDialog(this);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("DependencyTitle"), error); }
        finally { _dependencySearchBusy = false; }
    }
}
