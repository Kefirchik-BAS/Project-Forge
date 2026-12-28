using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Missing static box collider request, independent of existing shapes and dynamics.</summary>
internal readonly record struct GroupColliderRequest(bool FitSprite, double Width, double Height, int Layer)
{
    internal bool IsValid => Layer is >= 1 and <= 8 && (FitSprite ||
        double.IsFinite(Width) && double.IsFinite(Height) && Width is >= 0.1 and <= 20000 && Height is >= 0.1 and <= 20000);
}

internal sealed record GroupColliderRow(Guid Id, string Name, SceneBox2D? Box, bool Existing, string? Blocked,
    string? Asset = null, string? Digest = null, PixelSize? Pixels = null, TileSourceRect? Region = null);
internal sealed record GroupColliderReview(GroupColliderRequest Request, GroupColliderRow[] Rows)
{
    internal bool CanApply => Rows.Any(row => row.Box.HasValue) && Rows.All(row => row.Blocked is null);
}

/// <summary>Review newly added local rectangles; never replace any existing collider or edit its graph/physics.</summary>
internal static class GroupColliderPlan
{
    internal const int Limit = 256;
    private const int ImageLimit = 32;
    private const long ByteLimit = 64L * 1024 * 1024;

    /// <summary>Fit identical direct sprite assets once, using strict actual bytes and the exact atlas crop per object.</summary>
    internal static async Task<GroupColliderReview> InspectAsync(string root, ForgeSceneEntity[] entities,
        GroupColliderRequest request, IReadOnlySet<Guid> locked, IReadOnlySet<Guid> hidden, CancellationToken token)
    {
        if (!request.IsValid || entities.Length is < 2 or > Limit)
            throw new InvalidDataException(EditorLocalization.Get("GroupColliderInvalid"));
        Dictionary<string, (string Digest, PixelSize Size)?> images = new(StringComparer.Ordinal);
        long bytes = 0;
        var rows = new List<GroupColliderRow>();
        foreach (var entity in entities)
        {
            token.ThrowIfCancellationRequested();
            bool existing = SceneBox2D.Read(entity).HasValue;
            string? blocked = locked.Contains(entity.Id) || hidden.Contains(entity.Id) ? "GroupColliderProtected" :
                entity.PrefabInstance is not null ? "GroupColliderLinked" : null;
            if (existing || blocked is not null)
            { rows.Add(new(entity.Id, entity.Name, null, existing, blocked)); continue; }
            if (!request.FitSprite)
            {
                rows.Add(new(entity.Id, entity.Name, new SceneBox2D(request.Width, request.Height, Layer: request.Layer), false, null));
                continue;
            }

            string? asset = ForgeSceneSprite2D.ReadAssetPath(entity);
            var region = SceneSpriteRegion.Read(entity);
            if (SceneAnimationLibrary.Read(entity) is not null)
            { rows.Add(new(entity.Id, entity.Name, null, false, "GroupColliderAnimated", asset, Region: region)); continue; }
            if (asset is null || !ForgeSceneSprite2D.IsValidAssetPath(asset))
            { rows.Add(new(entity.Id, entity.Name, null, false, "GroupColliderSpriteMissing", asset, Region: region)); continue; }
            if (!images.TryGetValue(asset, out var image))
            {
                if (images.Count >= ImageLimit)
                    throw new InvalidDataException(EditorLocalization.Get("GroupColliderImageLimit"));
                try
                {
                    var data = await SceneSpriteSwap.ReadTargetAsync(root, new(ProjectResourceKind.Sprite, Path.GetFileName(asset), asset));
                    bytes += data.Bytes.Length;
                    image = (data.Digest, data.Size);
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
                { image = null; }
                if (bytes > ByteLimit) throw new InvalidDataException(EditorLocalization.Get("GroupColliderImageLimit"));
                images.Add(asset, image);
            }
            if (image is not { } valid || region is { } crop && !crop.Fits(valid.Size))
            { rows.Add(new(entity.Id, entity.Name, null, false, "GroupColliderSpriteMissing", asset, Region: region)); continue; }
            var pixels = region is { } r ? new PixelSize(r.Width, r.Height) : valid.Size;
            var dimensions = SpritePreviewGeometry.BaseSize(pixels);
            if (dimensions.Width < 0.1 || dimensions.Height < 0.1)
            { rows.Add(new(entity.Id, entity.Name, null, false, "GroupColliderSpriteMissing", asset, Region: region)); continue; }
            rows.Add(new(entity.Id, entity.Name, new SceneBox2D(dimensions.Width, dimensions.Height, Layer: request.Layer),
                false, null, asset, valid.Digest, valid.Size, region));
        }
        token.ThrowIfCancellationRequested();
        return new(request, rows.ToArray());
    }

    /// <summary>Only add reviewed missing rectangles, retaining the exact existing entity/component references.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene, GroupColliderReview review)
    {
        if (!review.CanApply) return scene;
        var changes = review.Rows.Where(row => row.Box.HasValue).ToDictionary(row => row.Id, row => row.Box!.Value);
        if (scene.Entities.Count(e => changes.ContainsKey(e.Id) && SceneBox2D.Read(e) is null) != changes.Count)
            throw new InvalidDataException(EditorLocalization.Get("GroupColliderChanged"));
        return scene with { Entities = scene.Entities.Select(e => changes.TryGetValue(e.Id, out var shape) ?
            SceneBox2D.Write(e, shape) : e).ToArray() };
    }
}
