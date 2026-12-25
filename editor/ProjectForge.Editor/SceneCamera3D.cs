using System.Numerics;
using System.Runtime.InteropServices;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Optional authored world-space perspective camera; absent setting retains fit-all framing.</summary>
internal readonly record struct SceneCamera3D(Vector3 Eye, Vector3 Target, float Fov, float Near, float Far)
{
    internal const string Key="forge.camera3d";
    internal bool IsValid => Bounded(Eye)&&Bounded(Target)&&Fov is >=15 and <=100&&Near is >=.01f and <=100&&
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

    /// <summary>Read strict v1 authored values; null means automatic framing.</summary>
    internal static SceneCamera3D? Read(ForgeSceneManifest scene)
    {
        if(scene.Settings is null||!scene.Settings.TryGetValue(Key,out var raw))return null;
        try
        {
            if(raw is not JsonElement j||j.ValueKind!=JsonValueKind.Object||j.EnumerateObject().Count()!=6||
                j.GetProperty("version").GetInt32()!=1)throw Invalid();
            var camera=new SceneCamera3D(Vector(j.GetProperty("eye")),Vector(j.GetProperty("target")),
                j.GetProperty("fov").GetSingle(),j.GetProperty("near").GetSingle(),j.GetProperty("far").GetSingle());
            return camera.IsValid?camera:throw Invalid();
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
            if(!c.IsValid)throw Invalid();
            settings[Key]=JsonSerializer.SerializeToElement(new {version=1,eye=new[]{c.Eye.X,c.Eye.Y,c.Eye.Z},
                target=new[]{c.Target.X,c.Target.Y,c.Target.Z},fov=c.Fov,near=c.Near,far=c.Far});
        }
        return scene with { Settings=settings };
    }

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
