using Avalonia;
using System.Text.Json.Serialization;

namespace ProjectForge.Editor;

/// <summary>One nonempty pixel-space region of a project-local atlas; no derived image is stored.</summary>
internal readonly record struct TileSourceRect(
    [property:JsonRequired] int X,[property:JsonRequired] int Y,
    [property:JsonRequired] int Width,[property:JsonRequired] int Height)
{
    internal const int MaxSide=4096;
    /// <summary>Validate using wide arithmetic before image data is opened.</summary>
    internal bool IsValid => X>=0&&Y>=0&&Width>0&&Height>0&&
        (long)X+Width<=MaxSide&&(long)Y+Height<=MaxSide;

    /// <summary>Reject regions that no longer fit after an atlas image is replaced.</summary>
    internal bool Fits(PixelSize image)=>IsValid&&image.Width is >0 and <=MaxSide&&image.Height is >0 and <=MaxSide&&
        (long)X+Width<=image.Width&&(long)Y+Height<=image.Height;

    /// <summary>Convert pixel coordinates to image DIPs for Avalonia drawing.</summary>
    internal Rect ToImageRect(PixelSize pixels,Size dips)
    {
        if(!Fits(pixels)) throw new InvalidDataException("Tile region is outside its source image.");
        double sx=dips.Width/pixels.Width,sy=dips.Height/pixels.Height;
        return new Rect(X*sx,Y*sy,Width*sx,Height*sy);
    }

    /// <summary>
    /// Normalized texel centres keep linear-filtered samples inside the region, including single-pixel strips.
    /// The full-image legacy commands retain their unchanged 0–1 UVs.
    /// </summary>
    internal (float U0,float V0,float U1,float V1) ToUv(PixelSize image)
    {
        if(!Fits(image)) throw new InvalidDataException("Tile region is outside its source image.");
        return ((X+.5f)/image.Width,(Y+.5f)/image.Height,
            (X+Width-.5f)/image.Width,(Y+Height-.5f)/image.Height);
    }

    /// <summary>Recover a uniform grid and cell identity when this region is exactly aligned.</summary>
    internal bool TryGetGrid(PixelSize image,out (int Columns,int Rows,int Column,int Row) grid)
    {
        grid=default;
        if(!Fits(image)||image.Width%Width!=0||image.Height%Height!=0||X%Width!=0||Y%Height!=0) return false;
        int columns=image.Width/Width,rows=image.Height/Height;
        if(!SpriteSheetImporter.IsValidGrid(image,columns,rows,TileAtlasWindow.Limit)) return false;
        grid=(columns,rows,X/Width,Y/Height);
        return true;
    }

    /// <summary>Move through an aligned atlas in row-major order, wrapping at either edge.</summary>
    internal TileSourceRect Step(PixelSize image,int direction)
    {
        if(direction is not (-1 or 1)||!TryGetGrid(image,out var grid))
            throw new InvalidDataException("Tile region does not identify a uniform atlas grid.");
        int count=grid.Columns*grid.Rows,index=grid.Row*grid.Columns+grid.Column;
        index=(index+direction+count)%count;
        return FromGrid(image,grid.Columns,grid.Rows,index%grid.Columns,index/grid.Columns);
    }

    /// <summary>Address one exact cell of an already validated uniform atlas grid.</summary>
    internal static TileSourceRect FromGrid(PixelSize image,int columns,int rows,int column,int row)
    {
        if(!SpriteSheetImporter.IsValidGrid(image,columns,rows,TileAtlasWindow.Limit)||
            column<0||column>=columns||row<0||row>=rows)
            throw new InvalidDataException("Invalid atlas grid selection.");
        int w=image.Width/columns,h=image.Height/rows;
        return new TileSourceRect(column*w,row*h,w,h);
    }
}
