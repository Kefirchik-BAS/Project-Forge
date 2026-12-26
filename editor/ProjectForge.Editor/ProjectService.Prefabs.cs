using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectForge.Editor;

/// <summary>A version-one, single-object prefab source; linked scene instances keep their metadata separately.</summary>
public sealed record ForgePrefabManifest
{
    [JsonRequired] public string Format { get; init; } = "forge-prefab";
    [JsonRequired] public int SchemaVersion { get; init; } = 1;
    [JsonRequired] public Guid PrefabId { get; init; }
    [JsonRequired] public string Name { get; init; } = "";
    [JsonRequired] public ForgeSceneEntity Root { get; init; } = new();
    [JsonRequired] public JsonElement[] Overrides { get; init; } = [];
    public Guid[] Dependencies { get; init; } = [];
}

public sealed partial class ProjectService
{
    private const string PrefabExtension = ".forgePrefab";
    private const int MaxPrefabBytes = 1024 * 1024;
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
        name = name.Trim();
        ValidateProjectName(name);
        if (name.EndsWith(".", StringComparison.Ordinal) || IsReservedWindowsName(name))
            throw new ArgumentException("Choose a non-reserved prefab name.", nameof(name));
        var fileName = name + PrefabExtension;
        if (ListPrefabFiles(project).Contains(fileName, StringComparer.OrdinalIgnoreCase))
            throw new IOException("A prefab with this name already exists.");
        if (entity.ParentId.HasValue)
            throw new InvalidDataException("Only a standalone object can be saved as a prefab.");
        var prefab = new ForgePrefabManifest
        {
            PrefabId = Guid.NewGuid(), Name = name,
            Root = entity with { Id = Guid.NewGuid(), PrefabInstance = null }
        };
        ValidatePrefab(prefab);
        var bytes = JsonSerializer.SerializeToUtf8Bytes(prefab, PrefabJsonOptions);
        if (bytes.Length > MaxPrefabBytes) throw new InvalidDataException("Prefab is too large.");
        var path = Path.Combine(PrefabDirectory(project, true), fileName);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                await stream.WriteAsync(bytes);
            File.Move(temporary, path, false);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
        return fileName;
    }

    /// <summary>Loads a bounded, validated snapshot and assigns a fresh scene-local UUID for each insertion.</summary>
    public async Task<ForgeSceneEntity> InstantiatePrefabAsync(ForgeProjectManifest project, string fileName)
    {
        var prefab = await LoadPrefabAsync(project, fileName).ConfigureAwait(false);
        return prefab.Root with { Id = Guid.NewGuid(), ParentId = null };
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
        var resolved = await ResolvePrefabAsync(project, source.PrefabId).ConfigureAwait(false);
        return PrefabInstanceRules.Instantiate(resolved);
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
        return PrefabInstanceRules.Refresh(entity, source);
    }

    /// <summary>Validate a materialized refresh in its scene, retaining all cross-object constraints.</summary>
    internal static void ValidateLinkedPrefabScene(ForgeSceneEntity[] entities) => ValidateSceneEntities(entities);

    /// <summary>Allows only the implemented standalone 2D component subset.</summary>
    private static void ValidatePrefab(ForgePrefabManifest prefab)
    {
        if (prefab.Format != "forge-prefab" || prefab.SchemaVersion != 1 || prefab.PrefabId == Guid.Empty ||
            string.IsNullOrWhiteSpace(prefab.Name) || prefab.Root is null || prefab.Root.ParentId.HasValue || prefab.Root.PrefabInstance is not null ||
            prefab.Overrides is not { Length: 0 } || prefab.Dependencies is not { Length: 0 })
            throw new InvalidDataException("Unsupported prefab format, hierarchy, overrides or dependencies.");
        ValidateSceneEntities([prefab.Root]);
        foreach (var component in prefab.Root.Components)
        {
            if (component.TypeId == SceneSpriteAnimation.TypeId || component.TypeId == SceneBox2D.TypeId || component.TypeId == SceneDecorBehaviour.TypeId || component.TypeId == SceneSpritePresentation.TypeId || component.TypeId == SceneSpriteRegion.TypeId || component.TypeId == SceneParticleEmitter.TypeId || component.TypeId == SceneLighting2D.TypeId || component.TypeId == SceneShadow2D.TypeId) continue; // Validated by ValidateSceneEntities.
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
