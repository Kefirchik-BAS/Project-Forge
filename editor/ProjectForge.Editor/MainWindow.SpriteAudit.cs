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
            await new AssetAuditWindow(entries).ShowDialog(this);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("SpriteAudit"), error); }
    }

    /// <summary>Audits saved graph references even if a referenced WAV prevents normal graph compilation.</summary>
    private async void OnAudioAuditClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _switching || _saving || _confirming) return;
        try
        {
            var entries = await Task.Run(() => _projectService.InspectAudioAssetsAsync(project));
            if (!ReferenceEquals(project, _currentProject)) return;
            await new AssetAuditWindow(entries, audio: true).ShowDialog(this);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("AudioAudit"), error); }
    }

    /// <summary>Verify bounded project-local OBJ geometry and authored references on a background worker; never change resources.</summary>
    private async void OnMeshAuditClick(object? sender, RoutedEventArgs args)
    {
        if(_currentProject is not { } project||_switching||_saving||_confirming)return;
        try
        {
            var active=_currentScene;
            var entries=await Task.Run(()=>_projectService.InspectMeshAssetsAsync(project,active));
            if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(active,_currentScene))return;
            await new AssetAuditWindow(entries,AssetAuditKind.Mesh).ShowDialog(this);
        }
        catch(Exception error){ReportError(EditorLocalization.Get("MeshAudit"),error);}
    }
}
