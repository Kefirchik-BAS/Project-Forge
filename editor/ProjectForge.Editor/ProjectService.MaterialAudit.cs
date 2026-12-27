namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Report authored material references, including saved/unsaved scenes, archives, template branches and generated backups; never modify files.</summary>
    internal async Task<AssetAuditEntry[]> InspectMaterialsAsync(ForgeProjectManifest project, ForgeSceneManifest? active = null)
    {
        SceneMaterials.Validate(project.Materials);
        const long byteLimit = 32L * 1024 * 1024;
        var root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Material audit refuses a redirected project.");
        var references = new Dictionary<Guid, HashSet<string>>();
        int count = 0;
        void Record(ForgeSceneEntity[] entities, string scope)
        {
            foreach (var entity in entities)
            {
                if (SceneMaterials.Read(entity) is not Guid id) continue;
                if (++count > 100_000) throw new InvalidDataException("Material audit reference limit (100000).");
                if (!references.TryGetValue(id, out var uses)) references.Add(id, uses = new(StringComparer.Ordinal));
                uses.Add(scope + " · " + entity.Name + " · " + entity.Id.ToString("D"));
            }
        }
        // Refuse incomplete or unsafe scans: never mark an item unreferenced based on a partial catalog.
        var sceneFolder = SceneDirectory(project);
        var sceneEntries = Directory.EnumerateFileSystemEntries(sceneFolder).Take(4097).ToArray();
        if (sceneEntries.Length > 4096) throw new InvalidDataException("Material audit scene directory limit.");
        var files = sceneEntries.Where(p => Path.GetExtension(p).Equals(SceneExtension, StringComparison.OrdinalIgnoreCase)).ToArray();
        long remaining = byteLimit;
        foreach (var path in files)
        {
            if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException("Material audit refuses redirected scenes.");
            var length = new FileInfo(path).Length;
            if (length < 1 || length > remaining) throw new InvalidDataException("Material audit scene byte limit.");
            remaining -= length;
        }
        var saved = await LoadSceneCatalogAsync(project).ConfigureAwait(false);
        foreach (var scene in saved)
            Record(scene.Entities, "Scenes/" + Path.GetFileName(scene.SceneFilePath));
        if (active is not null)
        {
            var stored = saved.SingleOrDefault(scene => scene.SceneId == active.SceneId);
            var comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
            if (stored is null || active.Format != "forge-scene" || active.SchemaVersion != 1 ||
                string.IsNullOrEmpty(active.SceneFilePath) ||
                !Path.GetFullPath(active.SceneFilePath).Equals(stored.SceneFilePath, comparison))
                throw new InvalidDataException("Material audit active scene is stale.");
            ValidateSceneEntities(active.Entities);
            // Report both disk and unsaved data: a material detached in the editor is still referenced on disk until save.
            Record(active.Entities, "Scenes/" + Path.GetFileName(active.SceneFilePath) + " [" + EditorLocalization.Get("MaterialAuditActive") + "]");
        }
        foreach (var scene in await ReadArchivedSceneCatalogAsync(project).ConfigureAwait(false))
            Record(scene.Entities, "Scenes/Archive/" + Path.GetFileName(scene.SceneFilePath));

        var folder = PrefabDirectory(project, false);
        if (Directory.Exists(folder))
        {
            var entries = Directory.EnumerateFileSystemEntries(folder).Take(4097).ToArray();
            if (entries.Length > 4096) throw new InvalidDataException("Material audit prefab directory limit.");
            var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var path in entries)
            {
                string file = Path.GetFileName(path);
                bool prefab = Path.GetExtension(file).Equals(PrefabExtension, StringComparison.OrdinalIgnoreCase);
                // Recognize only the generated direct backup naming convention, including a removed source's backup.
                bool backup = file.Length > 37 && IsPrefabBackupName(file[..^37], file) &&
                    Path.GetExtension(file[..^37]).Equals(PrefabExtension, StringComparison.OrdinalIgnoreCase);
                if (!prefab && !backup) continue;
                if (!names.Add(file) || (File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                    throw new InvalidDataException("Material audit refuses ambiguous or redirected prefab files.");
                long length = new FileInfo(path).Length;
                if (length < 1 || length > remaining) throw new InvalidDataException("Material audit prefab byte limit.");
                remaining -= length;
                if (prefab) ValidatePrefabFileName(file); else ValidatePrefabFileName(file[..^37]);
                var source = await ReadPrefabDocumentAsync(path).ConfigureAwait(false);
                if (source.Bytes.LongLength != length) throw new InvalidDataException("Prefab changed during material audit.");
                Record(source.Manifest.OrderedEntities(), "Prefabs/" + file);
            }
        }
        else if (File.Exists(folder)) throw new InvalidDataException("Material audit prefab folder is not a directory.");

        var materials = project.Materials.ToDictionary(m => m.Id);
        return materials.Keys.Union(references.Keys).Select(id =>
        {
            var found = materials.TryGetValue(id, out var material);
            references.TryGetValue(id, out var uses);
            var status = !found ? AssetAuditStatus.MissingOrUnsafe :
                uses is { Count: > 0 } ? AssetAuditStatus.Used : AssetAuditStatus.NoKnownReferences;
            return new AssetAuditEntry((found ? material!.Name + " · " : "") + id.ToString("D"), status,
                uses?.Order(StringComparer.Ordinal).ToArray() ?? []);
        }).OrderBy(entry => entry.Status == AssetAuditStatus.MissingOrUnsafe ? 0 : entry.Status == AssetAuditStatus.NoKnownReferences ? 1 : 2)
            .ThenBy(entry => entry.AssetPath, StringComparer.OrdinalIgnoreCase).ToArray();
    }
}
