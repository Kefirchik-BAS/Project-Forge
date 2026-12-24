using System.Text.Json;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ProjectForge.Editor;

/// <summary>Local dimensions of a centered box. Rotation expands its world-axis envelope.</summary>
internal readonly record struct SceneBox2D(double Width, double Height, string? Mask = null)
{
    internal const int Side = 32;
    internal const string TypeId = "forge.collider2d.box";

    /// <summary>Accepts authored numbers and their JSON round trip, rejecting malformed shapes.</summary>
    internal static SceneBox2D? Read(ForgeSceneEntity entity)
    {
        var c = entity.Components.FirstOrDefault(x => x.TypeId == TypeId);
        if (c is null) return null;
        if (c.SchemaVersion != 1 || c.Data.Count != (c.Data.ContainsKey("mask") ? 3 : 2) || !c.Data.TryGetValue("width", out var w) ||
            !c.Data.TryGetValue("height", out var h)) throw new InvalidDataException("Invalid 2D box component.");
        var mask = c.Data.TryGetValue("mask", out var value) ? value?.ToString() ?? "" : null;
        if (mask != null && (mask.Length != Side * Side || !mask.Contains('1') || mask.Any(ch => ch != '0' && ch != '1')))
            throw new InvalidDataException("Invalid 2D collision mask.");
        return new SceneBox2D(Dimension(w), Dimension(h), mask);
    }

    /// <summary>Rejects strings, non-finite numbers and impractical dimensions.</summary>
    private static double Dimension(object? value)
    {
        double n = value switch
        {
            double d => d, int i => i, long l => l, float f => f,
            JsonElement j when j.ValueKind == JsonValueKind.Number && j.TryGetDouble(out var v) => v,
            _ => double.NaN
        };
        return n is >= 0.1 and <= 20000 ? n : throw new InvalidDataException("Invalid 2D box dimension.");
    }

    /// <summary>Replaces just this component without mutating undo snapshots.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity, SceneBox2D? box)
    {
        var components = entity.Components.Where(c => c.TypeId != TypeId).ToList();
        if (box is { } b) components.Add(new ForgeSceneComponent
        {
            TypeId = TypeId, SchemaVersion = 1,
            Data = new() { ["width"] = Dimension(b.Width), ["height"] = Dimension(b.Height) }
        });
        if (box?.Mask is string mask) components[^1].Data["mask"] = mask;
        var result = entity with { Components = components.ToArray() };
        _ = Read(result);
        return result;
    }

    /// <summary>Accumulates alpha coverage one scanline at a time, keeping holes transparent.</summary>
    internal static unsafe string FromAlpha(Bitmap bitmap, int threshold)
    {
        if (bitmap.Format != PixelFormat.Bgra8888 && bitmap.Format != PixelFormat.Rgba8888)
            throw new InvalidDataException("Unsupported pixel format.");
        int w = bitmap.PixelSize.Width, h = bitmap.PixelSize.Height;
        var row = new byte[checked(w * 4)];
        var mask = new char[Side * Side];
        Array.Fill(mask, '0');
        fixed (byte* ptr = row)
        {
            for (int y = 0; y < h; y++)
            {
                bitmap.CopyPixels(new PixelRect(0, y, w, 1), (IntPtr)ptr, row.Length, row.Length);
                int top = y * Side / h, bottom = Math.Max(top + 1, (y + 1) * Side / h);
                for (int x = 0; x < w; x++)
                {
                    if (bitmap.AlphaFormat != AlphaFormat.Opaque && row[4 * x + 3] < threshold) continue;
                    int left = x * Side / w, right = Math.Max(left + 1, (x + 1) * Side / w);
                    for (int j = top; j < bottom; j++)
                        for (int i = left; i < right; i++) mask[j * Side + i] = '1';
                }
            }
        }
        return new string(mask);
    }

    /// <summary>Merges adjacent solid cells into disjoint oriented rectangles.</summary>
    internal WorldBox[] Parts(ForgeTransform2D t)
    {
        var radians = t.RotationDegrees * Math.PI / 180;
        var u = new Vector(Math.Cos(radians), Math.Sin(radians));
        var v = new Vector(-u.Y, u.X);
        var center = new Vector(t.PositionX, t.PositionY);
        var w = Width * Math.Abs(t.ScaleX);
        var h = Height * Math.Abs(t.ScaleY);
        if (Mask is null) return [new(center, u, v, w / 2, h / 2)];
        var cells = Mask.ToCharArray();
        var result = new List<WorldBox>();
        for (int y = 0; y < Side; y++)
        for (int x = 0; x < Side; x++)
        {
            if (cells[y * Side + x] != '1') continue;
            int right = x + 1, bottom = y + 1;
            while (right < Side && cells[y * Side + right] == '1') right++;
            while (bottom < Side)
            {
                int i = x;
                while (i < right && cells[bottom * Side + i] == '1') i++;
                if (i != right) break;
                bottom++;
            }
            for (int j = y; j < bottom; j++) Array.Fill(cells, '0', j * Side + x, right - x);
            var offset = u * ((x + right - Side) * w / (2 * Side)) + v * ((y + bottom - Side) * h / (2 * Side));
            result.Add(new(center + offset, u, v, (right - x) * w / (2 * Side), (bottom - y) * h / (2 * Side)));
        }
        return result.ToArray();
    }
}

/// <summary>Continuous separating-axis test for translating compound shapes with fixed orientation.</summary>
internal readonly record struct WorldBox(Vector Center, Vector U, Vector V, double HalfX, double HalfY)
{
    /// <summary>Projects a vector onto a unit axis.</summary>
    private static double Dot(Vector a, Vector b) => a.X * b.X + a.Y * b.Y;

    /// <summary>Projects both local half axes onto a separating axis.</summary>
    private double Radius(Vector axis) => Math.Abs(Dot(U, axis)) * HalfX + Math.Abs(Dot(V, axis)) * HalfY;

    /// <summary>Finds the first entry time and contact normal on all four face axes.</summary>
    private bool Sweep(WorldBox wall, Vector offset, Vector velocity, out double enter, out Vector normal)
    {
        var relative = Center + offset - wall.Center;
        var reach = HalfX + HalfY + wall.HalfX + wall.HalfY;
        enter = double.NegativeInfinity;
        normal = default;
        if (Math.Abs(relative.X) > reach + Math.Abs(velocity.X) ||
            Math.Abs(relative.Y) > reach + Math.Abs(velocity.Y)) return false;
        double exit = double.PositiveInfinity;
        for (int i = 0; i < 4; i++)
        {
            var axis = i switch { 0 => U, 1 => V, 2 => wall.U, _ => wall.V };
            var distance = Dot(relative, axis);
            var radius = Radius(axis) + wall.Radius(axis);
            var speed = Dot(velocity, axis);
            if (Math.Abs(speed) < 1e-10)
            {
                if (Math.Abs(distance) >= radius - 1e-8) return false;
                continue;
            }
            var a = (-radius - distance) / speed;
            var b = (radius - distance) / speed;
            if (Math.Min(a, b) > enter) { enter = Math.Min(a, b); normal = axis; }
            exit = Math.Min(exit, Math.Max(a, b));
            if (enter >= exit) return false;
        }
        // Initial overlap may be exited; an exact touch blocks only inward motion.
        return enter >= -1e-8 && enter <= 1 && exit > 0;
    }

    /// <summary>Advances to the closest impact, then slides along its tangent with bounded iterations.</summary>
    internal static Vector Move(WorldBox[] body, WorldBox[] walls, Vector start, Vector velocity)
    {
        var position = start;
        for (int pass = 0; pass < 4 && Dot(velocity, velocity) > 1e-18; pass++)
        {
            double time = 1;
            Vector normal = default;
            foreach (var piece in body)
            foreach (var wall in walls)
                if (piece.Sweep(wall, position, velocity, out var hit, out var axis) && hit < time)
                {
                    time = Math.Max(0, hit);
                    normal = axis;
                }
            position += velocity * time;
            if (time == 1) break;
            velocity = (velocity - normal * Dot(velocity, normal)) * (1 - time);
        }
        return position;
    }
}
