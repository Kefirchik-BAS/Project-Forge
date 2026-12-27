using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Configuration for one use of a shared inventory resource by an explicit input event.</summary>
internal sealed record ConsumableRecipeSettings(string CounterKey, int Cost, int Healing, string? Key, Guid? Button)
{
    internal const string DefaultCounter = "Inventory.Medkits";
    internal bool IsValid => CollectibleScriptSettings.IsCounterKey(CounterKey) && Cost is >= 1 and <= 100 &&
        Healing is >= 1 and <= 100 && (Key is not null || Button.HasValue) &&
        (Key is null || GraphInputKeys.IsSupported(Key)) && (!Button.HasValue || Button.Value != Guid.Empty);

    internal string MissingPrefix => EditorLocalization.Format("GraphConsumableMissing", Cost);
    internal string UsedPrefix => EditorLocalization.Format("GraphConsumableUsed", Healing);

    /// <summary>A designated enabled 2D player is required; authoring this recipe never creates or replaces one.</summary>
    internal static bool HasPlayer(ForgeSceneManifest scene) => ScenePlayer.Read(scene).Id is Guid player &&
        scene.Entities.Any(e => e.Id == player && e.Enabled);

    /// <summary>Offer only unused letters/digits, excluding movement plus reserved jump/navigation/confirmation keys.</summary>
    internal static string[] AvailableKeys(ForgeSceneManifest scene, GraphDocument graph)
    {
        string movement = SceneMovementKeys.Read(scene);
        var used = graph.Nodes.Where(n => SceneGraphDraft.IsKeyEvent(n.NodeTypeId))
            .Select(n => SceneGraphDraft.ReadValue(n, "key")).ToHashSet(StringComparer.Ordinal);
        return GraphInputKeys.All.Where(key => key.Length == 1 && char.IsAsciiLetterOrDigit(key[0]) &&
            !movement.Contains(key, StringComparison.Ordinal) && !used.Contains(key)).ToArray();
    }

    /// <summary>Buttons are authored HUD identities; buttons already owning a graph event are not offered.</summary>
    internal static HudButton[] AvailableButtons(ForgeSceneManifest scene, GraphDocument graph)
    {
        var used = graph.Nodes.Where(n => n.NodeTypeId == GraphNodeTypes.UiClick)
            .Select(n => SceneGraphDraft.ReadId(n, "button_id")).OfType<Guid>().ToHashSet();
        return SceneHud.Read(scene).Buttons.Where(b => !used.Contains(b.Id)).ToArray();
    }

    /// <summary>Recheck the exact scene and draft on apply. Either or both independently selected inputs must still be free.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene, GraphDocument graph) => IsValid && HasPlayer(scene) &&
        (Key is null || AvailableKeys(scene, graph).Contains(Key, StringComparer.Ordinal)) &&
        (Button is null || AvailableButtons(scene, graph).Any(b => b.Id == Button));
}
