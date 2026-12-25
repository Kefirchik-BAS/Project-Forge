using System.Numerics;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Optional bounded ambient and two-sided directional flat lighting; absent preserves legacy colours.</summary>
internal readonly record struct SceneLighting3D(float Ambient,float Intensity,float Azimuth,float Elevation)
{
    internal const string Key="forge.lighting3d";
    internal static SceneLighting3D Default=>new(.35f,.65f,35,55);
    internal bool IsValid=>Ambient is >=0 and <=1&&Intensity is >=0 and <=1&&Azimuth is >=-180 and <=180&&Elevation is >=-90 and <=90;

    /// <summary>Evaluate the same bounded face illumination for software and GPU vertex colours.</summary>
    internal float Factor(Vector3 normal)
    {
        float az=Azimuth*MathF.PI/180,el=Elevation*MathF.PI/180;
        var direction=new Vector3(MathF.Sin(az)*MathF.Cos(el),MathF.Sin(el),MathF.Cos(az)*MathF.Cos(el));
        return Math.Clamp(Ambient+Intensity*MathF.Abs(Vector3.Dot(normal,direction)),0,1);
    }

    /// <summary>Read strict scene-local v1 values; no preset modifies older scenes.</summary>
    internal static SceneLighting3D? Read(ForgeSceneManifest scene)
    {
        if(scene.Settings is null||!scene.Settings.TryGetValue(Key,out var raw))return null;
        try
        {
            if(raw is not JsonElement j||j.ValueKind!=JsonValueKind.Object||j.EnumerateObject().Count()!=5||j.GetProperty("version").GetInt32()!=1)throw Invalid();
            var value=new SceneLighting3D(j.GetProperty("ambient").GetSingle(),j.GetProperty("intensity").GetSingle(),
                j.GetProperty("azimuth").GetSingle(),j.GetProperty("elevation").GetSingle());
            return value.IsValid?value:throw Invalid();
        }
        catch(Exception e) when(e is InvalidOperationException or KeyNotFoundException or FormatException or OverflowException)
        {throw Invalid();}
    }

    /// <summary>Write a new snapshot without touching existing scene settings; null restores default contrast.</summary>
    internal static ForgeSceneManifest Write(ForgeSceneManifest scene,SceneLighting3D? value)
    {
        var settings=new Dictionary<string,object?>(scene.Settings??new());
        if(value is not { } l)settings.Remove(Key);
        else
        {
            if(!l.IsValid)throw Invalid();
            settings[Key]=JsonSerializer.SerializeToElement(new {version=1,ambient=l.Ambient,intensity=l.Intensity,azimuth=l.Azimuth,elevation=l.Elevation});
        }
        return scene with {Settings=settings};
    }

    private static InvalidDataException Invalid()=>new("Invalid scene 3D lighting.");
}
