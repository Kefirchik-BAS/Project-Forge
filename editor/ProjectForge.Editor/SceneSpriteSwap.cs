using Avalonia;
using SkiaSharp;
using System.Security.Cryptography;

namespace ProjectForge.Editor;

/// <summary>One reviewed base-sprite reference; a region mismatch blocks the entire proposed edit.</summary>
internal sealed record SpriteSwapRow(Guid Id, string Name, TileSourceRect? Region, string? Exclusion)
{
    internal bool Eligible => Exclusion is null;
}

/// <summary>Exact destination image bytes and the complete current-scene object review.</summary>
internal sealed record SpriteSwapReview(ProjectResourceEntry Target, string Digest, PixelSize Size, byte[] Bytes, SpriteSwapRow[] Rows)
{
    internal bool CanApply => Rows.Any(row => row.Eligible) && !Rows.Any(row => row.Exclusion == "SpriteSwapRegionBlocked");
}

/// <summary>Build and apply an explicit in-memory base-sprite substitution without changing files or component order.</summary>
internal static class SceneSpriteSwap
{
    /// <summary>Read one bounded, regular, currently available sprite and decode its actual reviewed bytes.</summary>
    internal static async Task<(byte[] Bytes, string Digest, PixelSize Size)> ReadTargetAsync(string root, ProjectResourceEntry target)
    {
        if (target.Kind != ProjectResourceKind.Sprite || !ProjectResourceCatalog.IsAvailable(root, target) ||
            ProjectSpritePath.Resolve(root, target.RelativePath) is not { } path)
            throw new InvalidDataException(EditorLocalization.Get("SpriteSwapUnavailable"));
        await using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 8192, useAsync: true);
        long length = input.Length;
        if (length is <= 0 or > 32L * 1024 * 1024)
            throw new InvalidDataException(EditorLocalization.Get("SpriteSwapUnavailable"));
        byte[] bytes = new byte[checked((int)length)];
        await input.ReadExactlyAsync(bytes).ConfigureAwait(false);
        if (input.ReadByte() != -1 || input.Length != length || !ProjectResourceCatalog.IsAvailable(root, target))
            throw new IOException(EditorLocalization.Get("SpriteSwapChanged"));
        using var encoded = new MemoryStream(bytes, writable: false);
        using var codec = SKCodec.Create(encoded) ?? throw new InvalidDataException(EditorLocalization.Get("SpriteSwapUnavailable"));
        var info = codec.Info;
        if (info.Width is <= 0 or > 8192 || info.Height is <= 0 or > 8192 ||
            (long)info.Width * info.Height > 64_000_000)
            throw new InvalidDataException(EditorLocalization.Get("SpriteSwapUnavailable"));
        var outputInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888,
            info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
        using var decoded = new SKBitmap(outputInfo);
        if (decoded.GetPixels() == IntPtr.Zero || codec.GetPixels(outputInfo, decoded.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException(EditorLocalization.Get("SpriteSwapUnavailable"));
        return (bytes, Convert.ToHexString(SHA256.HashData(bytes)), new PixelSize(info.Width, info.Height));
    }

    /// <summary>Classify exact source references; preserve protected or coupled visual states without guessing intent.</summary>
    internal static SpriteSwapRow[] Rows(ForgeSceneManifest scene, string source, PixelSize size, IReadOnlySet<Guid> fixedIds, IReadOnlySet<Guid> hiddenIds)
    {
        return scene.Entities.Where(entity => ForgeSceneSprite2D.ReadAssetPath(entity) == source).Select(entity =>
        {
            var region = SceneSpriteRegion.Read(entity);
            string? reason = fixedIds.Contains(entity.Id) || hiddenIds.Contains(entity.Id) ? "SpriteSwapProtected" :
                entity.PrefabInstance is not null ? "SpriteSwapLinked" :
                SceneAnimationLibrary.Read(entity) is not null ? "SpriteSwapAnimated" :
                region is { } crop && !crop.Fits(size) ? "SpriteSwapRegionBlocked" : null;
            return new SpriteSwapRow(entity.Id, entity.Name, region, reason);
        }).ToArray();
    }

    /// <summary>Replace only the path field, retaining original entity and component identities, order, atlas, and all other data.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene, string source, SpriteSwapReview review)
    {
        if (!review.CanApply || source == review.Target.RelativePath || !ForgeSceneSprite2D.IsValidAssetPath(review.Target.RelativePath))
            return scene;
        var ids = review.Rows.Where(row => row.Eligible).Select(row => row.Id).ToHashSet();
        if (scene.Entities.Count(entity => ids.Contains(entity.Id) && ForgeSceneSprite2D.ReadAssetPath(entity) == source) != ids.Count)
            throw new InvalidDataException(EditorLocalization.Get("SpriteSwapChanged"));
        return scene with { Entities = scene.Entities.Select(entity => !ids.Contains(entity.Id) ? entity :
            entity with { Components = entity.Components.Select(component => component.TypeId != "forge.sprite2d" ? component :
                component with { Data = new(component.Data) { ["asset_path"] = review.Target.RelativePath } }).ToArray() }).ToArray() };
    }
}
