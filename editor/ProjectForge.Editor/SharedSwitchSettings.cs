using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Two-state shared session switch: zero turns on; any nonzero value turns off.</summary>
internal sealed record SharedSwitchSettings(string StateKey,string OnText,string OffText,string? Key,Guid? Button)
{
    internal static SharedSwitchSettings Default => new("Switch.Enabled",EditorLocalization.Get("ScriptSwitchDefaultOn"),
        EditorLocalization.Get("ScriptSwitchDefaultOff"),"E",null);

    internal bool IsValid => CollectibleScriptSettings.IsCounterKey(StateKey) &&
        OnText is {Length:>0 and <=160} && !string.IsNullOrWhiteSpace(OnText) &&
        OffText is {Length:>0 and <=160} && !string.IsNullOrWhiteSpace(OffText) &&
        (Key is not null||Button.HasValue) && (Key is null||GraphInputKeys.IsSupported(Key)) &&
        (!Button.HasValue||Button.Value!=Guid.Empty);

    internal string NearPrompt => Key is { } key
        ? EditorLocalization.Format(Button.HasValue?"ScriptSwitchNearBoth":"ScriptSwitchNearKey",key)
        : EditorLocalization.Get("ScriptSwitchNearButton");

    /// <summary>Require the same passive, reachable trigger and unused input as the quest/portal recipes.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,ForgeSceneEntity entity,GraphDocument graph) =>
        IsValid && QuestTurnInSettings.CanAttach(scene,entity,graph) &&
        (Key is null||QuestTurnInSettings.AvailableKeys(scene,graph).Contains(Key,StringComparer.Ordinal)) &&
        (Button is null||QuestTurnInSettings.AvailableButtons(scene,graph).Any(button=>button.Id==Button));
}
