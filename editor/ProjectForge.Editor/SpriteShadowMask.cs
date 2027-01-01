using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ProjectForge.Editor;

/// <summary>Immutable, bounded alpha coverage of one exact decoded sprite frame/atlas region.</summary>
internal sealed class SpriteShadowMask
{
    private readonly byte[] _alpha;
    internal int Width { get; }
    internal int Height { get; }
    internal bool IsEmpty { get; }
    internal bool IsFullOpaque { get; }

    private SpriteShadowMask(int width,int height,byte[] alpha)
    {
        Width=width;Height=height;_alpha=alpha;IsEmpty=!alpha.Any(value=>value!=0);IsFullOpaque=alpha.All(value=>value==255);
    }

    /// <summary>Exact alpha-grid fixture or already sampled frame; the caller cannot mutate the grid.</summary>
    internal static SpriteShadowMask FromAlpha(int width,int height,byte[] alpha)
    {
        if(width is <1 or >512||height is <1 or >512||alpha.Length!=width*height)
            throw new ArgumentOutOfRangeException(nameof(width));
        return new(width,height,alpha.ToArray());
    }

    internal byte Alpha(int x,int y)=>(uint)x<(uint)Width&&(uint)y<(uint)Height?_alpha[y*Width+x]:(byte)0;
    internal bool IsOpaque(int x,int y)=>Alpha(x,y)>0;

    /// <summary>Map the sprite's local world axes back to top-left image cells, honoring both runtime mirror flags.</summary>
    internal byte LocalAlpha(double x,double y,double halfWidth,double halfHeight,int mirrorFlags)
    {
        double u=x/(2*halfWidth)+.5,v=y/(2*halfHeight)+.5;
        if(u<0||u>=1||v<0||v>=1)return 0;
        int ix=(int)(u*Width),iy=(int)(v*Height);
        if((mirrorFlags&1)!=0)ix=Width-1-ix;
        if((mirrorFlags&2)!=0)iy=Height-1-iy;
        return Alpha(ix,iy);
    }

    /// <summary>Sample the actual decoded bitmap/region once. At native grid size alpha is exact;
    /// larger images use bounded stratified area samples, without allocating a source-sized RGBA copy.</summary>
    internal static unsafe SpriteShadowMask? FromBitmap(Bitmap bitmap,TileSourceRect? region,int quality)
    {
        if(quality is <0 or >3)return null;
        var source=bitmap.PixelSize;
        if(source.Width<=0||source.Height<=0||region is {} crop&&!crop.Fits(source))return null;
        int ox=region?.X??0,oy=region?.Y??0,sw=region?.Width??source.Width,sh=region?.Height??source.Height;
        // Bound row-copy storage even for unusual imported image aspect ratios.
        if(sw is <1 or >16384||sh is <1 or >16384)return null;
        int limit=quality switch{1=>192,2=>256,3=>512,_=>128};
        double scale=Math.Min(1,limit/(double)Math.Max(sw,sh));
        int width=Math.Max(1,(int)Math.Round(sw*scale)),height=Math.Max(1,(int)Math.Round(sh*scale));
        byte[] alpha=new byte[width*height];
        if(bitmap.AlphaFormat==AlphaFormat.Opaque)
        {Array.Fill(alpha,(byte)255);return new(width,height,alpha);}
        if(bitmap.Format!=PixelFormat.Bgra8888&&bitmap.Format!=PixelFormat.Rgba8888)return null;
        var line=new byte[sw*4];var sums=new int[width];var counts=new int[width];
        fixed(byte* ptr=line)
        {
            for(int y=0;y<height;y++)
            {
                Array.Clear(sums);Array.Clear(counts);
                int y0=y*sh/height,y1=(y+1)*sh/height,ny=Math.Min(3,y1-y0);
                for(int sampleY=0;sampleY<ny;sampleY++)
                {
                    int sy=y0+(int)((sampleY+.5)*(y1-y0)/ny);
                    bitmap.CopyPixels(new PixelRect(ox,oy+sy,sw,1),(IntPtr)ptr,line.Length,sw*4);
                    for(int x=0;x<width;x++)
                    {
                        int x0=x*sw/width,x1=(x+1)*sw/width,nx=Math.Min(3,x1-x0);
                        for(int sampleX=0;sampleX<nx;sampleX++)
                        {
                            int sx=x0+(int)((sampleX+.5)*(x1-x0)/nx);
                            sums[x]+=line[sx*4+3];counts[x]++;
                        }
                    }
                }
                for(int x=0;x<width;x++)
                    alpha[y*width+x]=(byte)((sums[x]+counts[x]/2)/counts[x]);
            }
        }
        return new(width,height,alpha);
    }
}

/// <summary>Bounded per-window decoded-frame cache. A new decoded bitmap reference cannot reuse stale alpha.</summary>
internal sealed class SpriteShadowMaskCache
{
    private const int Limit=64;
    private readonly Dictionary<(Bitmap Bitmap,TileSourceRect? Region,int Quality),(SpriteShadowMask? Mask,long Age)> _entries=new();
    private long _age;
    internal SpriteShadowMask? Get(Bitmap bitmap,TileSourceRect? region,int quality)
    {
        var key=(bitmap,region,quality);
        if(_entries.TryGetValue(key,out var entry))
        { _entries[key]=(entry.Mask,++_age);return entry.Mask; }
        if(_entries.Count>=Limit)_entries.Remove(_entries.MinBy(item=>item.Value.Age).Key);
        SpriteShadowMask? mask;
        try{mask=SpriteShadowMask.FromBitmap(bitmap,region,quality);}
        catch(Exception error)when(error is ArgumentException or InvalidOperationException or NotSupportedException){mask=null;}
        _entries.Add(key,(mask,++_age));return mask;
    }
    internal void Clear()=>_entries.Clear();
}

/// <summary>One bounded polar visibility table from an exact sprite mask to a particular world light.
/// DDA visits only crossed alpha-grid cells, never all sprite pixels for every light-map sample.</summary>
internal sealed class SpriteShadowRayMap
{
    private readonly RayHit[] _rays;
    private readonly double _anglesPerRadian;
    private const double Tau=2*Math.PI;
    private readonly record struct RayHit(float First,float Strongest,byte FirstAlpha,byte StrongestAlpha)
    {
        internal double Coverage(double distance)=>StrongestAlpha>0&&distance>Strongest+1e-7?StrongestAlpha/255.0:
            FirstAlpha>0&&distance>First+1e-7?FirstAlpha/255.0:0;
    }

    private SpriteShadowRayMap(RayHit[] rays){_rays=rays;_anglesPerRadian=rays.Length/Tau;}
    internal static SpriteShadowRayMap? Build(ShadowCaster2D box,double sourceX,double sourceY,int radius)
    {
        var mask=box.Mask;
        if(mask is null||mask.IsEmpty||box.Opacity==0)return null;
        int n=box.Quality switch{1=>1536,2=>2048,3=>4096,_=>1024};
        var rays=new RayHit[n];bool any=false;
        double scaleX=mask.Width/(2*box.HalfWidth),scaleY=mask.Height/(2*box.HalfHeight);
        double sx=(sourceX+box.HalfWidth)*scaleX,sy=(sourceY+box.HalfHeight)*scaleY;
        bool mirrorX=(box.MirrorFlags&1)!=0,mirrorY=(box.MirrorFlags&2)!=0;
        if(mirrorX)sx=mask.Width-sx;if(mirrorY)sy=mask.Height-sy;
        if(!double.IsFinite(scaleX)||!double.IsFinite(scaleY)||!double.IsFinite(sx)||!double.IsFinite(sy))return null;
        for(int i=0;i<n;i++)
        {
            double angle=i*Tau/n,dx=Math.Cos(angle)*scaleX,dy=Math.Sin(angle)*scaleY;
            if(mirrorX)dx=-dx;if(mirrorY)dy=-dy;
            rays[i]=Trace(mask,sx,sy,dx,dy,radius);any|=rays[i].FirstAlpha>0;
        }
        return any?new(rays):null;
    }

    /// <summary>Grid DDA in world distance t, clipped to the mask rectangle and the source radius.
    /// Record the first and strongest encountered opacity; a ray through empty cells stays entirely clear.</summary>
    private static RayHit Trace(SpriteShadowMask mask,double sx,double sy,double dx,double dy,double radius)
    {
        double enter=0,exit=radius;
        if(!Clip(sx,dx,mask.Width,ref enter,ref exit)||!Clip(sy,dy,mask.Height,ref enter,ref exit)||exit<=enter)return default;
        double start=Math.Min(exit,enter+1e-7);
        int x=Math.Clamp((int)Math.Floor(sx+dx*start),0,mask.Width-1),y=Math.Clamp((int)Math.Floor(sy+dy*start),0,mask.Height-1);
        int stepX=Math.Sign(dx),stepY=Math.Sign(dy);
        double deltaX=stepX==0?double.PositiveInfinity:Math.Abs(1/dx),deltaY=stepY==0?double.PositiveInfinity:Math.Abs(1/dy);
        double tx=stepX==0?double.PositiveInfinity:((stepX>0?x+1:x)-sx)/dx;
        double ty=stepY==0?double.PositiveInfinity:((stepY>0?y+1:y)-sy)/dy;
        double first=0,strongest=0,current=enter;byte firstAlpha=0,strongestAlpha=0;
        for(int step=0;step<mask.Width+mask.Height+2&&(uint)x<(uint)mask.Width&&(uint)y<(uint)mask.Height;step++)
        {
            double next=Math.Min(exit,Math.Min(tx,ty));
            if(next>current+1e-9)
            {
                byte alpha=mask.Alpha(x,y);
                if(alpha!=0)
                {
                    if(firstAlpha==0){first=current;firstAlpha=alpha;}
                    if(alpha>strongestAlpha){strongest=current;strongestAlpha=alpha;}
                    if(alpha==255)break;
                }
            }
            if(next>=exit)break;
            bool advanceX=tx<=ty+1e-9,advanceY=ty<=tx+1e-9;
            if(advanceX){x+=stepX;tx+=deltaX;}
            if(advanceY){y+=stepY;ty+=deltaY;}
            current=next;
        }
        return new((float)first,(float)strongest,firstAlpha,strongestAlpha);
    }

    private static bool Clip(double origin,double direction,int size,ref double enter,ref double exit)
    {
        if(Math.Abs(direction)<1e-12)return origin>0&&origin<size;
        double a=-origin/direction,b=(size-origin)/direction;if(a>b)(a,b)=(b,a);
        enter=Math.Max(enter,a);exit=Math.Min(exit,b);return enter<exit;
    }

    /// <summary>Constant-time sample of the polar table. Higher quality adds a narrow angular feather;
    /// actual opaque sprite surface cells remain lit as in the original rectangle path.</summary>
    internal double Transmission(ShadowCaster2D box,double sourceX,double sourceY,double worldX,double worldY)
    {
        var (x,y)=box.Local(worldX,worldY);
        if((sourceX>=box.HalfWidth&&x>=box.HalfWidth)||(sourceX<=-box.HalfWidth&&x<=-box.HalfWidth)||
            (sourceY>=box.HalfHeight&&y>=box.HalfHeight)||(sourceY<=-box.HalfHeight&&y<=-box.HalfHeight))return 1;
        if(box.Mask!.LocalAlpha(x,y,box.HalfWidth,box.HalfHeight,box.MirrorFlags)>0)return 1;
        double dx=x-sourceX,dy=y-sourceY,distance=Math.Sqrt(dx*dx+dy*dy);
        if(distance<=1e-9)return 1;
        double angle=Math.Atan2(dy,dx);if(angle<0)angle+=Tau;
        double bin=angle*_anglesPerRadian;
        double coverage;
        if(box.Quality==0)
            coverage=_rays[((int)Math.Floor(bin+.5))%_rays.Length].Coverage(distance);
        else
        {
            coverage=Sample(bin,distance);
            double spread=Math.Clamp(box.Quality*2.0*_anglesPerRadian/distance,1,8);
            coverage=(coverage*2+Sample(bin-spread,distance)+Sample(bin+spread,distance))*.25;
        }
        return 1-coverage*(box.Opacity/255.0);
    }

    private double Sample(double bin,double distance)
    {
        int integral=(int)Math.Floor(bin);double fraction=bin-integral;
        int a=(integral%_rays.Length+_rays.Length)%_rays.Length,b=(a+1)%_rays.Length;
        return _rays[a].Coverage(distance)*(1-fraction)+_rays[b].Coverage(distance)*fraction;
    }
}
