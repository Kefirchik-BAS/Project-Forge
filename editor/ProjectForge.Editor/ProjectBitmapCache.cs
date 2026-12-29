using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Owns decoded project-local textures, with one shared path and memory policy for all preview surfaces.</summary>
internal sealed class ProjectBitmapCache : IDisposable
{
    private readonly string _directory;
    private readonly long _budget;
    private readonly Dictionary<string, Bitmap> _bitmaps;
    private readonly HashSet<string> _invalidAssets;
    private long _decodedBitmapBytes;

    /// <summary>Creates a cache scoped to a verified project directory; no file is decoded until requested.</summary>
    internal ProjectBitmapCache(string directory, long budget, bool exactPathIdentity = false)
    {
        _directory = Path.GetFullPath(directory);
        _budget = budget;
        // The HUD authoring draft can contain separately authored case-distinct paths.
        // Other existing cache surfaces retain their prior case-insensitive policy.
        var comparer = exactPathIdentity ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
        _bitmaps = new(comparer);
        _invalidAssets = new(comparer);
    }

    /// <summary>Inspect only an already decoded image; authoring preflight must not decode or remember a miss.</summary>
    internal Bitmap? FindCached(string assetPath) => _bitmaps.GetValueOrDefault(assetPath);

    /// <summary>Returns a cache-owned bitmap or null for missing, invalid, oversized or inaccessible input.</summary>
    internal Bitmap? Get(string assetPath)
    {
        if (_bitmaps.TryGetValue(assetPath, out var cached))
        {
            return cached;
        }
        if (_invalidAssets.Contains(assetPath) || !ForgeSceneSprite2D.IsValidAssetPath(assetPath))
        {
            return null;
        }

        try
        {
            var fullPath = ProjectSpritePath.Resolve(_directory, assetPath);
            if (fullPath is null)
            {
                _invalidAssets.Add(assetPath);
                return null;
            }

            var bitmap = SpriteImageValidation.LoadBoundedBitmap(fullPath,
                SpriteImageValidation.MaxRuntimeFileBytes, maxDecodedBytes: _budget - _decodedBitmapBytes);

            var decodedBytes = (long)bitmap.PixelSize.Width * bitmap.PixelSize.Height * 4;
            if (_decodedBitmapBytes + decodedBytes > _budget)
            {
                bitmap.Dispose();
                _invalidAssets.Add(assetPath);
                return null;
            }
            _decodedBitmapBytes += decodedBytes;
            _bitmaps.Add(assetPath, bitmap);
            return bitmap;
        }
        catch
        {
            _invalidAssets.Add(assetPath);
            return null;
        }
    }

    /// <summary>Releases every decoded image; the presentation controls do not own these bitmaps.</summary>
    public void Dispose()
    {
        foreach (var bitmap in _bitmaps.Values) bitmap.Dispose();
        _bitmaps.Clear();
        _invalidAssets.Clear();
        _decodedBitmapBytes = 0;
    }
}
