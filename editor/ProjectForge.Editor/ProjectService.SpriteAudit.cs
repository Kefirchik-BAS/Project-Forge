namespace ProjectForge.Editor;

/// <summary>Inventory status is limited to the supported authored resource references, not arbitrary future scripts.</summary>
internal enum AssetAuditStatus { Used, NoKnownReferences, MissingOrUnsafe }

/// <summary>Read-only resource inventory entry with known authored references and an optional validation diagnostic.</summary>
internal sealed record AssetAuditEntry(string AssetPath, AssetAuditStatus Status, string[] References, string? Diagnostic = null,
    SpriteAssetUsage[]? SpriteUsages = null);

/// <summary>One exact authored scene reference, not a parsed display string. Other resource families remain report-only.</summary>
internal sealed record SpriteAssetUsage(Guid SceneId, string SceneName, string SceneFile, Guid EntityId, string EntityName,
    string Path, Guid? ClipId = null, string? ClipName = null, int? FrameIndex = null, TileSourceRect? Region = null)
{
    internal string Label => SceneName + " (" + SceneFile + ") · " + EntityName + " · " + (ClipId.HasValue ?
        EditorLocalization.Format("SpriteUsageFrame",ClipName ?? "",(FrameIndex ?? 0)+1) : EditorLocalization.Get("SpriteUsageBase")) +
        (Region is { } crop ? $" [{crop.X},{crop.Y} {crop.Width}×{crop.Height}]" : "");
    public override string ToString() => Label + "\n" + EntityId.ToString("D");

    /// <summary>Revalidate complete scene/entity/clip/frame/path/crop identity against the actual authoring snapshot.</summary>
    internal bool Matches(ForgeSceneManifest scene)
    {
        if (scene.SceneId != SceneId || !string.Equals(System.IO.Path.GetFileName(scene.SceneFilePath),SceneFile,
            OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal) ||
            scene.Entities.SingleOrDefault(e=>e.Id==EntityId) is not { } entity) return false;
        if (ClipId is not Guid clip)
            return FrameIndex is null && ForgeSceneSprite2D.ReadAssetPath(entity)==Path && SceneSpriteRegion.Read(entity)==Region;
        var animation = SceneAnimationLibrary.Read(entity)?.Find(clip)?.Clip;
        return animation is not null && FrameIndex is int index && index>=0 && index<animation.Frames.Length &&
            animation.FrameAt(index)==new SpriteFrameReference(Path,Region);
    }
}

public sealed partial class ProjectService
{
#if FORGE_EDITOR_TEST
    internal static bool PreviousSpriteAuditLabelsForSmoke { get; set; }
#endif

    /// <summary>Inspects project-local references without decoding images, saving scenes or deleting resources.</summary>
    internal async Task<AssetAuditEntry[]> InspectSpriteAssetsAsync(ForgeProjectManifest project, ForgeSceneManifest? active = null,
        bool includeNavigation = false, string? exactExportPath = null)
    {
        // Export repair is deliberately limited to one typed path in playable scenes, not unrelated
        // authoring-only prefab/stamp files that do not participate in this export.
        if (exactExportPath is not null && (!ForgeSceneSprite2D.IsValidAssetPath(exactExportPath) ||
            exactExportPath != exactExportPath.Replace('\\','/')))
            throw new InvalidDataException(EditorLocalization.Get("SpriteUsageChanged"));
        if (exactExportPath is not null) await VerifyProjectRevisionAsync(project).ConfigureAwait(false);
        var scenes = await LoadSceneCatalogAsync(project, active).ConfigureAwait(false);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        var comparer = exactExportPath is not null || !OperatingSystem.IsWindows() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        string? Key(string? path) => exactExportPath is null ? path :
            path?.Replace('\\','/') == exactExportPath ? exactExportPath : null;
        var references = new Dictionary<string, HashSet<string>>(comparer);
        var typed = new Dictionary<string,List<SpriteAssetUsage>>(comparer);
        int referenceCount = 0;
        bool previousLabels = false;
#if FORGE_EDITOR_TEST
        previousLabels = PreviousSpriteAuditLabelsForSmoke;
#endif
        void Record(string? path, string source)
        {
            path = Key(path);
            if (path is null) return;
            if (++referenceCount > 100_000) throw new InvalidDataException("Sprite audit reference limit (100000).");
            if (!references.TryGetValue(path, out var uses)) references.Add(path, uses = new(StringComparer.Ordinal));
            uses.Add(source);
        }
        void RecordEntity(ForgeSceneEntity entity, string source, ForgeSceneManifest? scene = null)
        {
            // The authored entity and its scene filename are immutable for this audit. Reuse the
            // identical report label; each actual frame still counts toward the reference limit.
            string? animationSource = null, sceneFile = null;
            void AddTyped(string path,Guid? clip=null,string? clipName=null,int? index=null,TileSourceRect? region=null)
            {
                if (!includeNavigation || scene is null || Key(path) is not { } key) return;
                if (!typed.TryGetValue(key,out var uses)) typed.Add(key,uses=[]);
                uses.Add(new(scene.SceneId,scene.Name,previousLabels?Path.GetFileName(scene.SceneFilePath):
                    (sceneFile??=Path.GetFileName(scene.SceneFilePath)),entity.Id,entity.Name,path,clip,clipName,index,region));
            }
            var sprite = ForgeSceneSprite2D.ReadAssetPath(entity);
            Record(sprite, source + " · Sprite2D");
            if (includeNavigation && sprite is not null && scene is not null) AddTyped(sprite,region:SceneSpriteRegion.Read(entity));
            if (SceneAnimationLibrary.Read(entity) is { } library)
                foreach (var clip in library.Clips)
                for (int i=0;i<clip.Clip.Frames.Length;i++)
                {
                    string path=clip.Clip.Frames[i];
                    Record(path,previousLabels?source+" · Animation":(animationSource??=source+" · Animation"));
                    if (includeNavigation && scene is not null) AddTyped(path,clip.Id,clip.Name,i,clip.Clip.FrameAt(i).Region);
                }
        }
        foreach (var scene in scenes)
        {
            string file = "Scenes/" + Path.GetFileName(scene.SceneFilePath);
            foreach (var entity in scene.Entities)
                RecordEntity(entity, file + " · " + entity.Name + " · " + entity.Id.ToString("D"),scene);
            foreach (var asset in SceneTileMap.Read(scene).Assets)
                Record(asset, file + " · TileMap2D");
            foreach (var image in SceneHud.Read(scene).Images)
                Record(image.AssetPath, file + " · HUD · " + image.Id.ToString("D"));
        }
        if (exactExportPath is not null)
        {
            await VerifyProjectRevisionAsync(project).ConfigureAwait(false);
            if (!references.TryGetValue(exactExportPath, out var exactUses)) return [];
            return [new(exactExportPath,
                ProjectSpritePath.Resolve(directory, exactExportPath) is null ? AssetAuditStatus.MissingOrUnsafe : AssetAuditStatus.Used,
                exactUses.Order(StringComparer.Ordinal).ToArray(),
                SpriteUsages: typed.GetValueOrDefault(exactExportPath)?.ToArray())];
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
            return new AssetAuditEntry(path, status, uses?.Order(StringComparer.Ordinal).ToArray() ?? [],
                SpriteUsages:typed.TryGetValue(path,out var navigation)?navigation.ToArray():null);
        }).OrderBy(entry => entry.Status == AssetAuditStatus.MissingOrUnsafe ? 0 : entry.Status == AssetAuditStatus.NoKnownReferences ? 1 : 2)
            .ThenBy(entry => entry.AssetPath, comparer).ToArray();
    }
}
