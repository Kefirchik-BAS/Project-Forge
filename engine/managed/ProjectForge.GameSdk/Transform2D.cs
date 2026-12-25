namespace ProjectForge.GameSdk;

/// <summary>Marker for typed component value snapshots.</summary>
public interface IComponent { }

/// <summary>Value copy of an ECS 2D transform in authored units; modifying it alone never mutates the ECS.</summary>
/// <param name="X">World position X.</param>
/// <param name="Y">World position Y.</param>
/// <param name="RotationDegrees">Rotation in degrees.</param>
/// <param name="ScaleX">Horizontal scale.</param>
/// <param name="ScaleY">Vertical scale.</param>
public readonly record struct Transform2D(double X, double Y, double RotationDegrees, double ScaleX, double ScaleY) : IComponent
{
    /// <summary>Matches the current Native Core bounds and rejects non-finite fields.</summary>
    public bool IsValid => double.IsFinite(X) && Math.Abs(X) <= 10000 &&
        double.IsFinite(Y) && Math.Abs(Y) <= 10000 && double.IsFinite(RotationDegrees) &&
        double.IsFinite(ScaleX) && ScaleX is > 0 and <= 10 && double.IsFinite(ScaleY) && ScaleY is > 0 and <= 10;
}
