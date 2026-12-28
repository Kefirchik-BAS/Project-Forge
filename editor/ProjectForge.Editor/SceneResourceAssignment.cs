using Avalonia;

namespace ProjectForge.Editor;

/// <summary>One selected authored object, with its current reference and exact reason if it cannot be assigned.</summary>
internal sealed record ResourceAssignmentRow(Guid Id, string Name, string? Previous, TileSourceRect? Region, bool Changed, string? Blocked);

/// <summary>Immutable authoring review; no files or material library entries are modified.</summary>
internal sealed record ResourceAssignmentReview(ProjectResourceEntry Entry, string? Digest, PixelSize? Size,
    byte[]? ImageBytes, ForgeMaterial? Material, ResourceAssignmentRow[] Rows)
{
    internal bool CanApply => Rows.Any(row => row.Changed) && Rows.All(row => row.Blocked is null);
}

/// <summary>Plan an all-or-none assignment to the exact selected object identities.</summary>
internal static class SceneResourceAssignment
{
    internal const int SelectionLimit = 256;
    /// <summary>Review the real targets in scene order. Protected, linked and incompatible targets block the group.</summary>
    internal static ResourceAssignmentRow[] Rows(ForgeSceneManifest scene, IReadOnlySet<Guid> selected, ProjectResourceEntry entry,
        PixelSize? size, ForgeMaterial? material, IReadOnlySet<Guid> locked, IReadOnlySet<Guid> hidden)
    {
        if (selected.Count > SelectionLimit) throw new InvalidDataException(EditorLocalization.Format("ResourceAssignLimit", SelectionLimit));
        bool sprite = entry.Kind == ProjectResourceKind.Sprite;
        if (sprite ? size is null || !ForgeSceneSprite2D.IsValidAssetPath(entry.RelativePath) :
            entry.Kind != ProjectResourceKind.Material || material is null || entry.Identity != material.Id)
            throw new InvalidDataException(EditorLocalization.Get("ResourceAssignChanged"));
        int tint = 0;
        if (material is not null) { SceneMaterials.Validate([material]); SceneSpritePresentation.TryParseTint(material.Tint, out tint); }
        var rows = scene.Entities.Where(entity => selected.Contains(entity.Id)).Select(entity =>
        {
            string? path = ForgeSceneSprite2D.ReadAssetPath(entity);
            Guid? materialId = sprite ? null : SceneMaterials.Read(entity);
            var region = sprite ? SceneSpriteRegion.Read(entity) : null;
            var appearance = sprite ? SceneSpritePresentation.Default : SceneSpritePresentation.Read(entity) ?? SceneSpritePresentation.Default;
            string? reason = locked.Contains(entity.Id) || hidden.Contains(entity.Id) ? "SpriteSwapProtected" :
                entity.PrefabInstance is not null ? "SpriteSwapLinked" :
                sprite && SceneAnimationLibrary.Read(entity) is not null ? "SpriteSwapAnimated" :
                sprite && region is { } crop && (path is null || size is not { } pixels || !crop.Fits(pixels)) ? "SpriteSwapRegionBlocked" : null;
            bool changed = sprite ? path != entry.RelativePath :
                materialId != material!.Id || appearance.TintRgb != tint || appearance.OpacityPercent != material.Opacity || appearance.BlendMode != material.Blend;
            return new ResourceAssignmentRow(entity.Id, entity.Name, sprite ? path : materialId?.ToString("D"), region,
                changed && reason is null, reason);
        }).ToArray();
        if (rows.Length != selected.Count) throw new InvalidDataException(EditorLocalization.Get("ResourceAssignChanged"));
        return rows;
    }

    /// <summary>Change only the reviewed references and appearance fields, retaining identities, layers and unrelated data.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene, ResourceAssignmentReview review)
    {
        if (!review.CanApply) return scene;
        var ids = review.Rows.Where(row => row.Changed).Select(row => row.Id).ToHashSet();
        if (scene.Entities.Count(entity => ids.Contains(entity.Id)) != ids.Count)
            throw new InvalidDataException(EditorLocalization.Get("ResourceAssignChanged"));
        return scene with { Entities = scene.Entities.Select(entity =>
        {
            if (!ids.Contains(entity.Id)) return entity;
            if (review.Material is { } material) return SceneMaterials.Assign(entity, material);
            // Existing atlas and presentation components stay byte-for-byte unchanged.
            if (ForgeSceneSprite2D.ReadAssetPath(entity) is null)
                return ForgeSceneSprite2D.Write(entity, review.Entry.RelativePath);
            return entity with { Components = entity.Components.Select(component => component.TypeId != "forge.sprite2d" ? component :
                component with { Data = new(component.Data) { ["asset_path"] = review.Entry.RelativePath } }).ToArray() };
        }).ToArray() };
    }
}
