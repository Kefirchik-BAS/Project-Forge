using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Read-only mission status for one exact shared counter and an authored, unbound HUD caption.</summary>
internal sealed record MissionHudRecipeSettings(string CounterKey, int Threshold, Guid TextId,
    string InitialText, string ProgressText, string ReadyText, string? ProgressCounterKey = null, int ProgressThreshold = 1)
{
    internal const int RefreshTicks = 15;
    internal static string DefaultCounter => CollectibleScriptSettings.Default.CounterKey;

    /// <summary>A threshold of one has no intermediate state; its caption is still a valid editable literal.</summary>
    internal bool IsValid => CollectibleScriptSettings.IsCounterKey(CounterKey) && Threshold is >= 1 and <= 1_000_000 &&
        (ProgressCounterKey is null ? ProgressThreshold==1 : CollectibleScriptSettings.IsCounterKey(ProgressCounterKey)&&ProgressCounterKey!=CounterKey&&ProgressThreshold is >=1 and <=1_000_000) &&
        TextId != Guid.Empty && GraphNodeTypes.ValidHudText(InitialText) && GraphNodeTypes.ValidHudText(ProgressText) &&
        GraphNodeTypes.ValidHudText(ReadyText);

    /// <summary>Never take over a bound counter, button, existing caption writer or visibility-controlled element.</summary>
    internal static HudText[] AvailableTexts(ForgeSceneManifest scene, GraphDocument graph)
    {
        var owned = graph.Nodes.Where(node => node.NodeTypeId is GraphNodeTypes.SetHudText or GraphNodeTypes.SetHudVisible)
            .Select(node => SceneGraphDraft.ReadId(node, "element_id")).OfType<Guid>().ToHashSet();
        return SceneHud.Read(scene).Texts.Where(text => text.Binding is null && !owned.Contains(text.Id)).ToArray();
    }

    /// <summary>Revalidate the selected UUID against the scene and current graph at the point of insertion.</summary>
    internal bool TargetAvailable(ForgeSceneManifest scene, GraphDocument graph) =>
        IsValid && AvailableTexts(scene, graph).Any(text => text.Id == TextId);
}
