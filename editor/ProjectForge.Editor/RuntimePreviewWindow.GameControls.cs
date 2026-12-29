using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _gameControls=new(){Name="GameControlsHelp",Margin=new Thickness(4,0,0,0),Padding=new Thickness(7,4)};
    private bool _gameControlsOpen;

    /// <summary>Standalone-only help leaves the paused/finished world untouched and returns to the same menu.</summary>
    private Control BuildGameControlsButton()
    {
        _gameControls.IsVisible=_gameMode&&!_boundGamePreview;
        _gameControls.Click+=async(_,_)=>
        {
            if(!_gameMode||_boundGamePreview||_gameSaveFailed||_gameExitConfirming||_gameControlsOpen||_newSessionConfirming||_overwriteConfirming||
                !(_paused||_runtimeService.GameEnded))return;
            _gameControlsOpen=true;_gameControls.IsEnabled=false;RefreshGameNavigation();
            try{await new GameControlsWindow(_runtimeService.DescribeGameControls()).ShowDialog(this);}
            finally{_gameControlsOpen=false;_gameControls.IsEnabled=true;if(IsVisible)RefreshGameNavigation();}
        };
        RefreshGameControlsLabel();return _gameControls;
    }

    private void RefreshGameControlsLabel()
    {
        _gameControls.Content=EditorLocalization.Get("GameControlsTitle");
        ToolTip.SetTip(_gameControls,EditorLocalization.Get("GameControlsHelp"));
    }
}
