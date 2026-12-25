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
