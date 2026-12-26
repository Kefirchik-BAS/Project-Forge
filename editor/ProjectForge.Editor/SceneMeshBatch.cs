using System.Numerics;
using System.Runtime.InteropServices;

namespace ProjectForge.Editor;

/// <summary>Immutable world-space geometry built once from the currently loaded scene, shared with both preview backends.</summary>
internal sealed class SceneMeshBatch
{
    internal ForgeMeshVertex3D[] Vertices { get; }
    internal ushort[] Indices { get; }
    internal IReadOnlyList<(Vector3 A,Vector3 B,Vector3 C,int Rgb,Guid Id)> Faces { get; }
    private readonly Vector3 _center;
    private readonly float _radius;
    internal bool IsEmpty => Indices.Length == 0;
    internal bool HasGeometry { get; }

    /// <summary>Generate a bounded batch of opaque face-coloured triangles with stable ordering.</summary>
    internal SceneMeshBatch(ScenePrimitive3D[] items,IReadOnlyDictionary<string,ObjTriangle[]>? assets=null,SceneLighting3D? lighting=null)
    {
        var geometry=ScenePrimitives3D.Triangles(items,assets,lighting,includeHidden:true).Take(ProjectMeshAssets.MaxSceneTriangles+1).ToArray();
        if(geometry.Length>ProjectMeshAssets.MaxSceneTriangles)throw new InvalidDataException("Scene 3D triangle limit exceeded.");
        HasGeometry=geometry.Length>0;
        var hidden=items.Where(p=>p.RenderHidden).Select(p=>p.Id).ToHashSet();
        var triangles=hidden.Count==0?geometry:geometry.Where(t=>!hidden.Contains(t.Id)).ToArray();
        Faces=Array.AsReadOnly(triangles);
        Vertices=new ForgeMeshVertex3D[triangles.Length*3];Indices=new ushort[Vertices.Length];
        int i=0;var min=new Vector3(float.MaxValue);var max=new Vector3(float.MinValue);
        // Fit the active world, not a transient visibility subset; even the last hidden object keeps camera framing.
        foreach(var triangle in geometry)
        {
            min=Vector3.Min(min,Vector3.Min(triangle.A,Vector3.Min(triangle.B,triangle.C)));
            max=Vector3.Max(max,Vector3.Max(triangle.A,Vector3.Max(triangle.B,triangle.C)));
        }
        foreach(var triangle in triangles)
        {
            var rgba=((uint)triangle.Rgb<<8)|255;
            AddVertex(triangle.A,rgba);AddVertex(triangle.B,rgba);AddVertex(triangle.C,rgba);
        }
        void AddVertex(Vector3 p,uint rgba)
        {
            Vertices[i]=new(p.X,p.Y,p.Z,rgba);
            Indices[i]=checked((ushort)i);i++;
        }
        _center=HasGeometry?(min+max)/2:Vector3.Zero;
        _radius=HasGeometry?Math.Max(1,Vector3.Distance(min,max)/2):1;
    }

    internal static readonly float DefaultElevation=MathF.Atan(.65f)*180/MathF.PI;

    /// <summary>Fit all enabled geometry; optional free-view parameters never override an authored camera.</summary>
    internal ForgeCamera3D Camera(double width,double height,float angle=30,SceneCamera3D? authored=null,
        float? elevation=null,float zoom=1,Vector3 pan=default)
    {
        if(authored is { } c)return c.Native();
        float aspect=(float)Math.Clamp(width/Math.Max(1,height),.01,100);
        float distance=_radius*3/Math.Min(1,aspect)/Math.Clamp(float.IsFinite(zoom)?zoom:1,.5f,2.5f);
        float radians=(float.IsFinite(angle)?angle:30)*MathF.PI/180;
        float slope=elevation is float value && float.IsFinite(value)
            ? MathF.Tan(Math.Clamp(value,-85,85)*MathF.PI/180):.65f;
        if(!float.IsFinite(pan.X)||!float.IsFinite(pan.Y)||!float.IsFinite(pan.Z))pan=Vector3.Zero;
        pan=Vector3.Clamp(pan,new(-1000),new(1000));
        var target=_center+pan;
        var eye=target+Vector3.Normalize(new Vector3(MathF.Sin(radians),slope,MathF.Cos(radians)))*distance;
        return new()
        {
            Size=(uint)Marshal.SizeOf<ForgeCamera3D>(),EyeX=eye.X,EyeY=eye.Y,EyeZ=eye.Z,
            TargetX=target.X,TargetY=target.Y,TargetZ=target.Z,UpY=1,
            VerticalFovDegrees=2*MathF.Atan(1/1.6f)*180/MathF.PI,
            NearPlane=.01f,FarPlane=distance+pan.Length()+_radius*2+10
        };
    }
}
