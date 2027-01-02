using System.Text.Json;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ProjectForge.Editor;

/// <summary>Local dimensions, center offset and collision filtering for a compound 2D shape.</summary>
internal readonly record struct SceneBox2D(double Width, double Height, string? Mask = null, double OffsetX = 0, double OffsetY = 0, int Layer = 1, int CollidesWith = 255, bool IsTrigger = false, bool Dynamic = false,
    double Density = 1, double Friction = 0.4, double Bounce = 0, double Gravity = 1, bool FixedRotation = false,
    bool Platformer = false, double JumpSpeed = 6,
    double TravelX = 0, double TravelY = 0, double TravelSeconds = 2, bool OneWay = false, int TriggerAction = 0, int TriggerAmount = 25, Guid? TargetScene = null,
    double LinearDamping = 0, double AngularDamping = 0, double InitialVelocityX = 0, double InitialVelocityY = 0, double InitialAngularVelocity = 0, bool PreserveCheckpointHealth = false)
{
    internal bool HasMotionSettings => LinearDamping != 0 || AngularDamping != 0 || InitialVelocityX != 0 || InitialVelocityY != 0 || InitialAngularVelocity != 0;
    internal bool Moving => TravelX != 0 || TravelY != 0;
    internal const int Side = 32;
    internal const string TypeId = "forge.collider2d.box";

    /// <summary>Accepts authored numbers and their JSON round trip, rejecting malformed shapes.</summary>
    internal static SceneBox2D? Read(ForgeSceneEntity entity)
    {
        var c = entity.Components.FirstOrDefault(x => x.TypeId == TypeId);
        if (c is null) return null;
        if (c.SchemaVersion is not (1 or 2 or 3 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 12 or 13 or 14 or 15 or 16) || c.Data.Count != (c.Data.ContainsKey("mask") ? 3 : 2) + (c.SchemaVersion >= 2 ? 4 : 0) + (c.SchemaVersion is 12 or 14 or 16 ? 2 : c.SchemaVersion is 11 or 13 ? 1 : c.SchemaVersion == 9 ? 3 : c.SchemaVersion == 4 ? 1 : c.SchemaVersion == 15 ? 12 : c.SchemaVersion == 8 ? 7 : c.SchemaVersion == 7 ? 5 : c.SchemaVersion == 6 ? 4 : 0) || !c.Data.TryGetValue("width", out var w) ||
            !c.Data.TryGetValue("height", out var h)) throw new InvalidDataException("Invalid 2D box component.");
        var mask = c.Data.TryGetValue("mask", out var value) ? value switch
        {
            string str => str,
            JsonElement { ValueKind: JsonValueKind.String } json => json.GetString()!,
            _ => throw new InvalidDataException("Invalid 2D collision mask type.")
        } : null;
        if (c.SchemaVersion == 3 && mask?.Length is not (256 or 4096 or 16384))
            throw new InvalidDataException("Invalid extended mask dimensions.");
        if (mask != null && ((c.SchemaVersion < 3 && mask.Length != Side * Side) || (c.SchemaVersion >= 4 && mask.Length is not (256 or 1024 or 4096 or 16384)) || !mask.Contains('1') || mask.AsSpan().IndexOfAnyExcept('0', '1') >= 0))
            throw new InvalidDataException("Invalid 2D collision mask.");
        if (c.SchemaVersion == 1) return new SceneBox2D(Dimension(w), Dimension(h), mask);
        if (!c.Data.TryGetValue("offset_x", out var x) || !c.Data.TryGetValue("offset_y", out var y) ||
            !c.Data.TryGetValue("layer", out var layer) || !c.Data.TryGetValue("collides_with", out var filter))
            throw new InvalidDataException("Missing collision settings.");
        bool trigger = false;
        if (c.SchemaVersion == 4)
        {
            if (!c.Data.TryGetValue("is_trigger", out var raw))
                throw new InvalidDataException("Missing trigger mode.");
            trigger = raw switch
            {
                bool b => b,
                JsonElement { ValueKind: JsonValueKind.True } => true,
                JsonElement { ValueKind: JsonValueKind.False } => false,
                _ => throw new InvalidDataException("Invalid trigger mode.")
            };
        }
        // Strictly decode both in-memory values and reloaded JSON flags.
        bool ReadFlag(string key)
        {
            if (!c.Data.TryGetValue(key, out var flag)) throw new InvalidDataException($"Missing {key}.");
            return flag switch
            {
                bool valueFlag => valueFlag,
                JsonElement { ValueKind: JsonValueKind.True } => true,
                JsonElement { ValueKind: JsonValueKind.False } => false,
                _ => throw new InvalidDataException($"Invalid {key}.")
            };
        }
        // Schema 5 preserves the initial Box2D material defaults.
        double Material(string key, double fallback, double min, double max)
        {
            if (c.SchemaVersion < 6) return fallback;
            if (c.Data.TryGetValue(key, out var rawValue) && Number(rawValue) is var number && number >= min && number <= max)
                return number;
            throw new InvalidDataException($"Invalid physics property: {key}");
        }
        if (c.SchemaVersion is 11 or 12 or 13 or 14 or 16)
        {
            if (!c.Data.TryGetValue("action", out var action)) throw new InvalidDataException("Missing trigger action.");
            int mode = c.SchemaVersion switch { 11 => Integer(action, 1, 3), 12 => Integer(action, 4, 5), 13 or 16 => Integer(action, 6, 6), _ => Integer(action, 7, 7) };
            int amount = c.SchemaVersion == 12
                ? c.Data.TryGetValue("amount", out var points) ? Integer(points, 1, 100) : throw new InvalidDataException("Missing health amount.")
                : 25;
            Guid? target = null;
            if (c.SchemaVersion == 14)
            {
                string? text = c.Data.GetValueOrDefault("target_scene") switch
                {
                    string targetText => targetText,
                    JsonElement { ValueKind: JsonValueKind.String } targetJson => targetJson.GetString(),
                    _ => null
                };
                if (!Guid.TryParseExact(text, "D", out var id) || id == Guid.Empty)
                    throw new InvalidDataException("Invalid target scene identity.");
                target = id;
            }
            return new SceneBox2D(Dimension(w), Dimension(h), mask, Offset(x), Offset(y),
                Integer(layer, 1, 8), Integer(filter, 0, 255), IsTrigger: true, TriggerAction: mode, TriggerAmount: amount, TargetScene: target, PreserveCheckpointHealth: c.SchemaVersion == 16 && ReadFlag("preserve_health"));
        }
        if (c.SchemaVersion == 10)
        {
            if (mask != null) throw new InvalidDataException("One-way platforms require a rectangle.");
            return new SceneBox2D(Dimension(w), Dimension(h), null, Offset(x), Offset(y),
                Integer(layer, 1, 8), Integer(filter, 0, 255), OneWay: true);
        }
        if (c.SchemaVersion == 9)
        {
            double dx = Material("travel_x", 0, -10000, 10000);
            double dy = Material("travel_y", 0, -10000, 10000);
            double seconds = Material("travel_seconds", 2, 0.1, 600);
            if (!ValidRoute(dx, dy, seconds)) throw new InvalidDataException("Invalid platform route.");
            return new SceneBox2D(Dimension(w), Dimension(h), mask, Offset(x), Offset(y),
                Integer(layer, 1, 8), Integer(filter, 0, 255), TravelX: dx, TravelY: dy, TravelSeconds: seconds);
        }
        var result = new SceneBox2D(Dimension(w), Dimension(h), mask, Offset(x), Offset(y),
            Integer(layer, 1, 8), Integer(filter, 0, 255), trigger, c.SchemaVersion >= 5,
            Material("density", 1, 0.01, 1000),
            Material("friction", 0.4, 0, 10),
            Material("bounce", 0, 0, 1),
            Material("gravity", 1, -100, 100), c.SchemaVersion >= 7 && ReadFlag("fixed_rotation"),
            c.SchemaVersion >= 8 && ReadFlag("platformer"),
            c.SchemaVersion >= 8 ? Material("jump_speed", 6, 0.1, 30) : 6,
            LinearDamping: c.SchemaVersion == 15 ? Material("linear_damping", 0, 0, 100) : 0,
            AngularDamping: c.SchemaVersion == 15 ? Material("angular_damping", 0, 0, 100) : 0,
            InitialVelocityX: c.SchemaVersion == 15 ? Material("initial_velocity_x", 0, -10000, 10000) : 0,
            InitialVelocityY: c.SchemaVersion == 15 ? Material("initial_velocity_y", 0, -10000, 10000) : 0,
            InitialAngularVelocity: c.SchemaVersion == 15 ? Material("initial_angular_velocity", 0, -10000, 10000) : 0);
        if (result.FixedRotation && result.InitialAngularVelocity != 0)
            throw new InvalidDataException("A locked body cannot have initial angular velocity.");
        return result;
    }

    /// <summary>Bound travel to 20 metres per second and reject empty paths.</summary>
    internal static bool ValidRoute(double dx, double dy, double seconds) =>
        seconds is >= 0.1 and <= 600 && (dx != 0 || dy != 0) &&
        Math.Sqrt(dx * dx + dy * dy) <= 1000 * seconds;

    /// <summary>Rejects strings, non-finite numbers and impractical dimensions.</summary>
    private static double Number(object? value) => value switch
        {
            double d => d, int i => i, long l => l, float f => f,
            JsonElement j when j.ValueKind == JsonValueKind.Number && j.TryGetDouble(out var v) => v,
            _ => double.NaN
        };

    /// <summary>Validates local dimensions before rendering or allocation.</summary>
    private static double Dimension(object? value) =>
        Number(value) is >= 0.1 and <= 20000 ? Number(value) : throw new InvalidDataException("Invalid 2D box dimension.");

    /// <summary>Bounds local offsets independently of positive collider dimensions.</summary>
    private static double Offset(object? value) =>
        Number(value) is >= -10000 and <= 10000 ? Number(value) : throw new InvalidDataException("Invalid collider offset.");

    /// <summary>Checks an integer layer or bit mask, rejecting fractional values and strings.</summary>
    private static int Integer(object? value, int minimum, int maximum)
    {
        double n = Number(value);
        return n >= minimum && n <= maximum && n == Math.Truncate(n)
            ? (int)n : throw new InvalidDataException("Invalid collision layer or filter.");
    }

    /// <summary>Both shapes must allow the other shape's layer; zero mask permits no collisions.</summary>
    internal bool CanCollide(SceneBox2D other) =>
        (CollidesWith & (1 << (other.Layer - 1))) != 0 &&
        (other.CollidesWith & (1 << (Layer - 1))) != 0;

    /// <summary>Change only collision filtering, preserving the original component schema and other serialized values.</summary>
    internal static ForgeSceneEntity WriteFilter(ForgeSceneEntity entity, int layer, int filter)
    {
        if (layer is < 1 or > 8 || filter is < 0 or > 255) throw new InvalidDataException("Invalid collision filter.");
        var before = Read(entity) ?? throw new InvalidDataException("Missing collision shape.");
        if (before.Layer == layer && before.CollidesWith == filter) return entity;
        var component = entity.Components.Single(c => c.TypeId == TypeId);
        // Version 1 has implicit filtering, so only it needs the regular versioned writer.
        if (component.SchemaVersion == 1) return Write(entity, before with { Layer = layer, CollidesWith = filter });
        var updated = component with { Data = new(component.Data) { ["layer"] = layer, ["collides_with"] = filter } };
        var result = entity with { Components = entity.Components.Select(c => ReferenceEquals(c, component) ? updated : c).ToArray() };
        _ = Read(result);
        return result;
    }

    /// <summary>Replaces just this component without mutating undo snapshots.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity, SceneBox2D? box)
    {
        var components = entity.Components.Where(c => c.TypeId != TypeId).ToList();
        if (box is { } b)
        {
            if(b.IsTrigger&&entity.Components.Any(c=>c.TypeId==SceneTriggerZone2D.TypeId))
                throw new InvalidDataException(EditorLocalization.Get("TriggerZoneConflict"));
            if (b.PreserveCheckpointHealth && (!b.IsTrigger || b.TriggerAction != 6)) throw new InvalidDataException("Preserved health requires a checkpoint.");
            bool variable = b.Mask != null && b.Mask.Length != Side * Side;
            if (b.HasMotionSettings && !b.Dynamic) throw new InvalidDataException("Motion settings require a dynamic body.");
            if (b.Dynamic && b.IsTrigger) throw new InvalidDataException("A dynamic collider cannot be a trigger.");
            if (b.Moving && (b.Dynamic || b.IsTrigger)) throw new InvalidDataException("Invalid moving platform mode.");
            if (b.OneWay && (b.Moving || b.Dynamic || b.IsTrigger || b.Mask != null))
                throw new InvalidDataException("Invalid one-way platform.");
            bool extended = b.OneWay || b.Moving || b.Dynamic || b.IsTrigger || variable || b.OffsetX != 0 || b.OffsetY != 0 || b.Layer != 1 || b.CollidesWith != 255;
            var component = new ForgeSceneComponent
            {
                TypeId = TypeId, SchemaVersion = b.IsTrigger && b.TriggerAction != 0 ? (b.TriggerAction == 7 ? 14 : b.TriggerAction == 6 ? (b.PreserveCheckpointHealth ? 16 : 13) : b.TriggerAction >= 4 ? 12 : 11) : b.OneWay ? 10 : b.Moving ? 9 : b.Dynamic ? (b.HasMotionSettings ? 15 : 8) : b.IsTrigger ? 4 : variable ? 3 : extended ? 2 : 1,
                Data = new() { ["width"] = Dimension(b.Width), ["height"] = Dimension(b.Height) }
            };
            if (b.Mask is string mask) component.Data["mask"] = mask;
            if (extended)
            {
                component.Data["offset_x"] = Offset(b.OffsetX);
                component.Data["offset_y"] = Offset(b.OffsetY);
                component.Data["layer"] = Integer(b.Layer, 1, 8);
                component.Data["collides_with"] = Integer(b.CollidesWith, 0, 255);
            }
            if (b.IsTrigger && b.TriggerAction != 0)
            {
                component.Data["action"] = Integer(b.TriggerAction, 1, 7);
                if (b.TriggerAction is 4 or 5) component.Data["amount"] = Integer(b.TriggerAmount, 1, 100);
                if (b.TriggerAction == 6 && b.PreserveCheckpointHealth) component.Data["preserve_health"] = true;
                if (b.TriggerAction == 7) component.Data["target_scene"] = b.TargetScene?.ToString("D") ?? throw new InvalidDataException("Missing target scene.");
            }
            else if (b.IsTrigger) component.Data["is_trigger"] = true;
            if (b.Moving)
            {
                component.Data["travel_x"] = b.TravelX;
                component.Data["travel_y"] = b.TravelY;
                component.Data["travel_seconds"] = b.TravelSeconds;
            }
            if (b.Dynamic)
            {
                component.Data["density"] = b.Density;
                component.Data["friction"] = b.Friction;
                component.Data["bounce"] = b.Bounce;
                component.Data["gravity"] = b.Gravity;
                component.Data["fixed_rotation"] = b.FixedRotation;
                component.Data["platformer"] = b.Platformer;
                component.Data["jump_speed"] = b.JumpSpeed;
                if (b.HasMotionSettings)
                {
                    component.Data["linear_damping"] = b.LinearDamping;
                    component.Data["angular_damping"] = b.AngularDamping;
                    component.Data["initial_velocity_x"] = b.InitialVelocityX;
                    component.Data["initial_velocity_y"] = b.InitialVelocityY;
                    component.Data["initial_angular_velocity"] = b.InitialAngularVelocity;
                }
            }
            components.Add(component);
        }
        var result = entity with { Components = components.ToArray() };
        _ = Read(result);
        return result;
    }

    /// <summary>Resamples a draft. Downsampling keeps thin solid features using conservative coverage.</summary>
    internal static string ResizeMask(string mask, int size)
    {
        if (size is not (16 or 32 or 64 or 128) || mask.Length is not (256 or 1024 or 4096 or 16384))
            throw new ArgumentOutOfRangeException(nameof(size));
        var old = (int)Math.Sqrt(mask.Length);
        if (old == size) return mask;
        var output = new string('0', size * size).ToCharArray();
        int scale = Math.Max(1, size / old);
        for (int i = 0; i < mask.Length; i++)
        {
            if (mask[i] != '1') continue;
            int x = i % old * size / old, y = i / old * size / old;
            for (int row = y; row < y + scale; row++) Array.Fill(output, '1', row * size + x, scale);
        }
        return new string(output);
    }

    /// <summary>Accumulates alpha coverage one scanline at a time, keeping holes transparent.</summary>
    internal static unsafe string FromAlpha(Bitmap bitmap, int threshold, int size = Side,TileSourceRect? region=null)
    {
        if (size is not (16 or 32 or 64 or 128)) throw new ArgumentOutOfRangeException(nameof(size));
        if (bitmap.Format != PixelFormat.Bgra8888 && bitmap.Format != PixelFormat.Rgba8888)
            throw new InvalidDataException("Unsupported pixel format.");
        if(region is {} crop&&!crop.Fits(bitmap.PixelSize)) throw new InvalidDataException("Sprite source region is invalid.");
        int w=region?.Width??bitmap.PixelSize.Width,h=region?.Height??bitmap.PixelSize.Height;
        int offsetX=region?.X??0,offsetY=region?.Y??0;
        var row = new byte[checked(w * 4)];
        var mask = new char[size * size];
        Array.Fill(mask, '0');
        fixed (byte* ptr = row)
        {
            for (int y = 0; y < h; y++)
            {
                bitmap.CopyPixels(new PixelRect(offsetX, offsetY+y, w, 1), (IntPtr)ptr, row.Length, row.Length);
                int top = y * size / h, bottom = Math.Max(top + 1, (y + 1) * size / h);
                for (int x = 0; x < w; x++)
                {
                    if (bitmap.AlphaFormat != AlphaFormat.Opaque && row[4 * x + 3] < threshold) continue;
                    int left = x * size / w, right = Math.Max(left + 1, (x + 1) * size / w);
                    for (int j = top; j < bottom; j++)
                        for (int i = left; i < right; i++) mask[j * size + i] = '1';
                }
            }
        }
        return new string(mask);
    }

    /// <summary>Build a static collision mask from every distinct animation frame without retaining decoded bitmaps.</summary>
    internal static string FromAnimationAlpha(IEnumerable<string> paths, Func<string, Bitmap?> load,
        int threshold, int size, bool intersection = false)=>
        FromAnimationAlpha(paths.Select(path=>new SpriteFrameReference(path)),load,threshold,size,intersection);

    /// <summary>Scan each distinct source region, decoding a shared atlas only once at a time.</summary>
    internal static string FromAnimationAlpha(IEnumerable<SpriteFrameReference> paths,Func<string,Bitmap?> load,
        int threshold,int size,bool intersection=false)
    {
        if(size is not (16 or 32 or 64 or 128)||threshold is <1 or >255) throw new ArgumentOutOfRangeException(nameof(size));
        var frames=paths.Distinct().Take(SceneAnimationLibrary.MaxTotalFrames+1).ToArray();
        if(frames.Length is <1 or >SceneAnimationLibrary.MaxTotalFrames||
            frames.Any(f=>!SceneSpriteAnimation.IsFramePath(f.Path)||f.Region is {IsValid:false}))
            throw new InvalidDataException("Invalid animation mask frame references.");
        var result = new char[size * size];
        Array.Fill(result, intersection ? '1' : '0');
        const long maxPixels = 64L * 1024 * 1024;
        long pixels = 0;
        foreach(var group in frames.GroupBy(f=>f.Path,StringComparer.Ordinal))
        {
            using var image=load(group.Key)??throw new InvalidDataException($"Animation mask frame unavailable: {group.Key}");
            foreach(var frame in group)
            {
                var dimensions=SceneSpriteRegion.Pixels(image,frame.Region)??throw new InvalidDataException("Invalid animation mask source region.");
                pixels=checked(pixels+(long)dimensions.Width*dimensions.Height);
                if(pixels>maxPixels) throw new InvalidDataException("Animation mask scan exceeds 64 Mi pixels.");
                var mask=FromAlpha(image,threshold,size,frame.Region);
                for(int i=0;i<result.Length;i++)
                    if(intersection?mask[i]=='0':mask[i]=='1') result[i]=mask[i];
            }
        }
        return new string(result);
    }

    /// <summary>Merges adjacent solid cells into disjoint oriented rectangles.</summary>
    internal WorldBox[] Parts(ForgeTransform2D t)
    {
        var radians = t.RotationDegrees * Math.PI / 180;
        var u = new Vector(Math.Cos(radians), Math.Sin(radians));
        var v = new Vector(-u.Y, u.X);
        var center = new Vector(t.PositionX, t.PositionY) + u * (OffsetX * t.ScaleX) + v * (OffsetY * t.ScaleY);
        var w = Width * Math.Abs(t.ScaleX);
        var h = Height * Math.Abs(t.ScaleY);
        if (Mask is null) return [new(center, u, v, w / 2, h / 2)];
        var size = (int)Math.Sqrt(Mask.Length);
        var cells = Mask.ToCharArray();
        var result = new List<WorldBox>();
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            if (cells[y * size + x] != '1') continue;
            int right = x + 1, bottom = y + 1;
            while (right < size && cells[y * size + right] == '1') right++;
            while (bottom < size)
            {
                int i = x;
                while (i < right && cells[bottom * size + i] == '1') i++;
                if (i != right) break;
                bottom++;
            }
            for (int j = y; j < bottom; j++) Array.Fill(cells, '0', j * size + x, right - x);
            var offset = u * ((x + right - size) * w / (2 * size)) + v * ((y + bottom - size) * h / (2 * size));
            result.Add(new(center + offset, u, v, (right - x) * w / (2 * size), (bottom - y) * h / (2 * size)));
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

    /// <summary>Tests positive-area overlap on all four oriented axes; touching alone is not a trigger.</summary>
    internal bool Overlaps(WorldBox other, Vector offset)
    {
        var relative = Center + offset - other.Center;
        for (int i = 0; i < 4; i++)
        {
            var axis = i switch { 0 => U, 1 => V, 2 => other.U, _ => other.V };
            if (Math.Abs(Dot(relative, axis)) >= Radius(axis) + other.Radius(axis) - 1e-8) return false;
        }
        return true;
    }

    /// <summary>Finds the first entry time and contact normal on all four face axes.</summary>
    internal bool Sweep(WorldBox wall, Vector offset, Vector velocity, out double enter, out Vector normal, bool positiveOverlap=false)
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
            // Trigger sweep must use the same positive-area separating axes as Overlaps.
            // Physical contacts still stop at the full contact radius, including exact inward touches.
            var radius = Radius(axis) + wall.Radius(axis) - (positiveOverlap ? 1e-8 : 0);
            var speed = Dot(velocity, axis);
            if (Math.Abs(speed) < 1e-10)
            {
                if (Math.Abs(distance) >= radius - (positiveOverlap ? 0 : 1e-8)) return false;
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
    internal static Vector Move(WorldBox[] body, WorldBox[] walls, Vector start, Vector velocity, CollisionIndex? index = null, Action<Vector, Vector>? onSegment = null)
    {
        var position = start;
        for (int pass = 0; pass < 4 && Dot(velocity, velocity) > 1e-18; pass++)
        {
            double time = 1;
            Vector normal = default;
            foreach (var piece in body)
            {
                if (index != null)
                {
                    index.FindHit(piece, position, velocity, ref time, ref normal);
                    continue;
                }
                foreach (var wall in walls)
                if (piece.Sweep(wall, position, velocity, out var hit, out var axis) && hit < time)
                {
                    time = Math.Max(0, hit);
                    normal = axis;
                }
            }
            var next = position + velocity * time;
            onSegment?.Invoke(position, next);
            position = next;
            if (time == 1) break;
            velocity = (velocity - normal * Dot(velocity, normal)) * (1 - time);
        }
        return position;
    }
}
