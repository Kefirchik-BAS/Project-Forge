namespace ProjectForge.GameSdk;

/// <summary>Marker for typed component value snapshots.</summary>
public interface IComponent { }

/// <summary>Read-only copy of an ECS 2D transform in authored units.</summary>
/// <param name="X">World position X.</param>
/// <param name="Y">World position Y.</param>
/// <param name="RotationDegrees">Rotation in degrees.</param>
/// <param name="ScaleX">Horizontal scale.</param>
/// <param name="ScaleY">Vertical scale.</param>
public readonly record struct Transform2D(double X, double Y, double RotationDegrees, double ScaleX, double ScaleY) : IComponent;
