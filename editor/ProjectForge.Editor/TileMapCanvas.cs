using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Single noninteractive drawing surface for sparse visible cells, not thousands of Controls or ECS entities.</summary>
internal sealed class TileMapCanvas(SceneTileMap map, Point cameraCenter, double zoom, Func<string, Bitmap?> bitmap, bool foreground=false) : Control
{
    internal bool Foreground => foreground;

    /// <summary>Update viewport geometry without replacing the immutable tile map or re-drawing a stationary view.</summary>
    internal void SetView(Point center, double scale)
    {
        if (cameraCenter == center && zoom == scale) return;
        cameraCenter = center;
        zoom = scale;
        InvalidateVisual();
    }
    /// <summary>Render project-local images at exact grid extents, with missing assets visibly marked.</summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (zoom <= 0 || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var world = new Rect(cameraCenter.X - Bounds.Width / (2 * zoom), cameraCenter.Y - Bounds.Height / (2 * zoom),
            Bounds.Width / zoom, Bounds.Height / zoom);
        foreach (var cell in map.Visible(world,foreground))
        {
            var bounds = map.BoundsOf(cell);
            var dest = new Rect((bounds.X-world.X)*zoom,(bounds.Y-world.Y)*zoom, bounds.Width*zoom,bounds.Height*zoom);
            DrawTile(context, bitmap(cell.AssetPath), dest,cell.Region,cell.Orientation);
        }
    }

    /// <summary>Draw a full cell or an explicit missing-image marker.</summary>
    internal static void DrawTile(DrawingContext context, Bitmap? image, Rect dest,TileSourceRect? region=null,TileOrientation orientation=default)
    {
        if(image is null||region is {} crop&&!crop.Fits(image.PixelSize))
        {
            context.DrawRectangle(Brushes.IndianRed,null,dest);return;
        }
        void Draw()
        {
            if(region is {} source)
            {
                using(context.PushRenderOptions(new RenderOptions{BitmapInterpolationMode=BitmapInterpolationMode.None}))
                    context.DrawImage(image,source.ToImageRect(image.PixelSize,image.Size),dest);
            }
            else context.DrawImage(image,dest);
        }
        if(orientation==default) Draw();
        else using(context.PushTransform(orientation.Around(dest.Center))) Draw();
    }
}
