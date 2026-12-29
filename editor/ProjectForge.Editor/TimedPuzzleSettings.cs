using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A bounded timed puzzle sharing the same exact independent console, lamp and exit choices as a binary puzzle.</summary>
internal sealed record TimedPuzzleSettings(Guid Station,Guid Indicator,Guid Exit,TimedActivationSettings Timer,string Blocked,
    ObjectiveGateAction Action,Guid? Destination)
{
    internal ObjectiveGateSettings Gate=>new(Timer.RemainingKey,1,Blocked,Action,Destination);
    internal StateIndicatorRecipeSettings Lamp=>new(Timer.RemainingKey,1,Indicator,true);
    internal bool IsValid=>Station!=Guid.Empty&&Indicator!=Guid.Empty&&Exit!=Guid.Empty&&Station!=Exit&&Station!=Indicator&&Exit!=Indicator&&Timer.IsValid&&Gate.IsValid&&Lamp.IsValid;

    /// <summary>Reuse the existing passive, compatible zone, free-input, independent sprite and exact destination guards.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument graph,IReadOnlySet<Guid> destinations)=>
        IsValid&&Destination!=scene.SceneId&&Gate.TargetsValid(destinations)&&
        SwitchPuzzleSettings.AvailableZones(scene,graph).Any(e=>e.Id==Station&&Timer.SourcesAvailable(scene,e,graph))&&
        SwitchPuzzleSettings.AvailableZones(scene,graph).Any(e=>e.Id==Exit)&&Lamp.TargetAvailable(scene,graph);
}
