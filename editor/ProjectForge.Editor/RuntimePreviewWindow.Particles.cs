using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>One noninteractive visual layer, shared snapshot semantics with the native white-texture quads.</summary>
internal sealed class ParticleCanvas(ParticleSnapshot[] particles, Point center, double zoom) : Control
{
    internal int Count => particles.Length;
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
            context.DrawRectangle(brush, null, rect);
        }
    }
}

internal sealed partial class RuntimePreviewWindow
{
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
        if (_runtimeService.ParticleCount == 0) return;
        var center = CameraCenter;
        var view = _canvas.Bounds;
        double zoom = CameraZoom;
        var visible = new Rect(center.X - view.Width / (2 * zoom), center.Y - view.Height / (2 * zoom),
            view.Width / zoom, view.Height / zoom);
        var map = _runtimeService.TileMap;
        int reserved = _lastSnapshot.Count(_runtimeService.ShouldDrawRuntimeSprite) +
            map.Visible(visible, false).Count() + map.Visible(visible, true).Count() + (LightPixels(visible) is null ? 0 : 1);
        var particles = ParticlesForView(visible, reserved);
        if (particles.Length > 0) _canvas.Children.Add(new ParticleCanvas(particles, center, zoom)
        {
            Width = view.Width, Height = view.Height, IsHitTestVisible = false
        });
    }
}
