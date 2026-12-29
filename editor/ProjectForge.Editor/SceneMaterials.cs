using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Optional authoring preset for existing dynamic 2D colliders, in the same units as SceneBox2D.</summary>
public sealed record ForgeMaterialPhysics([property: JsonRequired] double Density, [property: JsonRequired] double Friction, [property: JsonRequired] double Bounce)
{
    internal static ForgeMaterialPhysics Default => new(1, 0.4, 0);
    internal bool IsValid => double.IsFinite(Density) && Density is >= 0.01 and <= 1000 &&
        double.IsFinite(Friction) && Friction is >= 0 and <= 10 && double.IsFinite(Bounce) && Bounce is >= 0 and <= 1;
}

/// <summary>Optional surface sound, played only by an explicit scene graph action.</summary>
public sealed record ForgeMaterialSound([property: JsonRequired] string AssetPath, [property: JsonRequired] int Volume)
{
    internal bool IsValid => GraphCompiler.IsAudioAssetPath(AssetPath) && Volume is >= 0 and <= 100;
}

/// <summary>A reusable project-local 2D appearance and optional explicit physics/sound presets.</summary>
public sealed record ForgeMaterial
{
    public Guid Id { get; init; }
    public string Name { get; init; } = "";
    public string Tint { get; init; } = "#FFFFFF";
    public int Opacity { get; init; } = 100;
    public int Blend { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ForgeMaterialPhysics? Physics { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] public ForgeMaterialSound? Sound { get; init; }
}

/// <summary>Validates, assigns and resolves shared material references on scene objects.</summary>
internal static class SceneMaterials
{
    internal const string TypeId = "forge.material2d";
    internal const int Limit = 128;

    /// <summary>Built-in starting points are copied with a fresh identity when added.</summary>
    internal static (string Key, string Tint, int Opacity, int Blend, ForgeMaterialPhysics? Physics)[] Templates =>
    [
        ("MaterialDefault", "#FFFFFF", 100, 0, ForgeMaterialPhysics.Default),
        ("MaterialWood", "#C58B55", 100, 0, new(0.7, 0.6, 0.1)),
        ("MaterialStone", "#919AA6", 100, 0, new(2.5, 0.8, 0.05)),
        ("MaterialMetal", "#B6C8D9", 100, 0, new(7.8, 0.35, 0.2)),
        ("MaterialGlass", "#82CFE8", 45, 0, new(2.5, 0.2, 0.05)),
        ("MaterialFire", "#FF8038", 85, 1, null), ("MaterialWater", "#428ED6", 70, 0, null), ("MaterialGlow", "#81F6C8", 80, 1, null)
    ];

    /// <summary>Reject malformed or duplicate library entries before saving or loading.</summary>
    internal static void Validate(ForgeMaterial[] materials)
    {
        if (materials is null || materials.Length > Limit || materials.Any(m => m is null ||
            m.Id == Guid.Empty || string.IsNullOrWhiteSpace(m.Name) || m.Name.Length > 80 || m.Name.Any(char.IsControl) ||
            !SceneSpritePresentation.TryParseTint(m.Tint, out _) || m.Tint.Length != 7 || m.Tint[0] != '#' ||
            m.Opacity is < 0 or > 100 || m.Blend is < 0 or > 1 || m.Physics is { IsValid: false } || m.Sound is { IsValid: false }) ||
            materials.Select(m => m.Id).Distinct().Count() != materials.Length)
            throw new InvalidDataException("Invalid 2D material library.");
    }

    /// <summary>Read the stable material ID, accepting both authored and deserialized values.</summary>
    internal static Guid? Read(ForgeSceneEntity entity)
    {
        var component = entity.Components.FirstOrDefault(c => c.TypeId == TypeId);
        if (component is null) return null;
        if (component.SchemaVersion != 1 || component.Data.Count != 1 ||
            !component.Data.TryGetValue("id", out var raw)) throw new InvalidDataException("Invalid material reference.");
        string? value = raw switch
        {
            string s => s,
            Guid id => id.ToString("D"),
            JsonElement { ValueKind: JsonValueKind.String } j => j.GetString(),
            _ => null
        };
        return Guid.TryParseExact(value, "D", out var parsed) && parsed != Guid.Empty
            ? parsed : throw new InvalidDataException("Invalid material identity.");
    }

    /// <summary>Apply appearance without replacing unrelated sprite presentation settings.</summary>
    internal static ForgeSceneEntity Assign(ForgeSceneEntity entity, ForgeMaterial material)
    {
        Validate([material]);
        SceneSpritePresentation.TryParseTint(material.Tint, out int tint);
        var appearance = SceneSpritePresentation.Read(entity) ?? SceneSpritePresentation.Default;
        var updated = (appearance with { TintRgb = tint, OpacityPercent = material.Opacity, BlendMode = material.Blend }).Write(entity);
        if (Read(updated) == material.Id) return updated;
        return updated with { Components = updated.Components.Where(c => c.TypeId != TypeId).Append(
            new ForgeSceneComponent { TypeId = TypeId, Data = new() { ["id"] = material.Id.ToString("D", CultureInfo.InvariantCulture) } }).ToArray() };
    }

    /// <summary>Explicitly copy density, friction and restitution onto an existing dynamic body; never assign visuals or create a collider.</summary>
    internal static ForgeSceneEntity ApplyPhysics(ForgeSceneEntity entity, ForgeMaterial material)
    {
        Validate([material]);
        if (material.Physics is not { } preset || SceneBox2D.Read(entity) is not { Dynamic: true, IsTrigger: false } shape)
            throw new InvalidDataException("A physical material preset requires an existing dynamic 2D body.");
        var updated = shape with { Density = preset.Density, Friction = preset.Friction, Bounce = preset.Bounce };
        return updated == shape ? entity : SceneBox2D.Write(entity, updated);
    }

    /// <summary>Detach the shared reference while retaining the last appearance.</summary>
    internal static ForgeSceneEntity Detach(ForgeSceneEntity entity) =>
        entity with { Components = entity.Components.Where(c => c.TypeId != TypeId).ToArray() };

    /// <summary>Resolve one material cache without touching other presentation values; optionally reject missing referenced materials before prefab insertion.</summary>
    internal static ForgeSceneEntity ResolveEntity(ForgeSceneEntity entity, IReadOnlyDictionary<Guid, ForgeMaterial> lookup, bool requireKnown = false)
    {
        if (Read(entity) is not Guid id) return entity;
        if (!lookup.TryGetValue(id, out var material))
        {
            if (requireKnown) throw new InvalidDataException("Prefab material is unavailable: " + id);
            return entity;
        }
        var appearance = SceneSpritePresentation.Read(entity) ?? SceneSpritePresentation.Default;
        SceneSpritePresentation.TryParseTint(material.Tint, out int tint);
        if (appearance.TintRgb == tint && appearance.OpacityPercent == material.Opacity && appearance.BlendMode == material.Blend)
            return entity;
        return Assign(entity, material);
    }

    /// <summary>Materialize the latest project appearance for a reusable object, never guessing an unknown UUID.</summary>
    internal static ForgeSceneEntity ResolvePrefabEntity(ForgeSceneEntity entity, ForgeMaterial[] materials)
    {
        Validate(materials);
        return ResolveEntity(entity, materials.ToDictionary(m => m.Id), requireKnown: true);
    }

    /// <summary>Resolve one ordered prefab batch using a single validated project material index;
    /// report-only previews retain unknown references exactly as before.</summary>
    internal static ForgeSceneEntity[] ResolvePrefabEntities(ForgeSceneEntity[] entities, ForgeMaterial[] materials, bool preview = false)
    {
        Dictionary<Guid, ForgeMaterial>? lookup = null;
        var result = new ForgeSceneEntity[entities.Length];
        for (int i = 0; i < entities.Length; i++)
        {
            var entity = entities[i];
            // Before the first eligible entity the old preview only checked the raw identity list.
            // In particular, an entirely unknown preview did not validate the library.
            if (preview && Read(entity) is Guid id &&
                (lookup is null ? !materials.Any(m => m.Id == id) : !lookup.ContainsKey(id)))
            {
                result[i] = entity;
                continue;
            }
            if (lookup is null)
            {
                Validate(materials);
                lookup = materials.ToDictionary(m => m.Id);
            }
            result[i] = ResolveEntity(entity, lookup, requireKnown: true);
        }
        return result;
    }

    /// <summary>Resolve only explicitly referenced enabled entities to local surface clips at scene startup; absence is silence.</summary>
    internal static Dictionary<Guid, SceneMaterialVoice> AudioVoices(ForgeSceneEntity[] entities, ForgeMaterial[] materials, CompiledGraph? graph)
    {
        Validate(materials);
        var targets = graph?.MaterialAudioTargets.ToHashSet() ?? [];
        if (targets.Count == 0) return [];
        var lookup = materials.ToDictionary(m => m.Id);
        var result = new Dictionary<Guid, SceneMaterialVoice>();
        foreach (var entity in entities)
            if (entity.Enabled && targets.Contains(entity.Id) && Read(entity) is Guid id &&
                lookup.TryGetValue(id, out var material) && material.Sound is { } sound)
                result.Add(entity.Id, new(sound.AssetPath, sound.Volume));
        return result;
    }

    /// <summary>Refresh cached appearance from the library, leaving unknown references intact.</summary>
    internal static ForgeSceneManifest Resolve(ForgeSceneManifest scene, ForgeMaterial[] materials)
    {
        Validate(materials);
        var lookup = materials.ToDictionary(m => m.Id);
        bool changed = false;
        var entities = scene.Entities.Select(entity =>
        {
            var resolved = ResolveEntity(entity, lookup);
            changed |= !ReferenceEquals(entity, resolved);
            return resolved;
        }).ToArray();
        return changed ? scene with { Entities = entities } : scene;
    }
}
