using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private GamePlayerPreferencesStore? _playerOptionsStore;
    private readonly DispatcherTimer _playerOptionsTimer=new(){Interval=TimeSpan.FromMilliseconds(300)};
    private readonly TextBlock _playerOptionsStatus=new(){Name="GamePlayerOptionsStatus",IsVisible=false,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
    private bool _settingPlayerOptions,_preferredFullScreen;
    private GamePlayerPreferences? _pendingPlayerOptions;

    /// <summary>Apply startup values before opening the window, without recording a user edit or touching save slots.</summary>
    private void ConfigureGamePlayerPreferences(GamePlayerPreferencesStore? store,GamePlayerPreferences preferences,bool unavailable)
    {
        if(store is null)return;
        _playerOptionsStore=store;
        _settingPlayerOptions=true;
        try
        {
            _gameVolume.Value=preferences.Volume;
            _gameMute.IsChecked=preferences.Muted;
            _preferredFullScreen=preferences.FullScreen;
            WindowState=preferences.FullScreen?WindowState.FullScreen:WindowState.Normal;
            _playerOptionsStatus.Text=EditorLocalization.Get("GamePlayerOptionsUnavailable");
            _playerOptionsStatus.IsVisible=unavailable;
        }
        finally{_settingPlayerOptions=false;}
        _playerOptionsTimer.Tick+=(_,_)=>FlushPlayerOptions();
        Closing+=(_,_)=>FlushPlayerOptions();
        Closed+=(_,_)=>_playerOptionsTimer.Stop();
    }

    /// <summary>Coalesce a dragged slider's events; only explicit player controls request a local write.</summary>
    private void SchedulePlayerOptionsSave(bool? displayMode=null)
    {
        if(_playerOptionsStore is null||_settingPlayerOptions)return;
        if(displayMode is {} fullScreen)_preferredFullScreen=fullScreen;
        _pendingPlayerOptions=new((int)Math.Round(_gameVolume.Value),_gameMute.IsChecked==true,_preferredFullScreen);
        _playerOptionsTimer.Stop();_playerOptionsTimer.Start();
    }

    private void FlushPlayerOptions()
    {
        _playerOptionsTimer.Stop();
        if(_pendingPlayerOptions is not {} pending||_playerOptionsStore is not {} store)return;
        _pendingPlayerOptions=null;
        try
        {
            store.Save(pending);
            _playerOptionsStatus.IsVisible=false;
        }
        catch(Exception error)when(GamePlayerPreferencesStore.IsFileError(error))
        {
            _playerOptionsStatus.Text=EditorLocalization.Get("GamePlayerOptionsUnavailable");
            _playerOptionsStatus.IsVisible=true;
        }
    }
}
