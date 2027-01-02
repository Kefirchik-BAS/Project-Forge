namespace ProjectForge.GameSdk;

/// <summary>Restricted view of the current runtime world, not a native pointer or second ECS.</summary>
public interface IWorld
{
    /// <summary>Identity of the runtime world. A new play session receives a new identity.</summary>
    Guid Id { get; }

    /// <summary>Resolves a persistent UUID to the current live generation, or returns false.</summary>
    bool TryGetEntity(EntityId id, out Entity entity);

    /// <summary>Creates a disposable, bounded snapshot of live entities with a supported component.</summary>
    EntityQuery<T> Query<T>() where T : struct, IComponent;

    /// <summary>Creates a snapshot of live entities that have both supported components.</summary>
    EntityQuery<T1, T2> Query<T1, T2>() where T1 : struct, IComponent where T2 : struct, IComponent;

    /// <summary>Read an Int32 shared with visual logic and HUD for this play session. A valid unset key returns zero.
    /// False means the host is unavailable, the world is stale or the key is invalid; value is zero on failure.</summary>
    bool TryReadSessionInt(string key, out int value) { value = 0; return false; }

    /// <summary>Set one shared Int32 on the owning simulation thread, visible to subsequent graph events and HUD.
    /// At most 64 case-sensitive keys of up to 48 letters, digits, underscores, hyphens or dots are allowed.
    /// Returns false without mutation on invalid key, full capacity or unavailable world; never edits a source graph.</summary>
    bool TryWriteSessionInt(string key, int value) => false;

    /// <summary>Reads configured scene movement actions from the current input sample; false if no map is available.</summary>
    bool TryGetMovementInput(out MovementInput input);

    /// <summary>Find a shortest four-neighbour route on the authored TileMap's solid-cell mask. True includes a completed miss.
    /// False with a Found status and RequiredCount greater than the span length means retry with more space; other failures
    /// return default info. No failure writes the destination. Independent of physics filters and dynamic entities.</summary>
    bool TryFindTilePath2D(in TileNavigationQuery2D query, Span<TileNavigationCell> destination, out TileNavigationInfo info)
    { info=default; return false; }

    /// <summary>Find a point route with both solid TileMap cells and conservative static object collider
    /// bounds blocked. Dynamic bodies, moving/one-way platforms, and the controlled player are excluded.
    /// No route is written if the host does not support this query.</summary>
    bool TryFindStaticPath2D(in TileNavigationQuery2D query,Span<TileNavigationCell> destination,out TileNavigationInfo info)
    {info=default;return false;}

    /// <summary>
    /// Casts a finite world-space segment against the owning native 2D solver (including paused worlds).
    /// True means the query completed; inspect HasHit to distinguish hit and miss.
    /// False means unavailable or invalid, with a default result. Initial overlaps are excluded.
    /// </summary>
    bool TryRaycast2D(in Raycast2DQuery query, out Raycast2DHit hit) { hit = default; return false; }

    /// <summary>
    /// Casts a finite segment against the current scene's live 3D solver. True means completed (including a miss).
    /// False means unsupported, unavailable or invalid; hit is default on failure.
    /// The returned authored ID belongs to this scene's 3D namespace, not to the 2D ECS.
    /// </summary>
    bool TryRaycast3D(in Raycast3DQuery query, out Raycast3DHit hit) { hit = default; return false; }

    /// <summary>Read the current collider's nearest downward support on ABI 1.25+.
    /// True includes a completed miss; false is unsupported or invalid. No simulation step is taken.</summary>
    bool TryProbeGround3D(in GroundProbe3DQuery query,out GroundProbe3DHit hit) {hit=default;return false;}

    /// <summary>Reads all live 3D colliders overlapping the sphere (including sleeping bodies).
    /// True means complete, including an empty result. False with requiredCount greater than the span length
    /// means retry with more space; other failures keep count zero. No failure writes the destination.
    /// Returned IDs are authored scene-local 3D identities, not native handles or 2D entity leases.</summary>
    bool TryOverlapSphere3D(in SphereOverlap3DQuery query, Span<Scene3DObjectId> destination, out int requiredCount)
    { requiredCount=0; return false; }

    /// <summary>Read live 3D counterparts recorded in the last completed Jolt solve (ABI 1.21+).
    /// Inactive pairs may be absent; not persistent collision state. Empty success includes before the first step.
    /// False with requiredCount greater than destination.Length indicates insufficient capacity; other failures
    /// leave count zero. No failure writes the destination. Returned UUIDs are scene-local 3D objects.</summary>
    bool TryGetLastStepContacts3D(Scene3DObjectId objectId,Span<Scene3DObjectId> destination,out int requiredCount)
    { requiredCount=0; return false; }

    /// <summary>Read a persistent Jolt contact set on ABI 1.26+. Active survives sleeping pairs;
    /// Began and Ended are non-consuming transitions from the latest completed fixed tick.
    /// Empty before the first tick. Structural removal purges dead partners without emitting stale events.
    /// Insufficient capacity returns false and the required count; other failures return false/count zero.
    /// No failure writes the destination. Not a geometric overlap query.</summary>
    bool TryGetContacts3D(Scene3DObjectId objectId,Physics3DContactSet set,Span<Scene3DObjectId> destination,out int requiredCount)
    { requiredCount=0; return false; }

    /// <summary>Read non-solid trigger pairs on ABI 1.28+ for either attached participant.
    /// Active survives sleep; Began/Ended are non-consuming completed-tick transitions.
    /// Insufficient capacity returns false and the required count; other failures false/count zero.
    /// No failure writes the destination. Ordinary solid contacts remain separate.</summary>
    bool TryGetSensorContacts3D(Scene3DObjectId objectId,Physics3DContactSet set,Span<Scene3DObjectId> destination,out int requiredCount)
    { requiredCount=0; return false; }

    /// <summary>Create a temporary 3D solver distance constraint (ABI 1.29+), without changing the saved scene.</summary>
    bool TryCreateDistanceJoint3D(in DistanceJoint3DDescription description,out DistanceJoint3DHandle joint)
    {joint=default;return false;}
    /// <summary>Read one exact runtime constraint, including while paused. Failure returns default.</summary>
    bool TryReadDistanceJoint3D(DistanceJoint3DHandle joint,out DistanceJoint3DState state)
    {state=default;return false;}
    /// <summary>Release one live constraint on the owning simulation thread; both bodies are retained.</summary>
    bool TryDestroyDistanceJoint3D(DistanceJoint3DHandle joint)=>false;

    /// <summary>Read the current solver body's real pose and velocities, including while paused.
    /// Returns false/default for a disabled, unknown, nonphysical or unavailable object.</summary>
    bool TryGetPhysicsBody3D(Scene3DObjectId objectId, out PhysicsBody3DState state) { state=default; return false; }

    /// <summary>Replace a live dynamic 3D body's world linear velocity (m/s, Y up), each axis ±100.</summary>
    bool TrySetPhysicsVelocity3D(Scene3DObjectId objectId, System.Numerics.Vector3 velocity)=>false;
    /// <summary>Apply a world center-of-mass linear impulse (N·s), each axis ±10000.</summary>
    bool TryApplyPhysicsImpulse3D(Scene3DObjectId objectId, System.Numerics.Vector3 impulse)=>false;
    /// <summary>Replace world angular velocity (rad/s), each axis ±25. No source scene change.</summary>
    bool TrySetPhysicsAngularVelocity3D(Scene3DObjectId objectId, System.Numerics.Vector3 velocity)=>false;
    /// <summary>Apply a world angular impulse (kg·m²/s), each axis ±10000.</summary>
    bool TryApplyPhysicsAngularImpulse3D(Scene3DObjectId objectId, System.Numerics.Vector3 impulse)=>false;

    /// <summary>
    /// Reads unique entities intersecting the oriented rectangle in the current native solver.
    /// True means a complete snapshot was copied (possibly empty). False with requiredCount greater
    /// than destination.Length means retry with a larger buffer; other failures leave count zero.
    /// No failure changes destination. Initial overlaps and containment count.
    /// </summary>
    bool TryOverlapArea2D(in OverlapArea2DQuery query, Span<Entity> destination, out int requiredCount)
    { requiredCount = 0; return false; }
    /// <summary>Reads an authored live distance joint owned by an entity in this world, including paused worlds.
    /// Returns false with a default sample for no joint, disabled endpoint, unsupported solver or stale entity.</summary>
    bool TryGetDistanceJoint2D(Entity owner, out DistanceJoint2DState state) { state = default; return false; }

    /// <summary>Creates a temporary distance joint without changing the saved scene. Does not replace an existing joint.</summary>
    bool TryCreateDistanceJoint2D(in DistanceJoint2DDescription description, out DistanceJoint2DHandle joint)
    { joint = default; return false; }

    /// <summary>Reads a particular live joint; stale, foreign and unsupported handles return false/default.</summary>
    bool TryReadDistanceJoint2D(DistanceJoint2DHandle joint, out DistanceJoint2DState state)
    { state = default; return false; }

    /// <summary>Destroys this exact runtime joint, including an authored joint in the running scene only.</summary>
    bool TryDestroyDistanceJoint2D(DistanceJoint2DHandle joint) => false;

    /// <summary>Sets the linear velocity of a live uncontrolled dynamic body, in metres/second (Y down).</summary>
    bool TrySetPhysicsVelocity2D(Entity entity, float x, float y) => false;

    /// <summary>Applies a center-of-mass impulse to a live uncontrolled dynamic body, in newton-seconds (Y down).</summary>
    bool TryApplyPhysicsImpulse2D(Entity entity, float x, float y) => false;

    /// <summary>Sets angular velocity (rad/s, positive clockwise in scene coordinates) on a free-rotating dynamic body.</summary>
    bool TrySetPhysicsAngularVelocity2D(Entity entity, float radiansPerSecond) => false;

    /// <summary>Applies an angular impulse (kg·m²/s) without changing the linear velocity of a free-rotating dynamic body.</summary>
    bool TryApplyPhysicsAngularImpulse2D(Entity entity, float impulse) => false;

}

/// <summary>Read-only snapshot of the current native Sprite2D asset reference (including the current animation frame).</summary>
/// <param name="AssetPath">Validated project-relative sprite path; no file content or absolute path.</param>
public readonly record struct Sprite2D(string AssetPath) : IComponent;


/// <summary>Immutable world-local held actions; opposing directions cancel. No global or raw physical key access.</summary>
public readonly record struct MovementInput(bool Up, bool Left, bool Down, bool Right)
{
    /// <summary>Horizontal intent in world coordinates, −1 to 1.</summary>
    public int X => (Right ? 1 : 0) - (Left ? 1 : 0);

    /// <summary>Vertical intent in world coordinates, −1 to 1 (down is positive).</summary>
    public int Y => (Down ? 1 : 0) - (Up ? 1 : 0);
}

/// <summary>Finite segment in world units; Layer 1–8 and Mask bits 0–7 must agree with the target shape.
/// Sensors are opt-in. Ignore is an optional live Entity in this exact world.</summary>
public readonly record struct Raycast2DQuery(double StartX, double StartY, double EndX, double EndY,
    int Layer = 1, int Mask = 255, bool IncludeSensors = false, Entity Ignore = default)
{
    /// <summary>Basic validation before reaching the solver; the solver validates its own SI bounds.</summary>
    public bool IsValid => double.IsFinite(StartX) && double.IsFinite(StartY) &&
        double.IsFinite(EndX) && double.IsFinite(EndY) && (StartX != EndX || StartY != EndY) &&
        Layer is >= 1 and <= 8 && Mask is >= 0 and <= 255;
}

/// <summary>Read-only nearest intersection. Entity is generation-checked; coordinates are world units,
/// normal is outward and unit-length, and Fraction is in (0, 1]. A successful miss is default.</summary>
public readonly record struct Raycast2DHit(bool HasHit, Entity Entity, double X, double Y,
    float NormalX, float NormalY, float Fraction);


/// <summary>Oriented rectangle center and half extents in world units, angle in radians.
/// Layer 1–8 and mask bits 0–7 are reciprocal; sensors are opt-in. Ignore is a live local entity.</summary>
public readonly record struct OverlapArea2DQuery(double CenterX, double CenterY, double HalfExtentX,
    double HalfExtentY, double AngleRadians = 0, int Layer = 1, int Mask = 255,
    bool IncludeSensors = false, Entity Ignore = default)
{
    /// <summary>Basic geometry/filter validation; native SI limits are enforced by the solver.</summary>
    public bool IsValid => double.IsFinite(CenterX) && double.IsFinite(CenterY) &&
        double.IsFinite(HalfExtentX) && HalfExtentX > 0 && double.IsFinite(HalfExtentY) && HalfExtentY > 0 &&
        double.IsFinite(AngleRadians) && Math.Abs(AngleRadians) <= 100 &&
        Layer is >= 1 and <= 8 && Mask is >= 0 and <= 255;
}


/// <summary>Read-only native distance constraint snapshot; all distances are world units.
/// Owner and target are live, world-local generation-checked entities.</summary>
public readonly record struct DistanceJoint2DState(Entity Owner, Entity Target, double RestLength,
    double CurrentLength, bool Spring, bool CollideConnected)
{
    /// <summary>Opaque runtime identity; may become invalid after a break, scene transition or world teardown.</summary>
    public DistanceJoint2DHandle Handle { get; init; }
}
