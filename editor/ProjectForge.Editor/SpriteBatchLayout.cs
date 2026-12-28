using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Exact basket and user-authored grid settings, in world units.</summary>
internal sealed record SpriteBatchRequest(ProjectResourceEntry[] Entries, int Columns, int Gap, double CenterX, double CenterY)
{
    internal bool Same(SpriteBatchRequest other) => Columns == other.Columns && Gap == other.Gap &&
        CenterX == other.CenterX && CenterY == other.CenterY && Entries.SequenceEqual(other.Entries);
}

internal sealed record SpriteBatchAsset(ProjectResourceEntry Entry, string Digest, PixelSize Size);
internal sealed record SpriteBatchRow(SpriteBatchAsset Asset, string Name, ForgeTransform2D Transform, Size Marker);
internal sealed record SpriteBatchReview(SpriteBatchRequest Request, SpriteBatchRow[] Rows);

/// <summary>Plan a deterministic nonoverlapping gallery of independent sprite objects, without creating anything.</summary>
internal static class SpriteBatchLayout
{
    internal const int Limit = 32;
    internal const long ByteLimit = 64L * 1024 * 1024;

    /// <summary>Check grid settings before decoding assets; the entire arrangement must fit world bounds.</summary>
    internal static bool Valid(SpriteBatchRequest request) =>
        request.Entries.Length is >= 1 and <= Limit && request.Entries.All(e => e.Kind == ProjectResourceKind.Sprite) &&
        request.Entries.Select(e => e.RelativePath).Distinct(StringComparer.Ordinal).Count() == request.Entries.Length &&
        request.Columns is >= 1 and <= 16 && request.Gap is >= 0 and <= 256 &&
        double.IsFinite(request.CenterX) && double.IsFinite(request.CenterY) &&
        Math.Abs(request.CenterX) <= 10000 && Math.Abs(request.CenterY) <= 10000;

    /// <summary>Review actual marker sizes and choose unique, bounded names in stable basket order.</summary>
    internal static SpriteBatchReview Build(ForgeSceneManifest scene, SpriteBatchRequest request, SpriteBatchAsset[] assets)
    {
        if (!Valid(request) || !request.Entries.SequenceEqual(assets.Select(asset => asset.Entry)))
            throw new InvalidDataException(EditorLocalization.Get("BatchSpriteInvalid"));
        var sizes = assets.Select(asset => SpritePreviewGeometry.BaseSize(asset.Size)).ToArray();
        int columns = Math.Min(assets.Length, request.Columns), rows = (assets.Length + columns - 1) / columns;
        double pitchX = sizes.Max(size => size.Width) + request.Gap, pitchY = sizes.Max(size => size.Height) + request.Gap;
        var used = scene.Entities.Select(entity => entity.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var result = new SpriteBatchRow[assets.Length];
        for (int i = 0; i < assets.Length; i++)
        {
            double x = request.CenterX + (i % columns - (columns - 1) / 2d) * pitchX;
            double y = request.CenterY + (i / columns - (rows - 1) / 2d) * pitchY;
            if (Math.Abs(x) + sizes[i].Width / 2 > 10000 || Math.Abs(y) + sizes[i].Height / 2 > 10000)
                throw new InvalidDataException(EditorLocalization.Get("BatchSpriteBounds"));
            string stem = Path.GetFileNameWithoutExtension(assets[i].Entry.RelativePath).Trim();
            if (string.IsNullOrWhiteSpace(stem)) stem = EditorLocalization.Get("BatchSpriteDefaultName");
            if (stem.Length > GroupRenamePlan.MaximumNameLength - 12)
            {
                stem = stem[..(GroupRenamePlan.MaximumNameLength - 12)];
                if (char.IsHighSurrogate(stem[^1])) stem = stem[..^1];
                stem = stem.Trim();
            }
            string name = stem;
            for (int suffix = 2; !used.Add(name); suffix++) name = $"{stem} ({suffix})";
            result[i] = new(assets[i], name, new ForgeTransform2D(x, y, 0, 1, 1), sizes[i]);
        }
        return new(request, result);
    }

    /// <summary>Create fresh root UUIDs and only sprite/transform components from the exact reviewed plan.</summary>
    internal static ForgeSceneEntity[] Create(SpriteBatchReview review) => review.Rows.Select(row =>
        ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = row.Name },
            row.Transform), row.Asset.Entry.RelativePath)).ToArray();
}
