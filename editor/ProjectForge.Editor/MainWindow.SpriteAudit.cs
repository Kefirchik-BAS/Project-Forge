using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Audits the open project and unsaved current scene; does not save or remove assets.</summary>
    private async void OnSpriteAuditClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _switching || _saving || _confirming) return;
        try
        {
            var active = _currentScene;
            var entries = await _projectService.InspectSpriteAssetsAsync(project, active);
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(active, _currentScene)) return;
            await new SpriteAuditWindow(entries).ShowDialog(this);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("SpriteAudit"), error); }
    }
}
