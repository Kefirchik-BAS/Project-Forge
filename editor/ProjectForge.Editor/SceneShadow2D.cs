using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Local oriented rectangle for blocking point light, independent of sprite and physical collision.</summary>
internal readonly record struct ShadowBox2D(int Width, int Height, int OffsetX = 0, int OffsetY = 0)
{
    internal static ShadowBox2D Default => new(64, 64);
    internal bool IsValid => Width is >= 4 and <= 2000 && Height is >= 4 and <= 2000 &&
        OffsetX is >= -2000 and <= 2000 && OffsetY is >= -2000 and <= 2000;

    /// <summary>Applies authored local offset, nonuniform ECS scale and rotation to get world geometry.</summary>
    internal ShadowCaster2D ToWorld(ForgeTransform2D pose)
    {
        double angle = pose.RotationDegrees % 360 * Math.PI / 180;
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        double x = OffsetX * pose.ScaleX, y = OffsetY * pose.ScaleY;
        return new(pose.PositionX + x * cos - y * sin, pose.PositionY + x * sin + y * cos,
            Width * pose.ScaleX / 2, Height * pose.ScaleY / 2, cos, sin);
    }
}

/// <summary>Strict optional v1 component with a predictable per-scene rendering budget.</summary>
internal static class SceneShadow2D
{
    internal const string TypeId = "forge.shadow_box2d";
    internal const int Limit = 32;

    /// <summary>Reads exact integer dimensions and offset; an absent component casts no shadow.</summary>
    internal static ShadowBox2D? Read(ForgeSceneEntity entity)
    {
        var c = entity.Components.FirstOrDefault(component => component.TypeId == TypeId);
        if (c is null) return null;
        if (c.SchemaVersion != 1 || c.Data.Count != 4) throw Invalid();
        var box = new ShadowBox2D(Integer(c.Data.GetValueOrDefault("width")), Integer(c.Data.GetValueOrDefault("height")),
            Integer(c.Data.GetValueOrDefault("offset_x")), Integer(c.Data.GetValueOrDefault("offset_y")));
        if (!box.IsValid) throw Invalid();
        return box;
    }

    /// <summary>Copies just the shadow component, without mutating ECS physics or the authored sprite.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity, ShadowBox2D? box)
    {
        var components = entity.Components.Where(c => c.TypeId != TypeId);
        if (box is not { } settings) return entity with { Components = components.ToArray() };
        if (!settings.IsValid) throw Invalid();
        return entity with { Components = components.Append(new ForgeSceneComponent
        {
            TypeId = TypeId, SchemaVersion = 1, Data = new()
            {
                ["width"] = settings.Width, ["height"] = settings.Height,
                ["offset_x"] = settings.OffsetX, ["offset_y"] = settings.OffsetY
            }
        }).ToArray() };
    }

    /// <summary>Validates data and total authored budget, including disabled objects.</summary>
    internal static void Validate(IEnumerable<ForgeSceneEntity> entities)
    {
        if (entities.Count(e => Read(e).HasValue) > Limit)
            throw new InvalidDataException(EditorLocalization.Get("ShadowLimit"));
    }

    private static int Integer(object? raw) => raw switch
    {
        int value => value,
        long value when value is >= int.MinValue and <= int.MaxValue => (int)value,
        JsonElement { ValueKind: JsonValueKind.Number } j when j.TryGetInt32(out int value) => value,
        _ => int.MinValue
    };

    private static InvalidDataException Invalid() => new(EditorLocalization.Get("ShadowInvalid"));
}
