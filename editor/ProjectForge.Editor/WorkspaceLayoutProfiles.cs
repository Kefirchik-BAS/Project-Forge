using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Local pane sizes, placement, visibility and grid options; Left and Right retain the historical hierarchy/inspector widths, even when swapped.</summary>
internal sealed record PanelSizes(double Left = 235, double Right = 270, double Bottom = 175, int Step = 16,
    bool Snap = false, bool Visible = true, bool Hierarchy = true, bool Inspector = true, bool Output = true,
    bool SwapSides = false, bool OutputAcrossWidth = false, bool ResourceTab = false, double ResourceHeight = 228)
{
    /// <summary>Limit actual dock sizes without overwriting preferred sizes. Zero bounds precede the first arrange.</summary>
    internal (double Tree, double Inspector, double Bottom) DockLimits(double width, double height)
    {
        // Reserve 360 logical pixels for the scene, plus both six-pixel splitters.
        // Share the remaining space above the two minimum widths.
        double extra = Hierarchy && Inspector && double.IsFinite(width) && width > 0
            ? Math.Clamp(Math.Floor(width) - 360 - 12 - 220 - 255, 0, 255) : 255;
        double treeExtra = Math.Floor(extra * 130 / 255);
        double maximum = ResourceTab ? 335 : 310;
        double bottom = double.IsFinite(height) && height > 0
            ? Math.Clamp(Math.Floor(height) - 250 - 6, ResourceTab ? 195 : 85, maximum) : maximum;
        return (220 + treeExtra, 255 + extra - treeExtra, bottom);
    }

    /// <summary>Keep the scene usable even if a preference was saved with an old or invalid size.</summary>
    internal PanelSizes Normalized() => this with
    {
        Left = double.IsFinite(Left) ? Math.Clamp(Left, 220, 350) : 235,
        Right = double.IsFinite(Right) ? Math.Clamp(Right, 255, 380) : 270,
        Bottom = double.IsFinite(Bottom) ? Math.Clamp(Bottom, 85, 310) : 175,
        ResourceHeight = double.IsFinite(ResourceHeight) ? Math.Clamp(ResourceHeight, 195, 335) : 228,
        Step = Step is 4 or 8 or 16 or 32 or 64 ? Step : 16
    };
}

internal sealed record WorkspaceLayoutProfile(string Name, PanelSizes Layout)
{
    public override string ToString() => Name;
}

/// <summary>Named snapshots saved separately from the active layout, with bounded local storage.</summary>
internal sealed class WorkspaceLayoutProfiles
{
    internal const int Limit = 16;
    private const int MaxBytes = 32 * 1024;
    private readonly string? _path;
    private readonly List<WorkspaceLayoutProfile> _items = new();
    private sealed record Document(int Version, WorkspaceLayoutProfile[] Profiles);

    internal IReadOnlyList<WorkspaceLayoutProfile> Items => _items.AsReadOnly();

    /// <summary>Production uses the user profile; editor smoke tests use isolated memory.</summary>
    internal static WorkspaceLayoutProfiles LoadDefault()
    {
#if FORGE_EDITOR_TEST
        return new(null);
#else
        return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ProjectForge", "workspace-layouts.json"));
#endif
    }

    /// <summary>Load only the supported format and bounded names; invalid entries are ignored.</summary>
    internal WorkspaceLayoutProfiles(string? path)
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
            if (document is not { Version: 1, Profiles: not null } || document.Profiles.Length > Limit) return;
            foreach (var item in document.Profiles)
                if (item?.Layout is { } layout) TryAdd(item.Name, layout);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
    }

    /// <summary>Normalize display names without treating them as filenames; disallow duplicate names.</summary>
    internal static string? ValidName(string? name)
    {
        var trimmed = name?.Trim();
        return trimmed is { Length: > 0 and <= 48 } && !trimmed.Any(char.IsControl) ? trimmed : null;
    }

    private int IndexOf(string name) => _items.FindIndex(item => StringComparer.OrdinalIgnoreCase.Equals(item.Name, name));

    /// <summary>Create a new independent snapshot; never overwrite an existing profile implicitly.</summary>
    internal bool TryAdd(string? name, PanelSizes layout)
    {
        if (ValidName(name) is not { } valid || _items.Count >= Limit || IndexOf(valid) >= 0) return false;
        _items.Add(new(valid, layout.Normalized()));
        return true;
    }

    /// <summary>Replace only the selected snapshot, preserving its name.</summary>
    internal bool TryUpdate(string name, PanelSizes layout)
    {
        int i = IndexOf(name);
        if (i < 0) return false;
        _items[i] = _items[i] with { Layout = layout.Normalized() };
        return true;
    }

    /// <summary>Remove only a selected local preference; the active layout remains unchanged.</summary>
    internal bool TryRemove(string name)
    {
        int i = IndexOf(name);
        if (i < 0) return false;
        _items.RemoveAt(i);
        return true;
    }

    /// <summary>Write a complete atomic replacement; keep current session preferences on failure.</summary>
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
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(1, _items.ToArray()));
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
