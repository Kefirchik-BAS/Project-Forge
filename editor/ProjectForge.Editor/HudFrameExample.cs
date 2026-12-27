using ProjectForge.GameUI;
using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Original dark game-interface frame with transparent exterior and compatible source margins.</summary>
internal static class HudFrameExample
{
    internal const int Size=96,Margin=24;
    internal static HudNineSlice Margins { get; }=new(Margin,Margin,Margin,Margin);

    /// <summary>Generate a bevel and restrained accent corners directly in a small PNG; no external artwork.</summary>
    internal static SKData Encode()
    {
        using var bitmap=new SKBitmap(Size,Size,SKColorType.Rgba8888,SKAlphaType.Premul);
        using var canvas=new SKCanvas(bitmap);
        using var paint=new SKPaint{IsAntialias=true};
        canvas.Clear(SKColors.Transparent);
        // Polygon corners remain entirely inside the authored 24-pixel margin.
        void Bevel(float inset,float corner,SKColor color)
        {
            float left=inset,top=inset,right=Size-inset,bottom=Size-inset;
            using var path=new SKPath();
            path.MoveTo(left+corner,top);path.LineTo(right-corner,top);
            path.LineTo(right,top+corner);path.LineTo(right,bottom-corner);
            path.LineTo(right-corner,bottom);path.LineTo(left+corner,bottom);
            path.LineTo(left,bottom-corner);path.LineTo(left,top+corner);path.Close();
            paint.Color=color;canvas.DrawPath(path,paint);
        }
        Bevel(1,12,new SKColor(12,21,32,250));
        Bevel(3,10,new SKColor(84,113,139,255));
        Bevel(5,8,new SKColor(30,48,67,255));
        Bevel(8,6,new SKColor(48,76,96,255));
        Bevel(10,4,new SKColor(20,33,49,255));
        // Four small corner accents inside the margins; the middle remains an untextured dark panel.
        paint.IsAntialias=false;paint.Color=new SKColor(103,201,187);
        foreach(int x in new[]{13,Size-19})foreach(int y in new[]{13,Size-19})
        {
            canvas.DrawRect(x,y,6,2,paint);
            canvas.DrawRect(x+2,y,2,6,paint);
        }
        canvas.Flush();
        return bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("HUD frame PNG encoding failed.");
    }

    /// <summary>Create one new frame asset under Assets/Sprites; existing images remain untouched.</summary>
    internal static string Create(string directory)
    {
        using var png=Encode();
        return GeneratedSpriteFile.Create(directory,"HUD-Frame",png);
    }
}
