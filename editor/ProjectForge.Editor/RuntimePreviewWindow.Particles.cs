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
    // Lazily allocated; never published to the retained canvas or native command consumers.
    private ParticleSnapshot[]? _particleScratch;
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

    /// <summary>Filter the live snapshot by view and the renderer's explicit, bounded particle capacity.</summary>
    private ParticleSnapshot[] ParticlesForView(Rect visible, int capacity)
    {
        capacity = Math.Clamp(capacity, 0, ParticleSimulation.ParticleLimit);
        if (capacity == 0 || _runtimeService.ParticleCount == 0) return [];
        var scratch = _particleScratch ??= new ParticleSnapshot[ParticleSimulation.ParticleLimit];
        int length = _runtimeService.CopyParticleSnapshotTo(scratch), kept = 0;
        for (int i = 0; i < length && kept < capacity; i++)
        {
            var p = scratch[i];
            if (visible.Intersects(new Rect(p.X - p.Size / 2.0, p.Y - p.Size / 2.0, p.Size, p.Size)))
                scratch[kept++] = p;
        }
        // Publish only the visible copy. Subsequent camera redraws and native selection can
        // reuse scratch without modifying a frame already held by ParticleCanvas.
        return scratch.AsSpan(0, kept).ToArray();
    }

    /// <summary>Native commands still reserve their bounded slots for actual sprite, tile and light submissions.</summary>
    private ParticleSnapshot[] NativeParticlesForView(Rect visible, int reserved) =>
        ParticlesForView(visible, _commands.Length - reserved);

#if FORGE_EDITOR_TEST
    /// <summary>Exercise the exact native selection/budget path without requiring a graphics device.</summary>
    internal int NativeParticleCountForTest(Rect visible, int reserved) =>
        NativeParticlesForView(visible, reserved).Length;
#endif

    /// <summary>Draw particles between entity sprites and foreground tiles, matching the native draw order.</summary>
    private void DrawParticles()
    {
        if (_runtimeService.ParticleCount == 0) { _particleLayer = null; return; }
        var center = CameraCenter;
        var view = _canvas.Bounds;
        double zoom = CameraZoom;
        var visible = new Rect(center.X - view.Width / (2 * zoom), center.Y - view.Height / (2 * zoom),
            view.Width / zoom, view.Height / zoom);
        // Avalonia draws this bounded independent layer without submitting native
        // sprite commands. Off-camera entities, tiles and lights must not consume
        // its simulation particle budget or cause visible effects to disappear.
        var particles = ParticlesForView(visible, ParticleSimulation.ParticleLimit);
        if (particles.Length == 0) { _particleLayer = null; return; }
        _particleLayer ??= new ParticleCanvas(particles, center, zoom) { IsHitTestVisible = false };
        _particleLayer.Width = view.Width;
        _particleLayer.Height = view.Height;
        _particleLayer.SetFrame(particles, center, zoom);
        _visualFrame.Add(_particleLayer);
    }
}
