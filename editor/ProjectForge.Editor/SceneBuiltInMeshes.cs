using System.Numerics;

namespace ProjectForge.Editor;

/// <summary>Immutable local-unit geometry used by both CPU projection and GPU mesh batches.</summary>
internal static class SceneBuiltInMeshes
{
    private const int Segments=16;
    private const int Latitudes=8;
    internal const int SphereTriangleCount=2*Segments*(Latitudes-1);
    internal const int CylinderTriangleCount=4*Segments;
    private static readonly IReadOnlyList<ObjTriangle> Sphere=Array.AsReadOnly(BuildSphere());
    private static readonly IReadOnlyList<ObjTriangle> Cylinder=Array.AsReadOnly(BuildCylinder());

    /// <summary>Return read-only cached triangles; never load assets or change authoring state.</summary>
    internal static bool TryGet(string kind,out IReadOnlyList<ObjTriangle> triangles)
    {
        triangles=kind switch {"sphere"=>Sphere,"cylinder"=>Cylinder,_=>Array.Empty<ObjTriangle>()};
        return triangles.Count!=0;
    }

    /// <summary>Construct a UV sphere with exact poles and no degenerate pole quads.</summary>
    private static ObjTriangle[] BuildSphere()
    {
        var result=new List<ObjTriangle>(SphereTriangleCount);
        Vector3 Point(int latitude,int azimuth)
        {
            if(latitude==0)return new(0,.5f,0);
            if(latitude==Latitudes)return new(0,-.5f,0);
            float phi=MathF.PI*latitude/Latitudes;
            return Ring(azimuth,.5f*MathF.Sin(phi),.5f*MathF.Cos(phi));
        }
        for(int lat=0;lat<Latitudes;lat++)
            for(int az=0;az<Segments;az++)
            {
                var a=Point(lat,az);var b=Point(lat,az+1);
                var c=Point(lat+1,az+1);var d=Point(lat+1,az);
                if(lat!=0)result.Add(Outward(a,b,c));
                if(lat!=Latitudes-1)result.Add(Outward(a,c,d));
            }
        return result.ToArray();
    }

    /// <summary>Construct a closed cylinder with a centred flat cap at each end.</summary>
    private static ObjTriangle[] BuildCylinder()
    {
        var result=new List<ObjTriangle>(CylinderTriangleCount);
        for(int i=0;i<Segments;i++)
        {
            var a=Ring(i,.5f,-.5f);var b=Ring(i+1,.5f,-.5f);
            var c=Ring(i+1,.5f,.5f);var d=Ring(i,.5f,.5f);
            result.Add(Outward(a,b,c));result.Add(Outward(a,c,d));
            result.Add(Outward(new(0,-.5f,0),b,a));
            result.Add(Outward(new(0,.5f,0),d,c));
        }
        return result.ToArray();
    }

    /// <summary>Reuse the identical seam sample at index Segments rather than relying on trigonometric rounding.</summary>
    private static Vector3 Ring(int index,float radius,float height)
    {
        float angle=MathF.Tau*(index%Segments)/Segments;
        return new(MathF.Cos(angle)*radius,height,MathF.Sin(angle)*radius);
    }

    /// <summary>Ensure a consistent outward local winding for every closed convex face.</summary>
    private static ObjTriangle Outward(Vector3 a,Vector3 b,Vector3 c)=>
        Vector3.Dot(Vector3.Cross(b-a,c-a),a+b+c)>=0?new(a,b,c):new(a,c,b);
}
