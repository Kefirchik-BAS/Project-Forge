using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>After an explicit delivery, continue playing, finish, or transition to another existing scene.</summary>
internal enum QuestTurnInAction { Stay, Win, ChangeScene }

/// <summary>One shared-inventory delivery or a repeatable exchange with no completion flag.</summary>
internal sealed record QuestTurnInSettings(string CounterKey, int Required, string CompletionKey, string SuccessText,
    string? Key, Guid? Button, QuestTurnInAction Action, Guid? Destination = null, string? RewardKey = null, int RewardAmount = 0, bool Repeatable = false)
{
    internal static QuestTurnInSettings Default => new(CollectibleScriptSettings.Default.CounterKey,3,"Quest.Delivered",
        EditorLocalization.Get("ScriptQuestDefaultSuccess"),"E",null,QuestTurnInAction.Stay);

    internal bool IsValid => CollectibleScriptSettings.IsCounterKey(CounterKey) &&
        (Repeatable ? CompletionKey == "" && RewardKey is not null && Action == QuestTurnInAction.Stay :
            CollectibleScriptSettings.IsCounterKey(CompletionKey) && !string.Equals(CounterKey,CompletionKey,StringComparison.Ordinal)) &&
        Required is >= 1 and <= 1_000_000 && ValidReward && SuccessText is { Length: >0 and <=160 } && !string.IsNullOrWhiteSpace(SuccessText) &&
        (Key is not null || Button.HasValue) && (Key is null || GraphInputKeys.IsSupported(Key)) &&
        (!Button.HasValue || Button.Value!=Guid.Empty) && (Action switch
        {
            QuestTurnInAction.Stay or QuestTurnInAction.Win => Destination is null,
            QuestTurnInAction.ChangeScene => Destination is Guid id && id!=Guid.Empty,
            _ => false
        });

    /// <summary>An optional reward counter is distinct from both consumed stock and the completion flag.</summary>
    internal bool ValidReward => RewardKey is null ? RewardAmount == 0 :
        CollectibleScriptSettings.IsCounterKey(RewardKey) &&
        !string.Equals(RewardKey,CounterKey,StringComparison.Ordinal) &&
        !string.Equals(RewardKey,CompletionKey,StringComparison.Ordinal) &&
        RewardAmount is >= 1 and <= 1_000_000;

    internal string MissingPrefix => EditorLocalization.Format("ScriptQuestMissing",Required);
    internal string NearPrompt => Key is { } key
        ? EditorLocalization.Format(Repeatable ? (Button.HasValue?"ScriptExchangeNearBoth":"ScriptExchangeNearKey") : (Button.HasValue ? "ScriptQuestNearBoth" : "ScriptQuestNearKey"),key)
        : EditorLocalization.Get(Repeatable?"ScriptExchangeNearButton":"ScriptQuestNearButton");

    /// <summary>Only a passive enabled zone is eligible; the catalog may create the missing passive collider.</summary>
    internal static bool SupportsEntity(ForgeSceneEntity entity,bool allowMissingCollider=false) =>
        ObjectiveGateSettings.SupportsEntity(entity,allowMissingCollider);

    /// <summary>Proximity requires an assigned, enabled actor with mutually compatible collision layers.</summary>
    internal static bool CanAttach(ForgeSceneManifest scene,ForgeSceneEntity entity,GraphDocument? graph)
    {
        if(!SupportsEntity(entity) || ScenePlayer.Read(scene).Id is not Guid actor || actor==entity.Id ||
            scene.Entities.FirstOrDefault(e=>e.Id==actor&&e.Enabled) is not { } player ||
            SceneBox2D.Read(player) is not { } body || ObjectiveGateSettings.PassiveShape(entity) is not { } zone || !body.CanCollide(zone))
            return false;
        return !(graph?.Nodes??[]).Any(node=>(node.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit) &&
            SceneGraphDraft.ReadId(node,"entity_id")==entity.Id);
    }

    /// <summary>Free physical letter/digit bindings only: do not steal movement, jump, UI navigation or authored events.</summary>
    internal static string[] AvailableKeys(ForgeSceneManifest scene,GraphDocument? graph)
    {
        string movement=SceneMovementKeys.Read(scene);
        var used=(graph?.Nodes??[]).Where(node=>SceneGraphDraft.IsKeyEvent(node.NodeTypeId))
            .Select(node=>SceneGraphDraft.ReadValue(node,"key")).ToHashSet(StringComparer.Ordinal);
        return GraphInputKeys.All.Where(key=>key.Length==1&&char.IsAsciiLetterOrDigit(key[0])&&
            !movement.Contains(key,StringComparison.Ordinal)&&!used.Contains(key)).ToArray();
    }

    /// <summary>Available authored HUD buttons retain identity and existing click handlers are never replaced.</summary>
    internal static HudButton[] AvailableButtons(ForgeSceneManifest scene,GraphDocument? graph)
    {
        var used=(graph?.Nodes??[]).Where(node=>node.NodeTypeId==GraphNodeTypes.UiClick)
            .Select(node=>SceneGraphDraft.ReadId(node,"button_id")).OfType<Guid>().ToHashSet();
        return SceneHud.Read(scene).Buttons.Where(button=>!used.Contains(button.Id)).ToArray();
    }

    /// <summary>Validate the exact current scene, destination and draft before constructing any graph candidate.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,ForgeSceneEntity entity,GraphDocument graph,IReadOnlySet<Guid> destinations) =>
        IsValid && CanAttach(scene,entity,graph) &&
        (Key is null || AvailableKeys(scene,graph).Contains(Key,StringComparer.Ordinal)) &&
        (Button is null || AvailableButtons(scene,graph).Any(button=>button.Id==Button)) &&
        (Action!=QuestTurnInAction.ChangeScene || Destination is Guid target && destinations.Contains(target));
}
