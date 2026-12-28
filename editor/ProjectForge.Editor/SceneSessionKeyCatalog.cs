using System.Text.Json;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Counts literal authored references in one scene, not live values or arbitrary C# code.</summary>
internal sealed record SceneSessionKeyUsage(string Key, int GraphReads=0, int GraphWrites=0, int HudReads=0,
    int BehaviourReads=0, int BehaviourWrites=0);

internal static class SceneSessionKeyCatalog
{
    /// <summary>Find keys already controlled by known graph or built-in behaviour writers in this scene.</summary>
    internal static HashSet<string> WrittenKeys(ForgeSceneManifest scene,GraphDocument? graph)=>
        Collect(graph,SceneHud.Read(scene),scene.Entities).Where(x=>x.GraphWrites>0||x.BehaviourWrites>0)
            .Select(x=>x.Key).ToHashSet(StringComparer.Ordinal);

    /// <summary>Collect exact case-sensitive names from graph nodes (including local functions), HUD and known behaviours.</summary>
    internal static SceneSessionKeyUsage[] Collect(GraphDocument? graph, HudDocument hud, IEnumerable<ForgeSceneEntity> entities)
    {
        var keys = new Dictionary<string, SceneSessionKeyUsage>(StringComparer.Ordinal);
        void Add(string? key, Func<SceneSessionKeyUsage, SceneSessionKeyUsage> update)
        {
            if (!GraphSessionState.IsValidKey(key)) return;
            keys[key!] = update(keys.GetValueOrDefault(key!) ?? new(key!));
        }
        foreach (var node in graph?.Nodes ?? [])
        {
            if (node is null || !(GraphNodeTypes.IsSession(node.NodeTypeId) || GraphNodeTypes.IsSessionDirect(node.NodeTypeId)) ||
                !node.Properties.TryGetValue("key", out var key) || key.ValueKind != JsonValueKind.String) continue;
            if (node.NodeTypeId is GraphNodeTypes.LoadSessionInt or GraphNodeTypes.BranchSessionInt)
                Add(key.GetString(), u => u with { GraphReads=u.GraphReads+1 });
            else if (node.NodeTypeId == GraphNodeTypes.CommandSessionInt)
            {
                if (!node.Properties.TryGetValue("operation",out var operation) || operation.ValueKind != JsonValueKind.String ||
                    !GraphNodeTypes.IsSessionOperation(node.NodeTypeId,operation.GetString())) continue;
                Add(key.GetString(), u => u with { GraphWrites=u.GraphWrites+1, GraphReads=u.GraphReads+(operation.GetString()=="set"?0:1) });
            }
            else Add(key.GetString(), u => u with { GraphWrites=u.GraphWrites+1 });
        }
        foreach (var element in hud.Texts.Concat(hud.Meters))
            if (element.Binding is { Source:HudValueSource.SessionInt } binding)
                Add(binding.SessionKey, u => u with { HudReads=u.HudReads+1 });
        foreach (var entity in entities)
            if (SceneDecorBehaviour.Read(entity) is { Mode:"session_rotate" } behaviour)
            {
                Add(behaviour.SpeedKey, u => u with { BehaviourReads=u.BehaviourReads+1,BehaviourWrites=u.BehaviourWrites+1 });
                Add(behaviour.AngleKey, u => u with { BehaviourWrites=u.BehaviourWrites+1 });
            }
        return keys.Values.OrderBy(u=>u.Key,StringComparer.Ordinal).ToArray();
    }
}
