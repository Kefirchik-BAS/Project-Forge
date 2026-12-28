using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A bounded, sequential conversation using one shared completed-stage count and explicit input.</summary>
internal sealed record StagedConversationSettings(string ProgressKey,string[] Lines,string RevisitText,string? Key,Guid? Button)
{
    internal static StagedConversationSettings Default=>new("Dialogue.Progress",
        [EditorLocalization.Get("ScriptStagesDefault1"),EditorLocalization.Get("ScriptStagesDefault2"),EditorLocalization.Get("ScriptStagesDefault3")],
        EditorLocalization.Get("ScriptStagesDefaultRevisit"),"E",null);

    internal bool IsValid=>CollectibleScriptSettings.IsCounterKey(ProgressKey)&&Lines is {Length:>=2 and <=4}&&
        Lines.All(ValidText)&&ValidText(RevisitText)&&(Key is not null||Button.HasValue)&&
        (Key is null||GraphInputKeys.IsSupported(Key))&&(!Button.HasValue||Button.Value!=Guid.Empty);
    private static bool ValidText(string? value)=>value is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(value);

    internal string NearPrompt=>Key is { } key?EditorLocalization.Format(Button.HasValue?"ScriptStagesNearBoth":"ScriptStagesNearKey",key):
        EditorLocalization.Get("ScriptStagesNearButton");

    /// <summary>Never replace a known shared-key writer, occupied trigger or exact input handler.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,ForgeSceneEntity entity,GraphDocument graph)=>
        IsValid&&QuestTurnInSettings.CanAttach(scene,entity,graph)&&!SceneSessionKeyCatalog.WrittenKeys(scene,graph).Contains(ProgressKey)&&
        (Key is null||QuestTurnInSettings.AvailableKeys(scene,graph).Contains(Key,StringComparer.Ordinal))&&
        (Button is null||QuestTurnInSettings.AvailableButtons(scene,graph).Any(b=>b.Id==Button));
}
