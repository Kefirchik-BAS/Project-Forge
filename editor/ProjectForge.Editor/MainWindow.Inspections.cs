using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Capture the current editor scene and inspect it together with saved scenes on a cancellable background scan.</summary>
    private async void OnProjectInspectClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _switching || _saving || _confirming) return;
        var active = _currentScene;
        await new ProjectInspectionWindow(token => _projectService.InspectProjectAsync(project, active, token)).ShowDialog(this);
    }
}
