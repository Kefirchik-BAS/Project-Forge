namespace ProjectForge.GameSdk;

/// <summary>Motion type of a body participating in the native 2D physics solver.</summary>
public enum PhysicsMotion2D
{
    /// <summary>Immovable collision body.</summary>
    Static,
    /// <summary>Body moved by the host rather than solver forces.</summary>
    Kinematic,
    /// <summary>Body moved by forces and solver contacts.</summary>
    Dynamic
}

/// <summary>Read-only snapshot of a live solver body; no native handles or mutable physics state.</summary>
/// <param name="Motion">Static, kinematic or dynamic body.</param>
/// <param name="VelocityX">Horizontal velocity in metres per second.</param>
/// <param name="VelocityY">Vertical velocity in metres per second; down is positive.</param>
/// <param name="AngularVelocity">Angular velocity in radians per second.</param>
/// <param name="Mass">Mass in kilograms; non-dynamic bodies have zero mass.</param>
public readonly record struct PhysicsBody2D(PhysicsMotion2D Motion, float VelocityX, float VelocityY, float AngularVelocity, float Mass) : IComponent
{
    /// <summary>Magnitude of linear velocity in metres per second.</summary>
    public double Speed => Math.Sqrt((double)VelocityX * VelocityX + (double)VelocityY * VelocityY);
}
