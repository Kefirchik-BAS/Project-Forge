using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Describe actual serialized before/after components and identity-related fields without changing the source.</summary>
internal static class PrefabReviewText
{
    private static string State(bool enabled)=>EditorLocalization.Get(enabled?"GroupAppearanceOn":"GroupAppearanceOff");

    /// <summary>Value equality uses the complete immutable serialized entity.</summary>
    internal static bool Same(ForgeSceneEntity before,ForgeSceneEntity after)=>
        JsonElement.DeepEquals(JsonSerializer.SerializeToElement(before),JsonSerializer.SerializeToElement(after));

    /// <summary>List exactly which component types are added, removed or have different serialized values.</summary>
    internal static string Changes(ForgeSceneEntity before, ForgeSceneEntity after)
    {
        var old = before.Components.ToDictionary(c => c.TypeId, StringComparer.Ordinal);
        var next = after.Components.ToDictionary(c => c.TypeId, StringComparer.Ordinal);
        var changes = new List<string>();
        if(before.Name!=after.Name)changes.Add(EditorLocalization.Format("PrefabReviewNameChanged",before.Name,after.Name));
        if(before.Enabled!=after.Enabled)changes.Add(EditorLocalization.Format("PrefabReviewActivityChanged",State(before.Enabled),State(after.Enabled)));
        if(before.ParentId!=after.ParentId)changes.Add(EditorLocalization.Format("PrefabReviewParentChanged",before.ParentId?.ToString("D")??"—",after.ParentId?.ToString("D")??"—"));
        foreach (var key in old.Keys.Union(next.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal))
        {
            if (!old.TryGetValue(key, out var a))
                changes.Add(EditorLocalization.Format("ReplacePrefabComponentAdded", key));
            else if (!next.TryGetValue(key, out var b))
                changes.Add(EditorLocalization.Format("ReplacePrefabComponentRemoved", key));
            else if (!JsonElement.DeepEquals(JsonSerializer.SerializeToElement(a), JsonSerializer.SerializeToElement(b)))
                changes.Add(EditorLocalization.Format("ReplacePrefabComponentChanged", key));
        }
        return changes.Count == 0 ? EditorLocalization.Get("ReplacePrefabNoComponentChanges") : string.Join("\n", changes);
    }
}
