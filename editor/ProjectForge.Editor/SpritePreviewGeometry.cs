using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Shared aspect-preserving base dimensions before an object's independent X/Y transform.</summary>
internal static class SpritePreviewGeometry
{
    internal static Size BaseSize(PixelSize? pixels)
    {
        if (pixels is not { Width: > 0, Height: > 0 } size) return new Size(64, 36);
        double ratio = size.Width / (double)size.Height;
        double width = Math.Min(128, 64 * Math.Max(1, ratio));
        double height = Math.Min(128, 64 * Math.Max(1, 1 / ratio));
        width = Math.Min(width, height * ratio);
        return new Size(width, width / ratio);
    }
}
