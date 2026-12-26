namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    private const int ArchiveSceneLimit = 256;
    private const long ArchiveBytesLimit = 16L * 1024 * 1024;

    /// <summary>Resolve the project-local archive without following redirected directories.</summary>
    private static string ArchiveDirectory(ForgeProjectManifest project, bool create)
    {
        var root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("The project directory is redirected.");
        string folder = Path.Combine(SceneDirectory(project), "Archive");
        if (Directory.Exists(folder) || File.Exists(folder))
        {
            if ((File.GetAttributes(folder) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
                throw new InvalidDataException("The scene archive is not a real directory.");
        }
        else if (create) Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>List bounded direct archive filenames, rejecting ambiguous identities and redirects.</summary>
    internal static string[] ListArchivedSceneFiles(ForgeProjectManifest project)
    {
        string folder = ArchiveDirectory(project, false);
        if (!Directory.Exists(folder)) return [];
        var entries = Directory.EnumerateFileSystemEntries(folder).Take(4097).ToArray();
        if (entries.Length > 4096) throw new InvalidDataException("The scene archive is too large.");
        var files = entries.Where(path => Path.GetExtension(path).Equals(SceneExtension, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (files.Length > ArchiveSceneLimit || files.Any(path => (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0))
            throw new InvalidDataException("The scene archive exceeds its limit or contains a redirected scene.");
        var names = files.Select(Path.GetFileName).OfType<string>().Order(StringComparer.OrdinalIgnoreCase).ToArray();
        if (names.Any(IsMain) || names.Distinct(StringComparer.OrdinalIgnoreCase).Count() != names.Length)
            throw new InvalidDataException("The scene archive contains reserved or ambiguous filenames.");
        return names;
    }

    /// <summary>Read validated archive identities and names. Archived graph files stay at their UUID-owned paths.</summary>
    internal async Task<ForgeSceneManifest[]> ReadArchivedSceneCatalogAsync(ForgeProjectManifest project)
    {
        string folder = ArchiveDirectory(project, false);
        var scenes = new List<ForgeSceneManifest>();
        var ids = new HashSet<Guid>();
        long remaining = ArchiveBytesLimit;
        foreach (var file in ListArchivedSceneFiles(project))
        {
            _ = ScenePath(project, file); // reuse the live direct-filename validation
            var path = Path.Combine(folder, file);
            long length = new FileInfo(path).Length;
            if (length < 1 || length > remaining)
                throw new InvalidDataException("The scene archive exceeds its byte limit.");
            var scene = await ReadSceneManifestFileAsync(path, remaining).ConfigureAwait(false);
            if (new FileInfo(path).Length != length)
                throw new InvalidDataException("The archived scene changed while reading.");
            remaining -= length;
            if (!ids.Add(scene.SceneId)) throw new InvalidDataException("Duplicate archived scene UUID.");
            scenes.Add(scene);
        }
        return scenes.ToArray();
    }

    /// <summary>Reject a stale project identity or start selection before moving a scene file.</summary>
    private async Task CheckArchiveProjectAsync(ForgeProjectManifest project)
    {
        _ = ArchiveDirectory(project, false);
        if ((File.GetAttributes(project.ProjectFilePath) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("The project manifest is redirected.");
        // Unsupported or redirected direct scene files leave the incoming-reference scan incomplete.
        var entries = Directory.EnumerateFileSystemEntries(SceneDirectory(project)).Take(4097).ToArray();
        if (entries.Length > 4096 || entries.Any(path => Path.GetExtension(path).Equals(SceneExtension, StringComparison.OrdinalIgnoreCase) &&
            (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0))
            throw new InvalidDataException(EditorLocalization.Get("SceneArchiveIncomplete"));
        var current = await OpenAsync(project.ProjectFilePath).ConfigureAwait(false);
        if (current.ProjectId != project.ProjectId || current.DefaultScene != project.DefaultScene)
            throw new InvalidDataException("The project identity or start scene changed. Reopen it first.");
    }

    /// <summary>Checks every direct prefab, including disabled portal references. Incomplete checks block the move.</summary>
    private async Task CheckArchivePrefabReferencesAsync(ForgeProjectManifest project, Guid sceneId)
    {
        string folder = PrefabDirectory(project, false);
        if (File.Exists(folder)) throw new InvalidDataException(EditorLocalization.Get("SceneArchiveIncomplete"));
        if (!Directory.Exists(folder)) return;
        var entries = Directory.EnumerateFileSystemEntries(folder).Take(4097).ToArray();
        if (entries.Length > 4096) throw new InvalidDataException(EditorLocalization.Get("SceneArchiveIncomplete"));
        long bytes = 0;
        foreach (string path in entries.Where(path => Path.GetExtension(path).Equals(PrefabExtension, StringComparison.OrdinalIgnoreCase)))
        {
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                (bytes += new FileInfo(path).Length) > ArchiveBytesLimit)
                throw new InvalidDataException(EditorLocalization.Get("SceneArchiveIncomplete"));
            var prefab = await ReadPrefabEntitiesAsync(project, Path.GetFileName(path)).ConfigureAwait(false);
            if (prefab.Any(entity => SceneBox2D.Read(entity) is { IsTrigger: true, TriggerAction: 7, TargetScene: Guid target } && target == sceneId))
                throw new InvalidDataException(EditorLocalization.Format("SceneArchivePrefabReference", Path.GetFileName(path)));
        }
    }

    /// <summary>Move only an unreferenced secondary scene into its reversible archive; no scene, asset or graph is deleted.</summary>
    internal async Task ArchiveSceneAsync(ForgeProjectManifest project, ForgeSceneManifest active, Guid sceneId)
    {
        await CheckArchiveProjectAsync(project).ConfigureAwait(false);
        var live = await LoadSceneCatalogAsync(project, active).ConfigureAwait(false);
        var source = live.SingleOrDefault(scene => scene.SceneId == sceneId) ??
            throw new InvalidDataException("The selected live scene no longer exists.");
        string file = Path.GetFileName(source.SceneFilePath);
        if (source.SceneId == active.SceneId || source.SceneId == project.DefaultScene || IsMain(file))
            throw new InvalidDataException(EditorLocalization.Get("SceneArchiveProtected"));
        var archived = await ReadArchivedSceneCatalogAsync(project).ConfigureAwait(false);
        if (archived.Length >= ArchiveSceneLimit ||
            archived.Any(scene => scene.SceneId == sceneId || Path.GetFileName(scene.SceneFilePath).Equals(file, StringComparison.OrdinalIgnoreCase)) ||
            archived.Sum(scene => new FileInfo(scene.SceneFilePath).Length) + new FileInfo(source.SceneFilePath).Length > ArchiveBytesLimit)
            throw new InvalidDataException(EditorLocalization.Get("SceneArchiveConflict"));

        // An unsaved edit may remove a saved reference or add a new one. Check both versions before moving.
        foreach (var snapshot in new ForgeSceneManifest?[] { null, active })
        {
            var report = await ReadSceneConnectionsAsync(project, snapshot).ConfigureAwait(false);
            if (report.Truncated || report.UnreadableGraphs.Length > 0)
                throw new InvalidDataException(EditorLocalization.Get("SceneArchiveIncomplete"));
            if (report.Links.FirstOrDefault(link => link.TargetId == sceneId && link.SourceId != sceneId) is { } incoming)
                throw new InvalidDataException(EditorLocalization.Format("SceneArchiveIncomingReference", incoming.SourceName));
        }
        await CheckArchivePrefabReferencesAsync(project, sceneId).ConfigureAwait(false);
        await CheckArchiveProjectAsync(project).ConfigureAwait(false);
        var current = await LoadSceneAsync(project, file).ConfigureAwait(false);
        if (current.SceneId != sceneId)
            throw new InvalidDataException("The scene identity changed on disk.");
        // Same-volume file rename: the authoring bytes are preserved and no existing destination can be replaced.
        string archive = ArchiveDirectory(project, true);
        File.Move(current.SceneFilePath, Path.Combine(archive, file), overwrite: false);
    }

    /// <summary>Restore the exact archived scene to the live catalog, never replacing an existing scene.</summary>
    internal async Task RestoreArchivedSceneAsync(ForgeProjectManifest project, ForgeSceneManifest active, Guid sceneId)
    {
        await CheckArchiveProjectAsync(project).ConfigureAwait(false);
        var live = await LoadSceneCatalogAsync(project, active).ConfigureAwait(false);
        var archived = await ReadArchivedSceneCatalogAsync(project).ConfigureAwait(false);
        var source = archived.SingleOrDefault(scene => scene.SceneId == sceneId) ??
            throw new InvalidDataException("The selected archived scene no longer exists.");
        string file = Path.GetFileName(source.SceneFilePath);
        if (live.Length >= 256 || live.Any(scene => scene.SceneId == sceneId ||
            Path.GetFileName(scene.SceneFilePath).Equals(file, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException(EditorLocalization.Get("SceneArchiveConflict"));
        await CheckArchiveProjectAsync(project).ConfigureAwait(false);
        var current = await ReadSceneManifestFileAsync(source.SceneFilePath, ArchiveBytesLimit).ConfigureAwait(false);
        if (current.SceneId != sceneId) throw new InvalidDataException("The archived scene identity changed.");
        // Preserve the graph and any existing references. Ordinary project inspection diagnoses restored missing targets.
        File.Move(current.SceneFilePath, ScenePath(project, file), overwrite: false);
    }
}
