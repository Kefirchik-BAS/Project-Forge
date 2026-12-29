using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private string? _gameDisplayName;
    private WindowState _windowedGameState=WindowState.Normal;
    private readonly Button _gameDisplayMode=new(){Name="GameDisplayMode",Margin=new Thickness(10,0,0,0)};

    /// <summary>Legacy display names are accepted on open; only a bounded, single-line name is used as window chrome.</summary>
    internal static string? ReadGameDisplayName(string? name)
    {
        if(string.IsNullOrWhiteSpace(name)||name.Length>80||name.Any(c=>char.IsControl(c)||c is '\u2028' or '\u2029'))
            return null;
        return name.Trim();
    }

    /// <summary>Standalone pause/end display action and F11 share the same state, without replacing the game world.</summary>
    private Control BuildGameDisplayControl()
    {
        _gameDisplayMode.IsVisible=_gameMode&&!_boundGamePreview;
        _gameDisplayMode.Click+=(_,_)=>ToggleGameDisplayMode();
        PropertyChanged+=(_,change)=>
        {
            if(_gameMode&&change.Property==WindowStateProperty)
                RefreshGameDisplayLabels();
        };
        RefreshGameDisplayLabels();
        return _gameDisplayMode;
    }

    private void ToggleGameDisplayMode()
    {
        if(!_gameMode)return;
        if(WindowState==WindowState.FullScreen)
            WindowState=_windowedGameState;
        else
        {
            _windowedGameState=WindowState==WindowState.Maximized?WindowState.Maximized:WindowState.Normal;
            WindowState=WindowState.FullScreen;
        }
        RefreshGameDisplayLabels();
        SchedulePlayerOptionsSave(WindowState==WindowState.FullScreen);
    }

    /// <summary>Language changes and world replacement never substitute the editor title in an exported game.</summary>
    private void RefreshGameDisplayLabels()
    {
        Title=_boundGamePreview
            ? EditorLocalization.Get("BoundPreviewTitle")+(_gameDisplayName is {} name?" · "+name:"")
            : _gameMode&&_gameDisplayName is {} gameTitle?gameTitle:EditorLocalization.Get("RuntimePreviewWindowTitle");
        _gameDisplayMode.Content=EditorLocalization.Get(WindowState==WindowState.FullScreen?"GameWindowedMode":"GameFullScreenMode")+"  F11";
        ToolTip.SetTip(_gameDisplayMode,EditorLocalization.Get("GameDisplayModeHelp"));
    }
}
