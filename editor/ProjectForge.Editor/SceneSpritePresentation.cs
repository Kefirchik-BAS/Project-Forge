using System.Text.Json;
using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Versioned, visual-only sprite presentation. Does not change ECS transforms or collisions.</summary>
internal readonly record struct SceneSpritePresentation(int OpacityPercent, int ParallaxXPercent, int ParallaxYPercent)
{
    internal const string TypeId = "forge.sprite_presentation2d";
    internal static SceneSpritePresentation Default => new(100, 100, 100);
    internal bool IsValid => OpacityPercent is >= 0 and <= 100 &&
        ParallaxXPercent is >= 0 and <= 200 && ParallaxYPercent is >= 0 and <= 200;
    internal double Opacity => OpacityPercent / 100.0;
    internal uint AlphaByte => (uint)((OpacityPercent * 255 + 50) / 100);

    /// <summary>Returns the effective world position for rendering only, shared by both preview backends.</summary>
    internal Point Position(ForgeTransform2D transform, Point cameraCenter) => new(
        transform.PositionX + cameraCenter.X * (1 - ParallaxXPercent / 100.0),
        transform.PositionY + cameraCenter.Y * (1 - ParallaxYPercent / 100.0));

    /// <summary>Reads strictly bounded integer fields from the optional scene component.</summary>
    internal static SceneSpritePresentation? Read(ForgeSceneEntity entity)
    {
        var c = entity.Components.FirstOrDefault(item => item.TypeId == TypeId);
        if (c is null) return null;
        if (c.SchemaVersion != 1 || c.Data.Count != 3 ||
            !c.Data.TryGetValue("opacity_percent", out var opacity) ||
            !c.Data.TryGetValue("parallax_x_percent", out var x) ||
            !c.Data.TryGetValue("parallax_y_percent", out var y))
            throw new InvalidDataException("Invalid 2D sprite presentation fields.");
        var result = new SceneSpritePresentation(Integer(opacity), Integer(x), Integer(y));
        if (!result.IsValid) throw new InvalidDataException("Invalid 2D sprite presentation range.");
        return result;
    }

    /// <summary>Accepts serialized JSON integers and authored integral values, never textual numbers.</summary>
    private static int Integer(object? value) => value switch
    {
        int n => n,
        long n when n is >= int.MinValue and <= int.MaxValue => (int)n,
        JsonElement { ValueKind: JsonValueKind.Number } j when j.TryGetInt32(out int n) => n,
        _ => int.MinValue
    };

    /// <summary>Replaces only this component, preserving existing authored components and undo snapshots.</summary>
    internal ForgeSceneEntity Write(ForgeSceneEntity entity)
    {
        if (!IsValid) throw new ArgumentOutOfRangeException(nameof(entity), "Invalid sprite presentation.");
        var components = entity.Components.Where(item => item.TypeId != TypeId);
        if (this == Default) return entity with { Components = components.ToArray() };
        var component = new ForgeSceneComponent { TypeId = TypeId, SchemaVersion = 1, Data = new()
        {
            ["opacity_percent"] = OpacityPercent,
            ["parallax_x_percent"] = ParallaxXPercent,
            ["parallax_y_percent"] = ParallaxYPercent
        } };
        return entity with { Components = components.Append(component).ToArray() };
    }
}
