using System.Numerics;

namespace ProjectForge.GameSdk;

/// <summary>Persistent Jolt solver contact state and transitions from the latest completed fixed tick.</summary>
public enum Physics3DContactSet
{
    /// <summary>Confirmed partners, including pairs retained while both participants sleep.</summary>
    Active = 0,
    /// <summary>Partners newly confirmed during the last completed tick.</summary>
    Began = 1,
    /// <summary>Live partners separated during the last completed tick.</summary>
    Ended = 2
}

/// <summary>Motion type of an attached native 3D collider.</summary>
public enum PhysicsBody3DMotion
{
    /// <summary>A fixed collider; physics commands cannot move it.</summary>
    Static = 1,
    /// <summary>A dynamic body whose motion is owned by the solver.</summary>
    Dynamic = 3
}

/// <summary>Immutable copy of an authoritative 3D solver body. Position and linear velocity are in
/// world metres and metres/second (Y up), orientation is XYZW, angular velocity is world radians/second.
/// The identity is scene-local, not a 2D entity or native handle.</summary>
public readonly record struct PhysicsBody3DState(Scene3DObjectId Object, PhysicsBody3DMotion Motion,
    Vector3 Position, Quaternion Orientation, Vector3 Velocity, Vector3 AngularVelocity)
{
    /// <summary>Rejects malformed host samples, including invalid quaternions and moving static bodies.</summary>
    public bool IsValid => Object.Value != Guid.Empty &&
        Motion is PhysicsBody3DMotion.Static or PhysicsBody3DMotion.Dynamic &&
        Finite(Position) && Finite(Velocity) && Finite(AngularVelocity) &&
        float.IsFinite(Orientation.LengthSquared()) && Math.Abs(Orientation.LengthSquared()-1)<=.001f &&
        (Motion!=PhysicsBody3DMotion.Static || Velocity==Vector3.Zero&&AngularVelocity==Vector3.Zero);

    /// <summary>True only for a finite XYZ vector.</summary>
    private static bool Finite(Vector3 vector)=>float.IsFinite(vector.X)&&float.IsFinite(vector.Y)&&float.IsFinite(vector.Z);
}
