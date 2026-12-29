using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private SceneGameEnding _gameEnding=new();
    private readonly TextBlock _gameEndingNotice=new(){Name="GameEndingNotice",Margin=new Thickness(10,2),TextWrapping=TextWrapping.Wrap,IsVisible=false};
    private readonly Button _gameResume=new(){Name="GameResumeAction",IsVisible=false},_gameExit=new(){Name="GameExitAction",IsVisible=false};
    private bool _gameExitConfirming;

    /// <summary>Use the exact current level's authored presentation in preview and standalone.</summary>
    internal void SetAuthoredGameEnding(ForgeSceneManifest scene)
    {
        _gameEnding=SceneGameEnding.Read(scene);RefreshGameEndingNotice();
    }

    private void RefreshGameEndingNotice()
    {
        string text=_runtimeService.GameLost?_gameEnding.Lose:_runtimeService.GameWon?_gameEnding.Win:"";
        if(_gameEndingNotice.Text!=text)_gameEndingNotice.Text=text;
        _gameEndingNotice.IsVisible=text.Length>0;
    }

    /// <summary>Mouse-accessible standalone menu actions share the existing pause event and do not write checkpoints.</summary>
    private void BuildGameNavigation(WrapPanel controls)
    {
        foreach(var button in new[]{_gameResume,_gameExit})
        {button.Margin=new Thickness(3);button.Padding=new Thickness(10,5);controls.Children.Add(button);}
        _gameResume.Click+=(_,args)=>{if(_gameResume.IsEnabled&&_gameResume.IsVisible)PauseRequested?.Invoke(this,args);};
        _gameExit.Click+=async(_,_)=>
        {
            if(!_gameExit.IsEnabled||!_gameExit.IsVisible||_gameExitConfirming||_gameControlsOpen||_newSessionConfirming||_overwriteConfirming)return;
            _gameExitConfirming=true;RefreshGameSaveControls();
            try{if(await ConfirmGameExitAsync()&&IsVisible)Close();}
            finally{_gameExitConfirming=false;if(IsVisible)RefreshGameSaveControls();}
        };
        RefreshGameNavigationLabels();
    }

    private void RefreshGameNavigationLabels()
    {
        _gameResume.Content=EditorLocalization.Get("ButtonResume");
        _gameExit.Content=EditorLocalization.Get("GameExitAction");
    }

    private void RefreshGameNavigation()
    {
        bool menu=_gameMode&&!_boundGamePreview&&(_paused||_runtimeService.GameEnded||_gameSaveFailed);
        _gameResume.IsVisible=menu&&_paused&&!_runtimeService.GameEnded&&!_gameSaveFailed;
        _gameExit.IsVisible=menu;
        bool enabled=!_gameExitConfirming&&!_newSessionConfirming&&!_overwriteConfirming&&!_gameControlsOpen;
        _gameResume.IsEnabled=_gameResume.IsVisible&&enabled;
        _gameExit.IsEnabled=_gameExit.IsVisible&&enabled;
    }

    private Task<bool> ConfirmGameExitAsync()
    {
        string L(string key)=>EditorLocalization.Get(key);
        var dialog=new Window{Title=L("GameExitTitle"),Width=480,Height=245,MinWidth=360,MinHeight=220,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var cancel=new Button{Name="GameExitCancel",Content=L("Cancel"),IsCancel=true};
        var accept=new Button{Name="GameExitConfirm",Content=L("GameExitAction")};
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,accept}};
        cancel.Margin=new Thickness(0,0,8,4);
        var layout=new DockPanel{Margin=new Thickness(16),LastChildFill=true};
        DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);
        layout.Children.Add(new ScrollViewer{Content=new TextBlock{Text=L("GameExitHelp"),TextWrapping=TextWrapping.Wrap}});
        dialog.Content=layout;cancel.Click+=(_,_)=>dialog.Close(false);accept.Click+=(_,_)=>dialog.Close(true);
        dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Escape){dialog.Close(false);e.Handled=true;}};
        dialog.Opened+=(_,_)=>cancel.Focus();return dialog.ShowDialog<bool>(this);
    }
}
