using System.Runtime.CompilerServices;

namespace ProjectForge.Editor;

/// <summary>World-space caster: a rectangle or bounded alpha grid using the actual sprite pose.</summary>
internal readonly record struct ShadowCaster2D(double X, double Y, double HalfWidth, double HalfHeight, double Cos, double Sin, int Quality = 0, SpriteShadowMask? Mask=null,int MirrorFlags=0,byte Opacity=255)
{
    internal bool IsValid => double.IsFinite(X) && double.IsFinite(Y) &&
        double.IsFinite(HalfWidth) && double.IsFinite(HalfHeight) && HalfWidth > 0 && HalfHeight > 0 &&
        double.IsFinite(Cos) && double.IsFinite(Sin) && Math.Abs(Cos * Cos + Sin * Sin - 1) < 1e-8 && Quality is >= 0 and <= 3 && MirrorFlags is >=0 and <=3;

    /// <summary>Projects a world point onto the rotated rectangle axes.</summary>
    internal (double X, double Y) Local(double x, double y)
    {
        x -= X; y -= Y;
        return (x * Cos + y * Sin, -x * Sin + y * Cos);
    }

    /// <summary>Prepares this caster for one source only if it can intersect that source's illumination disk.</summary>
    internal ShadowRayBox2D? ForLight(LightSource2D source)
    {
        var (x, y) = Local(source.X, source.Y);
        if(Mask is {} mask)
        {
            if(mask.IsEmpty||Opacity==0||mask.LocalAlpha(x,y,HalfWidth,HalfHeight,MirrorFlags)>0)return null;
        }
        else if (Contains(x, y)) return null; // a light inside a caster is self-emissive, not entirely extinguished
        double dx = Math.Max(0, Math.Abs(x) - HalfWidth), dy = Math.Max(0, Math.Abs(y) - HalfHeight);
        if (dx * dx + dy * dy >= (double)source.Settings.Radius * source.Settings.Radius) return null;
        if(Mask is not null)
        {
            var rays=SpriteShadowRayMap.Build(this,x,y,source.Settings.Radius);
            return rays is null?null:new(this,x,y,SpriteMap:rays);
        }
        if (Quality == 0) return new(this, x, y);
        // Find tangent rays of the oriented rectangle in its local frame once per light.
        double min = double.PositiveInfinity, max = double.NegativeInfinity;
        double ax=0, ay=0, bx=0, by=0;
        for (int i=0;i<4;i++)
        {
            double vx=(i%2==0?-HalfWidth:HalfWidth)-x, vy=(i<2?-HalfHeight:HalfHeight)-y;
            double angle=Math.Atan2(-x*vy+y*vx,-x*vx-y*vy);
            double length=Math.Sqrt(vx*vx+vy*vy);
            if(length<=0||!double.IsFinite(length))continue;
            if(angle<min){min=angle;ax=vx/length;ay=vy/length;}
            if(angle>max){max=angle;bx=vx/length;by=vy/length;}
        }
        double feather=Math.Min(Quality*6.0,Math.Max(2,Math.Min(HalfWidth,HalfHeight)*.5));
        return min<max ? new(this,x,y,ax,ay,bx,by,feather) : new(this,x,y);
    }

    internal bool Contains(double x, double y) => Math.Abs(x) <= HalfWidth && Math.Abs(y) <= HalfHeight;
}

/// <summary>Per-light cached local source position for a rectangle or sprite silhouette.</summary>
internal readonly record struct ShadowRayBox2D(ShadowCaster2D Box, double SourceX, double SourceY, double EdgeAX=0, double EdgeAY=0, double EdgeBX=0, double EdgeBY=0, double Feather=0,SpriteShadowRayMap? SpriteMap=null)
{
    /// <summary>
    /// Tests only the open segment from light to a world sample. Samples on/inside the surface remain lit
    /// by that source; the dark region begins behind the object. Tangent-only contact does not occlude.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal bool Blocks(double worldX, double worldY)
    {
        if(SpriteMap is not null)return SpriteMap.Transmission(Box,SourceX,SourceY,worldX,worldY)<1;
        var (x, y) = Box.Local(worldX, worldY);
        // The source is constant across the raster. Compare it first, without evaluating
        // up to four min/max operations (including their floating-point NaN handling) per ray.
        // Conjunctions retain the same inclusive side test, even for non-finite projections.
        if ((SourceX >= Box.HalfWidth && x >= Box.HalfWidth) || (SourceX <= -Box.HalfWidth && x <= -Box.HalfWidth) ||
            (SourceY >= Box.HalfHeight && y >= Box.HalfHeight) || (SourceY <= -Box.HalfHeight && y <= -Box.HalfHeight)) return false;
        if (Box.Contains(x, y)) return false;
        double enter = 0, exit = 1;
        return ClipAxis(SourceX, x - SourceX, Box.HalfWidth, ref enter, ref exit) &&
            ClipAxis(SourceY, y - SourceY, Box.HalfHeight, ref enter, ref exit) && enter < exit - 1e-9;
    }

    /// <summary>Deterministic inward feather along the two geometric silhouette rays; quality zero remains binary.</summary>
    internal double Transmission(double worldX,double worldY)
    {
        if(SpriteMap is not null)return SpriteMap.Transmission(Box,SourceX,SourceY,worldX,worldY);
        if(!Blocks(worldX,worldY))return 1;
        if(Feather<=0)return 0;
        var (x,y)=Box.Local(worldX,worldY);
        x-=SourceX;y-=SourceY;
        double distance=Math.Min(Math.Abs(EdgeAX*y-EdgeAY*x),Math.Abs(EdgeBX*y-EdgeBY*x));
        double t=Math.Clamp(distance/Feather,0,1);
        return 1-t*t*(3-2*t);
    }

    /// <summary>Intersects a parametric segment interval with a single local rectangle slab.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool ClipAxis(double origin, double direction, double half, ref double enter, ref double exit)
    {
        if (Math.Abs(direction) < 1e-12) return Math.Abs(origin) < half;
        double a = (-half - origin) / direction, b = (half - origin) / direction;
        if (a > b) (a, b) = (b, a);
        enter = Math.Max(enter, a); exit = Math.Min(exit, b);
        return enter < exit;
    }
}
