namespace ProjectForge.GameSdk;

/// <summary>Stable serialized identity. The empty value does not represent an entity.</summary>
public readonly record struct EntityId(Guid Value);

/// <summary>Runtime-only access to the owning world's lifetime check.</summary>
internal interface IEntityLease
{
    Guid WorldId { get; }
    IWorld World { get; }
    bool IsAlive(EntityId id, uint generation);
    bool TryRead<T>(EntityId id, uint generation, out T value) where T : struct, IComponent;
    bool TryWrite<T>(EntityId id, uint generation, in T value) where T : struct, IComponent;
    bool TryEmitGraphIntEvent(GameBehaviour behaviour,string name,int value);
    bool TryReadSolidContacts(EntityId id, uint generation, Span<Entity> destination, out int requiredCount);
    bool TryReadSensorOverlaps(EntityId id, uint generation, Span<Entity> destination, out int requiredCount);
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

    /// <summary>Runtime-only generation used to distinguish replaced contact partners.</summary>
    internal uint Generation => _generation;

    /// <summary>Identity of the world that created this runtime handle.</summary>
    public Guid WorldId => _lease?.WorldId ?? Guid.Empty;

    /// <summary>Host-created restricted world view for a bound behaviour.</summary>
    internal IWorld GetWorld() => _lease?.World ?? throw new InvalidOperationException("Behaviour is not bound.");

    internal bool TryEmitGraphIntEvent(GameBehaviour behaviour,string name,int value) => _lease?.TryEmitGraphIntEvent(behaviour,name,value)==true;

    /// <summary>False for unbound, stale, disposed, or wrong-thread handles.</summary>
    public bool IsValid => _lease?.IsAlive(Id, _generation) == true;

    /// <summary>Reads a copy of a supported component, or returns false for invalid/missing components.</summary>
    public bool TryGet<T>(out T component) where T : struct, IComponent
    {
        component = default;
        return _lease is not null && _lease.TryRead(Id, _generation, out component);
    }

    /// <summary>
    /// Copies unique solid solver contacts from the latest completed simulation step.
    /// Speculative solver pairs may be separated; sensors are excluded.
    /// False with a positive requiredCount means the destination is too small; false with zero means unavailable.
    /// No elements are written on failure. Handles retain normal world/generation checks.
    /// </summary>
    public bool TryGetSolidContacts(Span<Entity> destination, out int requiredCount)
    {
        requiredCount = 0;
        return _lease is not null && _lease.TryReadSolidContacts(Id, _generation, destination, out requiredCount);
    }

    /// <summary>
    /// Copies the sensor body's unique non-sensor visitors from the latest completed solver step.
    /// False with a positive requiredCount means the destination is too small; false with zero means unavailable.
    /// No elements are written on failure. Non-sensor entities and worlds without a native solver are unavailable.
    /// </summary>
    public bool TryGetSensorOverlaps(Span<Entity> destination, out int requiredCount)
    {
        requiredCount = 0;
        return _lease is not null && _lease.TryReadSensorOverlaps(Id, _generation, destination, out requiredCount);
    }

    /// <summary>Reads a required component; throws if missing, unsupported or the entity is stale.</summary>
    public T Get<T>() where T : struct, IComponent => TryGet<T>(out var value) ? value :
        throw new InvalidOperationException("Entity or component is unavailable.");

    /// <summary>Replaces an existing writable component in the live world. No component is implicitly added.</summary>
    public bool TrySet<T>(in T component) where T : struct, IComponent =>
        _lease?.TryWrite(Id, _generation, in component) == true;

    /// <summary>Replaces a writable component, or throws for stale, invalid, missing or read-only data.</summary>
    public void Set<T>(in T component) where T : struct, IComponent
    {
        if (!TrySet(in component)) throw new InvalidOperationException("Entity or component cannot be written.");
    }
}
