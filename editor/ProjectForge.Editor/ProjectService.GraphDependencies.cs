using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    private const int GraphInventoryEntryLimit = 4096;
    private const long GraphInventoryByteLimit = 16L * 1024 * 1024;

    /// <summary>Resolve the optional graph directory without following directory links, even dangling ones.</summary>
    private static string? GraphInventoryDirectory(ForgeProjectManifest project)
    {
        string path = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new InvalidDataException("Project directory is redirected.");
        foreach (var segment in new[] { "Scripts", "Logic" })
        {
            path = Path.Combine(path, segment);
            FileAttributes attributes;
            try { attributes = File.GetAttributes(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            if ((attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new InvalidDataException("Graph directory is redirected or not a directory.");
        }
        return path;
    }

    /// <summary>Validate the direct live scene inventory before relying on an absence of an owner.</summary>
    private static void CheckGraphOwnerSceneScope(ForgeProjectManifest project)
    {
        var entries = Directory.EnumerateFileSystemEntries(SceneDirectory(project)).Take(GraphInventoryEntryLimit + 1).ToArray();
        if (entries.Length > GraphInventoryEntryLimit) throw new InvalidDataException("Scene inventory exceeds its limit.");
        long total = 0;
        foreach (var path in entries.Where(p => Path.GetExtension(p).Equals(SceneExtension, StringComparison.OrdinalIgnoreCase)))
        {
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                (total += new FileInfo(path).Length) > GraphInventoryByteLimit)
                throw new InvalidDataException("Scene inventory is redirected or exceeds its byte limit.");
        }
    }

    /// <summary>Inspect saved direct graph files and scene ownership by filename UUID, without compiling, executing or changing graphs.</summary>
    private async Task<(AssetAuditEntry[] Entries, bool Incomplete)> InspectGraphDependenciesAsync(
        ForgeProjectManifest project, ForgeSceneManifest? active)
    {
        string? folder = GraphInventoryDirectory(project);
        if (folder is null) return ([], false); // Graphs are optional, even for the startup scene.
        var paths = Directory.EnumerateFileSystemEntries(folder).Take(GraphInventoryEntryLimit + 1).ToArray();
        if (paths.Length > GraphInventoryEntryLimit) return ([], true);
        var graphPaths = paths.Where(path => Path.GetExtension(path).Equals(".forgeGraph", StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal).ToArray();
        if (graphPaths.Length == 0) return ([], false);
        var owners = new Dictionary<Guid, List<string>>();
        bool ownerScopeComplete = true;
        async Task Owners(Func<Task<ForgeSceneManifest[]>> load, bool archived)
        {
            try
            {
                foreach (var scene in await load().ConfigureAwait(false))
                {
                    if (!owners.TryGetValue(scene.SceneId, out var references)) owners[scene.SceneId] = references = [];
                    references.Add((archived ? "Scenes/Archive/" : "Scenes/") + Path.GetFileName(scene.SceneFilePath) +
                        " · " + scene.Name + " · " + scene.SceneId.ToString("D") + " · " +
                        EditorLocalization.Get(archived ? "DependencyGraphArchivedOwner" : "DependencyGraphLiveOwner"));
                }
            }
            catch (Exception error) when (IsInspectionInputError(error)) { ownerScopeComplete = false; }
        }
        await Owners(() => { CheckGraphOwnerSceneScope(project); return LoadSceneCatalogAsync(project, active); }, false).ConfigureAwait(false);
        await Owners(() => ReadArchivedSceneCatalogAsync(project), true).ConfigureAwait(false);

        var rows = new List<AssetAuditEntry>();
        var graphIds = new Dictionary<Guid, List<int>>();
        var unverifiedOwners = new HashSet<int>();
        long remaining = GraphInventoryByteLimit;
        bool incomplete = !ownerScopeComplete;
        foreach (var group in graphPaths.GroupBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase))
        {
            foreach (string path in group)
            {
                string name = Path.GetFileName(path);
                string relative = "Scripts/Logic/" + name;
                bool canonical = Guid.TryParseExact(Path.GetFileNameWithoutExtension(name), "N", out Guid owner) &&
                    owner != Guid.Empty && name == $"{owner:N}.forgeGraph";
                string[] references = canonical && owners.TryGetValue(owner, out var known) ? known.ToArray() : [];
                if (!canonical || group.Count() != 1)
                {
                    incomplete = true;
                    rows.Add(new(relative, AssetAuditStatus.MissingOrUnsafe, references, EditorLocalization.Get("DependencyGraphNameInvalid")));
                    continue;
                }
                GraphDocument document;
                try
                {
                    if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                        throw new InvalidDataException("Graph file is redirected.");
                    await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 4096, useAsync: true);
                    long length = stream.Length;
                    if (length is < 1 or > GraphJson.MaxBytes) throw new InvalidDataException("Invalid graph byte length.");
                    if (length > remaining)
                    {
                        incomplete = true;
                        continue;
                    }
                    remaining -= length; // Count malformed input too.
                    var bytes = new byte[checked((int)length)];
                    await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
                    if (stream.ReadByte() != -1) throw new InvalidDataException("Graph changed during loading.");
                    document = GraphJson.Parse(bytes);
                    if (document.Format != "forge-graph" || document.SchemaVersion != 1 || document.GraphId == Guid.Empty ||
                        string.IsNullOrWhiteSpace(document.Name) || document.Name.Length > 120 || document.Nodes is null || document.Events is null ||
                        document.Variables is null || document.Functions is null || document.Connections is null || document.ExposedParameters is null)
                        throw new InvalidDataException("Invalid graph source.");
                }
                catch (Exception error) when (IsInspectionInputError(error))
                {
                    incomplete = true;
                    rows.Add(new(relative, AssetAuditStatus.MissingOrUnsafe, references, EditorLocalization.Get("DependencyGraphUnreadable")));
                    continue;
                }
                // Owner absence is only meaningful with both validated scene catalogs.
                if (references.Length == 0 && !ownerScopeComplete) unverifiedOwners.Add(rows.Count);
                if (!graphIds.TryGetValue(document.GraphId, out var indices)) graphIds[document.GraphId] = indices = [];
                indices.Add(rows.Count);
                string identity = relative + " · " + owner.ToString("D") + " · " + document.Name + " · " + document.GraphId.ToString("D");
                rows.Add(new(identity,
                    references.Length == 0 ? AssetAuditStatus.NoKnownReferences :
                    references.Length > 1 ? AssetAuditStatus.MissingOrUnsafe : AssetAuditStatus.Used,
                    references, references.Length > 1 ? EditorLocalization.Get("DependencyGraphOwnerConflict") : null));
            }
        }
        // Duplicate source IDs are distinct from duplicate owner UUIDs or case-colliding file names.
        foreach (var indices in graphIds.Values.Where(indices => indices.Count > 1))
            foreach (int i in indices)
                rows[i] = rows[i] with { Status = AssetAuditStatus.MissingOrUnsafe,
                    Diagnostic = string.Join(" · ", new[] { rows[i].Diagnostic, EditorLocalization.Get("DependencyGraphDuplicateId") }.OfType<string>()) };
        return (rows.Where((row, i) => !unverifiedOwners.Contains(i) || row.Status == AssetAuditStatus.MissingOrUnsafe).ToArray(), incomplete);
    }
}
