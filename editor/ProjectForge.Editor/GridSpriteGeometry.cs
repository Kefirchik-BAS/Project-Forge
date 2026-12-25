namespace ProjectForge.Editor;

/// <summary>One geometry contract for fitted sprite placement and safe grid erasure.</summary>
internal readonly record struct GridSpriteGeometry(double Scale, double Width, double Height)
{
    /// <summary>Fits the largest dimension inside the grid cell while preserving the original aspect ratio.</summary>
    internal static GridSpriteGeometry Fit(int pixelWidth, int pixelHeight, int step)
    {
        if (pixelWidth <= 0 || pixelHeight <= 0 || step <= 0)
            throw new ArgumentOutOfRangeException(nameof(step));
        var ratio = pixelWidth / (double)pixelHeight;
        var size = Math.Min(128, 64 * Math.Max(ratio, 1 / ratio));
        return new(step / size,
            Math.Max(0.1, ratio >= 1 ? size : size * ratio),
            Math.Max(0.1, ratio >= 1 ? size / ratio : size));
    }
}
