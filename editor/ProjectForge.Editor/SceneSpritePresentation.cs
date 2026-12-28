using System.Text.Json;
using System.Globalization;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Versioned, visual-only sprite presentation. Does not change ECS transforms or collisions.</summary>
internal readonly record struct SceneSpritePresentation(int OpacityPercent, int ParallaxXPercent, int ParallaxYPercent, int RenderLayer = 0, int SortOffsetY = 0, int MirrorFlags = 0, int TintRgb = 0xFFFFFF, int BlendMode = 0)
{
    internal const string TypeId = "forge.sprite_presentation2d";
    internal static SceneSpritePresentation Default => new(100, 100, 100);
    internal bool IsValid => OpacityPercent is >= 0 and <= 100 &&
        ParallaxXPercent is >= 0 and <= 200 && ParallaxYPercent is >= 0 and <= 200 &&
        RenderLayer is >= -1000 and <= 1000 && SortOffsetY is >= -10000 and <= 10000 && MirrorFlags is >= 0 and <= 3 && TintRgb is >= 0 and <= 0xFFFFFF && BlendMode is >= 0 and <= 1;
    internal double Opacity => OpacityPercent / 100.0;
    internal uint AlphaByte => (uint)((OpacityPercent * 255 + 50) / 100);

    /// <summary>Multiplicative RGB tint, packed with independent opacity for the native sprite shader.</summary>
    internal uint Rgba => ((uint)TintRgb << 8) | AlphaByte;
    internal bool IsTinted => TintRgb != 0xFFFFFF;
    internal bool IsAdditive => BlendMode == 1;

    /// <summary>Source-over is legacy; additive contributes RGB times its alpha without replacing the backdrop.</summary>
    internal void ApplyBlend(Visual image)
    {
        if (IsAdditive) RenderOptions.SetBitmapBlendingMode(image, BitmapBlendingMode.Plus);
    }

    /// <summary>Parses exactly six hex digits with an optional leading hash, identically in both inspectors.</summary>
    internal static bool TryParseTint(string? text, out int rgb)
    {
        string value = text?.Trim() ?? "";
        if (value.StartsWith('#')) value = value[1..];
        rgb = 0;
        return value.Length == 6 && int.TryParse(value, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out rgb);
    }

    internal bool MirrorX => (MirrorFlags & 1) != 0;
    internal bool MirrorY => (MirrorFlags & 2) != 0;
    internal bool IsMirrored => MirrorFlags != 0;

    /// <summary>Local reflection of just the sprite image, before the owning marker's rotation.</summary>
    internal ScaleTransform? ImageMirror() => IsMirrored ? new(MirrorX ? -1 : 1, MirrorY ? -1 : 1) : null;

    /// <summary>Returns the effective world position for rendering only, shared by both preview backends.</summary>
    internal Point Position(ForgeTransform2D transform, Point cameraCenter) => new(
        transform.PositionX + cameraCenter.X * (1 - ParallaxXPercent / 100.0),
        transform.PositionY + cameraCenter.Y * (1 - ParallaxYPercent / 100.0));

    /// <summary>Reads strictly bounded integer fields from the optional scene component.</summary>
    internal static SceneSpritePresentation? Read(ForgeSceneEntity entity)
    {
        var c = entity.Components.FirstOrDefault(item => item.TypeId == TypeId);
        if (c is null) return null;
        bool layered = c.SchemaVersion is 2 or 3 or 4 or 5 or 6;
        bool depth = c.SchemaVersion is 3 or 4 or 5 or 6;
        bool mirrored = c.SchemaVersion is 4 or 5 or 6;
        bool tinted = c.SchemaVersion is 5 or 6;
        bool blended = c.SchemaVersion == 6;
        if (c.SchemaVersion is not (1 or 2 or 3 or 4 or 5 or 6) || c.Data.Count != (blended ? 8 : tinted ? 7 : mirrored ? 6 : depth ? 5 : layered ? 4 : 3) ||
            !c.Data.TryGetValue("opacity_percent", out var opacity) ||
            !c.Data.TryGetValue("parallax_x_percent", out var x) ||
            !c.Data.TryGetValue("parallax_y_percent", out var y))
            throw new InvalidDataException("Invalid 2D sprite presentation fields.");
        int layer = layered ? c.Data.TryGetValue("render_layer", out var value) ? Integer(value) : int.MinValue : 0;
        int offset = depth ? c.Data.TryGetValue("sort_offset_y", out var raw) ? Integer(raw) : int.MinValue : 0;
        int mirror = mirrored ? c.Data.TryGetValue("mirror_flags", out var flags) ? Integer(flags) : int.MinValue : 0;
        int tint = tinted ? c.Data.TryGetValue("tint_rgb", out var rgb) ? Integer(rgb) : int.MinValue : 0xFFFFFF;
        int blend = blended ? c.Data.TryGetValue("blend_mode", out var mode) ? Integer(mode) : int.MinValue : 0;
        var result = new SceneSpritePresentation(Integer(opacity), Integer(x), Integer(y), layer, offset, mirror, tint, blend);
        if (!result.IsValid) throw new InvalidDataException("Invalid 2D sprite presentation range.");
        return result;
    }

    /// <summary>Stable back-to-front order, shared by drawing, hit testing and the viewport eyedropper.</summary>
    internal static IEnumerable<ForgeSceneEntity> DrawOrder(IEnumerable<ForgeSceneEntity> entities, bool depth = false)
    {
        var layered = entities.OrderBy(entity => Read(entity)?.RenderLayer ?? 0);
        // OrderBy is already stable: an all-zero secondary key in manual mode only
        // allocates another sort key array and compares equal values.
        return depth ? layered.ThenBy(entity => (Read(entity) ?? Default).Depth(ForgeSceneTransform2D.Read(entity))) : layered;
    }

    /// <summary>Sort by the authored baseline in world coordinates, not by camera/parallax position.</summary>
    internal double Depth(ForgeTransform2D transform) => transform.PositionY + SortOffsetY;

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
        // Preserve v1–v5 encodings when their exact legacy defaults apply.
        var component = new ForgeSceneComponent { TypeId = TypeId, SchemaVersion = IsAdditive ? 6 : IsTinted ? 5 : IsMirrored ? 4 : SortOffsetY != 0 ? 3 : RenderLayer == 0 ? 1 : 2, Data = new()
        {
            ["opacity_percent"] = OpacityPercent,
            ["parallax_x_percent"] = ParallaxXPercent,
            ["parallax_y_percent"] = ParallaxYPercent
        } };
        if (RenderLayer != 0 || SortOffsetY != 0 || IsMirrored || IsTinted || IsAdditive) component.Data["render_layer"] = RenderLayer;
        if (SortOffsetY != 0 || IsMirrored || IsTinted || IsAdditive) component.Data["sort_offset_y"] = SortOffsetY;
        if (IsMirrored || IsTinted || IsAdditive) component.Data["mirror_flags"] = MirrorFlags;
        if (IsTinted || IsAdditive) component.Data["tint_rgb"] = TintRgb;
        if (IsAdditive) component.Data["blend_mode"] = BlendMode;
        return entity with { Components = components.Append(component).ToArray() };
    }
}

/// <summary>Scene-local opt-in to stable depth sorting within each authored render layer.</summary>
internal static class SceneDepthSort
{
    internal const string Key = "forge.depth_sort2d";

    /// <summary>Legacy scenes default to manual order; malformed present settings are rejected.</summary>
    internal static bool Read(ForgeSceneManifest? scene)
    {
        if (scene?.Settings is not { } settings || !settings.TryGetValue(Key, out var raw)) return false;
        return raw switch
        {
            bool value => value,
            JsonElement { ValueKind: JsonValueKind.True } => true,
            JsonElement { ValueKind: JsonValueKind.False } => false,
            _ => throw new InvalidDataException("Invalid 2D depth sort setting.")
        };
    }

    /// <summary>Copy metadata for undo, omitting the default setting for backward compatibility.</summary>
    internal static ForgeSceneManifest Write(ForgeSceneManifest scene, bool enabled)
    {
        var settings = new Dictionary<string, object?>(scene.Settings ?? new());
        if (enabled) settings[Key] = true; else settings.Remove(Key);
        return scene with { Settings = settings };
    }
}
