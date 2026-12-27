using System.Text.Json.Serialization;

namespace ProjectForge.GameUI;

/// <summary>Source-pixel margins of a nine-segment image. The middle must remain nonempty.</summary>
public sealed record HudNineSlice(
    [property:JsonPropertyName("left"),JsonRequired] int Left,
    [property:JsonPropertyName("top"),JsonRequired] int Top,
    [property:JsonPropertyName("right"),JsonRequired] int Right,
    [property:JsonPropertyName("bottom"),JsonRequired] int Bottom)
{
    public const int MaxMargin=1024;

    /// <summary>Reject negative, oversized or completely empty margins before accessing an image.</summary>
    public bool IsValid()=>Left is >=0 and <=MaxMargin&&Top is >=0 and <=MaxMargin&&
        Right is >=0 and <=MaxMargin&&Bottom is >=0 and <=MaxMargin&&Left+Top+Right+Bottom>0;

    /// <summary>Reject a source image without a positive middle row and column.</summary>
    public bool Fits(int width,int height)=>IsValid()&&width>Left+Right&&height>Top+Bottom;
}

/// <summary>Renderer-neutral mapping from integer source pixels to logical destination coordinates.</summary>
public readonly record struct HudSlicePatch(int SourceX,int SourceY,int SourceWidth,int SourceHeight,
    double X,double Y,double Width,double Height);

/// <summary>Calculate the bounded 3×3 image mapping without textures, editor APIs or file access.</summary>
public static class HudNineSliceLayout
{
    /// <summary>Keep corners at authored pixel scale, stretch the remaining area and shrink opposing margins proportionally when necessary.</summary>
    public static HudSlicePatch[] Arrange(HudNineSlice margins,int sourceWidth,int sourceHeight,double width,double height,double scale)
    {
        if(!margins.Fits(sourceWidth,sourceHeight)||!double.IsFinite(width)||!double.IsFinite(height)||
            !double.IsFinite(scale)||width<=0||height<=0||scale<=0||scale>100000||width>100000||height>100000)return [];
        int[] sx=[0,margins.Left,sourceWidth-margins.Right,sourceWidth];
        int[] sy=[0,margins.Top,sourceHeight-margins.Bottom,sourceHeight];
        double[] dx=Axis(width,margins.Left,margins.Right,scale),dy=Axis(height,margins.Top,margins.Bottom,scale);
        var patches=new List<HudSlicePatch>(9);
        for(int y=0;y<3;y++)for(int x=0;x<3;x++)
        {
            int sw=sx[x+1]-sx[x],sh=sy[y+1]-sy[y];
            double dw=dx[x+1]-dx[x],dh=dy[y+1]-dy[y];
            if(sw>0&&sh>0&&dw>0&&dh>0)patches.Add(new(sx[x],sy[y],sw,sh,dx[x],dy[y],dw,dh));
        }
        return patches.ToArray();
    }

    /// <summary>Ensure the opposite margins never overlap, including when the center collapses to zero.</summary>
    private static double[] Axis(double length,int before,int after,double scale)
    {
        double total=(before+after)*scale;
        if(total>=length&&before+after>0)
        {
            double join=length*before/(before+after);
            return [0,join,join,length];
        }
        return [0,before*scale,length-after*scale,length];
    }
}
