using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Original 64-pixel periodic terrain surfaces. All sampling wraps at the tile boundary.</summary>
internal static class PrototypeTerrainAsset
{
    private const int Size=PrototypeShapeAsset.Size;
    private static int Mod(int value,int period)=>(value%period+period)%period;
    private static double Hash(int x,int y,int seed)
    {
        unchecked
        {
            uint value=(uint)(x*73856093)^(uint)(y*19349663)^(uint)(seed*83492791);
            value^=value>>16;value*=0x7feb352dU;value^=value>>15;value*=0x846ca68bU;value^=value>>16;
            return value/(double)uint.MaxValue;
        }
    }
    private static double Mix(double a,double b,double t)=>a+(b-a)*t;
    /// <summary>Periodic interpolated noise at an integral cell scale; sampling outside the tile gives identical pixels.</summary>
    private static double Noise(int x,int y,int cell,int seed)
    {
        int n=Size/cell,ix=Mod(x,Size)/cell,iy=Mod(y,Size)/cell;
        double fx=Mod(x,cell)/(double)cell,fy=Mod(y,cell)/(double)cell;
        fx=fx*fx*(3-2*fx);fy=fy*fy*(3-2*fy);
        return Mix(Mix(Hash(ix,iy,seed),Hash((ix+1)%n,iy,seed),fx),
            Mix(Hash(ix,(iy+1)%n,seed),Hash((ix+1)%n,(iy+1)%n,seed),fx),fy);
    }
    private static SKColor Tint(int rgb,double light,int tint)
    {
        byte Channel(int shift)
        {
            double channel=((rgb>>shift)&255)*light;
            int value=(int)Math.Round(Math.Clamp(channel,0,255));
            return (byte)((value*((tint>>shift)&255)+127)/255);
        }
        return new(Channel(16),Channel(8),Channel(0),255);
    }

    /// <summary>Stable periodic palette and shading for each pixel; tint multiplies the actual base RGB.</summary>
    internal static SKColor Pixel(PrototypeShape shape,int x,int y,int tint=0xFFFFFF)
    {
        if(!PrototypeShapeAsset.IsTerrain(shape)||tint is <0 or >0xFFFFFF)throw new ArgumentOutOfRangeException();
        x=Mod(x,Size);y=Mod(y,Size);
        int seed=(int)shape+117;
        double broad=Noise(x,y,8,seed),fine=Hash(x,y,seed+7),detail=Noise(x,y,2,seed+19);
        double light=.88+.16*broad+.10*fine;int rgb;
        switch(shape)
        {
            case PrototypeShape.TerrainGrass:
                rgb=0x5C9253;
                if(detail>.72){rgb=0x82AA59;light=.92+.13*fine;}
                else if(detail<.25)rgb=0x457445;
                break;
            case PrototypeShape.TerrainDirt:
                rgb=broad>.6?0xA48660:0x907253;
                if(fine>.94)rgb=0xC2A47B;else if(fine<.06)rgb=0x6E5541;
                break;
            case PrototypeShape.TerrainSand:
                rgb=0xD6B87D;
                light=.93+.06*fine+.05*Math.Sin(2*Math.PI*(x+2*y)/16+4*broad);
                break;
            case PrototypeShape.TerrainSnow:
                rgb=0xDCE7EA;
                light=.90+.10*broad+.04*fine;
                if(detail<.17)rgb=0xBBCFD9;
                break;
            case PrototypeShape.TerrainWater:
                rgb=0x357DAD;
                double wave=Math.Sin(2*Math.PI*y/16+1.6*Math.Sin(2*Math.PI*x/32));
                if(wave>.82&&broad>.36)rgb=0x6BB3D2;else if(wave<-.68)rgb=0x28688F;
                light=.90+.13*broad;break;
            case PrototypeShape.TerrainStone:
            case PrototypeShape.TerrainBrick:
            case PrototypeShape.TerrainCobble:
            {
                bool stone=shape==PrototypeShape.TerrainStone,cobble=shape==PrototypeShape.TerrainCobble;
                int width=stone?32:cobble?16:32,height=stone?32:16;
                int row=y/height,shift=stone?0:(row%2)*width/2;
                int sx=Mod(x+shift,width),sy=y%height,column=Mod(x+shift,Size)/width;
                int edge=Math.Min(Math.Min(sx,width-1-sx),Math.Min(sy,height-1-sy));
                bool corner=cobble&&((sx<3||sx>=width-3)&&(sy<3||sy>=height-3));
                if(edge==0||corner){rgb=stone?0x4F5559:cobble?0x49514E:0x62544B;light=.87+.13*broad;break;}
                rgb=stone?0xA5ADB0:cobble?0x999B8A:0xB66D56;
                light=.78+.30*Hash(column,row,seed+31)+.06*fine+.08*broad;
                if(sx==1||sy==1)light+=.14;
                if(sx==width-2||sy==height-2)light-=.14;
                break;
            }
            case PrototypeShape.TerrainWood:
            {
                int row=x/16,sx=x%16,sy=Mod(y+(row%2)*32,64);
                if(sx==0||sy==0){rgb=0x564236;light=.9;break;}
                rgb=0xB28B5B;
                light=.8+.23*Hash(row,0,seed)+.10*Math.Sin(2*Math.PI*x/4+5*Noise(x,y,16,seed+5))+.07*fine;
                if(sx==1||sy==1)light+=.12;else if(sx==15||sy==63)light-=.10;
                break;
            }
            case PrototypeShape.TerrainMetal:
            {
                int sx=x%32,sy=y%32;
                rgb=0x87919D;light=.94+.09*broad+.03*fine;
                if(sx==0||sy==0){rgb=0x424B54;light=1;}
                else if(sx==1||sy==1)light+=.18;
                else if(sx==31||sy==31)light-=.18;
                int rx=Math.Min(Math.Abs(sx-5),Math.Abs(sx-26)),ry=Math.Min(Math.Abs(sy-5),Math.Abs(sy-26));
                if(rx*rx+ry*ry<=4){rgb=0xBEC8D0;light=ry==0?1:.76;}
                break;
            }
            case PrototypeShape.TerrainAsphalt:
                rgb=0x51565D;light=.80+.22*broad+.22*fine;
                if(fine>.95)rgb=0x797C7E;
                break;
            case PrototypeShape.TerrainChecker:
            {
                int sx=x%16,sy=y%16;
                rgb=((x/16+y/16)%2==0)?0xD8CFB8:0x68777C;
                light=.95+.05*broad;
                if(sx==0||sy==0){rgb=0x45494D;light=1;}
                else if(sx==1||sy==1)light+=.08;
                break;
            }
            default:throw new ArgumentOutOfRangeException(nameof(shape));
        }
        return Tint(rgb,light,tint);
    }

    /// <summary>Encode the exact tile, without a transparent gutter; never writes a file while browsing.</summary>
    internal static SKData Encode(PrototypeShape shape,int tint)
    {
        using var bitmap=new SKBitmap(Size,Size,SKColorType.Rgba8888,SKAlphaType.Premul);
        for(int y=0;y<Size;y++)for(int x=0;x<Size;x++)bitmap.SetPixel(x,y,Pixel(shape,x,y,tint));
        return bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("Terrain image encoding failed.");
    }

    /// <summary>A stable four-by-three atlas of the original tiles, ready to slice into 64-pixel cells.</summary>
    internal static SKData EncodeAtlas()
    {
        var tiles=Enum.GetValues<PrototypeShape>().Where(PrototypeShapeAsset.IsTerrain).ToArray();
        const int columns=4;
        if(tiles.Length!=12)throw new InvalidDataException("Terrain atlas layout changed.");
        using var bitmap=new SKBitmap(Size*columns,Size*3,SKColorType.Rgba8888,SKAlphaType.Premul);
        for(int tile=0;tile<tiles.Length;tile++)
            for(int y=0;y<Size;y++)for(int x=0;x<Size;x++)
                bitmap.SetPixel(tile%columns*Size+x,tile/columns*Size+y,Pixel(tiles[tile],x,y));
        return bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("Terrain atlas encoding failed.");
    }

    /// <summary>Map the stable built-in tile order to an ordinary source region of the four-by-three atlas.</summary>
    internal static TileSourceRect Region(PrototypeShape shape)
    {
        if(!PrototypeShapeAsset.IsTerrain(shape))throw new ArgumentOutOfRangeException(nameof(shape));
        int index=(int)shape-(int)PrototypeShape.TerrainGrass;
        return new(index%4*Size,index/4*Size,Size,Size);
    }

    /// <summary>Original four-way path shape. Arms cross cell edges at identical widths for each matching connection.</summary>
    private static bool Inside(int mask,int x,int y,int inset)
    {
        int low=10+inset,high=Size-10-inset;
        bool row=y>=low&&y<high,col=x>=low&&x<high;
        return row&&col||col&&((mask&1)!=0&&y<low||(mask&4)!=0&&y>=high)||
            row&&((mask&8)!=0&&x<low||(mask&2)!=0&&x>=high);
    }

    /// <summary>Sample one exact transparent variant pixel, including a subtle two-pixel border.</summary>
    private static SKColor ConnectedPixel(PrototypeShape shape,int mask,int x,int y)
    {
        if(!Inside(mask,x,y,0))return SKColors.Transparent;
        SKColor color=Pixel(shape,x,y);
        return Inside(mask,x,y,2)?color:new SKColor((byte)(color.Red*3/4),(byte)(color.Green*3/4),(byte)(color.Blue*3/4));
    }

    /// <summary>Display the exact four-way intersection as a small visual preview before importing.</summary>
    internal static SKData EncodeConnectedPreview(PrototypeShape shape)
    {
        if(!PrototypeShapeAsset.IsTerrain(shape))throw new ArgumentOutOfRangeException(nameof(shape));
        using var bitmap=new SKBitmap(Size,Size,SKColorType.Rgba8888,SKAlphaType.Premul);
        for(int y=0;y<Size;y++)for(int x=0;x<Size;x++)bitmap.SetPixel(x,y,ConnectedPixel(shape,15,x,y));
        return bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("Connected terrain preview encoding failed.");
    }

    /// <summary>Generate sixteen cardinally connected transparent variants of the selected original surface.</summary>
    internal static SKData EncodeConnected(PrototypeShape shape)
    {
        if(!PrototypeShapeAsset.IsTerrain(shape))throw new ArgumentOutOfRangeException(nameof(shape));
        using var bitmap=new SKBitmap(Size*4,Size*4,SKColorType.Rgba8888,SKAlphaType.Premul);
        for(int mask=0;mask<16;mask++)
            for(int y=0;y<Size;y++)for(int x=0;x<Size;x++)
                bitmap.SetPixel(mask%4*Size+x,mask/4*Size+y,ConnectedPixel(shape,mask,x,y));
        return bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("Connected terrain atlas encoding failed.");
    }

    /// <summary>Reuse only exact original atlas bytes from the known project asset list; otherwise publish a new file without overwriting.</summary>
    private static string FindOrCreate(string directory,IEnumerable<string> paths,string stem,SKData png)
    {
        byte[] expected=png.ToArray();
        string prefix="Assets/Sprites/"+stem+"-";
        foreach(string path in paths.Where(p=>p.StartsWith(prefix,StringComparison.Ordinal)&&p.EndsWith(".png",StringComparison.Ordinal)).Take(64))
        {
            string? full=ProjectSpritePath.Resolve(directory,path);
            if(full is null)continue;
            try
            {
                using var input=new FileStream(full,FileMode.Open,FileAccess.Read,FileShare.Read);
                if(input.Length!=expected.Length)continue;
                var actual=new byte[expected.Length];input.ReadExactly(actual);
                if(actual.AsSpan().SequenceEqual(expected))return path;
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException){ }
        }
        return GeneratedSpriteFile.Create(directory,stem,png);
    }

    /// <summary>All twelve ordinary brush tiles share one project-local atlas.</summary>
    internal static string FindOrCreateAtlas(string directory,IEnumerable<string> paths)
    {
        using var png=EncodeAtlas();
        return FindOrCreate(directory,paths,"Prototype-Terrain-Atlas",png);
    }

    /// <summary>One independent source atlas per connected surface; the runtime's existing neighbor mask chooses the region.</summary>
    internal static string FindOrCreateConnectedAtlas(string directory,IEnumerable<string> paths,PrototypeShape shape)
    {
        using var png=EncodeConnected(shape);
        return FindOrCreate(directory,paths,"Prototype-Connected-"+shape,png);
    }

    /// <summary>Publish the atlas as an ordinary sprite asset without changing scene history.</summary>
    internal static string CreateAtlas(string directory)
    {
        using var png=EncodeAtlas();
        return GeneratedSpriteFile.Create(directory,"Prototype-Terrain-Atlas",png);
    }
}
