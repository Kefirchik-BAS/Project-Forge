using System.Numerics;

namespace ProjectForge.GameSdk;

/// <summary>Opaque runtime-only identity; only its original world view can read or release it.</summary>
public readonly struct DistanceJoint3DHandle
{
    private readonly IWorld? _world;
    internal Guid Token { get; }
    internal DistanceJoint3DHandle(IWorld world,Guid token){_world=world;Token=token;}
    /// <summary>Owning runtime world ID, retained even after the joint is released.</summary>
    public Guid WorldId=>_world?.Id??Guid.Empty;
    /// <summary>Live on the original simulation thread; invalid after scene replacement or teardown.</summary>
    public bool IsValid=>_world?.TryReadDistanceJoint3D(this,out _)==true;
    internal bool BelongsTo(IWorld world)=>Token!=Guid.Empty&&ReferenceEquals(_world,world);
}

/// <summary>Metres, local centre-of-mass anchors (rotated, not visually scaled). Zero Hz and damping is rigid.</summary>
public readonly record struct DistanceJoint3DDescription(Scene3DObjectId First,Scene3DObjectId Second,float RestLength,
    Vector3 AnchorFirst=default,Vector3 AnchorSecond=default,float Hertz=0,float DampingRatio=0)
{
    /// <summary>Numerical domain only; the host separately verifies live distinct solid endpoints and motion.</summary>
    public bool IsValid=>First.Value!=Guid.Empty&&Second.Value!=Guid.Empty&&First!=Second&&RestLength is >=.025f and <=200&&
        InRange(AnchorFirst)&&InRange(AnchorSecond)&&((Hertz==0&&DampingRatio==0)||(Hertz is >=.1f and <=30&&DampingRatio is >=0 and <=1));
    private static bool InRange(Vector3 v)=>MathF.Abs(v.X)<=100&&MathF.Abs(v.Y)<=100&&MathF.Abs(v.Z)<=100;
}

/// <summary>Actual solver anchors and length; no native handles or saved-scene mutation.</summary>
public readonly record struct DistanceJoint3DState(Scene3DObjectId First,Scene3DObjectId Second,Vector3 WorldAnchorFirst,
    Vector3 WorldAnchorSecond,float RestLength,float CurrentLength,float Hertz,float DampingRatio)
{
    /// <summary>Validate the complete sample before returning it to a behaviour.</summary>
    public bool IsValid=>new DistanceJoint3DDescription(First,Second,RestLength,Hertz:Hertz,DampingRatio:DampingRatio).IsValid&&
        Finite(WorldAnchorFirst)&&Finite(WorldAnchorSecond)&&float.IsFinite(CurrentLength)&&CurrentLength>=0&&
        MathF.Abs(Vector3.Distance(WorldAnchorFirst,WorldAnchorSecond)-CurrentLength)<=.01f;
    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);
}
