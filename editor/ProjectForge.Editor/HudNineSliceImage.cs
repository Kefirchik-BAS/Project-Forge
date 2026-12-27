using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Passive image using the same fixed nine-part mapping in the HUD editor, F5 and exported game.</summary>
internal sealed class HudNineSliceImage(Bitmap bitmap,HudSlicePatch[] patches):Control
{
    /// <summary>Map source pixels into bitmap DIPs once per draw; no extra textures or per-segment controls.</summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        double sx=bitmap.Size.Width/bitmap.PixelSize.Width,sy=bitmap.Size.Height/bitmap.PixelSize.Height;
        using(context.PushRenderOptions(new RenderOptions{BitmapInterpolationMode=BitmapInterpolationMode.None}))
            foreach(var patch in patches)
                context.DrawImage(bitmap,new Rect(patch.SourceX*sx,patch.SourceY*sy,patch.SourceWidth*sx,patch.SourceHeight*sy),
                    new Rect(patch.X,patch.Y,patch.Width,patch.Height));
    }
}
