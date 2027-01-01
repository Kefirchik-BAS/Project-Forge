using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A single ordered delivery; stock and optional reward use exact shared key names.</summary>
internal sealed record StagedQuestStep(string Title,string StockKey,int Required,string? RewardKey,int RewardAmount)
{
    internal bool IsValid=>Title is {Length:>0 and <=80}&&!string.IsNullOrWhiteSpace(Title)&&
        CollectibleScriptSettings.IsCounterKey(StockKey)&&Required is >=1 and <=1_000_000&&
        (RewardKey is null?RewardAmount==0:CollectibleScriptSettings.IsCounterKey(RewardKey)&&
            RewardKey!=StockKey&&RewardAmount is >=1 and <=1_000_000);
}

/// <summary>One quest at one independently authored zone. Progress equals the number of completed stages.</summary>
internal sealed record StagedQuestSettings(Guid TriggerId,string StateKey,StagedQuestStep[] Steps,string? Key,Guid? Button,
    string CompletionText,QuestTurnInAction Action,Guid? Destination)
{
    internal bool IsValid=>TriggerId!=Guid.Empty&&CollectibleScriptSettings.IsCounterKey(StateKey)&&
        Steps is {Length:>=2 and <=6}&&Steps.All(s=>s is not null&&s.IsValid&&s.StockKey!=StateKey&&s.RewardKey!=StateKey)&&
        // A single input keeps one physical/virtual edge equivalent to exactly one delivery.
        ((Key is not null) != Button.HasValue)&&(Key is null||GraphInputKeys.IsSupported(Key))&&
        (!Button.HasValue||Button.Value!=Guid.Empty)&&CompletionText is {Length:>0 and <=160}&&!string.IsNullOrWhiteSpace(CompletionText)&&
        (Action switch{QuestTurnInAction.Stay or QuestTurnInAction.Win=>Destination is null,
            QuestTurnInAction.ChangeScene=>Destination is Guid id&&id!=Guid.Empty,_=>false});

    internal string Prompt(int index)=>EditorLocalization.Format("ScriptStagedQuestPrompt",index+1,Steps.Length,
        Steps[index].Title,Steps[index].Required,Steps[index].StockKey,Key??EditorLocalization.Get("ScriptStagedQuestHud"));
    internal string Missing(int index)=>EditorLocalization.Format("ScriptStagedQuestMissing",Steps[index].Title,
        Steps[index].Required,Steps[index].StockKey);

    /// <summary>Reject occupied sources and existing state writers, never commandeer a scene/HUD control.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument document,IReadOnlySet<Guid> destinations)=>
        IsValid&&MultiStepDialogueSettings.AvailableTriggers(scene,document).Any(e=>e.Id==TriggerId)&&
        !SceneSessionKeyCatalog.WrittenKeys(scene,document).Contains(StateKey)&&
        (Key is null||QuestTurnInSettings.AvailableKeys(scene,document).Contains(Key,StringComparer.Ordinal))&&
        (Button is null||QuestTurnInSettings.AvailableButtons(scene,document).Any(b=>b.Id==Button))&&
        (Action!=QuestTurnInAction.ChangeScene||Destination is Guid id&&destinations.Contains(id));

    /// <summary>Check the complete catalog again at Apply; other writers and nonzero initial progress are unsafe.</summary>
    internal bool ProjectKeysAvailable(ProjectSharedKeyReport report)=>IsValid&&MultiStepDialogueWindow.KeyAvailable(report,StateKey);
}
