using System.Text.Json;
using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Scene camera tuning in world units. The zero profile reproduces exact legacy tracking.</summary>
internal readonly record struct CameraProfile(double OffsetX, double OffsetY, double DeadWidth, double DeadHeight,
    double HalfLife, bool Limited = false, double Left = 0, double Top = 0, double Right = 0, double Bottom = 0)
{
    internal const string Key = "forge.camera.follow";
    private static readonly JsonSerializerOptions Options = new() { PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower };

    /// <summary>Reject non-finite parameters, invalid extents and reversed boundaries before applying an edit.</summary>
    internal bool Valid => Math.Abs(OffsetX) <= 10000 && Math.Abs(OffsetY) <= 10000 &&
        DeadWidth is >= 0 and <= 20000 && DeadHeight is >= 0 and <= 20000 && HalfLife is >= 0 and <= 5 &&
        Math.Abs(Left) <= 100000 && Math.Abs(Top) <= 100000 && Math.Abs(Right) <= 100000 && Math.Abs(Bottom) <= 100000 &&
        (!Limited || (Left < Right && Top < Bottom));

    /// <summary>Invalid optional camera data falls back to the original follow behaviour.</summary>
    internal static CameraProfile Read(Dictionary<string, object?> settings)
    {
        if (!settings.TryGetValue(Key, out var raw) || raw is not JsonElement { ValueKind: JsonValueKind.Object } json)
            return default;
        try
        {
            var profile = json.Deserialize<CameraProfile>(Options);
            return profile.Valid ? profile : default;
        }
        catch (JsonException) { return default; }
    }

    /// <summary>Keep default scenes free of optional settings and serialize a detached snapshot for undo.</summary>
    internal void Write(Dictionary<string, object?> settings)
    {
        if (!Valid) throw new InvalidDataException("Invalid follow camera profile.");
        if (this == default) settings.Remove(Key);
        else settings[Key] = JsonSerializer.SerializeToElement(this, Options);
    }

    /// <summary>Follow the target only past the nearest edge of the dead zone. Time is simulation time.</summary>
    internal Point Track(Point target, Point? previous, Size viewport, double zoom, double seconds)
    {
        double amount = HalfLife == 0 ? 1 : 1 - Math.Pow(0.5, Math.Max(0, seconds) / HalfLife);
        double x = target.X + OffsetX, y = target.Y + OffsetY;
        if (previous is { } center)
        {
            x = Approach(center.X, x, DeadWidth, amount);
            y = Approach(center.Y, y, DeadHeight, amount);
        }
        if (Limited)
        {
            x = Constrain(x, Left, Right, viewport.Width / (2 * zoom));
            y = Constrain(y, Top, Bottom, viewport.Height / (2 * zoom));
        }
        return new Point(x, y);
    }

    /// <summary>Exponentially close only the distance outside the axis-aligned dead zone.</summary>
    private static double Approach(double current, double target, double size, double amount) =>
        current + (Math.Clamp(current, target - size / 2, target + size / 2) - current) * amount;

    /// <summary>Keep the full visible span inside a level, centering levels smaller than the viewport.</summary>
    private static double Constrain(double value, double min, double max, double halfSpan) =>
        halfSpan * 2 >= max - min ? (min + max) / 2 : Math.Clamp(value, min + halfSpan, max - halfSpan);
}
