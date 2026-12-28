using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Shared bounded, read-only pixel validation for imported and exported sprite files.</summary>
internal static class SpriteImageValidation
{
    // Match the existing per-file runtime texture limit, not the aggregate runtime cache budget.
    internal const long MaxRuntimeFileBytes = 64L * 1024 * 1024;

    /// <summary>Open one regular, already resolved file; validate length and dimensions before decoding.
    /// Import requires a matching encoded extension; export retains the runtime's decoder-supported formats.</summary>
    internal static void Validate(string path, long maxFileBytes, string? requiredExtension = null)
    {
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (input.Length <= 0 || input.Length > maxFileBytes)
            throw new InvalidDataException("Image file is empty or exceeds its allowed size.");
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
