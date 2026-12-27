namespace ProjectForge.Gameplay;

/// <summary>Stable built-in visual silhouettes; not colliders or texture resources.</summary>
public enum ParticleShape { Square = 0, Circle = 1, Diamond = 2 }

/// <summary>Small procedural straight-alpha white masks for GPU sprites, independent from asset libraries.</summary>
public static class ParticleShapeRaster
{
    public const int Resolution = 32;

    /// <summary>Supersamples each pixel at 4×4 points; square, inscribed circle and diamond share the same bounds.</summary>
    public static byte[] CreateRgba(ParticleShape shape)
    {
        if (shape is not (ParticleShape.Square or ParticleShape.Circle or ParticleShape.Diamond))
            throw new ArgumentOutOfRangeException(nameof(shape));
        var pixels = new byte[Resolution * Resolution * 4];
        for (int y = 0; y < Resolution; y++)
        for (int x = 0; x < Resolution; x++)
        {
            int coverage = 0;
            for (int sy = 0; sy < 4; sy++)
            for (int sx = 0; sx < 4; sx++)
            {
                // Integer coordinates with center zero and extent 4*Resolution keep all four quadrants symmetric.
                int dx = 8 * x + 2 * sx + 1 - 4 * Resolution;
                int dy = 8 * y + 2 * sy + 1 - 4 * Resolution;
                int radius = 4 * Resolution;
                if (shape == ParticleShape.Square || (shape == ParticleShape.Circle
                    ? dx * dx + dy * dy <= radius * radius : Math.Abs(dx) + Math.Abs(dy) <= radius)) coverage++;
            }
            int offset = (y * Resolution + x) * 4;
            pixels[offset] = pixels[offset + 1] = pixels[offset + 2] = 255;
            pixels[offset + 3] = (byte)((coverage * 255 + 8) / 16);
        }
        return pixels;
    }
}

/// <summary>Bounded authored settings for a continuous or burst-only world-space 2D visual effect; angles are clockwise from +X.</summary>
public readonly record struct ParticleEmitterSettings(int Rate, int LifetimeTicks, int Speed, int Direction,
    int Spread, int Gravity, int Size, int Rgb, int EndSize = 0, int EndRgb = -1, ParticleShape Shape = ParticleShape.Square)
{
    public static ParticleEmitterSettings Default => new(45, 90, 90, -90, 60, 120, 6, 0xFFD36A);

    /// <summary>Zero size and −1 color keep the start value throughout the lifetime.</summary>
    public int FinalSize => EndSize == 0 ? Size : EndSize;
    public int FinalRgb => EndRgb == -1 ? Rgb : EndRgb;

    /// <summary>Rejects values that could overflow the fixed-size simulation or produce invalid render commands.</summary>
    public bool IsValid => Rate is >= 0 and <= 120 && LifetimeTicks is >= 1 and <= 300 &&
        Speed is >= 0 and <= 1000 && Direction is >= -360 and <= 360 && Spread is >= 0 and <= 360 &&
        Gravity is >= -1000 and <= 1000 && Size is >= 1 and <= 64 && Rgb is >= 0 and <= 0xFFFFFF &&
        EndSize is >= 0 and <= 64 && EndRgb is >= -1 and <= 0xFFFFFF &&
        Shape is ParticleShape.Square or ParticleShape.Circle or ParticleShape.Diamond;
}

/// <summary>Live source pose sampled once at the end of one executed world tick.</summary>
public readonly record struct ParticleOrigin(double X, double Y, double Rotation)
{
    internal bool IsValid => double.IsFinite(X) && double.IsFinite(Y) && double.IsFinite(Rotation) &&
        Math.Abs(X) <= 1_000_000 && Math.Abs(Y) <= 1_000_000;
}

/// <summary>Immutable render-only sample; color is straight-alpha RRGGBBAA, dimensions are world units.</summary>
public readonly record struct ParticleSnapshot(Guid Emitter, double X, double Y, int Size, uint Rgba, ParticleShape Shape = ParticleShape.Square);

/// <summary>Deterministic, bounded 60 Hz simulation. No asset, graphics, native ABI, or filesystem dependency.</summary>
public sealed class ParticleSimulation
{
    public const int EmitterLimit = 32, PerEmitterLimit = 128, ParticleLimit = 512;
    private const double Delta = 1.0 / 60;
    private readonly List<Emitter> _emitters = [];
    public int EmitterCount => _emitters.Count;
    public int Count { get; private set; }

    /// <summary>Registers one validated source using a reproducible UUID seed, preserving registration order.</summary>
    public void Add(Guid id, ParticleEmitterSettings settings)
    {
        if (id == Guid.Empty || !settings.IsValid || _emitters.Count >= EmitterLimit || Contains(id))
            throw new ArgumentException("Invalid, duplicate or excessive particle emitter.");
        uint seed = 2166136261;
        Span<byte> bytes = stackalloc byte[16];
        id.TryWriteBytes(bytes);
        foreach (byte value in bytes) seed = unchecked((seed ^ value) * 16777619);
        _emitters.Add(new Emitter(id, settings, seed == 0 ? 1u : seed));
    }

    /// <summary>Reports whether the authored object is a registered emitter.</summary>
    public bool Contains(Guid id) => _emitters.Any(emitter => emitter.Id == id);

    /// <summary>Queues a bounded one-shot burst for the next executed tick; no remainder carries into later ticks.</summary>
    public bool QueueBurst(Guid id, int count)
    {
        if (count < 0 || count > PerEmitterLimit) throw new ArgumentOutOfRangeException(nameof(count));
        var emitter = _emitters.FirstOrDefault(e => e.Id == id);
        if (emitter is null) return false;
        emitter.PendingBurst = Math.Min(PerEmitterLimit, emitter.PendingBurst + count);
        return true;
    }

    /// <summary>Advances exactly one fixed tick. An unavailable source stops spawning; existing particles expire normally.</summary>
    public void Advance(Func<Guid, ParticleOrigin?> readOrigin)
    {
        // Expire and integrate all existing particles before evaluating this tick's spawn budget.
        foreach (var emitter in _emitters)
        {
            var particles = emitter.Particles;
            var settings = emitter.Settings;
            int write = 0;
            for (int i = 0; i < particles.Count; i++)
            {
                var p = particles[i];
                if (++p.Age >= settings.LifetimeTicks) { Count--; continue; }
                p.Vy += settings.Gravity * Delta;
                p.X += p.Vx * Delta;
                p.Y += p.Vy * Delta;
                particles[write++] = p;
            }
            if (write < particles.Count) particles.RemoveRange(write, particles.Count - write);
        }

        foreach (var emitter in _emitters)
        {
            int burst = emitter.PendingBurst;
            emitter.PendingBurst = 0;
            var origin = readOrigin(emitter.Id);
            if (origin is not { IsValid: true }) { emitter.Units = 0; continue; }
            var settings = emitter.Settings;
            emitter.Units += settings.Rate;
            int attempts = burst + emitter.Units / 60;
            emitter.Units %= 60;
            for (int i = 0; i < attempts; i++)
            {
                // Skipped spawns are never queued; a full budget cannot trigger a later burst.
                if (Count >= ParticleLimit || emitter.Particles.Count >= PerEmitterLimit) break;
                double direction = Math.IEEERemainder(origin.Value.Rotation, 360) + settings.Direction +
                    (emitter.NextUnit() - .5) * settings.Spread;
                double radians = direction * Math.PI / 180;
                emitter.Particles.Add(new Particle(origin.Value.X, origin.Value.Y,
                    Math.Cos(radians) * settings.Speed, Math.Sin(radians) * settings.Speed, 0));
                Count++;
            }
        }
    }

    /// <summary>Returns a stable, bounded copy for either renderer; reading samples cannot advance simulation.</summary>
    public ParticleSnapshot[] Capture()
    {
        var result = new ParticleSnapshot[Count];
        CopySnapshotTo(result);
        return result;
    }

    /// <summary>Copy the same ordered snapshot into caller-owned storage without allocating or advancing simulation.</summary>
    public int CopySnapshotTo(Span<ParticleSnapshot> destination)
    {
        if (destination.Length < Count) throw new ArgumentException("Particle snapshot destination is too small.", nameof(destination));
        int index = 0;
        foreach (var emitter in _emitters)
        foreach (var p in emitter.Particles)
        {
            var settings = emitter.Settings;
            uint alpha = (uint)((settings.LifetimeTicks - p.Age) * 255 / settings.LifetimeTicks);
            // The final visible tick reaches the authored end; a one-tick effect starts at its original values.
            int duration = Math.Max(1, settings.LifetimeTicks - 1);
            int size = Interpolate(settings.Size, settings.FinalSize, p.Age, duration);
            int rgb = InterpolateRgb(settings.Rgb, settings.FinalRgb, p.Age, duration);
            destination[index++] = new ParticleSnapshot(emitter.Id, p.X, p.Y, size, ((uint)rgb << 8) | alpha, settings.Shape);
        }
        return index;
    }

    /// <summary>Deterministic integer-channel interpolation, rounded to the nearest value (half upward).</summary>
    private static int Interpolate(int from, int to, int age, int duration) =>
        (from * (duration - age) + to * age + duration / 2) / duration;

    /// <summary>Interpolates channels independently, without cross-channel bit carries.</summary>
    private static int InterpolateRgb(int from, int to, int age, int duration) =>
        Interpolate((from >> 16) & 255, (to >> 16) & 255, age, duration) << 16 |
        Interpolate((from >> 8) & 255, (to >> 8) & 255, age, duration) << 8 |
        Interpolate(from & 255, to & 255, age, duration);

    private struct Particle(double x, double y, double vx, double vy, int age)
    {
        internal double X = x, Y = y, Vx = vx, Vy = vy;
        internal int Age = age;
    }

    private sealed class Emitter(Guid id, ParticleEmitterSettings settings, uint seed)
    {
        internal Guid Id { get; } = id;
        internal ParticleEmitterSettings Settings { get; } = settings;
        internal List<Particle> Particles { get; } = new(PerEmitterLimit);
        internal int Units;
        internal int PendingBurst;
        private uint _state = seed;

        /// <summary>Cross-platform xorshift32 sample in [0,1); independent from unrelated systems.</summary>
        internal double NextUnit()
        {
            _state ^= _state << 13;
            _state ^= _state >> 17;
            _state ^= _state << 5;
            return _state / 4294967296.0;
        }
    }
}
