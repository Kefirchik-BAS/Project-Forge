using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Bounded authoring settings for a radial or directional 2D light, independent of the ECS physics and sprite.</summary>
internal readonly record struct PointLight2D(int Radius, int Intensity, int Rgb, int Tint, int ConeDegrees = 360, int Quality = 0)
{
    internal static PointLight2D Default => new(180, 90, 0xFFD49A, 25);
    internal bool IsValid => Radius is >= 16 and <= 2000 && Intensity is >= 0 and <= 100 &&
        Rgb is >= 0 and <= 0xFFFFFF && Tint is >= 0 and <= 100 && ConeDegrees is >= 10 and <= 360 && Quality is >= 0 and <= 3;
}

/// <summary>Scene-local ambient intensity and optional point-light components, with strict integral encodings.</summary>
internal static class SceneLighting2D
{
    internal const string TypeId = "forge.point_light2d";
    internal const string AmbientKey = "forge.ambient2d";
    internal const int Limit = 16;

    /// <summary>Absent ambient setting is fully lit; invalid present values cannot silently change the scene.</summary>
    internal static int Ambient(ForgeSceneManifest? scene)
    {
        if (scene?.Settings is not { } settings || !settings.TryGetValue(AmbientKey, out var raw)) return 100;
        int value = Integer(raw);
        if (value is < 0 or > 100) throw Invalid();
        return value;
    }

    /// <summary>Copies scene settings for history and omits the default value for legacy projects.</summary>
    internal static ForgeSceneManifest WriteAmbient(ForgeSceneManifest scene, int ambient)
    {
        if (ambient is < 0 or > 100) throw Invalid();
        var settings = new Dictionary<string, object?>(scene.Settings ?? new());
        if (ambient == 100) settings.Remove(AmbientKey); else settings[AmbientKey] = ambient;
        return scene with { Settings = settings };
    }

    /// <summary>Reads strict v1 radial or v2 directional data, without accepting numeric strings.</summary>
    internal static PointLight2D? Read(ForgeSceneEntity entity)
    {
        var c = entity.Components.FirstOrDefault(component => component.TypeId == TypeId);
        if (c is null) return null;
        if (c.SchemaVersion is not (1 or 2 or 3) || c.Data.Count != c.SchemaVersion + 3) throw Invalid();
        var light = new PointLight2D(Integer(c.Data.GetValueOrDefault("radius")),
            Integer(c.Data.GetValueOrDefault("intensity")), Integer(c.Data.GetValueOrDefault("rgb")),
            Integer(c.Data.GetValueOrDefault("tint")), c.SchemaVersion == 1 ? 360 : Integer(c.Data.GetValueOrDefault("cone_degrees")),
            c.SchemaVersion == 3 ? Integer(c.Data.GetValueOrDefault("quality")) : 0);
        if (!light.IsValid || (c.SchemaVersion == 2 && light.ConeDegrees == 360) || (c.SchemaVersion == 3 && light.Quality == 0)) throw Invalid();
        return light;
    }

    /// <summary>Replaces only this component, preserving UUID, components and original sprite files.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity, PointLight2D? light)
    {
        var components = entity.Components.Where(c => c.TypeId != TypeId);
        if (light is not { } value) return entity with { Components = components.ToArray() };
        if (!value.IsValid) throw Invalid();
        // Preserve the exact old v1 encoding for a radial source. Direction is the entity's live rotation.
        var data = new Dictionary<string, object?>
        {
            ["radius"] = value.Radius, ["intensity"] = value.Intensity, ["rgb"] = value.Rgb, ["tint"] = value.Tint
        };
        if (value.ConeDegrees < 360 || value.Quality > 0) data["cone_degrees"] = value.ConeDegrees;
        if(value.Quality>0)data["quality"]=value.Quality;
        return entity with { Components = components.Append(new ForgeSceneComponent
        {
            TypeId = TypeId, SchemaVersion = value.Quality > 0 ? 3 : value.ConeDegrees == 360 ? 1 : 2, Data = data
        }).ToArray() };
    }

    /// <summary>Enforces a deterministic scene budget, including disabled sources.</summary>
    internal static void Validate(IEnumerable<ForgeSceneEntity> entities)
    {
        if (entities.Count(e => Read(e).HasValue) > Limit)
            throw new InvalidDataException(EditorLocalization.Get("LightLimit"));
    }

    /// <summary>Accepts authored and persisted integers only.</summary>
    private static int Integer(object? raw) => raw switch
    {
        int value => value,
        long value when value is >= int.MinValue and <= int.MaxValue => (int)value,
        JsonElement { ValueKind: JsonValueKind.Number } j when j.TryGetInt32(out int value) => value,
        _ => int.MinValue
    };

    private static InvalidDataException Invalid() => new(EditorLocalization.Get("LightInvalid"));
}
