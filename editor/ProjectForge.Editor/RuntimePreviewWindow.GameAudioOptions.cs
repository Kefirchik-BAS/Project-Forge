using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly WrapPanel _gameAudioOptions=new(){IsVisible=false,Margin=new Thickness(10,2)};
    private readonly Slider _gameVolume=new(){Name="GameMasterVolume",Minimum=0,Maximum=100,Value=100,TickFrequency=1,IsSnapToTickEnabled=true,Width=150,SmallChange=5};
    private readonly CheckBox _gameMute=new(){Name="GameMasterMute"};
    private readonly TextBlock _gameVolumeLabel=new(){Name="GameMasterVolumeLabel",VerticalAlignment=VerticalAlignment.Center,MinWidth=110};
    private int RequestedGameMasterVolume=>_gameMute.IsChecked==true?0:(int)Math.Round(_gameVolume.Value);
    internal int CurrentGameMasterVolume=>_runtimeService.MasterAudioVolume;

    /// <summary>Standalone-only player controls; the preference is retained by this window across world replacement.</summary>
    private Control BuildGameAudioOptions()
    {
        _gameAudioOptions.Children.Add(_gameVolumeLabel);_gameAudioOptions.Children.Add(_gameVolume);_gameAudioOptions.Children.Add(_gameMute);
        _gameAudioOptions.Children.Add(BuildGameDisplayControl());
        _gameAudioOptions.Children.Add(BuildGameControlsButton());
        _gameAudioOptions.Children.Add(_playerOptionsStatus);
        _gameVolume.Margin=new Thickness(0,0,10,0);
        ToolTip.SetTip(_gameVolume,EditorLocalization.Get("GameMasterVolumeHelp"));
        ToolTip.SetTip(_gameMute,EditorLocalization.Get("GameMasterVolumeHelp"));
        _gameVolume.ValueChanged+=(_,_)=>ApplyGameMasterVolume();
        _gameMute.IsCheckedChanged+=(_,_)=>ApplyGameMasterVolume();
        RefreshGameAudioLabels();return _gameAudioOptions;
    }
    private void ApplyGameMasterVolume()
    {
        RefreshGameAudioLabels();
        if(_gameMode&&!_gameSaveFailed&&!_settingPlayerOptions)
        {
            _runtimeService.SetMasterAudioVolume(RequestedGameMasterVolume);
            SchedulePlayerOptionsSave();
        }
    }
    private void RefreshGameAudioLabels()
    {
        _gameVolumeLabel.Text=EditorLocalization.Format("GameMasterVolume",(int)Math.Round(_gameVolume.Value));
        _gameMute.Content=EditorLocalization.Get("GameMasterMute");
    }
}
