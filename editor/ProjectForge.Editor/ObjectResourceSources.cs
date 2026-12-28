namespace ProjectForge.Editor;

/// <summary>One exact authored source; the role is separate from the catalog kind and identity.</summary>
internal sealed record ObjectResourceSource(ProjectResourceKind Kind, string Path, string Name, string Role, Guid? Identity = null);

/// <summary>Enumerate supported direct object sources without touching the filesystem or guessing a C#/prefab path.</summary>
internal static class ObjectResourceSources
{
    /// <summary>A lightweight inspector visibility check; frame enumeration occurs only when explicitly opened.</summary>
    internal static bool MayHaveSources(ForgeSceneEntity entity) => ForgeSceneSprite2D.ReadAssetPath(entity) is not null ||
        SceneMaterials.Read(entity).HasValue || entity.Components.Any(c => c.TypeId == SceneSpriteAnimation.TypeId);

    /// <summary>Deduplicate exact sprite paths (base plus all named-animation frames), assigned material and material WAV.</summary>
    internal static ObjectResourceSource[] Read(ForgeProjectManifest project, ForgeSceneEntity entity)
    {
        var result = new List<ObjectResourceSource>();
        var frames = SceneAnimationLibrary.AllFrames(entity).ToHashSet(StringComparer.Ordinal);
        if (ForgeSceneSprite2D.ReadAssetPath(entity) is { } sprite)
        {
            bool animated = frames.Remove(sprite);
            result.Add(new(ProjectResourceKind.Sprite, sprite, Path.GetFileName(sprite),
                animated ? "ObjectSourceBaseAnimation" : "ObjectSourceBase"));
        }
        foreach (var frame in frames.Order(StringComparer.Ordinal))
            result.Add(new(ProjectResourceKind.Sprite, frame, Path.GetFileName(frame), "ObjectSourceAnimation"));
        if (SceneMaterials.Read(entity) is Guid id)
        {
            var material = project.Materials.FirstOrDefault(m => m.Id == id);
            result.Add(new(ProjectResourceKind.Material, ProjectResourceCatalog.MaterialKey(id),
                material?.Name ?? id.ToString("D"), "ObjectSourceMaterial", id));
            if (material?.Sound is { } sound)
                result.Add(new(ProjectResourceKind.Audio, sound.AssetPath, Path.GetFileName(sound.AssetPath), "ObjectSourceSound"));
        }
        return result.ToArray();
    }

    /// <summary>Check only the explicit selected source through the existing safe direct-resource catalog.</summary>
    internal static bool Available(ForgeProjectManifest project, ObjectResourceSource source) =>
        source.Kind == ProjectResourceKind.Material
            ? source.Identity is Guid id && source.Path == ProjectResourceCatalog.MaterialKey(id) && project.Materials.Any(m => m.Id == id)
            : ProjectResourceCatalog.IsAvailable(Path.GetDirectoryName(project.ProjectFilePath)!,
                new ProjectResourceEntry(source.Kind, source.Name, source.Path, Identity: source.Identity));
}
