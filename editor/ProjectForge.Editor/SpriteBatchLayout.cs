using Avalonia;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Exact basket and user-authored grid settings, in world units.</summary>
internal sealed record SpriteBatchRequest(ProjectResourceEntry[] Entries, int Columns, int Gap, double CenterX, double CenterY, bool Collider=false)
{
    internal bool Same(SpriteBatchRequest other) => Columns == other.Columns && Gap == other.Gap &&
        CenterX == other.CenterX && CenterY == other.CenterY && Collider==other.Collider && Entries.SequenceEqual(other.Entries);
}

internal sealed record SpriteBatchAsset(ProjectResourceEntry Entry, string Digest, PixelSize Size);
internal sealed record SpriteBatchRow(SpriteBatchAsset Asset, string Name, ForgeTransform2D Transform, Size Marker);
internal sealed record SpriteBatchReview(SpriteBatchRequest Request, SpriteBatchRow[] Rows);

/// <summary>UI-owned, bounded thumbnails from the same validated snapshots as the exact placement plan.</summary>
internal sealed class SpriteBatchVisualReview(SpriteBatchReview plan,Bitmap[] thumbnails):IDisposable
{
    internal SpriteBatchReview Plan{get;}=plan;
    internal Bitmap[] Thumbnails{get;}=thumbnails;
    private bool _disposed;
    public void Dispose()
    {
        if(_disposed)return;_disposed=true;
        foreach(var bitmap in Thumbnails)bitmap.Dispose();
    }

    /// <summary>Decode at most 128 pixels along the long side; never keep full-sized source bitmaps in the dialog.</summary>
    internal static Bitmap DecodeThumbnail(byte[] bytes,PixelSize size)
    {
        const int limit=128;
        using var stream=new MemoryStream(bytes,writable:false);
        var bitmap=Math.Max(size.Width,size.Height)<=limit?new Bitmap(stream):
            size.Width>=size.Height?Bitmap.DecodeToWidth(stream,limit):Bitmap.DecodeToHeight(stream,limit);
        if(bitmap.PixelSize.Width<=0||bitmap.PixelSize.Height<=0||Math.Max(bitmap.PixelSize.Width,bitmap.PixelSize.Height)>limit)
        {bitmap.Dispose();throw new InvalidDataException(EditorLocalization.Get("BatchSpritePreviewInvalid"));}
        return bitmap;
    }
}

/// <summary>Plan a deterministic nonoverlapping gallery of independent sprite objects, without creating anything.</summary>
internal static class SpriteBatchLayout
{
    internal const int Limit = 32;
    internal const int MaximumSceneObjects=2048;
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
        if(scene.Entities.Length>MaximumSceneObjects-assets.Length)
            throw new InvalidDataException(EditorLocalization.Get("BatchSpriteSceneLimit"));
        var sizes = assets.Select(asset => SpritePreviewGeometry.BaseSize(asset.Size)).ToArray();
        if(request.Collider&&sizes.Any(size=>size.Width<0.1||size.Height<0.1))
            throw new InvalidDataException(EditorLocalization.Get("BatchSpriteColliderInvalid"));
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

    /// <summary>Create fresh roots from the exact plan, optionally with a rectangular collider matching sprite bounds.</summary>
    internal static ForgeSceneEntity[] Create(SpriteBatchReview review) => review.Rows.Select(row =>
    {
        var entity=ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=row.Name},
            row.Transform),row.Asset.Entry.RelativePath);
        return review.Request.Collider?SceneBox2D.Write(entity,new SceneBox2D(row.Marker.Width,row.Marker.Height)):entity;
    }).ToArray();
}
