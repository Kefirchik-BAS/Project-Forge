using System.Text.Json;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A bounded visual-script recipe; keys remain literal, exact and local to the game session.</summary>
internal sealed record CollectibleScriptSettings(string CounterKey, int Amount, string Prefix,int? Capacity=null)
{
    internal const string FlagPrefix = "ForgePickup.";
    internal static CollectibleScriptSettings Default => new("Items.Collected", 1, EditorLocalization.Get("ScriptCollectibleMessage"));
    internal static bool IsCounterKey(string? key) => GraphSessionState.IsValidKey(key) &&
        !key!.StartsWith(FlagPrefix, StringComparison.OrdinalIgnoreCase) && !SceneBreakable2D.IsLatchKey(key);
    internal bool IsValid => IsCounterKey(CounterKey) && Amount is >= 1 and <= 100 &&
        Prefix is not null && Prefix.Length <= 160 && !string.IsNullOrWhiteSpace(Prefix)&&
        (Capacity is null||Capacity is int cap&&cap is >=1 and <=1_000_000&&cap>=Amount);
    internal string FullMessage=>EditorLocalization.Format("ScriptCollectibleFull",Capacity??0,Amount);

    /// <summary>Generated private flag uses the full entity UUID, not its name, list position or counter name.</summary>
    internal static string FlagKey(Guid entity) => FlagPrefix + entity.ToString("N");

    /// <summary>Never consume built-in pickups, portals, hazards, player bodies or objects with no visible sprite.</summary>
    internal static bool SupportsEntity(ForgeSceneEntity entity, bool allowMissingCollider = false) =>
        entity.Enabled && ForgeSceneSprite2D.ReadAssetPath(entity) is not null &&
        SceneDecorBehaviour.Read(entity) is null && (SceneBox2D.Read(entity) is { } box
            ? box is { IsTrigger: true, TriggerAction: 0, Dynamic: false, Moving: false, OneWay: false, Platformer: false }
            : allowMissingCollider);

    /// <summary>Only exact generated UUID keys follow copied entities; ordinary shared counter names remain shared.</summary>
    internal static string? RemapFlag(string? key, IReadOnlyDictionary<Guid, Guid> ids)
    {
        if (key is null) return null;
        foreach (string prefix in new[] { FlagPrefix, SceneBreakable2D.DamagePrefix, SceneBreakable2D.LatchPrefix })
            if (key.StartsWith(prefix, StringComparison.Ordinal) &&
                Guid.TryParseExact(key[prefix.Length..], "N", out var original) && key == prefix + original.ToString("N") &&
                ids.TryGetValue(original, out var copy)) return prefix + copy.ToString("N");
        return key;
    }

    /// <summary>Remap authored graph references to reserved item flags, including reads outside the generated recipe.</summary>
    internal static GraphNode RemapFlagNode(GraphNode node, IReadOnlyDictionary<Guid, Guid> ids)
    {
        if (!GraphNodeTypes.IsSession(node.NodeTypeId) && !GraphNodeTypes.IsSessionDirect(node.NodeTypeId) && node.NodeTypeId != GraphNodeTypes.SessionIntChanged) return node;
        if (!node.Properties.TryGetValue("key", out var value) || value.ValueKind != JsonValueKind.String) return node;
        string? before = value.GetString(), after = RemapFlag(before, ids);
        return before == after ? node : node with { Properties = new(node.Properties) { ["key"] = JsonSerializer.SerializeToElement(after) } };
    }

    /// <summary>Keep optional HUD and known C# readers of generated flags attached to their copied item, not the original.</summary>
    internal static ForgeSceneManifest RemapFlagBindings(ForgeSceneManifest scene, IReadOnlyDictionary<Guid, Guid> ids)
    {
        HudBinding? RemapBinding(HudBinding? binding)
        {
            if (binding is not { Source: HudValueSource.SessionInt } shared) return binding;
            string? key = RemapFlag(shared.SessionKey, ids);
            return key == shared.SessionKey ? binding : shared with { SessionKey = key };
        }
        var hud = SceneHud.Read(scene);
        var texts = hud.Texts.Select(t => RemapBinding(t.Binding) is { } b && b != t.Binding ? t with { Binding = b } : t).ToArray();
        var meters = hud.Meters.Select(t => RemapBinding(t.Binding) is { } b && b != t.Binding ? t with { Binding = b } : t).ToArray();
        if (!hud.Texts.SequenceEqual(texts) || !hud.Meters.SequenceEqual(meters))
            scene = SceneHud.Write(scene, hud with { Texts = texts, Meters = meters });
        var entities = scene.Entities.Select(e =>
        {
            if (SceneDecorBehaviour.Read(e) is not { Mode: "session_rotate" } behaviour) return e;
            string speed = RemapFlag(behaviour.SpeedKey, ids)!, angle = RemapFlag(behaviour.AngleKey, ids)!;
            return speed == behaviour.SpeedKey && angle == behaviour.AngleKey ? e :
                (behaviour with { SpeedKey = speed, AngleKey = angle }).Write(e);
        }).ToArray();
        return scene.Entities.SequenceEqual(entities) ? scene : scene with { Entities = entities };
    }
}
