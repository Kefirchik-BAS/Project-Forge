using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly LightMap2D _lightMap = new();
    private WriteableBitmap? _lightBitmap;
    private Image? _lightOverlay;
    private byte[]? _avaloniaLightPixels, _premultipliedLightBuffer;
    private byte[]? _nativeLightPixels;
    private ulong _nativeLightTexture;
    private bool _frameLightReady;
    private Rect _frameLightView;
    private byte[]? _frameLightPixels;
    internal ulong NativeLightHandle => _nativeLightTexture;

    /// <summary>Discard frame-local light references before each software or native redraw.</summary>
    private void BeginLightFrame()
    {
        _frameLightReady = false;
        _frameLightPixels = null;
    }

    /// <summary>Share one live light-mask capture between particle capacity accounting and the overlay.</summary>
    private byte[]? LightPixels(Rect visible)
    {
        if (_frameLightReady && _frameLightView == visible) return _frameLightPixels;
        var sources = _runtimeService.CaptureLights(_lastSnapshot);
        int ambient = _runtimeService.AmbientLight;
        bool castsShadows = sources.Any(source => source.Settings.Intensity != 0 &&
            (ambient != 100 || source.Settings.Tint != 0));
        _frameLightPixels = _lightMap.Get(visible, ambient, sources,
            castsShadows ? _runtimeService.CaptureShadowCasters(_lastSnapshot) : []);
        _frameLightView = visible;
        _frameLightReady = true;
        return _frameLightPixels;
    }

    /// <summary>Converts one immutable straight RGBA mask to the premultiplied BGRA Avalonia bitmap only on changes.</summary>
    private void DrawLighting()
    {
        var center = CameraCenter;
        var size = _canvas.Bounds.Size;
        double zoom = CameraZoom;
        var visible = new Rect(center.X - size.Width / (2 * zoom), center.Y - size.Height / (2 * zoom),
            size.Width / zoom, size.Height / zoom);
        var pixels = LightPixels(visible);
        if (pixels is null)
        {
            _lightOverlay = null;
            return;
        }
        int width=_lightMap.PixelWidth,height=_lightMap.PixelHeight;
        if(_lightBitmap is null||_lightBitmap.PixelSize.Width!=width||_lightBitmap.PixelSize.Height!=height)
        {
            var old=_lightBitmap;
            _lightBitmap=new WriteableBitmap(new PixelSize(width,height),new Vector(96,96),PixelFormat.Bgra8888,AlphaFormat.Premul);
            if(_lightOverlay is not null)_lightOverlay.Source=_lightBitmap;
            old?.Dispose();_avaloniaLightPixels=null;_premultipliedLightBuffer=null;
        }
        bool changed = !ReferenceEquals(pixels, _avaloniaLightPixels);
        if (changed)
        {
            int stride = width * 4;
            var premul = _premultipliedLightBuffer ??= new byte[width * height * 4];
            for (int i = 0; i < pixels.Length; i += 4)
            {
                int alpha = pixels[i + 3];
                premul[i] = (byte)((pixels[i + 2] * alpha + 127) / 255);
                premul[i + 1] = (byte)((pixels[i + 1] * alpha + 127) / 255);
                premul[i + 2] = (byte)((pixels[i] * alpha + 127) / 255);
                premul[i + 3] = (byte)alpha;
            }
            using (var buffer = _lightBitmap.Lock())
                for (int row = 0; row < height; row++)
                    Marshal.Copy(premul, row * stride, IntPtr.Add(buffer.Address, row * buffer.RowBytes), stride);
            _avaloniaLightPixels = pixels;
        }
        // World-only overlay above foreground tiles, before debug shapes; HUD remains outside the world canvas.
        if (_lightOverlay is null)
        {
            _lightOverlay = new Image { Source = _lightBitmap, Stretch = Stretch.Fill,
                IsHitTestVisible = false, Tag = "forge.light-overlay" };
            RenderOptions.SetBitmapInterpolationMode(_lightOverlay, BitmapInterpolationMode.HighQuality);
        }
        _lightOverlay.Width = size.Width;
        _lightOverlay.Height = size.Height;
        if (changed) _lightOverlay.InvalidateVisual();
        _visualFrame.Add(_lightOverlay);
    }

    /// <summary>Reuses the device texture for static masks, replacing/destroying only outside a native frame.</summary>
    private ulong NativeLightTexture(byte[]? pixels)
    {
        if (pixels is null)
        {
            if (_nativeLightTexture != 0) _runtimeService.ReleaseSpriteTexture(_nativeLightTexture);
            _nativeLightTexture = 0; _nativeLightPixels = null;
            return 0;
        }
        if (ReferenceEquals(pixels, _nativeLightPixels) && _nativeLightTexture != 0) return _nativeLightTexture;
        if (_textureBytes + 2L * pixels.Length > 256L * 1024 * 1024)
            throw new InvalidOperationException("GPU preview texture budget exceeded by the light mask.");
        ulong next = _runtimeService.UploadSprite((uint)_lightMap.PixelWidth, (uint)_lightMap.PixelHeight, pixels);
        try
        {
            if (_nativeLightTexture != 0) _runtimeService.ReleaseSpriteTexture(_nativeLightTexture);
        }
        catch
        {
            _runtimeService.ReleaseSpriteTexture(next);
            throw;
        }
        _nativeLightTexture = next;
        _nativeLightPixels = pixels;
        return next;
    }

    /// <summary>Renderer teardown owns all native textures; forget its previous handle and cached bytes.</summary>
    private void ResetNativeLightTexture()
    {
        _nativeLightTexture = 0;
        _nativeLightPixels = null;
    }

    /// <summary>Disposes the managed overlay only when the preview closes, not on every frame.</summary>
    private void DisposeLightBitmap()
    {
        _lightBitmap?.Dispose();
        _lightBitmap = null;
        _avaloniaLightPixels = _premultipliedLightBuffer = null;
    }
}
