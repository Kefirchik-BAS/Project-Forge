using System.Numerics;
using System.Runtime.InteropServices;

namespace ProjectForge.Editor;

/// <summary>Immutable world-space geometry built once from the currently loaded scene, shared with both preview backends.</summary>
internal sealed class SceneMeshBatch
{
    internal ForgeMeshVertex3D[] Vertices { get; }
    internal ushort[] Indices { get; }
    private readonly Vector3 _center;
    private readonly float _radius;
    internal bool IsEmpty => Indices.Length == 0;

    /// <summary>Generate a bounded batch of opaque face-coloured triangles with stable ordering.</summary>
    internal SceneMeshBatch(ScenePrimitive3D[] items,IReadOnlyDictionary<string,ObjTriangle[]>? assets=null)
    {
        var triangles=ScenePrimitives3D.Triangles(items,assets).Take(ProjectMeshAssets.MaxSceneTriangles+1).ToArray();
        if(triangles.Length>ProjectMeshAssets.MaxSceneTriangles)throw new InvalidDataException("Scene 3D triangle limit exceeded.");
        Vertices=new ForgeMeshVertex3D[triangles.Length*3];Indices=new ushort[Vertices.Length];
        int i=0;var min=new Vector3(float.MaxValue);var max=new Vector3(float.MinValue);
        foreach(var triangle in triangles)
            foreach(var p in new[]{triangle.A,triangle.B,triangle.C})
            {
                min=Vector3.Min(min,p);max=Vector3.Max(max,p);
                Vertices[i]=new(p.X,p.Y,p.Z,((uint)triangle.Rgb<<8)|255);
                Indices[i]=checked((ushort)i);i++;
            }
        _center=IsEmpty?Vector3.Zero:(min+max)/2;
        _radius=IsEmpty?1:Math.Max(1,Vector3.Distance(min,max)/2);
    }

    /// <summary>Initial camera fits all enabled geometry; perspective is shared with the authoring view.</summary>
    internal ForgeCamera3D Camera(double width,double height,float angle=30,SceneCamera3D? authored=null)
    {
        if(authored is { } c)return c.Native();
        float aspect=(float)Math.Clamp(width/Math.Max(1,height),.01,100);
        float distance=_radius*3/Math.Min(1,aspect);
        float radians=angle*MathF.PI/180;
        var eye=_center+Vector3.Normalize(new Vector3(MathF.Sin(radians),.65f,MathF.Cos(radians)))*distance;
        return new()
        {
            Size=(uint)Marshal.SizeOf<ForgeCamera3D>(),EyeX=eye.X,EyeY=eye.Y,EyeZ=eye.Z,
            TargetX=_center.X,TargetY=_center.Y,TargetZ=_center.Z,UpY=1,
            VerticalFovDegrees=2*MathF.Atan(1/1.6f)*180/MathF.PI,
            NearPlane=.01f,FarPlane=distance+_radius*2+10
        };
    }
}
