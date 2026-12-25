using System.Numerics;

namespace ProjectForge.GameSdk;

/// <summary>Persistent authoring identity of a 3D object in the current scene, not a 2D entity or native handle.</summary>
public readonly record struct Scene3DObjectId(Guid Value);

/// <summary>Which native 3D body motions participate in a segment query.</summary>
[Flags]
public enum Raycast3DMask : uint
{
    /// <summary>Include fixed static colliders.</summary>
    Static = 1,
    /// <summary>Include moving dynamic colliders.</summary>
    Dynamic = 2,
    /// <summary>Include both supported kinds.</summary>
    All = Static | Dynamic
}

/// <summary>Finite segment in world metres. Ignore is an optional authored 3D collider UUID in the current scene.</summary>
public readonly record struct Raycast3DQuery(Vector3 Start, Vector3 End,
    Raycast3DMask Mask = Raycast3DMask.All, Scene3DObjectId? Ignore = null)
{
    /// <summary>Matches the native Jolt spatial-query bounds; no infinite rays or zero-length segments.</summary>
    public bool IsValid => Bounded(Start) && Bounded(End) && Vector3.DistanceSquared(Start, End) >= 1e-8f &&
        Mask is Raycast3DMask.Static or Raycast3DMask.Dynamic or Raycast3DMask.All &&
        (Ignore is not { } ignored || ignored.Value != Guid.Empty);

    /// <summary>Check finite coordinates against the public native bound.</summary>
    private static bool Bounded(Vector3 point) =>
        Math.Abs(point.X) <= 1000 && Math.Abs(point.Y) <= 1000 && Math.Abs(point.Z) <= 1000;
}

/// <summary>Immutable nearest live 3D collider intersection. A completed miss returns default.
/// A start-inside hit has Fraction = 0 and zero normal; other hits have a unit surface normal.
/// Object is a scene-local authored ID, not a mutable or generation-checked ECS handle.</summary>
public readonly record struct Raycast3DHit(bool HasHit, Scene3DObjectId Object, float Fraction,
    Vector3 Point, Vector3 Normal);
