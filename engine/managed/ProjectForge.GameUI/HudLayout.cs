using System.Text.Json.Serialization;

namespace ProjectForge.GameUI;

/// <summary>Stable screen anchors; edges use inset offsets, center uses signed offsets.</summary>
public enum HudAnchor { TopLeft, TopRight, BottomLeft, BottomRight, Center }

/// <summary>Version-one static text element. All sizes are logical units at 960×540.</summary>
public sealed record HudText
{
    [JsonPropertyName("id")] public required Guid Id { get; init; }
    [JsonPropertyName("text")] public required string Text { get; init; }
    [JsonPropertyName("anchor")] public required HudAnchor Anchor { get; init; }
    [JsonPropertyName("offset_x")] public required double OffsetX { get; init; }
    [JsonPropertyName("offset_y")] public required double OffsetY { get; init; }
    [JsonPropertyName("width")] public required double Width { get; init; }
    [JsonPropertyName("height")] public required double Height { get; init; }
    [JsonPropertyName("font_size")] public required double FontSize { get; init; }
    [JsonPropertyName("color")] public required string Color { get; init; }
}

/// <summary>Authored screen HUD. Independent of editor, renderer backend and file system.</summary>
public sealed record HudDocument
{
    [JsonPropertyName("version")] public required int Version { get; init; }
    [JsonPropertyName("texts")] public required HudText[] Texts { get; init; }
    public static HudDocument Empty => new() { Version = 1, Texts = [] };
}

/// <summary>Renderer-neutral screen rectangle and scaled font. The renderer adapter owns drawing.</summary>
public readonly record struct HudPlacement(HudText Element, double X, double Y, double Width, double Height, double FontSize);

/// <summary>Bounded, resolution-independent layout for static authored text.</summary>
public static class HudLayout
{
    public const int MaxTexts = 32;
    public const double ReferenceWidth = 960, ReferenceHeight = 540;

    /// <summary>Rejects malformed documents before layout, saving, or runtime activation.</summary>
    public static void Validate(HudDocument document)
    {
        if (document.Version != 1 || document.Texts is null || document.Texts.Length > MaxTexts)
            throw new InvalidDataException("HUD document version or element limit is invalid.");
        var ids = new HashSet<Guid>();
        foreach (var item in document.Texts)
        {
            if (item is null || item.Id == Guid.Empty || !ids.Add(item.Id) ||
                string.IsNullOrWhiteSpace(item.Text) || item.Text.Length > 300 ||
                !Enum.IsDefined(item.Anchor) || !InRange(item.Width, 32, ReferenceWidth) ||
                !InRange(item.Height, 16, ReferenceHeight) || !InRange(item.FontSize, 10, 64) ||
                !InRange(item.OffsetX, item.Anchor == HudAnchor.Center ? -ReferenceWidth : 0, ReferenceWidth) ||
                !InRange(item.OffsetY, item.Anchor == HudAnchor.Center ? -ReferenceHeight : 0, ReferenceHeight) ||
                item.Color is not { Length: 7 } color || color[0] != '#' || color[1..].Any(c => !Uri.IsHexDigit(c)))
                throw new InvalidDataException("Invalid HUD text element.");
        }
    }

    /// <summary>Maps a bounded authored canvas to the current viewport, preserving aspect ratio and safe bounds.</summary>
    public static HudPlacement[] Arrange(HudDocument document, double viewportWidth, double viewportHeight)
    {
        Validate(document);
        if (!InRange(viewportWidth, 1, 100000) || !InRange(viewportHeight, 1, 100000)) return [];
        double scale = Math.Min(viewportWidth / ReferenceWidth, viewportHeight / ReferenceHeight);
        return document.Texts.Select(item =>
        {
            double width = item.Width * scale, height = item.Height * scale;
            double offsetX = item.OffsetX * scale, offsetY = item.OffsetY * scale;
            double x = item.Anchor switch
            {
                HudAnchor.TopRight or HudAnchor.BottomRight => viewportWidth - width - offsetX,
                HudAnchor.Center => (viewportWidth - width) / 2 + offsetX,
                _ => offsetX
            };
            double y = item.Anchor switch
            {
                HudAnchor.BottomLeft or HudAnchor.BottomRight => viewportHeight - height - offsetY,
                HudAnchor.Center => (viewportHeight - height) / 2 + offsetY,
                _ => offsetY
            };
            // Allow authoring near an edge, but never let a small viewport accidentally clip the whole control.
            return new HudPlacement(item, Math.Clamp(x, 0, Math.Max(0, viewportWidth - width)),
                Math.Clamp(y, 0, Math.Max(0, viewportHeight - height)), width, height, item.FontSize * scale);
        }).ToArray();
    }

    /// <summary>Finite numerical constraints for consistent serialization and layout.</summary>
    private static bool InRange(double value, double minimum, double maximum) =>
        double.IsFinite(value) && value >= minimum && value <= maximum;
}
