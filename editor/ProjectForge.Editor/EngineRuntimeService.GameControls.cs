using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private IReadOnlyDictionary<(string Key,bool Pressed),string>? _gameInputLabels;
    private SceneGameBriefing _gameBriefing=new();
    internal void ConfigureGameInputLabels(ForgeSceneManifest scene,GraphDocument? graph)
    {_gameInputLabels=GameInputLabels.ForHelp(scene,graph);_gameBriefing=SceneGameBriefing.Read(scene);}

    /// <summary>Read actual registered keys and currently visible HUD bindings without dispatching input or exposing graph state.</summary>
    internal GameControlsWindow.Section DescribeGameControls()
    {
        string[] Keys(bool pressed)=>_logic is {} graph?GraphInputKeys.All.Where(key=>graph.HasKeyEvent(key,pressed)).ToArray():[];
        var buttons=Hud.Buttons.Where(button=>IsHudVisible(button.Id)&&_logic?.HasUiEvent(button.Id)==true)
            .Select(button=>(GameControlsWindow.Caption(button.Text),IsHudButtonEnabled(button.Id))).ToArray();
        return new(EditorLocalization.Get("GameControlsCurrent"),true,MovementKeys,ControlledName is not null||HasScene3DMovement,
            PlatformControls,CanJump,Keys(true),Keys(false),buttons,_gameInputLabels,_gameBriefing);
    }
}
