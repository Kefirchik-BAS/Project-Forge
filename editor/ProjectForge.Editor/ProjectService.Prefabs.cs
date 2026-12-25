using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectForge.Editor;

/// <summary>A version-one, single-object prefab. Linked instances and overrides are not yet supported.</summary>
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
            Root = entity with { Id = Guid.NewGuid() }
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
        if (string.IsNullOrWhiteSpace(fileName) || fileName != Path.GetFileName(fileName) ||
            fileName.IndexOfAny(['/', '\\', ':', '*', '?', '"', '<', '>', '|']) >= 0 ||
            !string.Equals(Path.GetExtension(fileName), PrefabExtension, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a direct prefab filename.", nameof(fileName));
        var path = Path.Combine(PrefabDirectory(project, false), fileName);
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Prefab files must not be symbolic links.");
        await using var stream = File.OpenRead(path);
        if (stream.Length > MaxPrefabBytes) throw new InvalidDataException("Prefab is too large.");
        var prefab = await JsonSerializer.DeserializeAsync<ForgePrefabManifest>(stream, PrefabJsonOptions)
            ?? throw new InvalidDataException("Prefab is empty.");
        ValidatePrefab(prefab);
        return prefab.Root with { Id = Guid.NewGuid(), ParentId = null };
    }

    /// <summary>Allows only the implemented standalone 2D component subset.</summary>
    private static void ValidatePrefab(ForgePrefabManifest prefab)
    {
        if (prefab.Format != "forge-prefab" || prefab.SchemaVersion != 1 || prefab.PrefabId == Guid.Empty ||
            string.IsNullOrWhiteSpace(prefab.Name) || prefab.Root is null || prefab.Root.ParentId.HasValue ||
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
