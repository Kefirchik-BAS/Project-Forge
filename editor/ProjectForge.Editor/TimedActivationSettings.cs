using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A reusable proximity activation with a shared whole-second countdown in the current scene.</summary>
internal sealed record TimedActivationSettings(string RemainingKey,int Seconds,string StartText,string EndText,string? Key,Guid? Button)
{
    internal static TimedActivationSettings Default=>new("Timer.Remaining",10,EditorLocalization.Get("ScriptTimedDefaultStart"),
        EditorLocalization.Get("ScriptTimedDefaultEnd"),"E",null);

    internal bool IsValid=>CollectibleScriptSettings.IsCounterKey(RemainingKey)&&Seconds is >=1 and <=300&&
        StartText is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(StartText)&&EndText is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(EndText)&&
        (Key is not null||Button.HasValue)&&(Key is null||GraphInputKeys.IsSupported(Key))&&(!Button.HasValue||Button.Value!=Guid.Empty);

    internal string NearPrompt=>Key is { } key?EditorLocalization.Format(Button.HasValue?"ScriptTimedNearBoth":"ScriptTimedNearKey",key):
        EditorLocalization.Get("ScriptTimedNearButton");

    /// <summary>A countdown owns its key in this scene. Readers are welcome; never attach a second known writer.</summary>
    internal static HashSet<string> OccupiedKeys(ForgeSceneManifest scene,GraphDocument? graph)=>
        SceneSessionKeyCatalog.Collect(graph,SceneHud.Read(scene),scene.Entities)
            .Where(x=>x.GraphWrites>0||x.BehaviourWrites>0).Select(x=>x.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>Validate the current passive zone, exact free input and key before any graph change.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,ForgeSceneEntity entity,GraphDocument graph)=>
        IsValid&&QuestTurnInSettings.CanAttach(scene,entity,graph)&&!OccupiedKeys(scene,graph).Contains(RemainingKey)&&
        (Key is null||QuestTurnInSettings.AvailableKeys(scene,graph).Contains(Key,StringComparer.Ordinal))&&
        (Button is null||QuestTurnInSettings.AvailableButtons(scene,graph).Any(b=>b.Id==Button));
}
