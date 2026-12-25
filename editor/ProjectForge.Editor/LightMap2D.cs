using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Current world-space source; camera and parallax do not mutate authored light parameters.</summary>
internal readonly record struct LightSource2D(double X, double Y, PointLight2D Settings);

/// <summary>
/// Generates one bounded, reusable straight RGBA screen-space overlay. This is an ambient darkness and
/// radial colored glow pass, not a physical light/shadow or normal-map renderer.
/// </summary>
internal sealed class LightMap2D
{
    internal const int Width = 160, Height = 100;
    private Rect _view;
    private int _ambient = -1;
    private LightSource2D[] _sources = [];
    private byte[]? _pixels;

    /// <summary>Returns the same immutable pixel buffer for an unchanged camera, ambient and active source set.</summary>
    internal byte[]? Get(Rect view, int ambient, LightSource2D[] sources)
    {
        if (ambient is < 0 or > 100 || !double.IsFinite(view.X) || !double.IsFinite(view.Y) ||
            !double.IsFinite(view.Width) || !double.IsFinite(view.Height) || view.Width <= 0 ||
            view.Height <= 0 || sources.Length > SceneLighting2D.Limit ||
            sources.Any(s => !s.Settings.IsValid || !double.IsFinite(s.X) || !double.IsFinite(s.Y)))
            throw new ArgumentOutOfRangeException(nameof(view), "Invalid light map input.");
        if (_ambient == ambient && _view == view && _sources.SequenceEqual(sources)) return _pixels;
        _ambient = ambient; _view = view; _sources = sources.ToArray();
        if (ambient == 100 && sources.All(s => s.Settings.Intensity == 0 || s.Settings.Tint == 0))
            return _pixels = null;
        var pixels = new byte[Width * Height * 4];
        for (int y = 0; y < Height; y++)
        for (int x = 0; x < Width; x++)
        {
            double wx = view.X + (x + .5) * view.Width / Width;
            double wy = view.Y + (y + .5) * view.Height / Height;
            double illumination = 0, tintWeight = 0, red = 0, green = 0, blue = 0;
            foreach (var source in sources)
            {
                var s = source.Settings;
                double dx = wx - source.X, dy = wy - source.Y;
                double fall = 1 - (dx * dx + dy * dy) / ((double)s.Radius * s.Radius);
                if (fall <= 0 || s.Intensity == 0) continue;
                // Squared falloff gives a smooth edge without hard light circles or square textures.
                double strength = fall * fall * s.Intensity / 100;
                illumination += strength;
                double tint = strength * s.Tint / 100;
                tintWeight += tint;
                red += tint * ((s.Rgb >> 16) & 255);
                green += tint * ((s.Rgb >> 8) & 255);
                blue += tint * (s.Rgb & 255);
            }
            double dark = (1 - ambient / 100.0) * (1 - Math.Min(1, illumination));
            // Combine black ambient darkness and bounded colored source-over tint into a single RGBA quad.
            // RGB stays straight (the native GPU blend contract); Avalonia converts it to premultiplied.
            double glow = Math.Min(.5, tintWeight * .5);
            double alpha = dark * (1 - glow) + glow;
            int index = (y * Width + x) * 4;
            if (alpha > 0 && tintWeight > 0)
            {
                double coefficient = glow / (alpha * tintWeight);
                pixels[index] = Byte(red * coefficient);
                pixels[index + 1] = Byte(green * coefficient);
                pixels[index + 2] = Byte(blue * coefficient);
            }
            pixels[index + 3] = Byte(alpha * 255);
        }
        return _pixels = pixels;
    }

    /// <summary>Converts a bounded channel using deterministic rounding.</summary>
    private static byte Byte(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
}
