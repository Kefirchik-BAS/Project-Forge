using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectForge.Editor;

/// <summary>Editor-only association with a stable project prefab ID and the last observed source groups.</summary>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ForgePrefabInstance
{
    [JsonRequired] public int SchemaVersion { get; init; } = 1;
    [JsonRequired] public Guid PrefabId { get; init; }
    [JsonRequired] public Dictionary<string, string> Baseline { get; init; } = new(StringComparer.Ordinal);
}

/// <summary>A completed refresh plan, including the groups that remain local.</summary>
internal sealed record PrefabRefreshResult(ForgeSceneEntity Entity, string SourceName, int Updated, int Overrides);

/// <summary>One local override and the types/values it would replace from the current source.</summary>
internal sealed record PrefabLocalGroup(string Key, string[] Added, string[] Removed, string[] Changed)
{
    internal bool ValuesMatch => Added.Length == 0 && Removed.Length == 0 && Changed.Length == 0;
}

/// <summary>Three-way group comparison: authoring metadata only; the engine always sees materialized components.</summary>
internal static class PrefabInstanceRules
{
    // Coupled visual parts must update together, or a sprite/atlas/animation/material could become inconsistent.
    private static readonly (string Key, string[] Types)[] Groups =
    [
        ("visual", ["forge.sprite2d", SceneSpriteRegion.TypeId, SceneSpritePresentation.TypeId, SceneSpriteAnimation.TypeId, SceneMaterials.TypeId]),
        ("physics", [SceneBox2D.TypeId]),
        ("decoration", [SceneDecorBehaviour.TypeId]),
        ("particles", [SceneParticleEmitter.TypeId]),
        ("lighting", [SceneLighting2D.TypeId, SceneShadow2D.TypeId])
    ];

    /// <summary>Validate all required signatures and reject ambiguous or future metadata versions.</summary>
    internal static void Validate(ForgePrefabInstance? instance)
    {
        if (instance is null) return;
        if (instance.SchemaVersion != 1 || instance.PrefabId == Guid.Empty || instance.Baseline is null ||
            instance.Baseline.Count != Groups.Length ||
            Groups.Any(group => !instance.Baseline.TryGetValue(group.Key, out var hash) ||
                hash is null || hash.Length != 64 || hash.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))))
            throw new InvalidDataException("Invalid linked prefab instance metadata.");
    }

    /// <summary>Return the given group's components in a stable order independent of document ordering.</summary>
    private static ForgeSceneComponent[] Components(ForgeSceneEntity entity, string[] types) =>
        entity.Components.Where(c => types.Contains(c.TypeId, StringComparer.Ordinal))
            .OrderBy(c => c.TypeId, StringComparer.Ordinal).ToArray();

    /// <summary>Normalize object key order recursively while keeping array order and exact JSON numeric representation.</summary>
    private static void Canonical(Utf8JsonWriter writer, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach (var property in value.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal))
                {
                    writer.WritePropertyName(property.Name);
                    Canonical(writer, property.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach (var item in value.EnumerateArray()) Canonical(writer, item);
                writer.WriteEndArray();
                break;
            default:
                value.WriteTo(writer);
                break;
        }
    }

    /// <summary>Hash a complete group including component type/version and all values, even when it is absent.</summary>
    private static string Fingerprint(ForgeSceneComponent[] components)
    {
        using var buffer = new MemoryStream();
        using (var writer = new Utf8JsonWriter(buffer))
            Canonical(writer, JsonSerializer.SerializeToElement(components));
        return Convert.ToHexStringLower(SHA256.HashData(buffer.ToArray()));
    }

    /// <summary>Material-managed tint, opacity and blend are a resolved cache, not prefab-local overrides.</summary>
    private static ForgeSceneComponent[] SignatureComponents(ForgeSceneEntity entity, (string Key, string[] Types) group)
    {
        if (group.Key == "visual" && SceneMaterials.Read(entity).HasValue)
        {
            var appearance = SceneSpritePresentation.Read(entity) ?? SceneSpritePresentation.Default;
            entity = (appearance with { TintRgb = 0xFFFFFF, OpacityPercent = 100, BlendMode = 0 }).Write(entity);
        }
        return Components(entity, group.Types);
    }

    /// <summary>Capture all supported groups from the actual source, including empty groups.</summary>
    private static Dictionary<string, string> Baseline(ForgeSceneEntity source) =>
        Groups.ToDictionary(g => g.Key, g => Fingerprint(SignatureComponents(source, g)), StringComparer.Ordinal);

    /// <summary>Create an ordinary authored object with an optional persistent link; identity and pose remain scene-local.</summary>
    internal static ForgeSceneEntity Instantiate(ForgePrefabManifest source)
    {
        ProjectService.RequireSinglePrefab(source);
        return source.Root with
        {
            Id = Guid.NewGuid(), ParentId = null,
            PrefabInstance = new() { PrefabId = source.PrefabId, Baseline = Baseline(source.Root) }
        };
    }

    /// <summary>Compare current values to the last source; report the number of locally changed groups.</summary>
    internal static int CountOverrides(ForgeSceneEntity entity)
    {
        if (entity.PrefabInstance is not { } link) return 0;
        Validate(link);
        return Groups.Count(group => Fingerprint(SignatureComponents(entity, group)) != link.Baseline[group.Key]);
    }

    /// <summary>Apply source changes to inherited groups only, preserving local pose, identity, activity, links and unrelated components.</summary>
    internal static PrefabRefreshResult Refresh(ForgeSceneEntity entity, ForgePrefabManifest source)
    {
        ProjectService.RequireSinglePrefab(source);
        var link = entity.PrefabInstance ?? throw new InvalidDataException("Object has no prefab link.");
        Validate(link);
        if (source.PrefabId != link.PrefabId) throw new InvalidDataException("Prefab source UUID changed.");
        var next = entity.Components.ToList();
        var newBaseline = Baseline(source.Root);
        int updated = 0, overrides = 0;
        bool baselineChanged = false;
        foreach (var group in Groups)
        {
            var current = Fingerprint(SignatureComponents(entity, group));
            string previous = link.Baseline[group.Key], latest = newBaseline[group.Key];
            if (previous != latest) baselineChanged = true;
            if (current != previous)
            {
                if (current != latest) overrides++;
                continue;
            }
            if (current == latest) continue;
            next.RemoveAll(c => group.Types.Contains(c.TypeId, StringComparer.Ordinal));
            next.AddRange(Components(source.Root, group.Types));
            updated++;
        }
        var result = !baselineChanged && updated == 0 ? entity : entity with
        {
            Components = updated == 0 ? entity.Components : next.ToArray(),
            PrefabInstance = link with { Baseline = newBaseline }
        };
        return new(result, source.Name, updated, overrides);
    }

    /// <summary>Describe only groups changed locally since their last source baseline, including local removals.</summary>
    internal static PrefabLocalGroup[] InspectLocalOverrides(ForgeSceneEntity entity, ForgePrefabManifest source)
    {
        ProjectService.RequireSinglePrefab(source);
        var link = entity.PrefabInstance ?? throw new InvalidDataException("Object has no prefab link.");
        Validate(link);
        if (source.PrefabId != link.PrefabId) throw new InvalidDataException("Prefab source UUID changed.");
        var result = new List<PrefabLocalGroup>();
        foreach (var group in Groups)
        {
            var current = SignatureComponents(entity, group);
            if (Fingerprint(current) == link.Baseline[group.Key]) continue;
            var old = current.ToDictionary(c => c.TypeId, StringComparer.Ordinal);
            var latest = SignatureComponents(source.Root, group).ToDictionary(c => c.TypeId, StringComparer.Ordinal);
            result.Add(new(group.Key,
                latest.Keys.Except(old.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                old.Keys.Except(latest.Keys, StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                old.Keys.Intersect(latest.Keys, StringComparer.Ordinal).Where(key =>
                    Fingerprint([old[key]]) != Fingerprint([latest[key]])).Order(StringComparer.Ordinal).ToArray()));
        }
        return result.ToArray();
    }

    /// <summary>Explicitly return checked local groups to the latest source; leave all other values and baselines intact.</summary>
    internal static ForgeSceneEntity ResetLocalOverrides(ForgeSceneEntity entity, ForgePrefabManifest source,
        IReadOnlySet<string> selected)
    {
        ProjectService.RequireSinglePrefab(source);
        var link = entity.PrefabInstance ?? throw new InvalidDataException("Object has no prefab link.");
        Validate(link);
        if (source.PrefabId != link.PrefabId) throw new InvalidDataException("Prefab source UUID changed.");
        if (selected.Count == 0) return entity;
        var local = InspectLocalOverrides(entity, source).Select(row => row.Key).ToHashSet(StringComparer.Ordinal);
        if (!selected.All(local.Contains)) throw new InvalidDataException("Select only locally modified prefab groups.");
        var baseline = new Dictionary<string, string>(link.Baseline, StringComparer.Ordinal);
        var components = entity.Components.ToList();
        bool changed = false;
        foreach (var group in Groups.Where(group => selected.Contains(group.Key)))
        {
            var latest = Components(source.Root, group.Types);
            string signature = Fingerprint(SignatureComponents(source.Root, group));
            baseline[group.Key] = signature;
            if (Fingerprint(SignatureComponents(entity, group)) == signature) continue;
            components.RemoveAll(c => group.Types.Contains(c.TypeId, StringComparer.Ordinal));
            components.AddRange(latest);
            changed = true;
        }
        return entity with { Components = changed ? components.ToArray() : entity.Components,
            PrefabInstance = link with { Baseline = baseline } };
    }

    /// <summary>Detach without removing components or changing any scene identity.</summary>
    internal static ForgeSceneEntity Detach(ForgeSceneEntity entity) =>
        entity.PrefabInstance is null ? entity : entity with { PrefabInstance = null };
}
