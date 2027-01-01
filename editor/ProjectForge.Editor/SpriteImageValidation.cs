using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Shared bounded, read-only pixel validation for imported and exported sprite files.</summary>
internal static class SpriteImageValidation
{
    // Match the existing per-file runtime texture limit, not the aggregate runtime cache budget.
    internal const long MaxRuntimeFileBytes = 64L * 1024 * 1024;

    /// <summary>Read a bounded encoded snapshot from one already resolved regular file.
    /// Check the exact same bytes' dimensions and available decoded budget before
    /// the original Avalonia decoder can allocate pixels.</summary>
    internal static Avalonia.Media.Imaging.Bitmap LoadBoundedBitmap(string path, long maxFileBytes,
        int maxSide = 8192, long maxDecodedBytes = long.MaxValue)
    {
        return DecodeBoundedBitmap(ReadBoundedEncoded(path, maxFileBytes), maxSide, maxDecodedBytes);
    }

    /// <summary>Read the exact bounded encoded snapshot once, without decoding pixels.</summary>
    internal static byte[] ReadBoundedEncoded(string path, long maxFileBytes)
    {
        byte[] encoded;
        using (var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            long length = input.Length;
            if (length <= 0 || length > maxFileBytes || length > int.MaxValue)
                throw new InvalidDataException("Image file is empty or exceeds its allowed size.");
            encoded = new byte[checked((int)length)];
            input.ReadExactly(encoded);
            if (input.ReadByte() != -1 || input.Length != length)
                throw new IOException("Image changed while being read.");
        }
        return encoded;
    }

    /// <summary>Decode exactly the caller's validated bounded snapshot, preserving all pixel limits.</summary>
    internal static Avalonia.Media.Imaging.Bitmap DecodeBoundedBitmap(byte[] encoded,
        int maxSide = 8192, long maxDecodedBytes = long.MaxValue)
    {
        // Both readers see the same bounded immutable snapshot, not a reopened path.
        // SKCodec only reads the header here; no output bitmap is allocated.
        using (var header = new MemoryStream(encoded, writable: false))
        using (var codec = SKCodec.Create(header) ?? throw new InvalidDataException("The image could not be decoded."))
            RequireBitmapDimensions(codec.Info.Width, codec.Info.Height, maxSide, maxDecodedBytes);

        using var source = new MemoryStream(encoded, writable: false);
#if FORGE_EDITOR_TEST
        _bitmapDecodeAttempts++;
#endif
        var bitmap = new Avalonia.Media.Imaging.Bitmap(source);
        try
        {
            RequireBitmapDimensions(bitmap.PixelSize.Width, bitmap.PixelSize.Height, maxSide, maxDecodedBytes);
            return bitmap;
        }
        catch
        {
            bitmap.Dispose();
            throw;
        }
    }

    /// <summary>Preserve the existing editor/runtime pixel and decoded-byte limits before and after decoding.</summary>
    private static void RequireBitmapDimensions(int width, int height, int maxSide, long maxDecodedBytes)
    {
        if (width <= 0 || height <= 0 || width > maxSide || height > maxSide ||
            (long)width * height > 64_000_000)
            throw new InvalidDataException("Image dimensions exceed the decoding limits.");
        if ((long)width * height * 4 > maxDecodedBytes)
            throw new InvalidDataException("Image exceeds the remaining decoded texture budget.");
    }

#if FORGE_EDITOR_TEST
    // Actual full decoder attempts on the calling thread, not header inspection or background UI work.
    [ThreadStatic] private static int _bitmapDecodeAttempts;
    internal static int BitmapDecodeAttemptsForTests => _bitmapDecodeAttempts;
#endif

    /// <summary>Open one regular, already resolved file; validate length and dimensions before decoding.
    /// Import requires a matching encoded extension; export retains the runtime's decoder-supported formats.</summary>
    internal static void Validate(string path, long maxFileBytes, string? requiredExtension = null)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length <= 0 || input.Length > maxFileBytes)
            throw new InvalidDataException("Image file is empty or exceeds its allowed size.");
        ValidateStream(input, requiredExtension);
    }

    /// <summary>Validate the exact encoded snapshot that will be shown and eventually imported.</summary>
    internal static void ValidateEncoded(byte[] encoded, long maxFileBytes, string requiredExtension)
    {
        if (encoded.Length <= 0 || encoded.LongLength > maxFileBytes)
            throw new InvalidDataException("Image file is empty or exceeds its allowed size.");
        using var input = new MemoryStream(encoded, writable: false);
        ValidateStream(input, requiredExtension);
    }

    /// <summary>Inspect the complete pixel data, sharing format and size checks for files and snapshots.</summary>
    private static void ValidateStream(Stream input, string? requiredExtension)
    {
        using var codec = SKCodec.Create(input) ?? throw new InvalidDataException("The image could not be decoded.");
        if (requiredExtension is not null)
        {
            var format = requiredExtension.Equals(".png", StringComparison.OrdinalIgnoreCase)
                ? SKEncodedImageFormat.Png : SKEncodedImageFormat.Jpeg;
            if (codec.EncodedFormat != format)
                throw new InvalidDataException("Image contents do not match its file extension.");
        }
        var info = codec.Info;
        if (info.Width is <= 0 or > 8192 || info.Height is <= 0 or > 8192 ||
            (long)info.Width * info.Height > 64_000_000)
            throw new InvalidDataException("Image exceeds the 8192 × 8192 / 64 million pixel limit.");
        var outputInfo = new SKImageInfo(info.Width, info.Height, SKColorType.Rgba8888,
            info.AlphaType == SKAlphaType.Opaque ? SKAlphaType.Opaque : SKAlphaType.Premul);
        using var bitmap = new SKBitmap(outputInfo);
        if (bitmap.GetPixels() == IntPtr.Zero || codec.GetPixels(outputInfo, bitmap.GetPixels()) != SKCodecResult.Success)
            throw new InvalidDataException("Image pixel data is incomplete or invalid.");
    }
}
