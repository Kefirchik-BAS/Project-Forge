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


/// <summary>Moves a non-physical NPC back and forth along the authored horizontal axis.</summary>
public sealed class PatrolDecoration : GameBehaviour
{
    private readonly double _speed, _distance;
    private double _origin, _phase;

    /// <summary>Configure speed and patrol distance in world units.</summary>
    public PatrolDecoration(double speed, double distance)
    {
        if (!double.IsFinite(speed) || speed is < 1 or > 1000 || !double.IsFinite(distance) || distance is < 1 or > 500)
            throw new ArgumentOutOfRangeException(nameof(speed));
        _speed = speed; _distance = distance;
    }

    /// <summary>Remember the authored position as the start of the patrol.</summary>
    protected override void OnStart() => _origin = Entity.Get<Transform2D>().X;

    /// <summary>Advance a bounded triangular wave at constant speed.</summary>
    protected override void OnFixedUpdate(float seconds)
    {
        _phase = (_phase + _speed * seconds) % (2 * _distance);
        double offset = _phase <= _distance ? _phase : 2 * _distance - _phase;
        var pose = Entity.Get<Transform2D>();
        Entity.Set(pose with { X = Math.Clamp(_origin + offset, -10000, 10000) });
    }
}

/// <summary>Moves a non-physical NPC toward the player inside a configurable detection radius.</summary>
public sealed class ChaseDecoration : GameBehaviour
{
    private readonly EntityId _target;
    private readonly double _speed, _radius;

    /// <summary>Configure the target, speed and detection radius.</summary>
    public ChaseDecoration(EntityId target, double speed, double radius)
    {
        if (target.Value == Guid.Empty || !double.IsFinite(speed) || speed is < 1 or > 1000 ||
            !double.IsFinite(radius) || radius is < 1 or > 500) throw new ArgumentOutOfRangeException(nameof(speed));
        _target = target; _speed = speed; _radius = radius;
    }

    /// <summary>Approach the live target without overshooting; stop outside the detection radius.</summary>
    protected override void OnFixedUpdate(float seconds)
    {
        if (_target == Entity.Id || !World.TryGetEntity(_target, out var target) || !target.TryGet(out Transform2D destination)) return;
        var pose = Entity.Get<Transform2D>();
        double dx = destination.X - pose.X, dy = destination.Y - pose.Y;
        double distance = Math.Sqrt(dx * dx + dy * dy);
        if (distance <= 0.001 || distance > _radius) return;
        double step = Math.Min(distance, _speed * seconds) / distance;
        Entity.Set(pose with { X = Math.Clamp(pose.X + dx * step, -10000, 10000), Y = Math.Clamp(pose.Y + dy * step, -10000, 10000) });
    }
}

/// <summary>Trusted example of bidirectional Visual Logic/C# communication through one play session.</summary>
public sealed class SessionRotateDecoration : GameBehaviour, IGraphIntSignalReceiver
{
    private readonly string _speedKey, _angleKey;
    private int? _lastEffectiveSpeed;

    /// <summary>Accept two distinct bounded keys; the input is degrees/second, the output is a rounded live angle.</summary>
    public SessionRotateDecoration(string speedKey, string angleKey)
    {
        if (!ValidKey(speedKey) || !ValidKey(angleKey) || string.Equals(speedKey, angleKey, StringComparison.Ordinal))
            throw new ArgumentException("Expected two distinct session keys.");
        _speedKey = speedKey;
        _angleKey = angleKey;
    }

    private static bool ValidKey(string? key) => key is { Length: > 0 and <= 48 } &&
        key.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.');

    /// <summary>Publish the starting angle without changing the authored transform.</summary>
    protected override void OnCreate()
    {
        if (Entity.TryGet<Transform2D>(out var pose)) Publish(pose.RotationDegrees);
    }

    /// <summary>Sample graph commands once per fixed tick, clamp speed, and report only the resulting live angle.</summary>
    protected override void OnFixedUpdate(float seconds)
    {
        if (!World.TryReadSessionInt(_speedKey, out int requested) ||
            !Entity.TryGet<Transform2D>(out var pose)) return;
        int speed = Math.Clamp(requested, -720, 720);
        if (speed != 0)
        {
            double angle = Math.IEEERemainder(Math.IEEERemainder(pose.RotationDegrees, 360) + speed * seconds, 360);
            if (!Entity.TrySet(pose with { RotationDegrees = angle }) || !Entity.TryGet(out pose)) return;
        }
        Publish(pose.RotationDegrees);
        if(_lastEffectiveSpeed!=speed)
        {
            _lastEffectiveSpeed=speed;
            TryEmitGraphIntEvent(GraphIntEndpointCatalog.RotationSpeedChanged,speed);
        }
    }

    /// <summary>Explicit C# integer commands: set normalized angle or write a clamped speed for the next fixed sample.</summary>
    public bool ReceiveGraphIntSignal(string signal,int value)
    {
        if(signal==GraphIntEndpointCatalog.RotationSetSpeed)return World.TryWriteSessionInt(_speedKey,Math.Clamp(value,-720,720));
        if(signal!=GraphIntEndpointCatalog.RotationSetAngle||!Entity.TryGet<Transform2D>(out var pose))return false;
        if(!Entity.TrySet(pose with {RotationDegrees=Math.IEEERemainder((double)value,360)})||!Entity.TryGet(out pose))return false;
        Publish(pose.RotationDegrees);
        TryEmitGraphIntEvent(GraphIntEndpointCatalog.RotationAngleSet,(int)Math.Round(Math.IEEERemainder(pose.RotationDegrees,360),MidpointRounding.AwayFromZero));
        return true;
    }

    /// <summary>Use the actual native pose and preserve a bounded Int32 representation; no fabricated result on failure.</summary>
    private void Publish(double rotation)
    {
        int angle = (int)Math.Round(Math.IEEERemainder(rotation, 360), MidpointRounding.AwayFromZero);
        World.TryWriteSessionInt(_angleKey, angle);
    }
}
