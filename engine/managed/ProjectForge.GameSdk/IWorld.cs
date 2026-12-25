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

    /// <summary>Reads configured scene movement actions from the current input sample; false if no map is available.</summary>
    bool TryGetMovementInput(out MovementInput input);

    /// <summary>
    /// Casts a finite world-space segment against the owning native 2D solver (including paused worlds).
    /// True means the query completed; inspect HasHit to distinguish hit and miss.
    /// False means unavailable or invalid, with a default result. Initial overlaps are excluded.
    /// </summary>
    bool TryRaycast2D(in Raycast2DQuery query, out Raycast2DHit hit) { hit = default; return false; }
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
