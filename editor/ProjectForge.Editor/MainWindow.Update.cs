using Avalonia.Interactivity;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private readonly int? _runningBuild = ForgeUpdater.RunningBuild();
    private int? _latestBuild;
    private bool _checkingBuild, _installedBuild;

    /// <summary>Keep the start screen and editor header in sync without relying on color alone.</summary>
    private void RefreshBuildBadge()
    {
        string label = _runningBuild is int build ? $"#{build}" : "DEV";
        bool newer = _runningBuild.HasValue && _latestBuild > _runningBuild;
        if (newer) label += $"  →  #{_latestBuild}";
        BuildLabel.Text = MenuBuild.Text = label;
        BuildLamp.Fill = MenuLamp.Fill = new SolidColorBrush(Color.Parse(
            !_latestBuild.HasValue ? "#929DB2" : newer ? "#FFD254" : "#47DA90"));
        string hint = EditorLocalization.Get(!_latestBuild.HasValue ? "BuildUnknown" : newer ? "BuildNew" : "BuildCurrent");
        Avalonia.Controls.ToolTip.SetTip(MenuBuild, hint);
        Avalonia.Controls.ToolTip.SetTip(BuildLabel, hint);
        if (!_installedBuild && !_checkingBuild && _latestBuild.HasValue)
            UpdateForgeStatus.Text = newer ? EditorLocalization.Format("BuildAvailable", (object)_latestBuild.Value)
                : EditorLocalization.Format("UpdateCurrent", (object)_runningBuild!.Value);
    }

    /// <summary>Check once after the window opens and allow a retry on network failure.</summary>
    private async Task CheckVersionAsync()
    {
        if (_checkingBuild || _installedBuild) return;
        _checkingBuild = true;
        RetryCheck.IsVisible = UpdateForge.IsEnabled = false;
        UpdateForgeStatus.IsVisible = true;
        UpdateForgeStatus.Text = EditorLocalization.Get("UpdateChecking");
        try
        {
            if (_runningBuild is null) throw new InvalidDataException("forge-build.txt");
            _latestBuild = await ForgeUpdater.LatestAsync();
            UpdateForge.IsEnabled = _latestBuild > _runningBuild;
        }
        catch (Exception error)
        {
            Log(error.Message);
            _latestBuild = null;
            RetryCheck.IsVisible = true;
            UpdateForgeStatus.Text = EditorLocalization.Get("BuildUnknown");
        }
        finally { _checkingBuild = false; RefreshBuildBadge(); }
    }

    /// <summary>Retry only the metadata request.</summary>
    private async void RetryVersionCheck(object? sender, RoutedEventArgs args) => await CheckVersionAsync();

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
            _installedBuild = true;
        }
        catch (Exception error)
        {
            Log(error.ToString());
            UpdateForgeStatus.Text = EditorLocalization.Get("UpdateError");
            UpdateForge.IsEnabled = true;
        }

    }
}
