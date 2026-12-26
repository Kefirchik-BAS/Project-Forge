using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>One noninteractive visual layer, shared silhouette and snapshot semantics with native white-mask quads.</summary>
internal sealed class ParticleCanvas(ParticleSnapshot[] particles, Point center, double zoom) : Control
{
    internal int Count => particles.Length;

    /// <summary>Replace the immutable particle snapshot and redraw only this layer.</summary>
    internal void SetFrame(ParticleSnapshot[] snapshot, Point camera, double scale)
    {
        particles = snapshot;
        center = camera;
        zoom = scale;
        InvalidateVisual();
    }
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        foreach (var p in particles)
        {
            double size = p.Size * zoom;
            var rect = new Rect(Bounds.Width / 2 + (p.X - center.X) * zoom - size / 2,
                Bounds.Height / 2 + (p.Y - center.Y) * zoom - size / 2, size, size);
            var brush = new SolidColorBrush(Color.FromArgb((byte)p.Rgba, (byte)(p.Rgba >> 24),
                (byte)(p.Rgba >> 16), (byte)(p.Rgba >> 8)));
            if (p.Shape == ParticleShape.Circle) context.DrawEllipse(brush, null, rect);
            else if (p.Shape == ParticleShape.Diamond)
            {
                double side = size / Math.Sqrt(2);
                using (context.PushTransform(Matrix.CreateRotation(Math.PI / 4, rect.Center)))
                    context.DrawRectangle(brush, null, new Rect(rect.Center.X - side / 2, rect.Center.Y - side / 2, side, side));
            }
            else context.DrawRectangle(brush, null, rect);
        }
    }
}

internal sealed partial class RuntimePreviewWindow
{
    private readonly Dictionary<ParticleShape, ulong> _particleTextures = new();
    private ParticleCanvas? _particleLayer;
    /// <summary>Diagnostic handle: zero before upload or after renderer teardown.</summary>
    internal ulong NativeParticleMaskHandle(ParticleShape shape) => _particleTextures.GetValueOrDefault(shape);

    /// <summary>Uploads each built-in curved/angled mask once per renderer, under the existing texture budget.</summary>
    private ulong NativeParticleTexture(ParticleShape shape)
    {
        if (shape == ParticleShape.Square) return TextureFor("", null);
        if (_particleTextures.TryGetValue(shape, out ulong handle)) return handle;
        byte[] pixels = ParticleShapeRaster.CreateRgba(shape);
        if (_textureBytes + pixels.Length > 256L * 1024 * 1024)
            throw new InvalidOperationException("GPU preview texture budget exceeded (256 MiB).");
        handle = _runtimeService.UploadSprite(ParticleShapeRaster.Resolution, ParticleShapeRaster.Resolution, pixels);
        _particleTextures.Add(shape, handle);
        _textureBytes += pixels.Length;
        return handle;
    }

    /// <summary>Uses the shared view rectangle and leaves space for every authored sprite and tile before cosmetic particles.</summary>
    private ParticleSnapshot[] ParticlesForView(Rect visible, int reserved)
    {
        int capacity = Math.Clamp(_commands.Length - reserved, 0, ParticleSimulation.ParticleLimit);
        if (capacity == 0 || _runtimeService.ParticleCount == 0) return [];
        return _runtimeService.CaptureParticles().Where(p => visible.Intersects(
            new Rect(p.X - p.Size / 2.0, p.Y - p.Size / 2.0, p.Size, p.Size))).Take(capacity).ToArray();
    }

    /// <summary>Draw particles between entity sprites and foreground tiles, matching the native draw order.</summary>
    private void DrawParticles()
    {
        if (_runtimeService.ParticleCount == 0) { _particleLayer = null; return; }
        var center = CameraCenter;
        var view = _canvas.Bounds;
        double zoom = CameraZoom;
        var visible = new Rect(center.X - view.Width / (2 * zoom), center.Y - view.Height / (2 * zoom),
            view.Width / zoom, view.Height / zoom);
        var map = _runtimeService.TileMap;
        int reserved = _lastSnapshot.Count(_runtimeService.ShouldDrawRuntimeSprite) +
            map.Visible(visible, false).Count() + map.Visible(visible, true).Count() + (LightPixels(visible) is null ? 0 : 1);
        var particles = ParticlesForView(visible, reserved);
        if (particles.Length == 0) { _particleLayer = null; return; }
        _particleLayer ??= new ParticleCanvas(particles, center, zoom) { IsHitTestVisible = false };
        _particleLayer.Width = view.Width;
        _particleLayer.Height = view.Height;
        _particleLayer.SetFrame(particles, center, zoom);
        _visualFrame.Add(_particleLayer);
    }
}
