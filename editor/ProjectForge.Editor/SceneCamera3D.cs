using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Perspective viewpoints; none changes the projection type or follow target.</summary>
internal enum SceneCameraPreset3D { Front, Side, Diagonal, High }

/// <summary>Optional authored world-space perspective camera; absent setting retains fit-all framing.</summary>
internal readonly record struct SceneCamera3D(Vector3 Eye, Vector3 Target, float Fov, float Near, float Far, Guid? FollowId=null,bool HorizontalFollow=false,float SmoothSeconds=0)
{
    internal const string Key="forge.camera3d";
    internal bool IsValid => (!(HorizontalFollow||SmoothSeconds>0)||FollowId.HasValue)&&SmoothSeconds is >=0 and <=5&&FollowId!=Guid.Empty&&Bounded(Eye)&&Bounded(Target)&&Fov is >=15 and <=100&&Near is >=.01f and <=100&&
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

    /// <summary>Read strict v1–v4 authored values; null means automatic framing.</summary>
    internal static SceneCamera3D? Read(ForgeSceneManifest scene)
    {
        if(scene.Settings is null||!scene.Settings.TryGetValue(Key,out var raw))return null;
        try
        {
            if(raw is not JsonElement j||j.ValueKind!=JsonValueKind.Object)throw Invalid();
            int version=j.GetProperty("version").GetInt32();
            if(version is not (1 or 2 or 3 or 4)||j.EnumerateObject().Count()!=version+5)throw Invalid();
            var camera=new SceneCamera3D(Vector(j.GetProperty("eye")),Vector(j.GetProperty("target")),
                j.GetProperty("fov").GetSingle(),j.GetProperty("near").GetSingle(),j.GetProperty("far").GetSingle(),
                version>=2?j.GetProperty("follow_id").GetGuid():null,version>=3&&j.GetProperty("horizontal_follow").GetBoolean(),
                version==4?j.GetProperty("smooth_seconds").GetSingle():0);
            if((version==3&&!camera.HorizontalFollow)||(version==4&&camera.SmoothSeconds<=0))throw Invalid();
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
                ?c.SmoothSeconds>0
                    ?JsonSerializer.SerializeToElement(new {version=4,eye,target,fov=c.Fov,near=c.Near,far=c.Far,follow_id=follow,horizontal_follow=c.HorizontalFollow,smooth_seconds=c.SmoothSeconds})
                    :c.HorizontalFollow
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

    /// <summary>Reorient the view at its existing distance and target, retaining FOV, clip planes and follow settings.
    /// No camera is returned if the resulting position would violate the authored coordinate bounds.</summary>
    internal SceneCamera3D? WithPreset(SceneCameraPreset3D preset)
    {
        if(!IsValid)return null;
        var offset=preset switch
        {
            SceneCameraPreset3D.Front=>Vector3.UnitZ,
            SceneCameraPreset3D.Side=>Vector3.UnitX,
            SceneCameraPreset3D.Diagonal=>new Vector3(1,1,1),
            SceneCameraPreset3D.High=>new Vector3(0,5.671282f,1), // 80 degrees, not a singular vertical Y-up view.
            _=>Vector3.Zero
        };
        if(offset==Vector3.Zero)return null;
        var candidate=this with {Eye=Target+Vector3.Normalize(offset)*Vector3.Distance(Eye,Target)};
        return candidate.IsValid?candidate:null;
    }

    /// <summary>Move the look-at target to an authored point while keeping the camera's relative pose.</summary>
    internal SceneCamera3D? CenterOn(Vector3 target)
    {
        if(!IsValid||!Bounded(target))return null;
        var candidate=this with{Eye=target+(Eye-Target),Target=target};
        return candidate.IsValid?candidate:null;
    }

    /// <summary>Rotate normalized world-axis keyboard input into the authored camera's horizontal forward/right basis.
    /// Following and smoothing translate both endpoints equally, so the authored heading cannot drift.</summary>
    internal Vector3 HorizontalMovement(Vector3 direction)
    {
        var forward=Target-Eye;forward.Y=0;
        // A valid Y-up camera cannot point vertically; keep world axes for defensive invalid data.
        if(!float.IsFinite(forward.LengthSquared())||forward.LengthSquared()<.00000001f)return direction;
        forward=Vector3.Normalize(forward);
        var right=Vector3.Cross(forward,Vector3.UnitY);
        return direction.X*right-direction.Z*forward;
    }

    /// <summary>Track the bounded target with an exponential half-life on simulation time; manual redraws do not advance it.</summary>
    internal SceneCamera3D TrackDisplacement(Vector3 delta, SceneCamera3D? previous, double elapsed)
    {
        var desired=FollowDisplacement(delta);
        if(SmoothSeconds<=0||previous is not { } last)return desired;
        if(!double.IsFinite(elapsed)||elapsed<=0)return last;
        var lastDelta=last.Eye-Eye;
        var desiredDelta=desired.Eye-Eye;
        if(Vector3.DistanceSquared(lastDelta,desiredDelta)<=.00000001f)return desired;
        var weight=(float)(1-Math.Pow(.5,elapsed/SmoothSeconds));
        return FollowDisplacement(Vector3.Lerp(lastDelta,desiredDelta,weight));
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
