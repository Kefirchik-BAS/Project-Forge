namespace ProjectForge.GameSdk;

/// <summary>Runtime-only, world-local distance joint identity. No native handle or serialized ID is exposed.</summary>
public readonly struct DistanceJoint2DHandle
{
    private readonly IWorld? _world;
    internal Guid Token { get; }

    internal DistanceJoint2DHandle(IWorld world, Guid token) { _world = world; Token = token; }

    /// <summary>Identity of the original runtime world, retained after teardown.</summary>
    public Guid WorldId => _world?.Id ?? Guid.Empty;

    /// <summary>Checks the live solver constraint on its owning simulation thread.</summary>
    public bool IsValid => _world?.TryReadDistanceJoint2D(this, out _) == true;

    /// <summary>Rejects even a different world view claiming the same identity.</summary>
    internal bool BelongsTo(IWorld world) => Token != Guid.Empty && ReferenceEquals(_world, world);
}

/// <summary>Distance joint in world units; local anchors rotate with their bodies, but are not scaled.
/// One active distance joint per owner. The owner and target must be distinct live bodies; at least one dynamic.</summary>
public readonly record struct DistanceJoint2DDescription(Entity Owner, Entity Target, double Length,
    double AnchorX = 0, double AnchorY = 0, double TargetAnchorX = 0, double TargetAnchorY = 0,
    bool Spring = false, double Hertz = 4, double Damping = .7, bool CollideConnected = false)
{
    /// <summary>Bounds match the current runtime's 50 world units/metre. World ownership is checked separately.</summary>
    public bool IsValid => Length is >= 1 and <= 50000 &&
        AnchorX is >= -50000 and <= 50000 && AnchorY is >= -50000 and <= 50000 &&
        TargetAnchorX is >= -50000 and <= 50000 && TargetAnchorY is >= -50000 and <= 50000 &&
        Hertz is >= 0 and <= 30 && (!Spring || Hertz >= .1) && Damping is >= 0 and <= 1;
}
