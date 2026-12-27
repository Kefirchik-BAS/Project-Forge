using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Original example terrain artwork generated as one project-local 4×4 atlas, with exact cardinal connections.</summary>
internal static class TileTerrainExample
{
    internal const int TileSize=48;

    /// <summary>Generate sixteen matching transparent path variants, with no external assets or model.</summary>
    internal static SKData Encode()
    {
        using var bitmap=new SKBitmap(TileSize*4,TileSize*4,SKColorType.Rgba8888,SKAlphaType.Premul);
        using var canvas=new SKCanvas(bitmap);
        using var paint=new SKPaint{IsAntialias=false};
        canvas.Clear(SKColors.Transparent);
        for(int mask=0;mask<16;mask++)
        {
            canvas.Save();canvas.Translate(mask%4*TileSize,mask/4*TileSize);
            canvas.ClipRect(new SKRect(0,0,TileSize,TileSize));
            void Rect(int l,int t,int r,int b,SKColor color){paint.Color=color;canvas.DrawRect(new SKRect(l,t,r,b),paint);}
            void Shape(int low,int high,SKColor color)
            {
                Rect(low,low,high,high,color);
                if((mask&1)!=0)Rect(low,0,high,low,color);
                if((mask&2)!=0)Rect(high,low,TileSize,high,color);
                if((mask&4)!=0)Rect(low,high,high,TileSize,color);
                if((mask&8)!=0)Rect(0,low,low,high,color);
                // The inner arm extends through the common square boundary; no seam at a shared tile edge.
            }
            Shape(9,39,new SKColor(31,53,62));
            Shape(12,36,new SKColor(97,163,160));
            Shape(15,33,new SKColor(65,111,119));
            Rect(19,19,29,29,new SKColor(82,138,140));
            Rect(21,21,27,23,new SKColor(130,183,175));
            canvas.Restore();
        }
        canvas.Flush();
        return bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("Terrain example PNG encoding failed.");
    }

    /// <summary>Create one unique PNG in the existing safe project sprite folder; never overwrite another file.</summary>
    internal static string Create(string directory)
    {
        using var bytes=Encode();
        return GeneratedSpriteFile.Create(directory,"Terrain-4x4",bytes);
    }
}
