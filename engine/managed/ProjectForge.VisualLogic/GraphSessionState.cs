namespace ProjectForge.VisualLogic;

/// <summary>Bounded, in-memory Int32 values of one play session. Owned by the serial game host, never shared across independent games.</summary>
public sealed class GraphSessionState
{
    public const int MaxKeys = 256;
    public const int MaxKeyLength = 48;
    private Dictionary<string, int> _values = new(StringComparer.Ordinal);

    /// <summary>Validates literal case-sensitive names; no expressions, paths or executable text.</summary>
    public static bool IsValidKey(string? key) => key is { Length: > 0 and <= MaxKeyLength } &&
        key.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.');

    /// <summary>Returns the current committed value; an unset key starts at zero.</summary>
    public int Read(string key)
    {
        if (!IsValidKey(key)) throw new ArgumentException("Invalid session key.", nameof(key));
        return _values.GetValueOrDefault(key);
    }

    /// <summary>Read a valid literal key in the serial game host; unset keys return zero, invalid keys fail.</summary>
    public bool TryRead(string? key, out int value)
    {
        value = 0;
        if (!IsValidKey(key)) return false;
        value = _values.GetValueOrDefault(key!);
        return true;
    }

    /// <summary>Publish one value from a trusted host callback between graph events, without bypassing the session budget.</summary>
    public bool TryWrite(string? key, int value)
    {
        if (!IsValidKey(key) || !_values.ContainsKey(key!) && _values.Count >= MaxKeys) return false;
        _values[key!] = value;
        return true;
    }

    /// <summary>Number of committed named values in this session.</summary>
    public int Count => _values.Count;

    /// <summary>Returns a sorted detached copy for a read-only debugger.</summary>
    public KeyValuePair<string, int>[] Inspect() => _values.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToArray();

    /// <summary>Reconstructs a validated, detached session snapshot for a persisted checkpoint.</summary>
    public static GraphSessionState FromValues(IEnumerable<KeyValuePair<string, int>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var result = new GraphSessionState();
        foreach (var pair in values)
        {
            if (result.Count >= MaxKeys || !IsValidKey(pair.Key) || !result._values.TryAdd(pair.Key, pair.Value))
                throw new InvalidDataException("Invalid session snapshot.");
        }
        return result;
    }

    /// <summary>Creates an isolated snapshot suitable for restoring a checkpoint.</summary>
    public GraphSessionState Clone() => new() { _values = Snapshot() };

    /// <summary>Returns an independent transaction snapshot in the serial game thread.</summary>
    internal Dictionary<string, int> Snapshot() => new(_values, StringComparer.Ordinal);

    /// <summary>Publishes a validated transaction after the complete graph event succeeds.</summary>
    internal void Commit(Dictionary<string, int> values) => _values = values;
}
