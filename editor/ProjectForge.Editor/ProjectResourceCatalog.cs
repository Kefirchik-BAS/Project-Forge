namespace ProjectForge.Editor;

/// <summary>Supported authoring resource families; no arbitrary folders or executable discovery.</summary>
internal enum ProjectResourceKind { Sprite, Audio, Prefab, Material, Scene, Graph, Code }

/// <summary>Project-relative metadata. Materials use their serialized UUID, not a fictional file.</summary>
internal sealed record ProjectResourceEntry(ProjectResourceKind Kind, string Name, string RelativePath,
    long? Bytes = null, Guid? Identity = null);

internal sealed record ProjectResourceSnapshot(ProjectResourceEntry[] Entries, bool Incomplete);

/// <summary>Bounded, read-only inventory of direct project resources. Never reads file contents.</summary>
internal static class ProjectResourceCatalog
{
    internal const int MaxEntriesPerFolder = 4096;

    /// <summary>Use the same identity for discovery, selection and local bookmarks.</summary>
    internal static string MaterialKey(Guid id) => "Project.forgeproj#materials/" + id.ToString("D");

    private static readonly (ProjectResourceKind Kind, string Folder)[] Folders =
    [
        (ProjectResourceKind.Sprite, "Assets/Sprites"), (ProjectResourceKind.Audio, "Assets/Audio"),
        (ProjectResourceKind.Prefab, "Prefabs"), (ProjectResourceKind.Scene, "Scenes"),
        (ProjectResourceKind.Graph, "Scripts/Logic"), (ProjectResourceKind.Code, "Scripts")
    ];

    /// <summary>Only direct, cross-platform filenames accepted by the corresponding specialized editors.</summary>
    internal static bool IsSupported(ProjectResourceKind kind, string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name is "." or ".." || name.Any(char.IsControl) ||
            name.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0)
            return false;
        string ext = Path.GetExtension(name).ToLowerInvariant();
        string stem = Path.GetFileNameWithoutExtension(name);
        return kind switch
        {
            ProjectResourceKind.Sprite => ext is ".png" or ".jpg" or ".jpeg",
            ProjectResourceKind.Audio => ext == ".wav",
            ProjectResourceKind.Prefab => ext == ".forgeprefab",
            ProjectResourceKind.Scene => ext == ".forgescene",
            ProjectResourceKind.Graph => ext == ".forgegraph" && Guid.TryParseExact(stem, "N", out var id) && id != Guid.Empty,
            ProjectResourceKind.Code => ext == ".cs" && name.EndsWith(".cs", StringComparison.Ordinal) &&
                stem.Length is >= 1 and <= 63 && (char.IsAsciiLetter(stem[0]) || stem[0] == '_') &&
                stem.All(c => char.IsAsciiLetterOrDigit(c) || c == '_'),
            _ => false
        };
    }

    /// <summary>Walk only known folder segments; never enumerate redirected or non-directory paths.</summary>
    private static bool IsRegularDirectory(string path) =>
        (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) == FileAttributes.Directory;

    private static string? ResolveFolder(string root, string folder, out bool invalid)
    {
        invalid = false;
        string current = Path.GetFullPath(root);
        if (!Directory.Exists(current) || !IsRegularDirectory(current))
        { invalid = true; return null; }
        foreach (var segment in folder.Split('/'))
        {
            current = Path.Combine(current, segment);
            if (!Directory.Exists(current))
            {
                // A missing optional catalog is normal; a file or dangling link in its place is not.
                try { _ = File.GetAttributes(current); invalid = true; }
                catch (FileNotFoundException) { }
                catch (DirectoryNotFoundException) { }
                return null;
            }
            if (!IsRegularDirectory(current)) { invalid = true; return null; }
        }
        return current;
    }

#if FORGE_EDITOR_TEST
    internal static bool PreviousMetadataScanForSmoke { get; set; }
#endif

    /// <summary>Scan a fixed number of direct entries per family; skipped paths produce an incomplete indicator.</summary>
    internal static ProjectResourceSnapshot Scan(string root)
    {
        var entries = new List<ProjectResourceEntry>();
        bool incomplete = false;
        foreach (var (kind, folder) in Folders)
        {
            try
            {
                var physical = ResolveFolder(root, folder, out bool invalid);
                incomplete |= invalid;
                if (physical is null) continue;
                int count = 0;
                foreach (var path in Directory.EnumerateFileSystemEntries(physical))
                {
                    if (++count > MaxEntriesPerFolder) { incomplete = true; break; }
                    try
                    {
                        string? name=null;
                        bool supported=false;
                        FileInfo? info=null;
#if FORGE_EDITOR_TEST
                        if(!PreviousMetadataScanForSmoke)
#endif
                        {
                            name=Path.GetFileName(path);supported=IsSupported(kind,name);
                            // Fresh per-entry metadata, not stale enumeration metadata. Attributes and Length use
                            // the same FileInfo's initialized stat; selected-file actions still revalidate separately.
                            if(supported)info=new FileInfo(path);
                        }
                        var attributes=info is null?File.GetAttributes(path):info.Attributes;
                        if ((attributes & FileAttributes.ReparsePoint) != 0) { incomplete = true; continue; }
                        if ((attributes & FileAttributes.Directory) != 0) continue;
                        if(name is null){name=Path.GetFileName(path);supported=IsSupported(kind,name);}
                        if (!supported) continue;
                        Guid? id = kind == ProjectResourceKind.Graph
                            ? Guid.ParseExact(Path.GetFileNameWithoutExtension(name), "N") : null;
                        entries.Add(new(kind, name, folder + "/" + name,(info??new FileInfo(path)).Length,id));
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
                    { incomplete = true; }
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
            { incomplete = true; }
        }
        return new(entries.OrderBy(e => e.Kind).ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.RelativePath, StringComparer.Ordinal).ToArray(), incomplete);
    }

    /// <summary>Revalidate the selected file against its exact supported direct path before navigation.</summary>
    internal static bool IsAvailable(string root, ProjectResourceEntry entry)
    {
        var folder = Folders.FirstOrDefault(x => x.Kind == entry.Kind).Folder;
        if (folder is null || !entry.RelativePath.StartsWith(folder + "/", StringComparison.Ordinal)) return false;
        var name = entry.RelativePath[(folder.Length + 1)..];
        if (!IsSupported(entry.Kind, name)) return false;
        try
        {
            var physical = ResolveFolder(root, folder, out _);
            if (physical is null) return false;
            var path = Path.Combine(physical, name);
            return File.Exists(path) && (File.GetAttributes(path) &
                (FileAttributes.ReparsePoint | FileAttributes.Directory)) == 0;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        { return false; }
    }

    /// <summary>Match every search term against the human label or relative path, without I/O.</summary>
    internal static ProjectResourceEntry[] Filter(IEnumerable<ProjectResourceEntry> entries, ProjectResourceKind? kind, string? query)
    {
        var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return entries.Where(e => (!kind.HasValue || e.Kind == kind) && MatchesWords(e, words)).ToArray();
    }

    /// <summary>Short-circuit the same terms in order without allocating a captured predicate for every entry.</summary>
    private static bool MatchesWords(ProjectResourceEntry entry, string[] words)
    {
        foreach (var word in words)
            if (!entry.Name.Contains(word, StringComparison.OrdinalIgnoreCase) &&
                !entry.RelativePath.Contains(word, StringComparison.OrdinalIgnoreCase))
                return false;
        return true;
    }
}
