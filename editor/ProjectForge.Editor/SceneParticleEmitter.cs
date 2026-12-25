using ProjectForge.Gameplay;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Optional strict, versioned authoring component for the managed visual particle simulation.</summary>
internal static class SceneParticleEmitter
{
    internal const string TypeId = "forge.particle_emitter2d";

    /// <summary>Reads strict v1–v4 fields; v2 allows burst-only, v3 adds visual endpoints and v4 selects a silhouette.</summary>
    internal static ParticleEmitterSettings? Read(ForgeSceneEntity entity)
    {
        var c = entity.Components.FirstOrDefault(component => component.TypeId == TypeId);
        if (c is null) return null;
        if (c.SchemaVersion is not (1 or 2 or 3 or 4) || c.Data.Count != (c.SchemaVersion == 4 ? 11 : c.SchemaVersion == 3 ? 10 : 8)) throw Invalid();
        int Integer(string key) => c.Data.TryGetValue(key, out var raw) ? raw switch
        {
            int value => value,
            long value when value is >= int.MinValue and <= int.MaxValue => (int)value,
            JsonElement { ValueKind: JsonValueKind.Number } j when j.TryGetInt32(out int value) => value,
            _ => int.MinValue
        } : int.MinValue;
        var settings = new ParticleEmitterSettings(Integer("rate"), Integer("lifetime_ticks"),
            Integer("speed"), Integer("direction"), Integer("spread"), Integer("gravity"), Integer("size"), Integer("rgb"),
            c.SchemaVersion >= 3 ? Integer("end_size") : 0, c.SchemaVersion >= 3 ? Integer("end_rgb") : -1,
            c.SchemaVersion == 4 ? (ParticleShape)Integer("shape") : ParticleShape.Square);
        if (!settings.IsValid || c.SchemaVersion == 1 && settings.Rate == 0) throw Invalid();
        return settings;
    }

    /// <summary>Applies or removes only the emitter component, leaving UUID, transforms and gameplay intact.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity, ParticleEmitterSettings? settings)
    {
        var components = entity.Components.Where(c => c.TypeId != TypeId);
        if (settings is not { } value) return entity with { Components = components.ToArray() };
        if (!value.IsValid) throw Invalid();
        bool animated = value.EndSize != 0 || value.EndRgb != -1;
        bool shaped = value.Shape != ParticleShape.Square;
        var data = new Dictionary<string, object?>
        {
            ["rate"] = value.Rate, ["lifetime_ticks"] = value.LifetimeTicks,
            ["speed"] = value.Speed, ["direction"] = value.Direction, ["spread"] = value.Spread,
            ["gravity"] = value.Gravity, ["size"] = value.Size, ["rgb"] = value.Rgb
        };
        if (animated || shaped) { data["end_size"] = value.EndSize; data["end_rgb"] = value.EndRgb; }
        if (shaped) data["shape"] = (int)value.Shape;
        return entity with { Components = components.Append(new ForgeSceneComponent
        {
            TypeId = TypeId, SchemaVersion = shaped ? 4 : animated ? 3 : value.Rate == 0 ? 2 : 1, Data = data
        }).ToArray() };
    }

    /// <summary>Checks every authored emitter, including disabled entities, before opening, running or exporting a scene.</summary>
    internal static void ValidateScene(IEnumerable<ForgeSceneEntity> entities)
    {
        if (entities.Count(entity => Read(entity).HasValue) > ParticleSimulation.EmitterLimit)
            throw new InvalidDataException(EditorLocalization.Get("ParticleLimit"));
    }

    private static InvalidDataException Invalid() => new(EditorLocalization.Get("ParticleInvalid"));
}
