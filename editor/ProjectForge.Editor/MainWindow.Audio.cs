using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Opens the audio resource catalog for the current project only.</summary>
    private async void OnAudioAssetsClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project) return;
        try
        {
            var window = new AudioAssetWindow(Path.GetDirectoryName(project.ProjectFilePath)!);
            await window.ShowDialog(this);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("AudioAssets"), error); }
    }
}
