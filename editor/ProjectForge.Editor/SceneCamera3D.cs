using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Optional authored world-space perspective camera; absent setting retains fit-all framing.</summary>
internal readonly record struct SceneCamera3D(Vector3 Eye, Vector3 Target, float Fov, float Near, float Far, Guid? FollowId=null,bool HorizontalFollow=false)
{
    internal const string Key="forge.camera3d";
    internal bool IsValid => (!HorizontalFollow||FollowId.HasValue)&&FollowId!=Guid.Empty&&Bounded(Eye)&&Bounded(Target)&&Fov is >=15 and <=100&&Near is >=.01f and <=100&&
        Far>Near+.01f&&Far<=10000&&Vector3.DistanceSquared(Eye,Target)>=.0025f&&
        Vector3.Cross(Vector3.Normalize(Target-Eye),Vector3.UnitY).LengthSquared()>=.0001f;

    /// <summary>Convert the validated Y-up camera to the borrowed native ABI payload.</summary>
    internal ForgeCamera3D Native()
    {
        if(!IsValid)throw new InvalidDataException("Invalid 3D camera.");
        return new() { Size=(uint)Marshal.SizeOf<ForgeCamera3D>(),
            EyeX=Eye.X,EyeY=Eye.Y,EyeZ=Eye.Z,TargetX=Target.X,TargetY=Target.Y,TargetZ=Target.Z,
            UpY=1,VerticalFovDegrees=Fov,NearPlane=Near,FarPlane=Far };
    }

    /// <summary>Read strict v1/v2/v3 authored values; null means automatic framing.</summary>
    internal static SceneCamera3D? Read(ForgeSceneManifest scene)
    {
        if(scene.Settings is null||!scene.Settings.TryGetValue(Key,out var raw))return null;
        try
        {
            if(raw is not JsonElement j||j.ValueKind!=JsonValueKind.Object)throw Invalid();
            int version=j.GetProperty("version").GetInt32();
            if(version is not (1 or 2 or 3)||j.EnumerateObject().Count()!=(version==3?8:version==2?7:6))throw Invalid();
            var camera=new SceneCamera3D(Vector(j.GetProperty("eye")),Vector(j.GetProperty("target")),
                j.GetProperty("fov").GetSingle(),j.GetProperty("near").GetSingle(),j.GetProperty("far").GetSingle(),
                version>=2?j.GetProperty("follow_id").GetGuid():null,version==3&&j.GetProperty("horizontal_follow").GetBoolean());
            if(version==3&&!camera.HorizontalFollow)throw Invalid();
            return camera.IsValid&&HasTarget(scene,camera)?camera:throw Invalid();
        }
        catch(Exception ex) when(ex is InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        {throw Invalid();}
    }

    /// <summary>Return independent settings; auto-fit mode removes the setting entirely.</summary>
    internal static ForgeSceneManifest Write(ForgeSceneManifest scene,SceneCamera3D? camera)
    {
        var settings=new Dictionary<string,object?>(scene.Settings??new());
        if(camera is not { } c)settings.Remove(Key);
        else
        {
            if(!c.IsValid||!HasTarget(scene,c))throw Invalid();
            var eye=new[]{c.Eye.X,c.Eye.Y,c.Eye.Z};var target=new[]{c.Target.X,c.Target.Y,c.Target.Z};
            settings[Key]=c.FollowId is Guid follow
                ?c.HorizontalFollow
                    ?JsonSerializer.SerializeToElement(new {version=3,eye,target,fov=c.Fov,near=c.Near,far=c.Far,follow_id=follow,horizontal_follow=true})
                    :JsonSerializer.SerializeToElement(new {version=2,eye,target,fov=c.Fov,near=c.Near,far=c.Far,follow_id=follow})
                :JsonSerializer.SerializeToElement(new {version=1,eye,target,fov=c.Fov,near=c.Near,far=c.Far});
        }
        return scene with { Settings=settings };
    }

    /// <summary>Keep the authored camera direction and bounds while translating by a live target's displacement.</summary>
    internal SceneCamera3D FollowDisplacement(Vector3 delta)
    {
        if(FollowId is null)return this;
        if(HorizontalFollow)delta.Y=0;
        var min=new Vector3(-1000)-Vector3.Min(Eye,Target);
        var max=new Vector3(1000)-Vector3.Max(Eye,Target);
        delta=Vector3.Clamp(delta,min,max);
        var moved=this with { Eye=Eye+delta,Target=Target+delta };
        return moved.IsValid?moved:this;
    }

    /// <summary>Reject dangling references but preserve a disabled target for later reactivation.</summary>
    private static bool HasTarget(ForgeSceneManifest scene, SceneCamera3D camera)=>
        camera.FollowId is not Guid id||ScenePrimitives3D.Read(scene).Any(p=>p.Id==id);

    /// <summary>Convert fit framing to an editable profile within authored limits.</summary>
    internal static SceneCamera3D FromFit(ForgeCamera3D camera)
    {
        var result=new SceneCamera3D(new(camera.EyeX,camera.EyeY,camera.EyeZ),new(camera.TargetX,camera.TargetY,camera.TargetZ),
            camera.VerticalFovDegrees,camera.NearPlane,camera.FarPlane);
        return result.IsValid?result:new(new(4,3.2f,7),Vector3.Zero,55,.1f,100);
    }

    private static bool Bounded(Vector3 v)=>MathF.Abs(v.X)<=1000&&MathF.Abs(v.Y)<=1000&&MathF.Abs(v.Z)<=1000;
    private static Vector3 Vector(JsonElement j)
    {
        if(j.ValueKind!=JsonValueKind.Array||j.GetArrayLength()!=3)throw Invalid();
        return new(j[0].GetSingle(),j[1].GetSingle(),j[2].GetSingle());
    }
    private static InvalidDataException Invalid()=>new("Invalid scene 3D camera data.");
}
