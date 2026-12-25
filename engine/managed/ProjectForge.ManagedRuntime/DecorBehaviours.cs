using ProjectForge.GameSdk;

namespace ProjectForge.ManagedRuntime;

/// <summary>Trusted engine-provided decoration scripts, not assembly or source-code loading.</summary>
public sealed class RotateDecoration : GameBehaviour
{
    private readonly double _degreesPerSecond;

    /// <summary>Creates a clockwise or counterclockwise rotation at a bounded speed.</summary>
    public RotateDecoration(double degreesPerSecond)
    {
        if (!double.IsFinite(degreesPerSecond) || Math.Abs(degreesPerSecond) > 720)
            throw new ArgumentOutOfRangeException(nameof(degreesPerSecond));
        _degreesPerSecond = degreesPerSecond;
    }

    /// <summary>Updates the live transform once per simulation tick without accumulating huge angles.</summary>
    protected override void OnFixedUpdate(float seconds)
    {
        var pose = Entity.Get<Transform2D>();
        Entity.Set(pose with { RotationDegrees = Math.IEEERemainder(Math.IEEERemainder(pose.RotationDegrees, 360) + _degreesPerSecond * seconds, 360) });
    }
}

/// <summary>Trusted vertical oscillation around the authored start position, using simulation time.</summary>
public sealed class BobDecoration : GameBehaviour
{
    private readonly double _frequency, _amplitude;
    private double _originY, _phase;

    /// <summary>Creates a bounded oscillation in cycles per second and world units.</summary>
    public BobDecoration(double frequency, double amplitude)
    {
        if (!double.IsFinite(frequency) || frequency is < .1 or > 5)
            throw new ArgumentOutOfRangeException(nameof(frequency));
        if (!double.IsFinite(amplitude) || amplitude is < 1 or > 500)
            throw new ArgumentOutOfRangeException(nameof(amplitude));
        _frequency = frequency;
        _amplitude = amplitude;
    }

    /// <summary>Records the live pose once; restarting the world starts a new oscillation.</summary>
    protected override void OnStart() => _originY = Entity.Get<Transform2D>().Y;

    /// <summary>Advances a bounded phase and replaces only Y, preserving other transform fields.</summary>
    protected override void OnFixedUpdate(float seconds)
    {
        _phase = (_phase + seconds * _frequency) % 1;
        var pose = Entity.Get<Transform2D>();
        Entity.Set(pose with { Y = Math.Clamp(_originY + _amplitude * Math.Sin(_phase * Math.Tau), -10000, 10000) });
    }
}

/// <summary>Trusted decorative orbit around the currently controlled scene object; no collider or targeting logic.</summary>
public sealed class OrbitDecoration : GameBehaviour
{
    private readonly EntityId _center;
    private readonly double _degreesPerSecond, _radius;
    private double _phase;

    /// <summary>Creates a bounded orbit around a stable scene-local identity.</summary>
    public OrbitDecoration(EntityId center, double degreesPerSecond, double radius)
    {
        if (center.Value == Guid.Empty) throw new ArgumentException("Expected an orbit center.", nameof(center));
        if (!double.IsFinite(degreesPerSecond) || Math.Abs(degreesPerSecond) > 720)
            throw new ArgumentOutOfRangeException(nameof(degreesPerSecond));
        if (!double.IsFinite(radius) || radius is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(radius));
        _center = center;
        _degreesPerSecond = degreesPerSecond;
        _radius = radius;
    }

    /// <summary>Use the authored direction from the center to avoid an arbitrary initial angle.</summary>
    protected override void OnStart()
    {
        if (ReadCenter(out var center))
        {
            var pose = Entity.Get<Transform2D>();
            _phase = Math.Atan2(pose.Y - center.Y, pose.X - center.X);
        }
    }

    /// <summary>Orbit the live center after its motion tick, preserving rotation/scale and clamping world bounds.</summary>
    protected override void OnFixedUpdate(float seconds)
    {
        if (!ReadCenter(out var center)) return;
        _phase = Math.IEEERemainder(_phase + _degreesPerSecond * (Math.PI / 180) * seconds, Math.Tau);
        var pose = Entity.Get<Transform2D>();
        Entity.Set(pose with
        {
            X = Math.Clamp(center.X + _radius * Math.Cos(_phase), -10000, 10000),
            Y = Math.Clamp(center.Y + _radius * Math.Sin(_phase), -10000, 10000)
        });
    }

    /// <summary>Missing or self-referencing centers leave the decoration still, without a stale handle.</summary>
    private bool ReadCenter(out Transform2D pose)
    {
        pose = default;
        return _center != Entity.Id && World.TryGetEntity(_center, out var center) && center.TryGet(out pose);
    }
}


/// <summary>Trusted additional decorative object that moves using the same configured directional actions.</summary>
public sealed class MoveDecoration : GameBehaviour
{
    private readonly double _speed;

    /// <summary>Creates a non-physical movement behaviour at 1–1000 world units per second.</summary>
    public MoveDecoration(double speed)
    {
        if (!double.IsFinite(speed) || speed is < 1 or > 1000)
            throw new ArgumentOutOfRangeException(nameof(speed));
        _speed = speed;
    }

    /// <summary>Applies normalized held input to its own permitted native transform; no collision or raw keyboard access.</summary>
    protected override void OnFixedUpdate(float seconds)
    {
        if (!World.TryGetMovementInput(out var input)) return;
        int x = input.X, y = input.Y;
        if (x == 0 && y == 0) return;
        var pose = Entity.Get<Transform2D>();
        double step = _speed * seconds / Math.Sqrt(x * x + y * y);
        Entity.Set(pose with
        {
            X = Math.Clamp(pose.X + x * step, -10000, 10000),
            Y = Math.Clamp(pose.Y + y * step, -10000, 10000)
        });
    }
}
