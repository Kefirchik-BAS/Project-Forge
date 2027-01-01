using System.Globalization;
using System.Text.Json;
using ProjectForge.ManagedRuntime;

namespace ProjectForge.Editor;

/// <summary>Canonical value representation of an optional authored NPC patrol route. No mutable arrays in scene records.</summary>
internal static class EncounterPatrolRoute
{
    internal static bool TryParse(string? route,out EncounterPatrolPoint[] points)
    {
        points=[];
        if(route is null||route.Length>96)return false;
        if(route.Length==0)return true;
        var entries=route.Split(';');
        if(entries.Length>EncounterPatrolPoint.MaximumPoints)return false;
        var parsed=new EncounterPatrolPoint[entries.Length];
        for(int i=0;i<entries.Length;i++)
        {
            var fields=entries[i].Split(',');
            if(fields.Length!=2||!int.TryParse(fields[0],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int x)||
                !int.TryParse(fields[1],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int y))return false;
            parsed[i]=new(x,y);
        }
        if(!EncounterPatrolPoint.IsValidRoute(parsed)||Canonical(parsed)!=route)return false;
        points=parsed;return true;
    }

    /// <summary>Convert reviewed waypoints to a canonical value; empty means the legacy horizontal patrol.</summary>
    internal static string Format(IReadOnlyList<EncounterPatrolPoint> points)
    {
        if(points.Count==0)return "";
        if(!EncounterPatrolPoint.IsValidRoute(points))throw new ArgumentException("Invalid encounter patrol route.",nameof(points));
        return Canonical(points);
    }

    private static string Canonical(IEnumerable<EncounterPatrolPoint> points)=>string.Join(";",points.Select(p=>
        p.X.ToString(CultureInfo.InvariantCulture)+","+p.Y.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Strict version-eight authored JSON: only a bounded array of exact integer x/y fields.</summary>
    internal static string ReadJson(object? raw)
    {
        if(raw is not JsonElement {ValueKind:JsonValueKind.Array} array||array.GetArrayLength() is <1 or >EncounterPatrolPoint.MaximumPoints)
            throw new InvalidDataException("Invalid encounter patrol points.");
        var points=array.EnumerateArray().Select(p=>
        {
            if(p.ValueKind!=JsonValueKind.Object||p.EnumerateObject().Count()!=2||
                !p.TryGetProperty("x",out var x)||x.ValueKind!=JsonValueKind.Number||!x.TryGetInt32(out int px)||
                !p.TryGetProperty("y",out var y)||y.ValueKind!=JsonValueKind.Number||!y.TryGetInt32(out int py))
                throw new InvalidDataException("Invalid encounter patrol point.");
            return new EncounterPatrolPoint(px,py);
        }).ToArray();
        if(!EncounterPatrolPoint.IsValidRoute(points))throw new InvalidDataException("Invalid encounter patrol route.");
        return Format(points);
    }

    internal static JsonElement WriteJson(string route)
    {
        if(!TryParse(route,out var points)||points.Length==0)throw new InvalidDataException("Invalid encounter patrol route.");
        return JsonSerializer.SerializeToElement(points.Select(p=>new{x=p.X,y=p.Y}).ToArray());
    }
}
