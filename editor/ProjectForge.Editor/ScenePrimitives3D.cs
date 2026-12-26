using System.Numerics;
using System.Text.Json;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

/// <summary>Explicit SI collider geometry and material; independent of visual scale.</summary>
internal readonly record struct SceneBody3D(string Motion,string Shape,Vector3 HalfExtent,float Radius,
    Vector3 Velocity,float Density,float Friction,float Restitution,float GravityFactor,
    Vector3 AngularVelocity=default,float LinearDamping=.05f,float AngularDamping=.05f,uint RotationLocks=0,uint CollisionLayer=0,uint CollisionMask=255,bool Sensor=false)
{
    internal bool IsValid => (Motion is "static" or "dynamic") && (Shape is "box" or "sphere" or "cylinder" or "capsule") &&
        InRange(HalfExtent,.025f,10) && Radius is >= .025f and <= 10 && InRange(Velocity,-100,100) &&
        InRange(AngularVelocity,-25,25) && LinearDamping is >=0 and <=10 && AngularDamping is >=0 and <=10 &&
        (!Sensor||Motion=="static") && CollisionLayer<=7 && CollisionMask<=255 && RotationLocks<=7 && ((RotationLocks&1)==0||AngularVelocity.X==0) &&
        ((RotationLocks&2)==0||AngularVelocity.Y==0) && ((RotationLocks&4)==0||AngularVelocity.Z==0) &&
        (Motion=="dynamic" || (Velocity==Vector3.Zero && !HasMotionExtension && RotationLocks==0)) && Density is >= .1f and <= 10000 &&
        Friction is >=0 and <=1 && Restitution is >=0 and <=1 && GravityFactor is >=0 and <=4;

    /// <summary>ABI 1.27 is needed only for a non-default authored collision filter.</summary>
    internal bool HasCollisionFilter => CollisionLayer!=0 || CollisionMask!=255;

    /// <summary>Test category acceptance without treating geometric overlap as a contact.</summary>
    internal bool AcceptsCollisionCategory(uint category)=>category<8&&(CollisionMask&(1u<<(int)category))!=0;

    /// <summary>Both bodies must accept each other's category. Motion type is checked separately.</summary>
    internal bool HasMutualCollisionFilter(in SceneBody3D other)=>
        AcceptsCollisionCategory(other.CollisionLayer)&&other.AcceptsCollisionCategory(CollisionLayer);

    internal bool HasMotionExtension => AngularVelocity!=Vector3.Zero || LinearDamping!=.05f || AngularDamping!=.05f;

    private static bool InRange(Vector3 v,float lower,float upper) =>
        v.X>=lower && v.X<=upper && v.Y>=lower && v.Y<=upper && v.Z>=lower && v.Z<=upper;

    /// <summary>Reasonable initial dimensions, with a thin explicit collider for a visual plane.</summary>
    internal static SceneBody3D DefaultFor(ScenePrimitive3D item) => new("static",item.Kind switch {"sphere"=>"sphere","cylinder"=>"cylinder",_=>"box"},
        item.Kind=="plane" ? new(item.Scale.X/2,.05f,item.Scale.Z/2) : item.Scale/2,
        (item.Kind=="cylinder"?MathF.Min(item.Scale.X,item.Scale.Z):MathF.Min(item.Scale.X,MathF.Min(item.Scale.Y,item.Scale.Z)))/2,Vector3.Zero,1000,.5f,0,1);
}

/// <summary>Fixed-tick, solver-owned capsule movement (metres/second). A zero jump speed disables jump.</summary>
internal readonly record struct SceneCharacter3D(float WalkSpeed,float JumpSpeed,float Acceleration=0,float Braking=0,int JumpBufferMs=0,int CoyoteMs=0,bool CameraRelative=false)
{
    internal static SceneCharacter3D Default=>new(4,5);
    internal bool IsValid=>WalkSpeed is >=.1f and <=12&&JumpSpeed is >=0 and <=15&&
        Acceleration is >=0 and <=100&&Braking is >=0 and <=100&&
        JumpBufferMs is >=0 and <=250&&CoyoteMs is >=0 and <=250;
    internal bool HasAcceleration=>Acceleration>0||Braking>0;
    internal bool HasJumpGrace=>JumpBufferMs>0||CoyoteMs>0;
}

/// <summary>One persistent outgoing rigid distance joint or damped spring, in local centre-of-mass metres.</summary>
internal readonly record struct SceneDistanceJoint3D(Guid Target,float RestLength,Vector3 AnchorOwner=default,
    Vector3 AnchorTarget=default,float Hertz=0,float DampingRatio=0)
{
    internal DistanceJoint3DDescription Describe(Guid owner)=>new(new(owner),new(Target),RestLength,AnchorOwner,AnchorTarget,Hertz,DampingRatio);
    internal bool IsValid(Guid owner)=>Describe(owner).IsValid;
    /// <summary>Convert an unscaled local COM anchor using the same XYZ rotation as the body.</summary>
    internal static Vector3 WorldAnchor(ScenePrimitive3D item,Vector3 anchor)=>
        Vector3.Transform(anchor,Matrix4x4.CreateRotationX(item.Rotation.X*MathF.PI/180)*
            Matrix4x4.CreateRotationY(item.Rotation.Y*MathF.PI/180)*Matrix4x4.CreateRotationZ(item.Rotation.Z*MathF.PI/180))+item.Position;
    /// <summary>Require two distinct solid bodies with at least one dynamic, even when disabled in the scene.</summary>
    internal bool CanConnect(ScenePrimitive3D owner,ScenePrimitive3D target)=>owner.Id!=target.Id&&Target==target.Id&&
        owner.Body is {Sensor:false} a&&target.Body is {Sensor:false} b&&(a.Motion=="dynamic"||b.Motion=="dynamic");
}

/// <summary>A scene-local primitive; angles are degrees, applied X then Y then Z. RenderHidden is a runtime-only override and is never serialized.</summary>
internal readonly record struct ScenePrimitive3D(Guid Id, string Name, bool Enabled, string Kind,
    Vector3 Position, Vector3 Rotation, Vector3 Scale, int Rgb, string? AssetPath=null, Vector3 AngularVelocity=default, float ControlSpeed=0, SceneBody3D? Body=null, bool RenderHidden=false, SceneCharacter3D? Character=null, SceneDistanceJoint3D? Joint=null)
{
    internal bool IsValid => Id != Guid.Empty && !string.IsNullOrWhiteSpace(Name) && Name.Length <= 80 &&
        !Name.Any(char.IsControl) && ((Kind is "cube" or "plane" or "sphere" or "cylinder" && AssetPath is null)||(Kind=="obj"&&ProjectMeshAssets.IsPath(AssetPath))) && InRange(Position,-100,100) &&
        InRange(Rotation,-360,360) && InRange(AngularVelocity,-360,360) && ControlSpeed is >= 0 and <= 20 && InRange(Scale,.05f,20) && Rgb is >= 0 and <= 0xFFFFFF &&
        (Body is null || (Body.Value.IsValid && AngularVelocity==Vector3.Zero && ControlSpeed==0)) &&
        (Joint is null || Joint.Value.IsValid(Id)) &&
        (Character is null || (Character.Value.IsValid && Body is {Motion:"dynamic",Shape:"capsule",GravityFactor:>0} c &&
            (c.RotationLocks&5)==5 && Rotation.X==0 && Rotation.Z==0));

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

    /// <summary>Read strict v1–v14 JSON, whether just authored or loaded from the project file.</summary>
    internal static ScenePrimitive3D[] Read(ForgeSceneManifest scene)
    {
        if (scene.Settings is null || !scene.Settings.TryGetValue(Key,out var raw)) return [];
        try
        {
            if (raw is not JsonElement root || root.ValueKind != JsonValueKind.Object ||
                root.EnumerateObject().Count() != 2 || root.GetProperty("version").GetInt32() is not (1 or 2 or 3 or 4 or 5 or 6 or 7 or 8 or 9 or 10 or 11 or 12 or 13 or 14))
                throw Invalid();
            int version=root.GetProperty("version").GetInt32();
            bool assets=version>=2;
            var items = root.GetProperty("items");
            if (items.ValueKind != JsonValueKind.Array || items.GetArrayLength() > Limit) throw Invalid();
            var result = new List<ScenePrimitive3D>();
            foreach (var item in items.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object || item.EnumerateObject().Count() != (version>=14?14:version>=8?13:version>=5?12:version==4?11:version==3?10:assets?9:8)) throw Invalid();
                result.Add(new(item.GetProperty("id").GetGuid(),item.GetProperty("name").GetString() ?? "",
                    item.GetProperty("enabled").GetBoolean(),item.GetProperty("kind").GetString() ?? "",
                    Vector(item.GetProperty("position")),Vector(item.GetProperty("rotation")),
                    Vector(item.GetProperty("scale")),item.GetProperty("rgb").GetInt32(),assets?item.GetProperty("asset").GetString():null,
                    version>=3?Vector(item.GetProperty("angular_velocity")):Vector3.Zero,
                    version>=4?item.GetProperty("control_speed").GetSingle():0,
                    version>=5?ReadBody(item.GetProperty("body"),version):null,
                    Character:version>=8?ReadCharacter(item.GetProperty("character"),version):null,
                    Joint:version>=14?ReadJoint(item.GetProperty("joint")):null));
            }
            Validate(result);
            return result.ToArray();
        }
        catch (Exception ex) when (ex is InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        { throw Invalid(); }
    }

    /// <summary>Read the optional exact versioned body contract, with no inherited defaults for missing fields.</summary>
    private static SceneBody3D? ReadBody(JsonElement raw,int version)
    {
        if(raw.ValueKind==JsonValueKind.Null)return null;
        if(raw.ValueKind!=JsonValueKind.Object || raw.EnumerateObject().Count()!=(version>=13?16:version>=12?15:version>=7?13:version==6?12:9))throw Invalid();
        return new SceneBody3D(raw.GetProperty("motion").GetString()??"",raw.GetProperty("shape").GetString()??"",
            Vector(raw.GetProperty("half_extent")),raw.GetProperty("radius").GetSingle(),Vector(raw.GetProperty("velocity")),
            raw.GetProperty("density").GetSingle(),raw.GetProperty("friction").GetSingle(),raw.GetProperty("restitution").GetSingle(),
            raw.GetProperty("gravity_factor").GetSingle(),version>=6?Vector(raw.GetProperty("angular_velocity")):Vector3.Zero,
            version>=6?raw.GetProperty("linear_damping").GetSingle():.05f,version>=6?raw.GetProperty("angular_damping").GetSingle():.05f,
            version>=7?raw.GetProperty("rotation_locks").GetUInt32():0,
            version>=12?raw.GetProperty("collision_layer").GetUInt32():0,version>=12?raw.GetProperty("collision_mask").GetUInt32():255,
            version>=13&&raw.GetProperty("sensor").GetBoolean());
    }

    /// <summary>Encode a nullable body using the canonical field names.</summary>
    private static object? WriteBody(SceneBody3D? body,int version) => body is { } b ? version>=13 ? new
    {
        motion=b.Motion,shape=b.Shape,half_extent=Values(b.HalfExtent),radius=b.Radius,velocity=Values(b.Velocity),
        density=b.Density,friction=b.Friction,restitution=b.Restitution,gravity_factor=b.GravityFactor,
        angular_velocity=Values(b.AngularVelocity),linear_damping=b.LinearDamping,angular_damping=b.AngularDamping,rotation_locks=b.RotationLocks,
        collision_layer=b.CollisionLayer,collision_mask=b.CollisionMask,sensor=b.Sensor
    } : version>=12 ? (object)new
    {
        motion=b.Motion,shape=b.Shape,half_extent=Values(b.HalfExtent),radius=b.Radius,velocity=Values(b.Velocity),
        density=b.Density,friction=b.Friction,restitution=b.Restitution,gravity_factor=b.GravityFactor,
        angular_velocity=Values(b.AngularVelocity),linear_damping=b.LinearDamping,angular_damping=b.AngularDamping,rotation_locks=b.RotationLocks,
        collision_layer=b.CollisionLayer,collision_mask=b.CollisionMask
    } : version>=7 ? (object)new
    {
        motion=b.Motion,shape=b.Shape,half_extent=Values(b.HalfExtent),radius=b.Radius,velocity=Values(b.Velocity),
        density=b.Density,friction=b.Friction,restitution=b.Restitution,gravity_factor=b.GravityFactor,
        angular_velocity=Values(b.AngularVelocity),linear_damping=b.LinearDamping,angular_damping=b.AngularDamping,rotation_locks=b.RotationLocks
    } : version==6 ? (object)new
    {
        motion=b.Motion,shape=b.Shape,half_extent=Values(b.HalfExtent),radius=b.Radius,velocity=Values(b.Velocity),
        density=b.Density,friction=b.Friction,restitution=b.Restitution,gravity_factor=b.GravityFactor,
        angular_velocity=Values(b.AngularVelocity),linear_damping=b.LinearDamping,angular_damping=b.AngularDamping
    } : (object)new {
        motion=b.Motion,shape=b.Shape,half_extent=Values(b.HalfExtent),radius=b.Radius,velocity=Values(b.Velocity),
        density=b.Density,friction=b.Friction,restitution=b.Restitution,gravity_factor=b.GravityFactor} : null;

    /// <summary>Read the exact optional character controller contract, without hidden defaults.</summary>
    private static SceneCharacter3D? ReadCharacter(JsonElement raw,int version)
    {
        if(raw.ValueKind==JsonValueKind.Null)return null;
        if(raw.ValueKind!=JsonValueKind.Object||raw.EnumerateObject().Count()!=(version>=11?7:version>=10?6:version>=9?4:2))throw Invalid();
        return new(raw.GetProperty("walk_speed").GetSingle(),raw.GetProperty("jump_speed").GetSingle(),
            version>=9?raw.GetProperty("acceleration").GetSingle():0,version>=9?raw.GetProperty("braking").GetSingle():0,
            version>=10?raw.GetProperty("jump_buffer_ms").GetInt32():0,version>=10?raw.GetProperty("coyote_ms").GetInt32():0,
            version>=11&&raw.GetProperty("camera_relative").GetBoolean());
    }

    /// <summary>Serialize the nullable character component independently of physics dimensions.</summary>
    private static object? WriteCharacter(SceneCharacter3D? value,int version)=>value is { } c?
        version>=11?(object)new {walk_speed=c.WalkSpeed,jump_speed=c.JumpSpeed,acceleration=c.Acceleration,braking=c.Braking,
            jump_buffer_ms=c.JumpBufferMs,coyote_ms=c.CoyoteMs,camera_relative=c.CameraRelative}:
        version>=10?(object)new {walk_speed=c.WalkSpeed,jump_speed=c.JumpSpeed,acceleration=c.Acceleration,braking=c.Braking,jump_buffer_ms=c.JumpBufferMs,coyote_ms=c.CoyoteMs}:
        version>=9?(object)new {walk_speed=c.WalkSpeed,jump_speed=c.JumpSpeed,acceleration=c.Acceleration,braking=c.Braking}:
        new {walk_speed=c.WalkSpeed,jump_speed=c.JumpSpeed}:null;

    /// <summary>Read the exact optional joint contract. Collection validation resolves target identity.</summary>
    private static SceneDistanceJoint3D? ReadJoint(JsonElement raw)
    {
        if(raw.ValueKind==JsonValueKind.Null)return null;
        if(raw.ValueKind!=JsonValueKind.Object||raw.EnumerateObject().Count()!=6)throw Invalid();
        return new(raw.GetProperty("target").GetGuid(),raw.GetProperty("rest_length").GetSingle(),
            Vector(raw.GetProperty("anchor_owner")),Vector(raw.GetProperty("anchor_target")),
            raw.GetProperty("hertz").GetSingle(),raw.GetProperty("damping_ratio").GetSingle());
    }

    /// <summary>Serialize only authored values, never runtime identifiers or solver state.</summary>
    private static object? WriteJoint(SceneDistanceJoint3D? value)=>value is { } j?new
    {
        target=j.Target,rest_length=j.RestLength,anchor_owner=Values(j.AnchorOwner),anchor_target=Values(j.AnchorTarget),
        hertz=j.Hertz,damping_ratio=j.DampingRatio
    }:null;

    /// <summary>Return a new settings snapshot; empty collections preserve the original scene format.</summary>
    internal static ForgeSceneManifest Write(ForgeSceneManifest scene,IReadOnlyCollection<ScenePrimitive3D> items)
    {
        Validate(items);
        var settings = new Dictionary<string,object?>(scene.Settings ?? new());
        if (items.Count == 0) settings.Remove(Key);
        else if(items.Any(p=>p.Joint.HasValue))
            settings[Key]=JsonSerializer.SerializeToElement(new {version=14,items=items.Select(p=>new
            {
                id=p.Id,name=p.Name,enabled=p.Enabled,kind=p.Kind,position=Values(p.Position),
                rotation=Values(p.Rotation),scale=Values(p.Scale),rgb=p.Rgb,asset=p.AssetPath,
                angular_velocity=Values(p.AngularVelocity),control_speed=p.ControlSpeed,body=WriteBody(p.Body,14),
                character=WriteCharacter(p.Character,14),joint=WriteJoint(p.Joint)
            }).ToArray()});
        else if(items.Any(p=>p.Character.HasValue||p.Body is {HasCollisionFilter:true} or {Sensor:true}))
        {
            int version=items.Any(p=>p.Body is {Sensor:true})?13:items.Any(p=>p.Body is {HasCollisionFilter:true})?12:items.Any(p=>p.Character is {CameraRelative:true})?11:items.Any(p=>p.Character is {HasJumpGrace:true})?10:items.Any(p=>p.Character is {HasAcceleration:true})?9:8;
            settings[Key]=JsonSerializer.SerializeToElement(new {version,items=items.Select(p=>new
            {
                id=p.Id,name=p.Name,enabled=p.Enabled,kind=p.Kind,position=Values(p.Position),
                rotation=Values(p.Rotation),scale=Values(p.Scale),rgb=p.Rgb,asset=p.AssetPath,
                angular_velocity=Values(p.AngularVelocity),control_speed=p.ControlSpeed,body=WriteBody(p.Body,version),
                character=WriteCharacter(p.Character,version)
            }).ToArray()});
        }
        else if(items.Any(p=>p.Body.HasValue))
        {
            int version=items.Any(p=>p.Body is {RotationLocks:>0})?7:items.Any(p=>p.Body is {HasMotionExtension:true})?6:5;
            settings[Key] = JsonSerializer.SerializeToElement(new {version,items=items.Select(p=>new
            {
                id=p.Id,name=p.Name,enabled=p.Enabled,kind=p.Kind,position=Values(p.Position),
                rotation=Values(p.Rotation),scale=Values(p.Scale),rgb=p.Rgb,asset=p.AssetPath,
                angular_velocity=Values(p.AngularVelocity),control_speed=p.ControlSpeed,body=WriteBody(p.Body,version)
            }).ToArray()});
        }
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
    internal static void Validate(IReadOnlyCollection<ScenePrimitive3D> items)
    {
        if (items.Count > Limit || items.Any(p => !p.IsValid) || items.Select(p=>p.Id).Distinct().Count()!=items.Count)
            throw Invalid();
        var byId=items.ToDictionary(p=>p.Id);
        foreach(var owner in items)
            if(owner.Joint is { } joint&&(!byId.TryGetValue(joint.Target,out var target)||!joint.CanConnect(owner,target)))
                throw Invalid();
    }

    /// <summary>Detach invalid authored links only during an explicit endpoint edit, within the same undo snapshot.</summary>
    internal static void PruneInvalidJoints(List<ScenePrimitive3D> items)
    {
        var byId=items.ToDictionary(p=>p.Id);
        for(int i=0;i<items.Count;i++)
            if(items[i].Joint is { } joint&&(!byId.TryGetValue(joint.Target,out var target)||!joint.CanConnect(items[i],target)))
                items[i]=items[i] with{Joint=null};
    }

    /// <summary>Remap scene-local endpoints on a whole-scene copy; a single copied object gets no outgoing link.</summary>
    internal static ScenePrimitive3D RemapCopy(ScenePrimitive3D item,IReadOnlyDictionary<Guid,Guid> ids)=>
        item with{Id=ids[item.Id],Joint=item.Joint is { } joint&&ids.TryGetValue(joint.Target,out var target)?joint with{Target=target}:null};

    /// <summary>Read an exact three-number vector, not strings or missing elements.</summary>
    private static Vector3 Vector(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength()!=3) throw Invalid();
        return new(element[0].GetSingle(),element[1].GetSingle(),element[2].GetSingle());
    }

    private static float[] Values(Vector3 v) => [v.X,v.Y,v.Z];
    private static InvalidDataException Invalid() => new("Invalid scene 3D primitive data.");

    /// <summary>Generate bounded world-space triangles; a plane is horizontal in local XZ.</summary>
    internal static IEnumerable<(Vector3 A,Vector3 B,Vector3 C,int Rgb,Guid Id)> Triangles(IEnumerable<ScenePrimitive3D> items,IReadOnlyDictionary<string,ObjTriangle[]>? assets=null,SceneLighting3D? lighting=null,bool includeHidden=false)
    {
        Vector3[] corners = [new(-.5f,-.5f,-.5f),new(.5f,-.5f,-.5f),new(.5f,.5f,-.5f),new(-.5f,.5f,-.5f),
            new(-.5f,-.5f,.5f),new(.5f,-.5f,.5f),new(.5f,.5f,.5f),new(-.5f,.5f,.5f)];
        int[][] faces = [[0,1,2,3],[4,7,6,5],[0,3,7,4],[1,5,6,2],[0,4,5,1],[3,2,6,7]];
        foreach (var primitive in items.Where(p => p.Enabled && (includeHidden || !p.RenderHidden)))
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
                        float light=lighting?.Factor(Vector3.Normalize(cross))??(.48f+.52f*MathF.Abs(Vector3.Dot(Vector3.Normalize(cross),Vector3.Normalize(new(.5f,1,.65f)))));
                        yield return (a,b,c,Shade(primitive.Rgb,light),primitive.Id);
                    }
                continue;
            }
            if (SceneBuiltInMeshes.TryGet(primitive.Kind,out var builtIn))
            {
                foreach(var triangle in builtIn)
                {
                    var a=Vector3.Transform(triangle.A,matrix);var b=Vector3.Transform(triangle.B,matrix);var c=Vector3.Transform(triangle.C,matrix);
                    var cross=Vector3.Cross(b-a,c-a);
                    if(cross.LengthSquared()<=1e-20f)continue;
                    var normal=Vector3.Normalize(cross);
                    float light=lighting?.Factor(normal)??(.48f+.52f*MathF.Abs(Vector3.Dot(normal,Vector3.Normalize(new(.5f,1,.65f)))));
                    yield return (a,b,c,Shade(primitive.Rgb,light),primitive.Id);
                }
                continue;
            }
            if (primitive.Kind == "plane")
            {
                var a=Vector3.Transform(new(-.5f,0,-.5f),matrix);var b=Vector3.Transform(new(.5f,0,-.5f),matrix);
                var c=Vector3.Transform(new(.5f,0,.5f),matrix);var d=Vector3.Transform(new(-.5f,0,.5f),matrix);
                int planeRgb=lighting is { } l?Shade(primitive.Rgb,l.Factor(Vector3.Normalize(Vector3.Cross(b-a,c-a)))):primitive.Rgb;
                yield return (a,b,c,planeRgb,primitive.Id);yield return (a,c,d,planeRgb,primitive.Id);continue;
            }
            var vertices = corners.Select(v=>Vector3.Transform(v,matrix)).ToArray();
            foreach (var face in faces)
            {
                var a=vertices[face[0]];var b=vertices[face[1]];var c=vertices[face[2]];var d=vertices[face[3]];
                var normal=Vector3.Normalize(Vector3.Cross(b-a,c-a));
                float light=lighting?.Factor(normal)??(.48f+.52f*MathF.Abs(Vector3.Dot(normal,Vector3.Normalize(new(.5f,1,.65f)))));
                int rgb=Shade(primitive.Rgb,light);
                yield return (a,b,c,rgb,primitive.Id);yield return (a,c,d,rgb,primitive.Id);
            }
        }
    }

    /// <summary>Apply bounded flat colour contrast; both rendering backends share these vertex colours.</summary>
    private static int Shade(int rgb,float factor) =>
        ((int)(((rgb>>16)&255)*factor)<<16)|((int)(((rgb>>8)&255)*factor)<<8)|(int)((rgb&255)*factor);
}
