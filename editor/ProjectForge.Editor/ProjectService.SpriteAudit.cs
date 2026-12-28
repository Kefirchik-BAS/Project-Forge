namespace ProjectForge.Editor;

/// <summary>Inventory status is limited to the supported authored resource references, not arbitrary future scripts.</summary>
internal enum AssetAuditStatus { Used, NoKnownReferences, MissingOrUnsafe }

/// <summary>Read-only resource inventory entry with known authored references and an optional validation diagnostic.</summary>
internal sealed record AssetAuditEntry(string AssetPath, AssetAuditStatus Status, string[] References, string? Diagnostic = null);

public sealed partial class ProjectService
{
    /// <summary>Inspects project-local references without decoding images, saving scenes or deleting resources.</summary>
    internal async Task<AssetAuditEntry[]> InspectSpriteAssetsAsync(ForgeProjectManifest project, ForgeSceneManifest? active = null)
    {
        var scenes = await LoadSceneCatalogAsync(project, active).ConfigureAwait(false);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var comparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        var references = new Dictionary<string, HashSet<string>>(comparer);
        int referenceCount = 0;
        void Record(string? path, string source)
        {
            if (path is null) return;
            if (++referenceCount > 100_000) throw new InvalidDataException("Sprite audit reference limit (100000).");
            if (!references.TryGetValue(path, out var uses)) references.Add(path, uses = new(StringComparer.Ordinal));
            uses.Add(source);
        }
        void RecordEntity(ForgeSceneEntity entity, string source)
        {
            Record(ForgeSceneSprite2D.ReadAssetPath(entity), source + " · Sprite2D");
            foreach (var frame in SceneAnimationLibrary.AllFrames(entity))
                Record(frame, source + " · Animation");
        }
        foreach (var scene in scenes)
        {
            string file = "Scenes/" + Path.GetFileName(scene.SceneFilePath);
            foreach (var entity in scene.Entities)
                RecordEntity(entity, file + " · " + entity.Name + " · " + entity.Id.ToString("D"));
            foreach (var asset in SceneTileMap.Read(scene).Assets)
                Record(asset, file + " · TileMap2D");
            foreach (var image in SceneHud.Read(scene).Images)
                Record(image.AssetPath, file + " · HUD · " + image.Id.ToString("D"));
        }
        // A saved authoring brush is also a known project use; it does not enter the game export.
        foreach(var brush in TileBrushStore.Read(directory).Brushes)
            Record(brush.AssetPath,TileBrushStore.RelativePath+" · "+brush.Name);
        foreach(var stamp in TileStampStore.Read(directory).Presets)
            foreach(var asset in stamp.Tiles.Select(t=>t.AssetPath).Distinct(StringComparer.Ordinal))
                Record(asset,TileStampStore.RelativePath+" · "+stamp.Name);
        var prefabs = ListPrefabFiles(project);
        if (prefabs.Length > 4096) throw new InvalidDataException("Sprite audit prefab limit (4096).");
        foreach (string file in prefabs)
        {
            foreach (var entity in await ReadPrefabEntitiesAsync(project, file).ConfigureAwait(false))
                RecordEntity(entity, "Prefabs/" + file + " · " + entity.Name);
        }

        // Match the sprite browser's direct-file scope. Referenced nested paths are checked too,
        // but unknown nested files are deliberately not scanned or labelled unreferenced.
        var assetPaths = new HashSet<string>(references.Keys, comparer);
        var assets = Path.Combine(directory, "Assets");
        var sprites = Path.Combine(assets, "Sprites");
        if (Directory.Exists(sprites))
        {
            if ((File.GetAttributes(directory) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(assets) & FileAttributes.ReparsePoint) != 0 ||
                (File.GetAttributes(sprites) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Sprite audit refuses redirected asset folders.");
            int files = 0;
            foreach (var file in Directory.EnumerateFiles(sprites))
            {
                if (++files > 4096) throw new InvalidDataException("Sprite audit file limit (4096).");
                string path = "Assets/Sprites/" + Path.GetFileName(file);
                if (ForgeSceneSprite2D.IsValidAssetPath(path)) assetPaths.Add(path);
            }
        }
        return assetPaths.Select(path =>
        {
            references.TryGetValue(path, out var uses);
            var status = ProjectSpritePath.Resolve(directory, path) is null ? AssetAuditStatus.MissingOrUnsafe :
                uses is { Count: > 0 } ? AssetAuditStatus.Used : AssetAuditStatus.NoKnownReferences;
            return new AssetAuditEntry(path, status, uses?.Order(StringComparer.Ordinal).ToArray() ?? []);
        }).OrderBy(entry => entry.Status == AssetAuditStatus.MissingOrUnsafe ? 0 : entry.Status == AssetAuditStatus.NoKnownReferences ? 1 : 2)
            .ThenBy(entry => entry.AssetPath, comparer).ToArray();
    }
}
