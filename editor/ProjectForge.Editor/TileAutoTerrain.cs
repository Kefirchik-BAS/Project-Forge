using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Four cardinal neighbors encode an explicitly marked terrain cell in a 4×4 row-major atlas.</summary>
internal static class TileAutoTerrain
{
    internal static readonly (int X,int Y)[] Neighbors=[(0,-1),(1,0),(0,1),(-1,0)];

    /// <summary>Validate the whole atlas dimensions and return variant zero; no images are generated.</summary>
    internal static TileSourceRect First(PixelSize image)
    {
        if(!SpriteSheetImporter.IsValidGrid(image,4,4,16))
            throw new InvalidDataException(EditorLocalization.Get("TileAutoTerrainInvalid"));
        return TileSourceRect.FromGrid(image,4,4,0,0);
    }

    /// <summary>Only explicitly marked, untransformed atlas regions participate.</summary>
    internal static bool Valid(TileCell cell)=>!cell.AutoTerrain||
        cell.Orientation==default&&cell.Region is {} r&&r.IsValid&&
        r.Width<=TileSourceRect.MaxSide/4&&r.Height<=TileSourceRect.MaxSide/4&&
        r.X%r.Width==0&&r.Y%r.Height==0&&r.X/r.Width<4&&r.Y/r.Height<4;

    /// <summary>Detect an incompatible replacement atlas even if the currently used variant still fits.</summary>
    internal static bool Fits(TileCell cell,PixelSize image)=>cell.Region is {} r&&r.Fits(image)&&
        (!cell.AutoTerrain||Valid(cell)&&image.Width==r.Width*4&&image.Height==r.Height*4);

    /// <summary>N=1,E=2,S=4,W=8; connect only marked cells using the same atlas and dimensions on this layer.</summary>
    internal static TileCell Resolve(TileCell cell,Func<int,int,TileCell?> neighbor)
    {
        if(!cell.AutoTerrain||cell.Region is not {} region)return cell;
        int mask=0;
        for(int i=0;i<Neighbors.Length;i++)
        {
            var (dx,dy)=Neighbors[i];var other=neighbor(cell.X+dx,cell.Y+dy);
            if(other is {AutoTerrain:true}&&other.AssetPath==cell.AssetPath&&
                other.Region is {} source&&source.Width==region.Width&&source.Height==region.Height)mask|=1<<i;
        }
        return cell with {Region=new TileSourceRect(mask%4*region.Width,mask/4*region.Height,region.Width,region.Height)};
    }
}
