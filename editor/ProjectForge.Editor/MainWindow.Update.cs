using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Updates are opt-in. The active process keeps its current files until the next launch.</summary>
    private async void OnUpdateForge(object? sender, RoutedEventArgs args)
    {
        if (!UpdateForge.IsEnabled) return;
        UpdateForge.IsEnabled = false;
        UpdateForgeStatus.IsVisible = true;
        UpdateForgeStatus.Text = EditorLocalization.Get("UpdateChecking");
        try
        {
            var progress = new Progress<ForgeUpdateProgress>(message => UpdateForgeStatus.Text = message.Stage switch
            {
                ForgeUpdateStage.Current => EditorLocalization.Format("UpdateCurrent", (object)message.Version),
                ForgeUpdateStage.Downloading => EditorLocalization.Format("UpdateDownloading", message.Version, message.Percent),
                ForgeUpdateStage.Verifying => EditorLocalization.Get("UpdateInstalling"),
                ForgeUpdateStage.Ready => EditorLocalization.Format("UpdateReady", (object)message.Version),
                _ => EditorLocalization.Get("UpdateChecking")
            });
            await Task.Run(() => ForgeUpdater.InstallAsync(progress));
        }
        catch (Exception error)
        {
            Log(error.ToString());
            UpdateForgeStatus.Text = EditorLocalization.Get("UpdateError");
        }
        finally { UpdateForge.IsEnabled = true; }
    }
}
