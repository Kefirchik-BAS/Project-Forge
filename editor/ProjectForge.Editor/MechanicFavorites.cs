using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Editor-local favorite preset IDs, independent of language, project and scene history.</summary>
internal sealed class MechanicFavorites
{
    private const int Version = 1;
    private const int MaxBytes = 16 * 1024;
    private sealed record Document(int Version, string[]? Favorites);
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
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(Version, _ids.Order(StringComparer.Ordinal).ToArray()));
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
