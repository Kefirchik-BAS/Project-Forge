using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Shared aspect-preserving base dimensions before an object's independent X/Y transform.</summary>
internal static class SpritePreviewGeometry
{
    // A small screen-space guard prevents repeated detach/attach during tiny camera movements.
    internal const double PreviewMarkerLimit = 640, PreviewCullGuard = 64;

    /// <summary>Conservative circumscribed disk of the rotated marker; any orientation or mirroring fits.</summary>
    internal static bool MayIntersectViewport(Point center, double width, double height, Size viewport)
    {
        if (!double.IsFinite(center.X) || !double.IsFinite(center.Y) || !double.IsFinite(width) ||
            !double.IsFinite(height) || !double.IsFinite(viewport.Width) || !double.IsFinite(viewport.Height)) return true;
        double dx = Math.Max(0, Math.Max(-PreviewCullGuard - center.X, center.X - viewport.Width - PreviewCullGuard));
        double dy = Math.Max(0, Math.Max(-PreviewCullGuard - center.Y, center.Y - viewport.Height - PreviewCullGuard));
        return dx * dx + dy * dy <= (width * width + height * height) * .25;
    }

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
