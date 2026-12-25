using System.Numerics;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>A scene-local, authorable primitive; angles are degrees, applied X then Y then Z.</summary>
internal readonly record struct ScenePrimitive3D(Guid Id, string Name, bool Enabled, string Kind,
    Vector3 Position, Vector3 Rotation, Vector3 Scale, int Rgb, string? AssetPath=null, Vector3 AngularVelocity=default, float ControlSpeed=0)
{
    internal bool IsValid => Id != Guid.Empty && !string.IsNullOrWhiteSpace(Name) && Name.Length <= 80 &&
        !Name.Any(char.IsControl) && ((Kind is "cube" or "plane" && AssetPath is null)||(Kind=="obj"&&ProjectMeshAssets.IsPath(AssetPath))) && InRange(Position,-100,100) &&
        InRange(Rotation,-360,360) && InRange(AngularVelocity,-360,360) && ControlSpeed is >= 0 and <= 20 && InRange(Scale,.05f,20) && Rgb is >= 0 and <= 0xFFFFFF;

    /// <summary>Finite inclusive component bounds for serialized and live edits.</summary>
    private static bool InRange(Vector3 v,float min,float max) =>
        v.X >= min && v.X <= max && v.Y >= min && v.Y <= max && v.Z >= min && v.Z <= max;

    /// <summary>Local scale, explicit Euler rotation order, then world translation.</summary>
    internal Matrix4x4 Matrix => Matrix4x4.CreateScale(Scale) *
        Matrix4x4.CreateRotationX(Rotation.X*MathF.PI/180) *
        Matrix4x4.CreateRotationY(Rotation.Y*MathF.PI/180) *
        Matrix4x4.CreateRotationZ(Rotation.Z*MathF.PI/180) * Matrix4x4.CreateTranslation(Position);
}

/// <summary>Versioned, scene-local 3D authoring collection; independent of legacy 2D entity IDs.</summary>
internal static class ScenePrimitives3D
{
    internal const string Key = "forge.primitives3d";
    internal const int Limit = 128;

    /// <summary>Read strict v1/v2/v3/v4 JSON, whether just authored or loaded from the project file.</summary>
    internal static ScenePrimitive3D[] Read(ForgeSceneManifest scene)
    {
        if (scene.Settings is null || !scene.Settings.TryGetValue(Key,out var raw)) return [];
        try
        {
            if (raw is not JsonElement root || root.ValueKind != JsonValueKind.Object ||
                root.EnumerateObject().Count() != 2 || root.GetProperty("version").GetInt32() is not (1 or 2 or 3 or 4))
                throw Invalid();
            int version=root.GetProperty("version").GetInt32();
            bool assets=version>=2;
            var items = root.GetProperty("items");
            if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() > Limit) throw Invalid();
            var result = new List<ScenePrimitive3D>();
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || item.EnumerateObject().Count() != (version==4?11:version==3?10:assets?9:8)) throw Invalid();
                result.Add(new(item.GetProperty("id").GetGuid(),item.GetProperty("name").GetString() ?? "",
                    item.GetProperty("enabled").GetBoolean(),item.GetProperty("kind").GetString() ?? "",
                    Vector(item.GetProperty("position")),Vector(item.GetProperty("rotation")),
                    Vector(item.GetProperty("scale")),item.GetProperty("rgb").GetInt32(),assets?item.GetProperty("asset").GetString():null,
                    version>=3?Vector(item.GetProperty("angular_velocity")):Vector3.Zero,
                    version==4?item.GetProperty("control_speed").GetSingle():0));
            }
            Validate(result);
            return result.ToArray();
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        { throw Invalid(); }
    }

    /// <summary>Return a new settings snapshot; empty collections preserve the original scene format.</summary>
    internal static ForgeSceneManifest Write(ForgeSceneManifest scene,IReadOnlyCollection<ScenePrimitive3D> items)
    {
        Validate(items);
        var settings = new Dictionary<string,object?>(scene.Settings ?? new());
        if (items.Count == 0) settings.Remove(Key);
        else if(items.Any(p=>p.ControlSpeed>0))
            settings[Key] = JsonSerializer.SerializeToElement(new { version=4,items=items.Select(p=>new
            {
                id=p.Id,name=p.Name,enabled=p.Enabled,kind=p.Kind,position=Values(p.Position),
                rotation=Values(p.Rotation),scale=Values(p.Scale),rgb=p.Rgb,asset=p.AssetPath,
                angular_velocity=Values(p.AngularVelocity),control_speed=p.ControlSpeed
            }).ToArray() });
        else if(items.Any(p=>p.AngularVelocity!=Vector3.Zero))
            settings[Key] = JsonSerializer.SerializeToElement(new { version=3,items=items.Select(p=>new
            {
                id=p.Id,name=p.Name,enabled=p.Enabled,kind=p.Kind,position=Values(p.Position),
                rotation=Values(p.Rotation),scale=Values(p.Scale),rgb=p.Rgb,asset=p.AssetPath,
                angular_velocity=Values(p.AngularVelocity)
            }).ToArray() });
        else if(items.Any(p=>p.AssetPath is not null))
            settings[Key] = JsonSerializer.SerializeToElement(new { version=2,items=items.Select(p=>new
            {
                id=p.Id,name=p.Name,enabled=p.Enabled,kind=p.Kind,position=Values(p.Position),
                rotation=Values(p.Rotation),scale=Values(p.Scale),rgb=p.Rgb,asset=p.AssetPath
            }).ToArray() });
        else settings[Key] = JsonSerializer.SerializeToElement(new { version=1, items=items.Select(p => new
        {
            id=p.Id,name=p.Name,enabled=p.Enabled,kind=p.Kind,position=Values(p.Position),
            rotation=Values(p.Rotation),scale=Values(p.Scale),rgb=p.Rgb
        }).ToArray() });
        return scene with { Settings=settings };
    }

    /// <summary>Reject invalid primitives, duplicate IDs and unbounded batches atomically.</summary>
    private static void Validate(IReadOnlyCollection<ScenePrimitive3D> items)
    {
        if (items.Count > Limit || items.Any(p => !p.IsValid) || items.Select(p=>p.Id).Distinct().Count()!=items.Count)
            throw Invalid();
    }

    /// <summary>Read an exact three-number vector, not strings or missing elements.</summary>
    private static Vector3 Vector(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength()!=3) throw Invalid();
        return new(element[0].GetSingle(),element[1].GetSingle(),element[2].GetSingle());
    }

    private static float[] Values(Vector3 v) => [v.X,v.Y,v.Z];
    private static InvalidDataException Invalid() => new("Invalid scene 3D primitive data.");

    /// <summary>Generate bounded world-space triangles; a plane is horizontal in local XZ.</summary>
    internal static IEnumerable<(Vector3 A,Vector3 B,Vector3 C,int Rgb,Guid Id)> Triangles(IEnumerable<ScenePrimitive3D> items,IReadOnlyDictionary<string,ObjTriangle[]>? assets=null)
    {
        Vector3[] corners = [new(-.5f,-.5f,-.5f),new(.5f,-.5f,-.5f),new(.5f,.5f,-.5f),new(-.5f,.5f,-.5f),
            new(-.5f,-.5f,.5f),new(.5f,-.5f,.5f),new(.5f,.5f,.5f),new(-.5f,.5f,.5f)];
        int[][] faces = [[0,1,2,3],[4,7,6,5],[0,3,7,4],[1,5,6,2],[0,4,5,1],[3,2,6,7]];
        foreach (var primitive in items.Where(p => p.Enabled))
        {
            var matrix = primitive.Matrix;
            if(primitive.Kind=="obj")
            {
                if(primitive.AssetPath is { } path&&assets?.TryGetValue(path,out var mesh)==true)
                    foreach(var triangle in mesh)
                    {
                        var a=Vector3.Transform(triangle.A,matrix);var b=Vector3.Transform(triangle.B,matrix);var c=Vector3.Transform(triangle.C,matrix);
                        var cross=Vector3.Cross(b-a,c-a);
                        // Very small faces may collapse at large world positions due to float precision.
                        if(cross.LengthSquared()<=1e-20f)continue;
                        float light=.48f+.52f*MathF.Abs(Vector3.Dot(Vector3.Normalize(cross),Vector3.Normalize(new(.5f,1,.65f))));
                        yield return (a,b,c,Shade(primitive.Rgb,light),primitive.Id);
                    }
                continue;
            }
            if (primitive.Kind == "plane")
            {
                var a=Vector3.Transform(new(-.5f,0,-.5f),matrix);var b=Vector3.Transform(new(.5f,0,-.5f),matrix);
                var c=Vector3.Transform(new(.5f,0,.5f),matrix);var d=Vector3.Transform(new(-.5f,0,.5f),matrix);
                yield return (a,b,c,primitive.Rgb,primitive.Id);yield return (a,c,d,primitive.Rgb,primitive.Id);continue;
            }
            var vertices = corners.Select(v=>Vector3.Transform(v,matrix)).ToArray();
            foreach (var face in faces)
            {
                var a=vertices[face[0]];var b=vertices[face[1]];var c=vertices[face[2]];var d=vertices[face[3]];
                var normal=Vector3.Normalize(Vector3.Cross(b-a,c-a));
                float light=.48f+.52f*MathF.Abs(Vector3.Dot(normal,Vector3.Normalize(new(.5f,1,.65f))));
                int rgb=Shade(primitive.Rgb,light);
                yield return (a,b,c,rgb,primitive.Id);yield return (a,c,d,rgb,primitive.Id);
            }
        }
    }

    /// <summary>Simple face contrast for authoring, not runtime lighting.</summary>
    private static int Shade(int rgb,float factor) =>
        ((int)(((rgb>>16)&255)*factor)<<16)|((int)(((rgb>>8)&255)*factor)<<8)|(int)((rgb&255)*factor);
}
