using ProjectForge.GameUI;
using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Original resizable interface frames and existing transparent sprites for direct HUD placement.</summary>
internal static class ReadyHudArtCatalog
{
    internal sealed record Entry(string Id,string NameKey,PrototypeShape? Shape,uint Fill=0,uint Edge=0,uint Highlight=0,bool Rounded=false)
    {
        internal bool IsFrame=>Shape is null;
        internal string Stem=>"HUD-"+Id;
    }
    internal static readonly HudNineSlice Margins=new(24,24,24,24);
    internal const int FrameSize=96;

    /// <summary>Stable frame palettes and all non-terrain sprite images; no assets are created by enumeration.</summary>
    internal static Entry[] Entries()=>new Entry[]
    {
        new("Slate","HudArtSlate",null,0x1D2838,0x566C8C,0xA6C0E0,true),
        new("Amber","HudArtAmber",null,0x352A20,0xAB7133,0xF5CA79),
        new("Forest","HudArtForest",null,0x1E342A,0x427B5C,0xA2D6A4,true),
        new("Ice","HudArtIce",null,0x172C40,0x456F99,0xA1E6FF),
        new("Copper","HudArtCopper",null,0x39271F,0xA56947,0xF3AB77),
        new("Violet","HudArtViolet",null,0x2C2341,0x73569B,0xDFC0FF,true),
        new("Neon","HudArtNeon",null,0x17252B,0x148C82,0x6CFFE0),
        new("Parchment","HudArtParchment",null,0xE2C99F,0xA78257,0xFFF0CB,true),
        new("Graphite","HudArtGraphite",null,0x25282D,0x545B64,0xDCE2E8,true),
        new("Ocean","HudArtOcean",null,0x16323C,0x258593,0x9FE5DA),
        new("Rose","HudArtRose",null,0x38252F,0xA34C73,0xFFD1DD,true),
        new("Ivory","HudArtIvory",null,0xF5EFE1,0xB7ABA0,0xFFFFFF)
    }.Concat(Enum.GetValues<PrototypeShape>().Where(s=>!PrototypeShapeAsset.IsTerrain(s)).Select(s=>
        new Entry(s.ToString(),PrototypeShapeAsset.NameKey(s),s))).ToArray();

    /// <summary>Encode the exact source PNG; all frame corner details lie inside the authored slice margins.</summary>
    internal static SKData Encode(Entry entry,int tint=0xFFFFFF)
    {
        if(entry.Shape is PrototypeShape shape)return PrototypeShapeAsset.Encode(shape,tint);
        using var bitmap=new SKBitmap(FrameSize,FrameSize,SKColorType.Rgba8888,SKAlphaType.Premul);
        using var canvas=new SKCanvas(bitmap);
        using var paint=new SKPaint{IsAntialias=true};
        canvas.Clear(SKColors.Transparent);
        SKColor Color(uint rgb)=>new((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
        void Layer(float inset,float corner,uint rgb)
        {
            paint.Color=Color(rgb);
            var rect=new SKRect(inset,inset,FrameSize-inset,FrameSize-inset);
            if(entry.Rounded){canvas.DrawRoundRect(rect,corner,corner,paint);return;}
            using var path=new SKPath();
            path.MoveTo(rect.Left+corner,rect.Top);path.LineTo(rect.Right-corner,rect.Top);
            path.LineTo(rect.Right,rect.Top+corner);path.LineTo(rect.Right,rect.Bottom-corner);
            path.LineTo(rect.Right-corner,rect.Bottom);path.LineTo(rect.Left+corner,rect.Bottom);
            path.LineTo(rect.Left,rect.Bottom-corner);path.LineTo(rect.Left,rect.Top+corner);path.Close();
            canvas.DrawPath(path,paint);
        }
        Layer(1,13,0x11151C);Layer(3,11,entry.Edge);Layer(6,8,entry.Fill);Layer(9,5,entry.Edge);
        Layer(11,3,entry.Fill);
        paint.IsAntialias=false;paint.Color=Color(entry.Highlight);
        foreach(int x in new[]{15,FrameSize-19})foreach(int y in new[]{15,FrameSize-19})
        {
            canvas.DrawRect(x,y,4,4,paint);
            if(!entry.Rounded){canvas.DrawRect(x-2,y+1,8,2,paint);canvas.DrawRect(x+1,y-2,2,8,paint);}
        }
        canvas.Flush();
        return bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("HUD art PNG encoding failed.");
    }

    /// <summary>Reuse an unchanged local source by exact bytes; never replace the user's edited artwork.</summary>
    internal static string Publish(string directory,IEnumerable<string> paths,Entry entry,int tint=0xFFFFFF)
    {
        using var png=Encode(entry,tint);
        string stem=entry.IsFrame||tint==0xFFFFFF?entry.Stem:entry.Stem+"-"+tint.ToString("X6",System.Globalization.CultureInfo.InvariantCulture);
        return GeneratedSpriteFile.FindOrCreate(directory,paths,stem,png);
    }
}
