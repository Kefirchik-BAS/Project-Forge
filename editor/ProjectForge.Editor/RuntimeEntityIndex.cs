namespace ProjectForge.Editor;

/// <summary>
/// One world's fixed 2D entity identity index. It does not own native handles,
/// components, generations or painter order; the owning runtime controls lifetime.
/// </summary>
internal sealed class RuntimeEntityIndex
{
    private readonly Dictionary<Guid, ulong> _handles = new();
    private readonly Dictionary<ulong, Guid> _ids = new();

    /// <summary>Register one enabled native-backed entity; duplicates or invalid handles cannot replace existing entries.</summary>
    internal void Add(Guid id, ulong handle)
    {
        if (id == Guid.Empty || handle == 0)
            throw new ArgumentException("Invalid runtime entity identity or native handle.");
        if (_handles.ContainsKey(id) || _ids.ContainsKey(handle))
            throw new InvalidOperationException("Duplicate runtime entity identity or native handle.");
        _handles.Add(id, handle);
        _ids.Add(handle, id);
    }

    /// <summary>Resolve a scene UUID, returning zero for an absent entity.</summary>
    internal bool TryGetHandle(Guid id, out ulong handle) => _handles.TryGetValue(id, out handle);

    /// <summary>Resolve a native handle within this world, returning Guid.Empty when absent.</summary>
    internal bool TryGetId(ulong handle, out Guid id) => _ids.TryGetValue(handle, out id);

    /// <summary>Preserves the zero sentinel used by existing optional graph and joint callers.</summary>
    internal ulong HandleOrDefault(Guid id) => _handles.GetValueOrDefault(id);

    /// <summary>Preserves the empty UUID sentinel used by animation event dispatch.</summary>
    internal Guid IdOrDefault(ulong handle) => _ids.GetValueOrDefault(handle);

    /// <summary>Required native-backed identity for initialization paths that already validated both endpoints.</summary>
    internal ulong RequiredHandle(Guid id) => _handles[id];

    /// <summary>Called after script destruction callbacks: no stale identity survives world disposal.</summary>
    internal void Clear()
    {
        _handles.Clear();
        _ids.Clear();
    }
}
