using System.Runtime.CompilerServices;

namespace ProjectForge.Editor;

/// <summary>World rectangle corresponding to a visible authored caster in the current ECS snapshot.</summary>
internal readonly record struct ShadowCaster2D(double X, double Y, double HalfWidth, double HalfHeight, double Cos, double Sin)
{
    internal bool IsValid => double.IsFinite(X) && double.IsFinite(Y) &&
        double.IsFinite(HalfWidth) && double.IsFinite(HalfHeight) && HalfWidth > 0 && HalfHeight > 0 &&
        double.IsFinite(Cos) && double.IsFinite(Sin) && Math.Abs(Cos * Cos + Sin * Sin - 1) < 1e-8;

    /// <summary>Projects a world point onto the rotated rectangle axes.</summary>
    internal (double X, double Y) Local(double x, double y)
    {
        x -= X; y -= Y;
        return (x * Cos + y * Sin, -x * Sin + y * Cos);
    }

    /// <summary>Prepares this caster for one source only if it can intersect that source's illumination disk.</summary>
    internal ShadowRayBox2D? ForLight(LightSource2D source)
    {
        var (x, y) = Local(source.X, source.Y);
        if (Contains(x, y)) return null; // a light inside a caster is self-emissive, not entirely extinguished
        double dx = Math.Max(0, Math.Abs(x) - HalfWidth), dy = Math.Max(0, Math.Abs(y) - HalfHeight);
        if (dx * dx + dy * dy >= (double)source.Settings.Radius * source.Settings.Radius) return null;
        return new(this, x, y);
    }

    internal bool Contains(double x, double y) => Math.Abs(x) <= HalfWidth && Math.Abs(y) <= HalfHeight;
}

/// <summary>Per-light cached local source position for a bounded oriented rectangular shadow.</summary>
internal readonly record struct ShadowRayBox2D(ShadowCaster2D Box, double SourceX, double SourceY)
{
    /// <summary>
    /// Tests only the open segment from light to a world sample. Samples on/inside the surface remain lit
    /// by that source; the dark region begins behind the object. Tangent-only contact does not occlude.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Blocks(double worldX, double worldY)
    {
        var (x, y) = Box.Local(worldX, worldY);
        // The source is constant across the raster. Compare it first, without evaluating
        // up to four min/max operations (including their floating-point NaN handling) per ray.
        // Conjunctions retain the same inclusive side test, even for non-finite projections.
        if ((SourceX >= Box.HalfWidth && x >= Box.HalfWidth) || (SourceX <= -Box.HalfWidth && x <= -Box.HalfWidth) ||
            (SourceY >= Box.HalfHeight && y >= Box.HalfHeight) || (SourceY <= -Box.HalfHeight && y <= -Box.HalfHeight)) return false;
        if (Box.Contains(x, y)) return false;
        double enter = 0, exit = 1;
        return ClipAxis(SourceX, x - SourceX, Box.HalfWidth, ref enter, ref exit) &&
            ClipAxis(SourceY, y - SourceY, Box.HalfHeight, ref enter, ref exit) && enter < exit - 1e-9;
    }

    /// <summary>Intersects a parametric segment interval with a single local rectangle slab.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ClipAxis(double origin, double direction, double half, ref double enter, ref double exit)
    {
        if (Math.Abs(direction) < 1e-12) return Math.Abs(origin) < half;
        double a = (-half - origin) / direction, b = (half - origin) / direction;
        if (a > b) (a, b) = (b, a);
        enter = Math.Max(enter, a); exit = Math.Min(exit, b);
        return enter < exit;
    }
}
