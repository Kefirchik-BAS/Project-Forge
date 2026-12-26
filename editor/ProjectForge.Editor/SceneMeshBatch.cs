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
        :this(items,ScenePrimitives3D.Triangles(items,assets,lighting,includeHidden:true).Take(ProjectMeshAssets.MaxSceneTriangles+1).ToArray()){}

    /// <summary>Assemble already transformed world-space faces without changing the visible subset or camera bounds.</summary>
    internal static SceneMeshBatch FromGeometry(ScenePrimitive3D[] items,(Vector3 A,Vector3 B,Vector3 C,int Rgb,Guid Id)[] geometry)
        =>new(items,geometry);

    private SceneMeshBatch(ScenePrimitive3D[] items,(Vector3 A,Vector3 B,Vector3 C,int Rgb,Guid Id)[] geometry)
    {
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

    /// <summary>Compute world-space visible face bounds for one selected object, without rebuilding geometry.</summary>
    internal bool TryGetVisibleBounds(Guid id,out Vector3 center,out float radius)
    {
        var min=new Vector3(float.MaxValue);var max=new Vector3(float.MinValue);
        bool found=false;
        foreach(var triangle in Faces)
        {
            if(triangle.Id!=id)continue;
            found=true;
            min=Vector3.Min(min,Vector3.Min(triangle.A,Vector3.Min(triangle.B,triangle.C)));
            max=Vector3.Max(max,Vector3.Max(triangle.A,Vector3.Max(triangle.B,triangle.C)));
        }
        center=found?(min+max)/2:Vector3.Zero;
        radius=found?Math.Max(.1f,Vector3.Distance(min,max)/2):0;
        return found;
    }

    internal static readonly float DefaultElevation=MathF.Atan(.65f)*180/MathF.PI;

    /// <summary>Fit all enabled geometry; optional free-view parameters never override an authored camera.</summary>
    internal ForgeCamera3D Camera(double width,double height,float angle=30,SceneCamera3D? authored=null,
        float? elevation=null,float zoom=1,Vector3 pan=default,float? focusRadius=null,Vector3? focusCenter=null)
    {
        if(authored is { } c)return c.Native();
        float aspect=(float)Math.Clamp(width/Math.Max(1,height),.01,100);
        float radius=focusRadius is >0 && float.IsFinite(focusRadius.Value)?focusRadius.Value:_radius;
        float distance=radius*3/Math.Min(1,aspect)/Math.Clamp(float.IsFinite(zoom)?zoom:1,.5f,2.5f);
        float radians=(float.IsFinite(angle)?angle:30)*MathF.PI/180;
        float slope=elevation is float value && float.IsFinite(value)
            ? MathF.Tan(Math.Clamp(value,-85,85)*MathF.PI/180):.65f;
        if(!float.IsFinite(pan.X)||!float.IsFinite(pan.Y)||!float.IsFinite(pan.Z))pan=Vector3.Zero;
        pan=Vector3.Clamp(pan,new(-1000),new(1000));
        var target=(focusCenter??_center)+pan;
        var eye=target+Vector3.Normalize(new Vector3(MathF.Sin(radians),slope,MathF.Cos(radians)))*distance;
        return new()
        {
            Size=(uint)Marshal.SizeOf<ForgeCamera3D>(),EyeX=eye.X,EyeY=eye.Y,EyeZ=eye.Z,
            TargetX=target.X,TargetY=target.Y,TargetZ=target.Z,UpY=1,
            VerticalFovDegrees=2*MathF.Atan(1/1.6f)*180/MathF.PI,
            NearPlane=.01f,FarPlane=distance+Vector3.Distance(target,_center)+_radius*2+10
        };
    }
}

/// <summary>Runtime scene-scoped cache: loaded OBJ arrays and lighting stay fixed until scene replacement.
/// Rebuild only objects whose authored geometry or runtime pose changed, not the entire world.</summary>
internal sealed class SceneMeshPoseCache(IReadOnlyDictionary<string,ObjTriangle[]> assets,SceneLighting3D? lighting)
{
    private sealed record Entry(ScenePrimitive3D Key,int Budget,(Vector3 A,Vector3 B,Vector3 C,int Rgb,Guid Id)[]? Faces);
    private Dictionary<Guid,Entry> _entries=new();
    internal long GeometryBuilds { get; private set; }

    /// <summary>Keep at most one face sequence per enabled object and preserve the original scene order.</summary>
    internal SceneMeshBatch Build(ScenePrimitive3D[] items)
    {
        var next=new Dictionary<Guid,Entry>(items.Length);
        int budget=0,unchanged=0;
        foreach(var item in items)
        {
            if(!item.Enabled)continue;
            // Hidden objects still contribute geometry to camera fit; their visibility is applied by the batch.
            var key=item with { RenderHidden=false };
            if(_entries.TryGetValue(item.Id,out var entry)&&entry.Key==key)unchanged+=entry.Budget;
            else entry=new(key,ProjectMeshAssets.TriangleBudget(key,assets),null);
            budget+=entry.Budget;
            if(budget>ProjectMeshAssets.MaxSceneTriangles)throw new InvalidDataException("Scene 3D triangle limit exceeded.");
            next.Add(item.Id,entry);
        }
        // When most geometry is moving, generating one full stream avoids per-object arrays and copies.
        // Keep only pose keys so a scene that later becomes static can enter the cached path again.
        if(_entries.Count>0&&unchanged*2<budget)
        {
            var fresh=new SceneMeshBatch(items,assets,lighting);
            GeometryBuilds+=next.Count;
            foreach(var item in items)
                if(next.TryGetValue(item.Id,out var entry)&&entry.Faces is not null)next[item.Id]=entry with { Faces=null };
            _entries=next;
            return fresh;
        }
        int count=0;
        foreach(var item in items)
        {
            if(!next.TryGetValue(item.Id,out var entry))continue;
            if(entry.Faces is null)
            {
                var faces=ScenePrimitives3D.Triangles([entry.Key],assets,lighting,includeHidden:true)
                    .Take(ProjectMeshAssets.MaxSceneTriangles-count+1).ToArray();
                entry=entry with { Faces=faces };next[item.Id]=entry;GeometryBuilds++;
            }
            count+=entry.Faces.Length;
            if(count>ProjectMeshAssets.MaxSceneTriangles)throw new InvalidDataException("Scene 3D triangle limit exceeded.");
        }
        var geometry=new (Vector3 A,Vector3 B,Vector3 C,int Rgb,Guid Id)[count];
        int offset=0;
        foreach(var item in items)
        {
            if(!next.TryGetValue(item.Id,out var entry))continue;
            entry.Faces!.CopyTo(geometry,offset);offset+=entry.Faces.Length;
        }
        var batch=SceneMeshBatch.FromGeometry(items,geometry);
        _entries=next;
        return batch;
    }
}
