using System.Numerics;

namespace ProjectForge.GameSdk;

/// <summary>Persistent authoring identity of a 3D object in the current scene, not a 2D entity or native handle.</summary>
public readonly record struct Scene3DObjectId(Guid Value);

/// <summary>Which native 3D body motions participate in a spatial query.</summary>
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

/// <summary>Finite sphere in world metres; optional ignored 3D body UUID in the current scene.</summary>
public readonly record struct SphereOverlap3DQuery(Vector3 Center, float Radius,
    Raycast3DMask Mask = Raycast3DMask.All, Scene3DObjectId? Ignore = null)
{
    /// <summary>Matches ABI 1.20 limits and rejects nonfinite coordinates and radius.</summary>
    public bool IsValid => Math.Abs(Center.X)<=1000 && Math.Abs(Center.Y)<=1000 && Math.Abs(Center.Z)<=1000 &&
        Radius is >=.025f and <=100f && Mask is Raycast3DMask.Static or Raycast3DMask.Dynamic or Raycast3DMask.All &&
        (Ignore is not { } ignored || ignored.Value!=Guid.Empty);
}

/// <summary>Cast the current physical collider downward, excluding itself. Distance is in world metres;
/// MinNormalY rejects walls and slopes steeper than the selected upward-normal threshold.</summary>
public readonly record struct GroundProbe3DQuery(Scene3DObjectId Source,float Distance=.1f,
    float MinNormalY=.5f,Raycast3DMask Mask=Raycast3DMask.All)
{
    /// <summary>Match the bounded ABI 1.25 contract.</summary>
    public bool IsValid => Source.Value!=Guid.Empty && Distance is >=.005f and <=2f &&
        MinNormalY is >=.05f and <=1f && Mask is Raycast3DMask.Static or Raycast3DMask.Dynamic or Raycast3DMask.All;
}

/// <summary>Closest qualifying support, with actual counterpart point and upward-facing unit normal.
/// A completed miss returns default.</summary>
public readonly record struct GroundProbe3DHit(bool HasHit,Scene3DObjectId Object,float Fraction,
    Vector3 Point,Vector3 Normal)
{
    /// <summary>Validate the immutable result against its original query.</summary>
    public bool IsValidFor(in GroundProbe3DQuery query) => !HasHit ? this==default :
        Object.Value!=Guid.Empty && Object!=query.Source && Fraction is >=0 and <=1 &&
        float.IsFinite(Point.X)&&float.IsFinite(Point.Y)&&float.IsFinite(Point.Z)&&
        Normal.Y>=query.MinNormalY&&Normal.LengthSquared() is >=.98f and <=1.02f;
}
