using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Shadow settings with an optional authored rectangle for spriteless light blockers; physical collision stays independent.</summary>
internal readonly record struct ShadowBox2D(int Width, int Height, int OffsetX = 0, int OffsetY = 0, int Quality = 0)
{
    internal static ShadowBox2D Default => new(64, 64);
    internal bool IsValid => Width is >= 4 and <= 2000 && Height is >= 4 and <= 2000 &&
        OffsetX is >= -2000 and <= 2000 && OffsetY is >= -2000 and <= 2000 && Quality is >= 0 and <= 3;

    /// <summary>Applies authored local offset, nonuniform ECS scale and rotation to get world geometry.</summary>
    internal ShadowCaster2D ToWorld(ForgeTransform2D pose)
    {
        double angle = pose.RotationDegrees % 360 * Math.PI / 180;
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        double x = OffsetX * pose.ScaleX, y = OffsetY * pose.ScaleY;
        return new(pose.PositionX + x * cos - y * sin, pose.PositionY + x * sin + y * cos,
            Width * pose.ScaleX / 2, Height * pose.ScaleY / 2, cos, sin, Quality);
    }
}

/// <summary>Strict optional v1/v2 shadow settings with a predictable per-scene rendering budget.</summary>
internal static class SceneShadow2D
{
    internal const string TypeId = "forge.shadow_box2d";
    internal const int Limit = 32;

    /// <summary>Reads exact integer dimensions and offset; an absent component casts no shadow.</summary>
    internal static ShadowBox2D? Read(ForgeSceneEntity entity)
    {
        var c = entity.Components.FirstOrDefault(component => component.TypeId == TypeId);
        if (c is null) return null;
        if (c.SchemaVersion is not (1 or 2) || c.Data.Count != c.SchemaVersion + 3) throw Invalid();
        var box = new ShadowBox2D(Integer(c.Data.GetValueOrDefault("width")), Integer(c.Data.GetValueOrDefault("height")),
            Integer(c.Data.GetValueOrDefault("offset_x")), Integer(c.Data.GetValueOrDefault("offset_y")),
            c.SchemaVersion == 2 ? Integer(c.Data.GetValueOrDefault("quality")) : 0);
        if (!box.IsValid || (c.SchemaVersion == 2 && box.Quality == 0)) throw Invalid();
        return box;
    }

    /// <summary>Copies just the shadow component, without mutating ECS physics or the authored sprite.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity, ShadowBox2D? box)
    {
        var components = entity.Components.Where(c => c.TypeId != TypeId);
        if (box is not { } settings) return entity with { Components = components.ToArray() };
        if (!settings.IsValid) throw Invalid();
        var data=new Dictionary<string,object?>
        {
            ["width"]=settings.Width,["height"]=settings.Height,
            ["offset_x"]=settings.OffsetX,["offset_y"]=settings.OffsetY
        };
        if(settings.Quality>0)data["quality"]=settings.Quality;
        return entity with { Components=components.Append(new ForgeSceneComponent {
            TypeId=TypeId,SchemaVersion=settings.Quality>0?2:1,Data=data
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
