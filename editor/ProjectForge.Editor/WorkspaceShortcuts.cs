using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Editor navigation and tool bindings, independent of game input and authored project data.</summary>
internal sealed record WorkspaceShortcutBindings(string Palette = "Ctrl+Shift+P", string FocusScene = "F11",
    string FitScene = "F", string FocusSelection = "Shift+F",
    string PreviousSelection = "Alt+Left", string NextSelection = "Alt+Right",
    string ResourceDock = "Ctrl+Space", string LocateResource = "Ctrl+Alt+R",
    string Mechanics = "", string Logic = "", string Script = "", string Hud = "", string Materials = "")
{
    /// <summary>Only keys without conflicts with fixed file, editing and runtime commands are offered.</summary>
    internal static IReadOnlyList<string> Choices { get; } = Array.AsReadOnly(
        new[] { "", "F", "Shift+F", "F1", "F2", "F3", "F4", "F11", "F12", "Alt+Left", "Alt+Right", "Ctrl+Space", "Ctrl+Alt+R" }
            .Concat("ABCDEFGHIJKLMNOPQRSTUVWXYZ".Where(c => !"NOSVZ".Contains(c)).Select(c => "Ctrl+Shift+" + c))
            .ToArray());

    /// <summary>Validate the complete map atomically; an empty chord disables only its command.</summary>
    internal bool IsValid()
    {
        string[] values = [Palette, FocusScene, FitScene, FocusSelection, PreviousSelection, NextSelection,
            ResourceDock, LocateResource, Mechanics, Logic, Script, Hud, Materials];
        return values.All(v => v is not null && Choices.Contains(v, StringComparer.Ordinal)) &&
            values.Where(v => v.Length > 0).Distinct(StringComparer.Ordinal).Count() ==
            values.Count(v => v.Length > 0);
    }
}

/// <summary>Bounded, versioned local shortcut preferences with an all-or-nothing conflict policy.</summary>
internal sealed class WorkspaceShortcuts
{
    private const int MaxBytes = 4096;
    private readonly string? _path;
    private sealed record Document(int Version, WorkspaceShortcutBindings Bindings);
    internal WorkspaceShortcutBindings Bindings { get; private set; } = new();

    /// <summary>Tests never modify the real user's settings.</summary>
    internal static WorkspaceShortcuts LoadDefault()
    {
#if FORGE_EDITOR_TEST
        return new(null);
#else
        return new(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "ProjectForge", "workspace-shortcuts.json"));
#endif
    }

    /// <summary>Restore a valid complete map or keep the standard defaults.</summary>
    internal WorkspaceShortcuts(string? path)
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
            if (document is { Version: 1, Bindings: { } bindings } && bindings.IsValid())
                Bindings = bindings;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException) { }
    }

    /// <summary>Apply a conflict-free map without touching the old state on invalid input.</summary>
    internal bool TryApply(WorkspaceShortcutBindings bindings)
    {
        if (!bindings.IsValid()) return false;
        Bindings = bindings;
        return true;
    }

    /// <summary>Atomically persist the active map; keep the session map if the disk write fails.</summary>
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
            var bytes = JsonSerializer.SerializeToUtf8Bytes(new Document(1, Bindings));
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
