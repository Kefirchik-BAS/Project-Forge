using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Stable identity for the local inspector layout, independent of copied names or paths.</summary>
internal readonly record struct InspectorObjectKey(Guid Project, Guid Scene, Guid Entity)
{
    internal bool Valid => Project != Guid.Empty && Scene != Guid.Empty && Entity != Guid.Empty;
}

/// <summary>Explicitly revealed optional cards and favorite sections; never changes components or project files. UI-thread owned.</summary>
internal sealed class InspectorWorkspacePreferences
{
    internal const int MaxObjects = 2048;
    private const int MaxBytes = 1024 * 1024;
    private const int Version = 1;
    private static readonly HashSet<string> OptionalCards = new(StringComparer.Ordinal)
    {
        "HeadingSpriteAssets", "SpritePresentationHeading", "DecorHeading", "PlayerHeading",
        "CameraHeading", "ColliderHeader", "TriggerZoneHeading", "LightHeading", "ParticleHeading", "HeadingAnimation"
    };
    // Stable identifiers, independent of language and project; only tagged inspector sections are allowed.
    internal static IReadOnlyList<string> FavoriteSections { get; } = Array.AsReadOnly(new[]
    {
        "HeadingObject", "SpritePresentationHeading", "DecorHeading", "PlayerHeading", "CameraHeading",
        "ColliderHeader", "TriggerZoneHeading", "HeadingTransform", "HeadingSpriteAssets", "LightHeading",
        "ParticleHeading", "HeadingAnimation"
    });
    private readonly HashSet<string> _favorites = new(StringComparer.Ordinal);
    private sealed record Entry(InspectorObjectKey Object, string[] Cards);
    private sealed record Document(int Version, Entry[] Objects, string[]? Favorites = null);
    private readonly string? _path;
    private readonly Dictionary<InspectorObjectKey, HashSet<string>> _cards = new();
    private readonly LinkedList<InspectorObjectKey> _recent = new();

    /// <summary>Test hosts use an isolated in-memory layout; production uses the local editor profile.</summary>
    internal static InspectorWorkspacePreferences LoadDefault()
    {
#if FORGE_EDITOR_TEST
        return new(null);
#else
        return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ProjectForge", "inspector-workspace.json"));
#endif
    }

    /// <summary>Read a bounded local preference document; missing, incompatible or damaged files use defaults.</summary>
    internal InspectorWorkspacePreferences(string? path)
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
            if (document is not { Version: Version, Objects: not null } || document.Objects.Length > MaxObjects) return;
            // Existing version-1 profiles have no Favorites property. Invalid favorite data does not erase reveals.
            if (document.Favorites is { } favorites && favorites.Length <= FavoriteSections.Count)
                foreach (var card in favorites)
                    if (FavoriteSections.Contains(card, StringComparer.Ordinal)) _favorites.Add(card);
            foreach (var entry in document.Objects)
            {
                if (entry is null || !entry.Object.Valid || entry.Cards is null ||
                    entry.Cards.Length > OptionalCards.Count || entry.Cards.Any(card => card is null || !OptionalCards.Contains(card)) ||
                    entry.Cards.Length == 0 || _cards.ContainsKey(entry.Object)) continue;
                _cards.Add(entry.Object, entry.Cards.ToHashSet(StringComparer.Ordinal));
                _recent.AddLast(entry.Object);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
    }

    /// <summary>Read the local favorite set independently of object identity.</summary>
    internal bool IsFavorite(string section) => _favorites.Contains(section);

    /// <summary>Replace favorites with an explicit bounded selection, ignoring no-op or unsupported changes.</summary>
    internal bool SetFavorites(IEnumerable<string> sections)
    {
        var desired = sections.Take(FavoriteSections.Count + 1).ToArray();
        if (desired.Length > FavoriteSections.Count || desired.Any(key => !FavoriteSections.Contains(key, StringComparer.Ordinal)))
            return false;
        if (_favorites.SetEquals(desired)) return false;
        _favorites.Clear();
        _favorites.UnionWith(desired);
        return true;
    }

    /// <summary>Whether this particular optional card was explicitly revealed for the object.</summary>
    internal bool IsRevealed(InspectorObjectKey key, string card) =>
        _cards.TryGetValue(key, out var cards) && cards.Contains(card);

    /// <summary>Whether the object has any explicit overrides; selection alone creates no entry.</summary>
    internal bool HasOverrides(InspectorObjectKey key) => _cards.ContainsKey(key);

    /// <summary>Reveal a known optional card. Evict the least recently edited override at the object limit.</summary>
    internal bool Reveal(InspectorObjectKey key, string card)
    {
        if (!key.Valid || !OptionalCards.Contains(card)) return false;
        if (!_cards.TryGetValue(key, out var cards))
        {
            if (_cards.Count >= MaxObjects && _recent.First is { } oldest)
            {
                _cards.Remove(oldest.Value);
                _recent.RemoveFirst();
            }
            _cards.Add(key, cards = new(StringComparer.Ordinal));
        }
        if (!cards.Add(card)) return false;
        _recent.Remove(key);
        _recent.AddLast(key);
        return true;
    }

    /// <summary>Forget explicit reveals without touching configured components, other objects or project history.</summary>
    internal bool Reset(InspectorObjectKey key)
    {
        if (!_cards.Remove(key)) return false;
        _recent.Remove(key);
        return true;
    }

    /// <summary>Atomically persist the local profile; on I/O failure keep the current in-memory layout.</summary>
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
            var entries = _recent.Select(key => new Entry(key, _cards[key].Order(StringComparer.Ordinal).ToArray())).ToArray();
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(Version, entries, FavoriteSections.Where(IsFavorite).ToArray()));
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
