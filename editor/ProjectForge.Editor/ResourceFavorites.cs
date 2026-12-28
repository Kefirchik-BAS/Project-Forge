using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Local bookmarks keyed by the exact project-relative identity. No project files are written.</summary>
internal sealed class ResourceFavorites
{
    internal const int Limit = 128;
    private const int MaxBytes = 256 * 1024;
    private readonly string? _file;
    private readonly HashSet<string> _keys = new(StringComparer.Ordinal);

    /// <summary>Keep bookmarks local to one project, independent of the current scene or workspace profile.</summary>
    internal static ResourceFavorites ForProject(Guid projectId)
    {
#if FORGE_EDITOR_TEST
        return new(null);
#else
        return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ProjectForge", "ResourceFavorites", projectId.ToString("N") + ".json"));
#endif
    }

    /// <summary>Read bounded, inert strings only. Stored entries are never used as filesystem paths.</summary>
    internal ResourceFavorites(string? file)
    {
        _file = file;
        if (file is null) return;
        try
        {
            if (!File.Exists(file) || (File.GetAttributes(file) & FileAttributes.ReparsePoint) != 0) return;
            using var input = File.OpenRead(file);
            if (input.Length is <= 0 or > MaxBytes) return;
            var bytes = new byte[(int)input.Length];
            input.ReadExactly(bytes);
            if (JsonSerializer.Deserialize<string[]>(bytes) is not { Length: <= Limit } items) return;
            foreach (var item in items)
                if (item is { Length: > 0 and <= 1024 } && !item.Any(char.IsControl)) _keys.Add(item);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
    }

    /// <summary>Look up the catalog identity, including the UUID for a material.</summary>
    internal bool Contains(ProjectResourceEntry entry) => _keys.Contains(entry.RelativePath);

    /// <summary>Toggle a single bookmark without making hidden or unavailable files navigable.</summary>
    internal bool TryToggle(ProjectResourceEntry entry)
    {
        if (_keys.Remove(entry.RelativePath)) return true;
        return _keys.Count < Limit && entry.RelativePath.Length is > 0 and <= 1024 &&
            !entry.RelativePath.Any(char.IsControl) && _keys.Add(entry.RelativePath);
    }

    /// <summary>Move only an existing local bookmark after an actual resource rename; never write project data.</summary>
    internal bool Rename(string source, string destination)
    {
        if (!_keys.Remove(source)) return true;
        _keys.Add(destination); // No increase in count; both paths came from the validated catalog.
        return TrySave();
    }

    /// <summary>Rewrite through a private temporary file, retaining the session state on a storage failure.</summary>
    internal bool TrySave()
    {
        if (_file is null) return true;
        string? temp = null;
        try
        {
            if (Path.GetDirectoryName(_file) is not { Length: > 0 } dir) return false;
            Directory.CreateDirectory(dir);
            if (File.Exists(_file) && (File.GetAttributes(_file) & FileAttributes.ReparsePoint) != 0) return false;
            var bytes = JsonSerializer.SerializeToUtf8Bytes(_keys.Order(StringComparer.Ordinal).ToArray());
            if (bytes.Length > MaxBytes) return false;
            temp = _file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                stream.Write(bytes);
            File.Move(temp, _file, true);
            temp = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
        finally
        {
            if (temp is not null)
                try { File.Delete(temp); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
