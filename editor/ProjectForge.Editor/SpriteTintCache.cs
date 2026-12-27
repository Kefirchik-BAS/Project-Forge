using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ProjectForge.Editor;

/// <summary>Owns bounded, derived CPU images for multiplicative RGB tint; source assets and alpha are never modified.</summary>
internal sealed class SpriteTintCache(long budget = 128L * 1024 * 1024, int entryLimit = 512) : IDisposable
{
    private readonly Dictionary<(Bitmap Source, int Rgb), (Bitmap Image, long Bytes)> _images = new();
    private HashSet<(Bitmap Source, int Rgb)> _used = new();
    private HashSet<(Bitmap Source, int Rgb)> _previousUsed = new();
    private long _bytes;
    internal int Count => _images.Count;

    /// <summary>Protect the new frame, and optionally the still-attached previous frame until reconciliation.</summary>
    internal void BeginFrame(bool retainPrevious = false)
    {
        _previousUsed.Clear();
        if (retainPrevious) (_previousUsed, _used) = (_used, _previousUsed);
        _used.Clear();
    }

    /// <summary>Release protection of old-only images after the previous controls have been updated or removed.</summary>
    internal void EndFrame() => _previousUsed.Clear();

    /// <summary>White uses the original image, other colors reuse a derived image; null explicitly reports capacity or format failure.</summary>
    internal Bitmap? Get(Bitmap source, int rgb)
    {
        if (rgb == 0xFFFFFF) return source;
        if (rgb is < 0 or > 0xFFFFFF ||
            (source.Format != PixelFormat.Bgra8888 && source.Format != PixelFormat.Rgba8888)) return null;
        var key = (source, rgb);
        if (_images.TryGetValue(key, out var existing))
        {
            _used.Add(key);
            return existing.Image;
        }
        long bytes = (long)source.PixelSize.Width * source.PixelSize.Height * 4;
        if (bytes <= 0 || bytes > budget || entryLimit <= 0) return null;
        // Most misses still fit. Under pressure reclaim only the necessary eligible entries,
        // in the same dictionary order as the old eager Where/ToArray. .NET 10 Dictionary.Remove
        // preserves an active enumerator; nothing is added until this scan has completed.
        // Never dispose a resource still used by either the current or attached prior frame.
        if (_bytes + bytes > budget || _images.Count >= entryLimit)
            foreach (var old in _images.Keys)
            {
                if (_used.Contains(old) || _previousUsed.Contains(old)) continue;
                Remove(old);
                if (_bytes + bytes <= budget && _images.Count < entryLimit) break;
            }
        if (_bytes + bytes > budget || _images.Count >= entryLimit) return null;
        WriteableBitmap? output = null;
        try
        {
            var size = source.PixelSize;
            output = new WriteableBitmap(size, source.Dpi, source.Format, source.AlphaFormat);
            using (var buffer = output.Lock())
            {
                if (buffer.Format != source.Format || output.AlphaFormat != source.AlphaFormat)
                    throw new NotSupportedException("The bitmap backend cannot preserve this sprite pixel format.");
                source.CopyPixels(new PixelRect(0, 0, size.Width, size.Height),
                    buffer.Address, checked(buffer.RowBytes * size.Height), buffer.RowBytes);
                Multiply(buffer, size, rgb, source.Format == PixelFormat.Bgra8888);
            }
            _images.Add(key, (output, bytes));
            _used.Add(key);
            _bytes += bytes;
            return output;
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or NotSupportedException)
        {
            output?.Dispose();
            return null;
        }
    }

    /// <summary>Multiplies stored RGB by tint while leaving alpha identical, valid for either straight or premultiplied images.</summary>
    private static unsafe void Multiply(ILockedFramebuffer buffer, PixelSize size, int rgb, bool bgra)
    {
        int r = (rgb >> 16) & 255, g = (rgb >> 8) & 255, b = rgb & 255;
        int first = bgra ? b : r, third = bgra ? r : b;
        for (int y = 0; y < size.Height; y++)
        {
            var row = new Span<byte>((void*)IntPtr.Add(buffer.Address, y * buffer.RowBytes), size.Width * 4);
            for (int i = 0; i < row.Length; i += 4)
            {
                row[i] = (byte)((row[i] * first + 127) / 255);
                row[i + 1] = (byte)((row[i + 1] * g + 127) / 255);
                row[i + 2] = (byte)((row[i + 2] * third + 127) / 255);
            }
        }
    }

    /// <summary>Invalidates all derivatives of a source after its controls have been detached.</summary>
    internal void RemoveSource(Bitmap source)
    {
        foreach (var key in _images.Keys.Where(k => ReferenceEquals(k.Source, source)).ToArray()) Remove(key);
    }

    /// <summary>Releases one derived bitmap and its memory budget.</summary>
    private void Remove((Bitmap Source, int Rgb) key)
    {
        if (!_images.Remove(key, out var entry)) return;
        _used.Remove(key);
        _previousUsed.Remove(key);
        _bytes -= entry.Bytes;
        entry.Image.Dispose();
    }

    /// <summary>Releases all derived bitmaps; does not own source assets and may be reused after a project switch.</summary>
    public void Dispose()
    {
        foreach (var entry in _images.Values) entry.Image.Dispose();
        _images.Clear();
        _used.Clear();
        _previousUsed.Clear();
        _bytes = 0;
    }
}
