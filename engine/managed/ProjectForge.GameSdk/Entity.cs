namespace ProjectForge.GameSdk;

/// <summary>Stable serialized identity. The empty value does not represent an entity.</summary>
public readonly record struct EntityId(Guid Value);

/// <summary>Runtime-only access to the owning world's lifetime check.</summary>
internal interface IEntityLease
{
    Guid WorldId { get; }
    bool IsAlive(EntityId id, uint generation);
}

/// <summary>Generation-checked runtime identity; does not own entity storage or native memory.</summary>
public readonly struct Entity
{
    private readonly IEntityLease? _lease;
    private readonly uint _generation;

    internal Entity(IEntityLease lease, EntityId id, uint generation)
    {
        _lease = lease;
        Id = id;
        _generation = generation;
    }

    /// <summary>Persistent identity for serialization, even if the runtime handle becomes stale.</summary>
    public EntityId Id { get; }

    /// <summary>Identity of the world that created this runtime handle.</summary>
    public Guid WorldId => _lease?.WorldId ?? Guid.Empty;

    /// <summary>False for unbound, stale, disposed, or wrong-thread handles.</summary>
    public bool IsValid => _lease?.IsAlive(Id, _generation) == true;
}
