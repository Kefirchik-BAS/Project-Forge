namespace ProjectForge.GameSdk;

/// <summary>Restricted view of the current runtime world, not a native pointer or second ECS.</summary>
public interface IWorld
{
    /// <summary>Identity of the runtime world. A new play session receives a new identity.</summary>
    Guid Id { get; }

    /// <summary>Resolves a persistent UUID to the current live generation, or returns false.</summary>
    bool TryGetEntity(EntityId id, out Entity entity);
}

/// <summary>Read-only snapshot of the current native Sprite2D asset reference (including the current animation frame).</summary>
/// <param name="AssetPath">Validated project-relative sprite path; no file content or absolute path.</param>
public readonly record struct Sprite2D(string AssetPath) : IComponent;
