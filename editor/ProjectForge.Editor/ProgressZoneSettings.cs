using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Periodic capped shared progress while the player is present in a passive zone.</summary>
internal sealed record ProgressZoneSettings(string CounterKey,int Target,int Gain,int IntervalTicks,string EnterText,string CompleteText)
{
    internal static ProgressZoneSettings Default=>new("Zone.Progress",5,1,60,
        EditorLocalization.Get("ScriptProgressDefaultEnter"),EditorLocalization.Get("ScriptProgressDefaultComplete"));
    internal bool IsValid=>CollectibleScriptSettings.IsCounterKey(CounterKey)&&Target is >=1 and <=1_000_000&&
        Gain>=1&&Gain<=Target&&IntervalTicks is >=6 and <=3600&&
        EnterText is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(EnterText)&&
        CompleteText is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(CompleteText);
    /// <summary>Reuse the passive-zone, enabled player/layer and occupied event protections.</summary>
    internal bool CanAttach(ForgeSceneManifest scene,ForgeSceneEntity entity,GraphDocument graph)=>
        IsValid&&QuestTurnInSettings.CanAttach(scene,entity,graph);
}
