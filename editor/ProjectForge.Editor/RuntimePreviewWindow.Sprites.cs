using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using System.Runtime.InteropServices;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Dictionary<string, ulong> _gpuTextures = new(StringComparer.OrdinalIgnoreCase);
    private readonly ForgeSpriteDraw[] _commands = new ForgeSpriteDraw[4096];
    private long _textureBytes;
    internal int SubmittedSprites { get; private set; }
    internal bool UploadedImage => _gpuTextures.Keys.Any(path => path.Length > 0);

    /// <summary>Converts a decoded asset once to straight-alpha RGBA and caches its device handle.</summary>
    private ulong TextureFor(string path, Bitmap? bitmap)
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
            using var staging = new WriteableBitmap(size, new Vector(96, 96), PixelFormat.Rgba8888, AlphaFormat.Unpremul);
            using var target = staging.Lock();
            bitmap.CopyPixels(target, AlphaFormat.Unpremul);
            var stride = size.Width * 4;
            for (int row = 0; row < size.Height; row++)
                Marshal.Copy(target.Address + row * target.RowBytes, pixels, row * stride, stride);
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
            if (_lastSnapshot.Count > _commands.Length)
                throw new InvalidOperationException("GPU preview limit exceeded (4096 sprites).");
            int count = 0;
            foreach (var item in _lastSnapshot)
            {
                var t = item.Transform;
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
                    X = (float)t.PositionX, Y = (float)t.PositionY,
                    Width = (float)(width * t.ScaleX), Height = (float)(height * t.ScaleY),
                    Degrees = (float)t.RotationDegrees, Layer = 0, Flags = 0,
                    Rgba = image is not null ? 0xFFFFFFFFu : item.SpriteAssetPath is null ? 0x28617EFFu : 0xC85656FFu
                };
            }
            _runtimeService.RenderNativeFrame((float)(-_cameraOffset.X / _cameraZoom),
                (float)(-_cameraOffset.Y / _cameraZoom), (float)_cameraZoom, _commands, count);
            SubmittedSprites = count;
        }
        catch (Exception error)
        {
            SubmittedSprites = 0;
            ShowNativeRendererUnavailable(error.Message);
        }
    }
}
