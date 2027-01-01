using System.Text.Json;
using System.Text.Json.Serialization;

using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Version one is a single object; version two adds independent branch snapshots with explicit layer order.</summary>
public sealed record ForgePrefabManifest
{
    [JsonRequired] public string Format { get; init; } = "forge-prefab";
    [JsonRequired] public int SchemaVersion { get; init; } = 1;
    [JsonRequired] public Guid PrefabId { get; init; }
    [JsonRequired] public string Name { get; init; } = "";
    [JsonRequired] public ForgeSceneEntity Root { get; init; } = new();
    [JsonRequired] public JsonElement[] Overrides { get; init; } = [];
    public Guid[] Dependencies { get; init; } = [];
    // Optional only for version two. Omit from version-one bytes to preserve the established wire format.
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public ForgeSceneEntity[]? Children { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? RootIndex { get; init; }

    /// <summary>Reconstruct stored layer order after complete document validation.</summary>
    internal ForgeSceneEntity[] OrderedEntities()
    {
        if (SchemaVersion == 1) return [Root];
        var entities = Children!.ToList();
        entities.Insert(RootIndex!.Value, Root);
        return entities.ToArray();
    }
}

public sealed partial class ProjectService
{
    private const string PrefabExtension = ".forgePrefab";
    private const int MaxPrefabBytes = 1024 * 1024;
    internal const int MaxPrefabBranchEntities = 256;
    private static readonly JsonSerializerOptions PrefabJsonOptions = new(JsonOptions)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    /// <summary>Lists direct, non-linked prefab files; old projects may not have a Prefabs folder yet.</summary>
    public string[] ListPrefabFiles(ForgeProjectManifest project)
    {
        var folder = PrefabDirectory(project, false);
        if (!Directory.Exists(folder)) return [];
        return Directory.EnumerateFiles(folder)
            .Where(file => string.Equals(Path.GetExtension(file), PrefabExtension, StringComparison.OrdinalIgnoreCase) &&
                           (File.GetAttributes(file) & FileAttributes.ReparsePoint) == 0)
            .Select(Path.GetFileName).OfType<string>()
            .OrderBy(file => file, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    /// <summary>Publishes a new independent prefab snapshot atomically, never overwriting an existing asset.</summary>
    public async Task<string> CreatePrefabAsync(ForgeProjectManifest project, string name, ForgeSceneEntity entity)
    {
        if (entity.ParentId.HasValue)
            throw new InvalidDataException("Only a standalone object can be saved as a prefab.");
        var prefab = new ForgePrefabManifest
        {
            PrefabId = Guid.NewGuid(), Name = name.Trim(),
            Root = entity with { Id = Guid.NewGuid(), PrefabInstance = null }
        };
        return await PublishNewPrefabAsync(project, prefab).ConfigureAwait(false);
    }

    /// <summary>Capture one complete independent branch, detaching only its external parent and preserving draw order.</summary>
    internal async Task<string> CreateBranchPrefabAsync(ForgeProjectManifest project, string name,
        ForgeSceneEntity[] scene, Guid rootId)
    {
        var candidate = CaptureBranchPrefab(name, scene, rootId);
        return await PublishNewPrefabAsync(project, RemapBranchPrefab(candidate)).ConfigureAwait(false);
    }

    /// <summary>Validate the selected branch before any remapping, rejecting external joint targets and linked metadata.</summary>
    private static ForgePrefabManifest CaptureBranchPrefab(string name, ForgeSceneEntity[] scene, Guid rootId)
    {
        var branch = SceneHierarchy2D.Subtree(scene, rootId);
        if (branch.Length is < 2 or > MaxPrefabBranchEntities || branch.Any(entity => entity.PrefabInstance is not null))
            throw new InvalidDataException(EditorLocalization.Get("PrefabBranchInvalid"));
        int rootIndex = Array.FindIndex(branch, entity => entity.Id == rootId);
        branch[rootIndex] = branch[rootIndex] with { ParentId = null };
        var candidate = new ForgePrefabManifest { SchemaVersion = 2, PrefabId = Guid.NewGuid(), Name = name.Trim(),
            Root = branch[rootIndex], Children = branch.Where((_, index) => index != rootIndex).ToArray(), RootIndex = rootIndex };
        ValidatePrefab(candidate);
        return candidate;
    }

    /// <summary>Remap the complete branch as one plan while keeping its explicit storage order.</summary>
    private static ForgePrefabManifest RemapBranchPrefab(ForgePrefabManifest candidate, Guid? retainedRoot = null, bool canonical = false)
    {
        var members = candidate.OrderedEntities();
        var ids = members.Select((entity, index) => (entity.Id, Next: canonical ?
            new Guid(index + 1, 0, 0, new byte[8]) : entity.Id == candidate.Root.Id && retainedRoot.HasValue ?
            retainedRoot.Value : Guid.NewGuid())).ToDictionary(pair => pair.Id, pair => pair.Next);
        var remapped = RemapPrefabEntities(members, ids);
        int rootIndex = candidate.RootIndex!.Value;
        return candidate with { Root = remapped[rootIndex], Children = remapped.Where((_, index) => index != rootIndex).ToArray() };
    }

    /// <summary>Compare the ordered graph independent of temporary scene UUIDs using canonical per-slot internal identities.</summary>
    private static bool SameBranchContent(ForgePrefabManifest first, ForgePrefabManifest second) =>
        JsonElement.DeepEquals(JsonSerializer.SerializeToElement(RemapBranchPrefab(first, canonical: true), PrefabJsonOptions),
            JsonSerializer.SerializeToElement(RemapBranchPrefab(second, canonical: true), PrefabJsonOptions));

    /// <summary>Publish exact validated bytes as a new project-local asset without overwriting an existing file.</summary>
    private async Task<string> PublishNewPrefabAsync(ForgeProjectManifest project, ForgePrefabManifest prefab)
    {
        string name = prefab.Name;
        ValidateProjectName(name);
        if (name.EndsWith(".", StringComparison.Ordinal) || IsReservedWindowsName(name))
            throw new ArgumentException("Choose a non-reserved prefab name.", nameof(name));
        var fileName = name + PrefabExtension;
        if (ListPrefabFiles(project).Contains(fileName, StringComparer.OrdinalIgnoreCase))
            throw new IOException("A prefab with this name already exists.");
        ValidatePrefab(prefab);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(prefab, PrefabJsonOptions);
        if (bytes.Length > MaxPrefabBytes) throw new InvalidDataException("Prefab is too large.");
        var path = Path.Combine(PrefabDirectory(project, true), fileName);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool ownsTemporary = false;
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                ownsTemporary = true;
                await stream.WriteAsync(bytes).ConfigureAwait(false);
                await stream.FlushAsync().ConfigureAwait(false);
                stream.Flush(flushToDisk: true);
            }
            AtomicFilePublication.MoveNoReplace(temporary, path);
        }
        finally
        {
            if (ownsTemporary && File.Exists(temporary)) File.Delete(temporary);
        }
        return fileName;
    }

    /// <summary>Allocate a fresh UUID for every record; remap internal parent and distance-joint identities.</summary>
    private static ForgeSceneEntity[] RemapPrefabEntities(ForgeSceneEntity[] entities, IReadOnlyDictionary<Guid, Guid>? mapping = null)
    {
        var ids = mapping ?? entities.ToDictionary(entity => entity.Id, _ => Guid.NewGuid());
        return entities.Select(entity =>
        {
            // Read against the old owner UUID before remapping; canonical IDs may overlap original UUIDs.
            var joint = SceneDistanceJoint2D.Read(entity);
            var copy = entity with { Id = ids[entity.Id], ParentId = entity.ParentId is Guid p ? ids[p] : null };
            return joint is { } value ? SceneDistanceJoint2D.Write(copy, value with { Target = ids[value.Target] }) : copy;
        }).ToArray();
    }

    /// <summary>Read all validated source records in stored order, with their original asset-local UUIDs.</summary>
    internal async Task<ForgeSceneEntity[]> ReadPrefabEntitiesAsync(ForgeProjectManifest project, string fileName) =>
        (await LoadPrefabAsync(project, fileName).ConfigureAwait(false)).OrderedEntities();

    /// <summary>Instantiate a complete independent copy, preserving internal links and world-space poses.</summary>
    internal async Task<ForgeSceneEntity[]> InstantiatePrefabEntitiesAsync(ForgeProjectManifest project, string fileName)
    {
        var result = SceneMaterials.ResolvePrefabEntities(
            RemapPrefabEntities(await ReadPrefabEntitiesAsync(project, fileName).ConfigureAwait(false)).Select(EncounterCopyPolicy.IndependentCopy).ToArray(), project.Materials);
        ValidateSceneEntities(result);
        return result;
    }

    /// <summary>Legacy one-object API; never silently truncate a version-two branch.</summary>
    public async Task<ForgeSceneEntity> InstantiatePrefabAsync(ForgeProjectManifest project, string fileName)
    {
        var prefab = await LoadPrefabAsync(project, fileName).ConfigureAwait(false);
        RequireSinglePrefab(prefab);
        return SceneMaterials.ResolvePrefabEntity(EncounterCopyPolicy.IndependentCopy(prefab.Root with { Id = Guid.NewGuid(), ParentId = null }), project.Materials);
    }

    /// <summary>Version-two branches are independent copies; single-object linked APIs cannot consume them.</summary>
    internal static void RequireSinglePrefab(ForgePrefabManifest prefab)
    {
        if (prefab.SchemaVersion != 1) throw new InvalidDataException(EditorLocalization.Get("PrefabBranchIndependentOnly"));
    }

    /// <summary>Read only the selected direct file's bounded header for UI availability; actions always validate the whole revision.</summary>
    internal int? ReadPrefabVersion(ForgeProjectManifest project, string fileName)
    {
        ValidatePrefabFileName(fileName);
        string path = Path.Combine(PrefabDirectory(project, false), fileName);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
        using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > MaxPrefabBytes) return null;
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) return null;
        using var document = JsonDocument.Parse(bytes);
        return document.RootElement.ValueKind == JsonValueKind.Object &&
            document.RootElement.TryGetProperty("schema_version", out var version) && version.ValueKind == JsonValueKind.Number &&
            version.TryGetInt32(out int number) && number is 1 or 2 ? number : null;
    }

    private sealed record PrefabSource(string Path, ForgePrefabManifest Manifest, byte[] Bytes);

    /// <summary>Load a direct source without altering its identity.</summary>
    private async Task<ForgePrefabManifest> LoadPrefabAsync(ForgeProjectManifest project, string fileName) =>
        (await ReadPrefabSourceAsync(project, fileName).ConfigureAwait(false)).Manifest;

    /// <summary>Validate a direct source filename before using it in a project-local path.</summary>
    private static void ValidatePrefabFileName(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName) ||
            fileName.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0 ||
            !string.Equals(Path.GetExtension(fileName), PrefabExtension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a direct prefab filename.", nameof(fileName));
    }

    /// <summary>Read a direct source snapshot without following redirected entries.</summary>
    private async Task<PrefabSource> ReadPrefabSourceAsync(ForgeProjectManifest project, string fileName)
    {
        ValidatePrefabFileName(fileName);
        return await ReadPrefabDocumentAsync(Path.Combine(PrefabDirectory(project, false), fileName)).ConfigureAwait(false);
    }

    /// <summary>Read a limited exact prefab document; callers must first authorize its direct project-local path.</summary>
    private static async Task<PrefabSource> ReadPrefabDocumentAsync(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Prefab files must not be symbolic links.");
        await using var stream = File.OpenRead(path);
        if (stream.Length is <= 0 or > MaxPrefabBytes) throw new InvalidDataException("Prefab is empty or too large.");
        var bytes = new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Prefab changed during the read.");
        var prefab = JsonSerializer.Deserialize<ForgePrefabManifest>(bytes, PrefabJsonOptions)
            ?? throw new InvalidDataException("Prefab is empty.");
        ValidatePrefab(prefab);
        return new(path, prefab, bytes);
    }

    /// <summary>Insert a linked snapshot only when its source identity resolves uniquely in the project.</summary>
    internal async Task<ForgeSceneEntity> InstantiateLinkedPrefabAsync(ForgeProjectManifest project, string fileName)
    {
        var source = await LoadPrefabAsync(project, fileName).ConfigureAwait(false);
        RequireSinglePrefab(source);
        var resolved = await ResolvePrefabAsync(project, source.PrefabId).ConfigureAwait(false);
        return SceneMaterials.ResolvePrefabEntity(PrefabInstanceRules.Instantiate(resolved), project.Materials);
    }

    /// <summary>Resolve a single source by UUID rather than filename.</summary>
    private async Task<ForgePrefabManifest> ResolvePrefabAsync(ForgeProjectManifest project, Guid prefabId) =>
        (await ResolvePrefabSourcesAsync(project, new HashSet<Guid> { prefabId }).ConfigureAwait(false))[prefabId].Manifest;

    /// <summary>Scan the bounded catalog only once, resolving all requested UUIDs without ambiguous matches.</summary>
    private async Task<Dictionary<Guid, PrefabSource>> ResolvePrefabSourcesAsync(ForgeProjectManifest project,
        IReadOnlySet<Guid> prefabIds)
    {
        if (prefabIds.Count == 0) return [];
        var files = ListPrefabFiles(project);
        if (files.Length > 4096) throw new InvalidDataException("Prefab catalog exceeds the scan limit.");
        var folder = PrefabDirectory(project, false);
        long total = 0;
        var matches = new Dictionary<Guid, PrefabSource>();
        foreach (string file in files)
        {
            long length = new FileInfo(Path.Combine(folder, file)).Length;
            if (length <= 0 || length > MaxPrefabBytes || (total += length) > 16 * 1024 * 1024)
                throw new InvalidDataException("Prefab catalog exceeds the scan limit.");
            var candidate = await ReadPrefabSourceAsync(project, file).ConfigureAwait(false);
            total += candidate.Bytes.LongLength - length;
            if (total > 16 * 1024 * 1024) throw new InvalidDataException("Prefab catalog exceeds the scan limit.");
            if (!prefabIds.Contains(candidate.Manifest.PrefabId)) continue;
            if (!matches.TryAdd(candidate.Manifest.PrefabId, candidate))
                throw new InvalidDataException("Duplicate prefab source UUID: " + candidate.Manifest.PrefabId);
        }
        foreach (Guid missing in prefabIds.Where(id => !matches.ContainsKey(id)))
            throw new InvalidDataException("Linked prefab source is missing: " + missing);
        return matches;
    }

    /// <summary>Plan a refresh of the current object from its uniquely resolved prefab source.</summary>
    internal async Task<PrefabRefreshResult> RefreshLinkedPrefabAsync(ForgeProjectManifest project, ForgeSceneEntity entity)
    {
        var link = entity.PrefabInstance ?? throw new InvalidDataException("Object has no prefab link.");
        PrefabInstanceRules.Validate(link);
        var source = await ResolvePrefabAsync(project, link.PrefabId).ConfigureAwait(false);
        return ResolvePrefabRefresh(project, PrefabInstanceRules.Refresh(entity, source));
    }

    /// <summary>Material caches are resolved after a source merge; other groups retain their exact authored values.</summary>
    private static PrefabRefreshResult ResolvePrefabRefresh(ForgeProjectManifest project, PrefabRefreshResult result)
    {
        var resolved = SceneMaterials.ResolvePrefabEntity(result.Entity, project.Materials);
        return ReferenceEquals(result.Entity, resolved) ? result : result with { Entity = resolved };
    }

    /// <summary>Validate a materialized refresh in its scene, retaining all cross-object constraints.</summary>
    internal static void ValidateLinkedPrefabScene(ForgeSceneEntity[] entities) => ValidateSceneEntities(entities);

    /// <summary>Validate the versioned snapshot, exact tree membership, supported components and bounded size.</summary>
    private static void ValidatePrefab(ForgePrefabManifest prefab)
    {
        if (prefab.Format != "forge-prefab" || prefab.SchemaVersion is not (1 or 2) || prefab.PrefabId == Guid.Empty ||
            string.IsNullOrWhiteSpace(prefab.Name) || prefab.Root is null || prefab.Root.ParentId.HasValue || prefab.Root.PrefabInstance is not null ||
            prefab.Overrides is not { Length: 0 } || prefab.Dependencies is not { Length: 0 })
            throw new InvalidDataException("Unsupported prefab format, hierarchy, overrides or dependencies.");
        bool branch = prefab.SchemaVersion == 2;
        if (branch ? prefab.Children is null || prefab.Children.Length is < 1 or >= MaxPrefabBranchEntities ||
            prefab.RootIndex is null || prefab.RootIndex < 0 || prefab.RootIndex > prefab.Children.Length ||
            prefab.Children.Any(entity => entity is null || !entity.ParentId.HasValue || entity.PrefabInstance is not null)
            : prefab.Children is not null || prefab.RootIndex.HasValue)
            throw new InvalidDataException("Invalid prefab branch data.");
        var entities = prefab.OrderedEntities();
        ValidateSceneEntities(entities);
        foreach (var entity in entities) ValidatePrefabComponents(entity, branch);
    }

    /// <summary>Allow the established standalone component subset, plus validated internal joints in branch documents.</summary>
    private static void ValidatePrefabComponents(ForgeSceneEntity entity, bool branch)
    {
        foreach (var component in entity.Components)
        {
            if (branch && component.TypeId == SceneDistanceJoint2D.TypeId) continue;
            if (component.TypeId == SceneSpriteAnimation.TypeId || component.TypeId == SceneBox2D.TypeId || component.TypeId == SceneDecorBehaviour.TypeId || component.TypeId == SceneCSharpBehaviour.TypeId || component.TypeId == SceneSpritePresentation.TypeId || component.TypeId == SceneMaterials.TypeId || component.TypeId == SceneSpriteRegion.TypeId || component.TypeId == SceneParticleEmitter.TypeId || component.TypeId == SceneLighting2D.TypeId || component.TypeId == SceneShadow2D.TypeId) continue; // Validated by ValidateSceneEntities.
            if (component.SchemaVersion != 1 ||
                component.TypeId is not ("forge.transform2d" or "forge.sprite2d"))
                throw new InvalidDataException("Prefab contains an unsupported component.");
            var keys = component.TypeId == "forge.transform2d"
                ? new[] { "position_x", "position_y", "rotation_degrees", "scale_x", "scale_y" }
                : new[] { "asset_path" };
            if (component.Data.Count != keys.Length || keys.Any(key => !component.Data.ContainsKey(key)))
                throw new InvalidDataException("Prefab component fields are unsupported.");
            if (component.TypeId == "forge.transform2d" &&
                component.Data.Values.Any(value => value is not (double or float or int or long) &&
                    !(value is JsonElement { ValueKind: JsonValueKind.Number } number && number.TryGetDouble(out var parsed) && double.IsFinite(parsed))))
                throw new InvalidDataException("Prefab transform requires numeric fields.");
        }
    }

    /// <summary>Resolves the real project-local folder and refuses reparse points.</summary>
    private static string PrefabDirectory(ForgeProjectManifest project, bool create)
    {
        ValidateManifest(project);
        var root = Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        var folder = Path.Combine(root, "Prefabs");
        if ((File.GetAttributes(root) & FileAttributes.ReparsePoint) != 0 ||
            (File.Exists(folder) || Directory.Exists(folder)) &&
             (File.GetAttributes(folder) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("The Prefabs folder is redirected.");
        if (create) Directory.CreateDirectory(folder);
        return folder;
    }
}
