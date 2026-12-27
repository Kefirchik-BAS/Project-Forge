using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Editor-local favorite preset IDs and optional numeric defaults, independent of language, project and scene history.</summary>
internal sealed class MechanicFavorites
{
    private const int Version = 1;
    private const int MaxBytes = 16 * 1024;
    private sealed record Document(int Version, string[]? Favorites, SavedDefaults[]? Defaults = null);
    private sealed record SavedDefaults(string Id, double Value, double Extra);
    private readonly Dictionary<string, SavedDefaults> _defaults = new(StringComparer.Ordinal);
    private readonly string? _path;
    private readonly HashSet<string> _ids = new(StringComparer.Ordinal);

    /// <summary>Use an isolated in-memory profile in editor test builds.</summary>
    internal static MechanicFavorites LoadDefault()
    {
#if FORGE_EDITOR_TEST
        return new(null);
#else
        return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ProjectForge", "mechanic-favorites.json"));
#endif
    }

    /// <summary>Read a bounded local profile, ignoring unknown identifiers and incompatible files.</summary>
    internal MechanicFavorites(string? path)
    {
        _path = path;
        if (path is null) return;
        try
        {
            if (!File.Exists(path) || (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return;
            using var stream = File.OpenRead(path);
            if (stream.Length is <= 0 or > MaxBytes) return;
            var bytes = new byte[MaxBytes + 1];
            int count = 0;
            while (count < bytes.Length)
            {
                int read = stream.Read(bytes, count, bytes.Length - count);
                if (read == 0) break;
                count += read;
            }
            if (count > MaxBytes) return;
            var document = JsonSerializer.Deserialize<Document>(bytes.AsSpan(0, count));
            if (document is not { Version: Version, Favorites: not null } ||
                document.Favorites.Length > 512) return;
            foreach (string id in document.Favorites)
                if (Known(id)) _ids.Add(id);
            // Version 1 originally stored only favorites. Absence of defaults remains fully compatible.
            if (document.Defaults is { Length: <= 512 } defaults)
                foreach (var entry in defaults)
                    if (entry is not null && ValidDefaults(entry.Id, entry.Value, entry.Extra))
                        _defaults.TryAdd(entry.Id, entry);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
    }

    /// <summary>Only stable built-in identities are accepted, never translated names or arbitrary paths.</summary>
    private static bool Known(string? id) => MechanicPreset.All.Any(p => p.Id == id);

    internal bool Contains(string id) => _ids.Contains(id);
    internal int Count => _ids.Count;

    /// <summary>Toggle one explicit favorite; invalid identities cannot alter local state.</summary>
    internal bool Toggle(string id)
    {
        if (!Known(id)) return false;
        if (!_ids.Remove(id)) _ids.Add(id);
        return true;
    }

    /// <summary>Validate both fields using the catalog's actual range and cross-field checks.</summary>
    private static bool ValidDefaults(string? id, double value, double extra)
    {
        if (MechanicPreset.All.FirstOrDefault(p => p.Id == id) is not { Primary: not null } preset) return false;
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        return preset.TryValues(value.ToString("R", invariant), extra.ToString("R", invariant),
            out double validated, out double validatedExtra, out _) &&
            value == validated && extra == validatedExtra;
    }

    /// <summary>Retrieve personal defaults only by an exact stable identity, not translated labels.</summary>
    internal bool TryGetDefaults(string id, out double value, out double extra)
    {
        if (_defaults.TryGetValue(id, out var saved))
        { value = saved.Value; extra = saved.Extra; return true; }
        value = extra = 0;
        return false;
    }

    /// <summary>Remember valid current inputs; invalid values cannot overwrite a previously saved default.</summary>
    internal bool RememberDefaults(string id, double value, double extra)
    {
        if (!ValidDefaults(id, value, extra)) return false;
        _defaults[id] = new(id, value, extra);
        return true;
    }

    /// <summary>Forget one personal default while retaining favorites and other preset settings.</summary>
    internal bool ForgetDefaults(string id) => _defaults.Remove(id);

    /// <summary>Atomically persist local settings. I/O failure leaves the in-memory preference intact.</summary>
    internal bool TrySave()
    {
        if (_path is null) return true;
        string? temporary = null;
        try
        {
            var parent = Path.GetDirectoryName(_path);
            if (string.IsNullOrEmpty(parent)) return false;
            Directory.CreateDirectory(parent);
            if (File.Exists(_path) && (File.GetAttributes(_path) & FileAttributes.ReparsePoint) != 0) return false;
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(Version, _ids.Order(StringComparer.Ordinal).ToArray(),
                _defaults.Values.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray()));
            if (bytes.Length > MaxBytes) return false;
            temporary = _path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                stream.Write(bytes);
            File.Move(temporary, _path, true);
            temporary = null;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
        finally
        {
            if (temporary is not null)
                try { File.Delete(temporary); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }
}
