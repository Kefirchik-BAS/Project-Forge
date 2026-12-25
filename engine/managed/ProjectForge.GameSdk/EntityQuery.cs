namespace ProjectForge.GameSdk;

/// <summary>Shared lifetime for a query and its copied, stack-bound enumerators.</summary>
internal sealed class EntityQueryState(Entity[] entities)
{
    internal Entity[]? Entities { get; private set; } = entities;

    /// <summary>Invalidates all enumerators and releases the snapshot, including copied queries.</summary>
    internal void Dispose() => Entities = null;
}

/// <summary>Stack-bound snapshot of entities that had a component at query creation.</summary>
public readonly ref struct EntityQuery<T> where T : struct, IComponent
{
    private readonly EntityQueryState? _state;
    internal EntityQuery(Entity[] entities) => _state = new(entities);

    /// <summary>Enumerates live handles in the host's stable order; newly added entities are not included.</summary>
    public EntityQueryEnumerator GetEnumerator() => new(_state);

    /// <summary>Releases the snapshot and invalidates all enumerators.</summary>
    public void Dispose() => _state?.Dispose();
}

/// <summary>Stack-bound snapshot of entities containing both requested component types.</summary>
public readonly ref struct EntityQuery<T1, T2>
    where T1 : struct, IComponent where T2 : struct, IComponent
{
    private readonly EntityQueryState? _state;
    internal EntityQuery(Entity[] entities) => _state = new(entities);

    /// <summary>Enumerates live handles in the host's stable order.</summary>
    public EntityQueryEnumerator GetEnumerator() => new(_state);

    /// <summary>Releases the snapshot and invalidates all enumerators.</summary>
    public void Dispose() => _state?.Dispose();
}

/// <summary>Stack-bound cursor over an owning world's query snapshot.</summary>
public ref struct EntityQueryEnumerator
{
    private readonly EntityQueryState? _state;
    private int _index;
    private Entity _current;

    internal EntityQueryEnumerator(EntityQueryState? state)
    {
        _state = state;
        _index = 0;
    }

    /// <summary>Advances to the next valid handle, skipping entities whose generations have expired.</summary>
    public bool MoveNext()
    {
        _current = default;
        if (_state?.Entities is not { } entities) return false;
        while (_index < entities.Length)
        {
            var entity = entities[_index++];
            if (!entity.IsValid) continue;
            _current = entity;
            return true;
        }
        return false;
    }

    /// <summary>Current live handle; throws before first item, after exhaustion or after disposal.</summary>
    public Entity Current => _state?.Entities is not null && _current.IsValid
        ? _current : throw new InvalidOperationException("Query cursor is not positioned on a live entity.");
}
