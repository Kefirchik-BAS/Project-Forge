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
