using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A bounded one-switch puzzle: independent decorative indicator and passive conditional finish.</summary>
internal sealed record SwitchPuzzleSettings(Guid Station,Guid Indicator,Guid Exit,SharedSwitchSettings Switch,string Blocked,
    ObjectiveGateAction Action,Guid? Destination)
{
    internal ObjectiveGateSettings Gate=>new(Switch.StateKey,1,Blocked,Action,Destination);
    internal StateIndicatorRecipeSettings Lamp=>new(Switch.StateKey,1,Indicator,true);
    internal bool IsValid=>Station!=Guid.Empty&&Indicator!=Guid.Empty&&Exit!=Guid.Empty&&Station!=Exit&&Station!=Indicator&&Exit!=Indicator&&
        Switch.IsValid&&Gate.IsValid&&Lamp.IsValid;

    /// <summary>Use compatible, unused passive trigger zones; neither the actor nor authored handlers are displaced.</summary>
    internal static ForgeSceneEntity[] AvailableZones(ForgeSceneManifest scene,GraphDocument graph)=>
        CollectionObjectiveSettings.AvailableExits(scene,graph).Where(e=>QuestTurnInSettings.CanAttach(scene,e,graph)).ToArray();

    /// <summary>Only a locally unwritten named key can become the puzzle's switch; existing HUD readers are allowed.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument graph,IReadOnlySet<Guid> destinations)=>
        IsValid&&Destination!=scene.SceneId&&Gate.TargetsValid(destinations)&&
        !SceneSessionKeyCatalog.WrittenKeys(scene,graph).Contains(Switch.StateKey)&&
        AvailableZones(scene,graph).Any(e=>e.Id==Station&&Switch.SourcesAvailable(scene,e,graph))&&
        AvailableZones(scene,graph).Any(e=>e.Id==Exit)&&Lamp.TargetAvailable(scene,graph);
}
