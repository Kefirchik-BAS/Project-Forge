using System.Numerics;
using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Editor-only world planes; the coordinate perpendicular to the selected plane is preserved.</summary>
internal enum PlacementPlane3D { XZ, XY, YZ }

internal static class PlacementPlanes3D
{
    /// <summary>World normal and in-plane axes, used by both unprojection and the reference grid.</summary>
    internal static (Vector3 Normal,Vector3 U,Vector3 V) Basis(this PlacementPlane3D plane)=>plane switch
    {
        PlacementPlane3D.XY=>(Vector3.UnitZ,Vector3.UnitX,Vector3.UnitY),
        PlacementPlane3D.YZ=>(Vector3.UnitX,Vector3.UnitY,Vector3.UnitZ),
        _=>(Vector3.UnitY,Vector3.UnitX,Vector3.UnitZ)
    };

    /// <summary>Keep the locked coordinate exact, rather than relying on floating-point cancellation.</summary>
    internal static Vector3 Lock(this PlacementPlane3D plane,Vector3 value,Vector3 origin)=>plane switch
    {
        PlacementPlane3D.XY=>new(value.X,value.Y,origin.Z),
        PlacementPlane3D.YZ=>new(origin.X,value.Y,value.Z),
        _=>new(value.X,origin.Y,value.Z)
    };
}

/// <summary>Software authoring/preview projection using the same view and perspective as the native camera.
/// Clips polygons against all six frustum planes before division; painter sorting remains approximate.</summary>
internal sealed class SceneProjection3D
{
    private readonly Vector3 _eye,_forward,_right,_up;
    private readonly float _tanX,_tanY,_near,_far;
    private readonly double _width,_height;

    /// <summary>Create a stable orthonormal view basis and camera-space frustum.</summary>
    internal SceneProjection3D(ForgeCamera3D camera,double width,double height)
    {
        _eye=new(camera.EyeX,camera.EyeY,camera.EyeZ);
        _forward=Vector3.Normalize(new Vector3(camera.TargetX,camera.TargetY,camera.TargetZ)-_eye);
        _right=Vector3.Normalize(Vector3.Cross(_forward,Vector3.UnitY));_up=Vector3.Cross(_right,_forward);
        _tanY=MathF.Tan(camera.VerticalFovDegrees*MathF.PI/360);
        _tanX=_tanY*(float)(width/height);_near=camera.NearPlane;_far=camera.FarPlane;
        _width=width;_height=height;
    }

    /// <summary>Unproject a viewport point onto the selected world plane passing through the object origin.</summary>
    internal Vector3? OnPlane(Point point,PlacementPlane3D plane,Vector3 origin)
    {
        if(!Finite(origin)||!double.IsFinite(point.X)||!double.IsFinite(point.Y)||
            _width<1||_height<1||point.X<0||point.X>_width||point.Y<0||point.Y>_height)return null;
        var ray=_forward+_right*((float)(2*point.X/_width-1)*_tanX)+
            _up*((float)(1-2*point.Y/_height)*_tanY);
        var normal=plane.Basis().Normal;
        float denom=Vector3.Dot(ray,normal);
        if(Math.Abs(denom)<1e-5f)return null;
        float depth=Vector3.Dot(origin-_eye,normal)/denom;
        if(!float.IsFinite(depth)||depth<_near||depth>_far)return null;
        var hit=_eye+ray*depth;
        return Finite(hit)?plane.Lock(hit,origin):null;
    }

    /// <summary>Compatibility helper for horizontal placement.</summary>
    internal Vector3? OnHorizontalPlane(Point point,float y)=>OnPlane(point,PlacementPlane3D.XZ,new(0,y,0));

    /// <summary>Clip and project one triangle; returns null when fully outside the view.</summary>
    internal (Point[] Points,float Depth)? Triangle(Vector3 a,Vector3 b,Vector3 c)
    {
        a=View(a);b=View(b);c=View(c);
        if(!Finite(a)||!Finite(b)||!Finite(c))return null;
        int outsideA=OutsideMask(a),outsideB=OutsideMask(b),outsideC=OutsideMask(c);
        // A shared outside plane rejects the triangle without allocating or clipping.
        if((outsideA&outsideB&outsideC)!=0)return null;
        if((outsideA|outsideB|outsideC)==0)
            return ([Screen(a),Screen(b),Screen(c)],(float)(((double)a.Z+b.Z+c.Z)/3));

        // A convex triangle normally gains at most one vertex per plane (3 + 6).
        // Even alternating inside/outside signs can add at most floor(n/2) per plane:
        // 3 -> 4 -> 6 -> 9 -> 13 -> 19 -> 28, so 32 also covers numerical degeneracies.
        // Only the final visible screen polygon is allocated.
        Span<Vector3> input=stackalloc Vector3[32],output=stackalloc Vector3[32];
        input[0]=a;input[1]=b;input[2]=c;int count=3;
        for(int plane=0;plane<6;plane++)
        {
            count=Clip(input[..count],output,plane);
            if(count==0)return null;
            var swap=input;input=output;output=swap;
        }
        if(count<3)return null;
        var points=new Point[count];double depth=0;
        for(int i=0;i<count;i++){points[i]=Screen(input[i]);depth+=input[i].Z;}
        return (points,(float)(depth/count));
    }

    /// <summary>Clip and project one wire segment against the same six planes as solid faces.</summary>
    internal (Point A,Point B)? Segment(Vector3 a,Vector3 b)
    {
        a=View(a); b=View(b);
        if(!Finite(a)||!Finite(b) ||
            !ClipLine(ref a,ref b,a.Z-_near,b.Z-_near) ||
            !ClipLine(ref a,ref b,_far-a.Z,_far-b.Z) ||
            !ClipLine(ref a,ref b,a.X+a.Z*_tanX,b.X+b.Z*_tanX) ||
            !ClipLine(ref a,ref b,a.Z*_tanX-a.X,b.Z*_tanX-b.X) ||
            !ClipLine(ref a,ref b,a.Y+a.Z*_tanY,b.Y+b.Z*_tanY) ||
            !ClipLine(ref a,ref b,a.Z*_tanY-a.Y,b.Z*_tanY-b.Y))return null;
        return (Screen(a),Screen(b));
    }

    private Point Screen(Vector3 v)=>new(_width*.5*(1+Math.Clamp(v.X/(v.Z*_tanX),-1,1)),
        _height*.5*(1-Math.Clamp(v.Y/(v.Z*_tanY),-1,1)));

    /// <summary>Clip a segment to one signed plane before perspective division.</summary>
    private static bool ClipLine(ref Vector3 a,ref Vector3 b,float da,float db)
    {
        if(da<0 && db<0)return false;
        if((da<0)!=(db<0))
        {
            var point=Vector3.Lerp(a,b,Math.Clamp(da/(da-db),0,1));
            if(da<0)a=point;else b=point;
        }
        return true;
    }

    private static bool Finite(Vector3 v)=>float.IsFinite(v.X)&&float.IsFinite(v.Y)&&float.IsFinite(v.Z);

    /// <summary>Right-handed world to camera coordinates with positive forward distance.</summary>
    private Vector3 View(Vector3 world)
    {
        var v=world-_eye;return new(Vector3.Dot(v,_right),Vector3.Dot(v,_up),Vector3.Dot(v,_forward));
    }

    /// <summary>Bit set for each plane excluding the vertex; the same signed distances feed clipping.</summary>
    private int OutsideMask(Vector3 v)
    {
        float x=v.Z*_tanX,y=v.Z*_tanY;
        return (!(v.Z-_near>=0)?1:0)|(!(_far-v.Z>=0)?2:0)|
            (!(v.X+x>=0)?4:0)|(!(x-v.X>=0)?8:0)|
            (!(v.Y+y>=0)?16:0)|(!(y-v.Y>=0)?32:0);
    }

    /// <summary>Signed distance to each of the six frustum planes, in the original clipping order.</summary>
    private float Distance(Vector3 v,int plane)=>plane switch
    {
        0=>v.Z-_near,1=>_far-v.Z,2=>v.X+v.Z*_tanX,3=>v.Z*_tanX-v.X,
        4=>v.Y+v.Z*_tanY,_=>v.Z*_tanY-v.Y
    };

    /// <summary>Sutherland-Hodgman clipping into a bounded caller-owned polygon, before perspective division.</summary>
    private int Clip(ReadOnlySpan<Vector3> input,Span<Vector3> output,int plane)
    {
        int count=0;var last=input[^1];float old=Distance(last,plane);
        foreach(var next in input)
        {
            float d=Distance(next,plane);bool inside=d>=0,previous=old>=0;
            if(inside!=previous)output[count++]=Vector3.Lerp(last,next,Math.Clamp(old/(old-d),0,1));
            if(inside)output[count++]=next;
            last=next;old=d;
        }
        return count;
    }
}
