using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Dictionary<string, ulong> _gpuTextures = new(StringComparer.OrdinalIgnoreCase);
    private readonly ForgeSpriteDraw[] _commands = new ForgeSpriteDraw[4096];
    private long _textureBytes;
    internal int SubmittedSprites { get; private set; }
    internal bool UploadedImage => _gpuTextures.Keys.Any(path => path.Length > 0);

    /// <summary>Converts a decoded asset once to straight-alpha RGBA and caches its device handle.</summary>
    private unsafe ulong TextureFor(string path, Bitmap? bitmap)
    {
        if (_gpuTextures.TryGetValue(path, out var existing)) return existing;
        var size = bitmap?.PixelSize ?? new PixelSize(1, 1);
        var bytes = checked(size.Width * size.Height * 4);
        if (_textureBytes + bytes > 256L * 1024 * 1024)
            throw new InvalidOperationException("GPU preview texture budget exceeded (256 MiB).");
        byte[] pixels = [255, 255, 255, 255];
        if (bitmap is not null)
        {
            pixels = new byte[bytes];
            if (bitmap.Format != PixelFormat.Bgra8888 && bitmap.Format != PixelFormat.Rgba8888)
                throw new NotSupportedException($"Unsupported pixel format: {bitmap.Format}");
            fixed (byte* data = pixels)
                bitmap.CopyPixels(new PixelRect(0, 0, size.Width, size.Height), (IntPtr)data, bytes, size.Width * 4);
            var bgra = bitmap.Format == PixelFormat.Bgra8888;
            var premultiplied = bitmap.AlphaFormat == AlphaFormat.Premul;
            for (int i = 0; i < bytes; i += 4)
            {
                if (bgra) (pixels[i], pixels[i + 2]) = (pixels[i + 2], pixels[i]);
                int alpha = pixels[i + 3];
                if (!premultiplied || alpha == 0 || alpha == 255) continue;
                for (int channel = i; channel < i + 3; channel++)
                    pixels[channel] = (byte)Math.Min(255, (pixels[channel] * 255 + alpha / 2) / alpha);
            }
        }
        var texture = _runtimeService.UploadSprite((uint)size.Width, (uint)size.Height, pixels);
        _gpuTextures.Add(path, texture);
        _textureBytes += bytes;
        return texture;
    }

    /// <summary>Uploads missing assets before opening the frame, preserving ECS snapshot order.</summary>
    private void RenderSprites()
    {
        try
        {
            if (_lastSnapshot.Count(item => item.Visible) > _commands.Length)
                throw new InvalidOperationException("GPU preview limit exceeded (4096 sprites).");
            int count = 0;
            var center = CameraCenter;
            foreach (var item in _lastSnapshot)
            {
                if (!item.Visible) continue;
                var t = item.Transform;
                var appearance = item.Presentation ?? SceneSpritePresentation.Default;
                var position = appearance.Position(t, center);
                var image = item.SpriteAssetPath is null ? null : GetBitmap(item.SpriteAssetPath);
                var ratio = image is null ? 1 : image.PixelSize.Width / (double)image.PixelSize.Height;
                double width = image is null ? 64 : Math.Min(128, 64 * Math.Max(1, ratio));
                double height = image is null ? 36 : Math.Min(128, 64 * Math.Max(1, 1 / ratio));
                if (image is not null)
                {
                    width = Math.Min(width, height * ratio);
                    height = width / ratio;
                }
                _commands[count++] = new ForgeSpriteDraw
                {
                    Texture = TextureFor(image is null ? "" : item.SpriteAssetPath!, image),
                    X = (float)position.X, Y = (float)position.Y,
                    Width = (float)(width * t.ScaleX), Height = (float)(height * t.ScaleY),
                    Degrees = (float)t.RotationDegrees, Layer = 0, Flags = 0,
                    Rgba = (image is not null ? 0xFFFFFF00u : item.SpriteAssetPath is null ? 0x28617E00u : 0xC8565600u) | appearance.AlphaByte
                };
            }
            _runtimeService.RenderNativeFrame((float)center.X, (float)center.Y, (float)CameraZoom, _commands, count);
            SubmittedSprites = count;
        }
        catch (Exception error)
        {
            SubmittedSprites = 0;
            ShowNativeRendererUnavailable(error.Message);
        }
    }
}
