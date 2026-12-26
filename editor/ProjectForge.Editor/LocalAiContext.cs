using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectForge.Editor;

/// <summary>Bounded, opt-in scene metadata for a read-only local advisor; no file, graph or component payload is read.</summary>
internal sealed class LocalAiContext
{
    internal const int MaxBytes=1900;
    private const int EntityScanLimit=512, ComponentScanLimit=32, DetailLimit=8;
    private static readonly JsonSerializerOptions Options=new()
    {
        Encoder=JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull
    };
    private static readonly IReadOnlyDictionary<string,string> ComponentKinds=new Dictionary<string,string>(StringComparer.Ordinal)
    {
        ["forge.transform2d"]="transform",["forge.sprite2d"]="sprite",["forge.sprite_animation2d"]="animation",
        ["forge.sprite_region2d"]="region",["forge.sprite_presentation2d"]="presentation",
        ["forge.collider2d.box"]="collider",["forge.physics2d.distance_joint"]="joint",
        ["forge.decor_behaviour2d"]="behaviour",["forge.particle_emitter2d"]="particles",
        ["forge.point_light2d"]="light",["forge.shadow_box2d"]="shadow"
    };
    internal string Json {get;}
    private LocalAiContext(string json)=>Json=json;

    /// <summary>Build a snapshot of the active in-memory scene only. Labels are excluded unless explicitly selected.</summary>
    internal static LocalAiContext Capture(ForgeSceneManifest scene,bool includeLabels)
    {
        var entities=scene.Entities??[];
        var primitives=ScenePrimitives3D.Read(scene);
        var sampled=entities.Take(EntityScanLimit).Where(e=>e is not null).ToArray();
        var counts=new SortedDictionary<string,int>(StringComparer.Ordinal);
        bool incomplete=sampled.Length!=entities.Length;
        var entityDetails=new List<object>();
        foreach(var entity in sampled)
        {
            var components=entity.Components??[];
            incomplete|=components.Length>ComponentScanLimit;
            var kinds=new SortedSet<string>(StringComparer.Ordinal);
            foreach(var component in components.Take(ComponentScanLimit))
            {
                string kind=component?.TypeId is string id&&ComponentKinds.TryGetValue(id,out var known)?known:"other";
                counts[kind]=counts.GetValueOrDefault(kind)+1;kinds.Add(kind);
            }
            if(entityDetails.Count<DetailLimit)
                entityDetails.Add(new {enabled=entity.Enabled,components=kinds.ToArray(),label=includeLabels?Label(entity.Name):null});
        }
        var primitiveDetails=primitives.Take(DetailLimit).Select(p=>(object)new
        {
            enabled=p.Enabled,kind=p.Kind,body=p.Body?.Motion,collider=p.Body?.Shape,character=p.Character.HasValue,
            label=includeLabels?Label(p.Name):null
        }).ToList();
        int enabled2d=sampled.Count(e=>e.Enabled),enabled3d=primitives.Count(p=>p.Enabled),
            physical3d=primitives.Count(p=>p.Body.HasValue),characters3d=primitives.Count(p=>p.Character.HasValue);
        int hud=SceneHud.Elements(scene).Length;
        bool camera3d=SceneCamera3D.Read(scene).HasValue;
        string Serialize()=>JsonSerializer.Serialize(new
        {
            schema="forge.advisor.scene.v1",
            scope="active in-memory scene; no file contents",
            name=includeLabels?Label(scene.Name):null,
            entities2d=entities.Length,scanned2d=sampled.Length,enabled2d,
            components2d=counts,
            objects3d=primitives.Length,enabled3d,physical3d,characters3d,hud,
            tilemap=scene.Settings?.ContainsKey(SceneTileMap.Key)==true,
            player2d=scene.Settings?.ContainsKey("forge.player.entity")==true,
            camera2d=scene.Settings?.ContainsKey("forge.camera.follow")==true,camera3d,
            samples2d=entityDetails,samples3d=primitiveDetails,
            truncated=incomplete||entityDetails.Count<entities.Length||primitiveDetails.Count<primitives.Length
        },Options);
        string json=Serialize();
        while(Encoding.UTF8.GetByteCount(json)>MaxBytes&&(entityDetails.Count>0||primitiveDetails.Count>0))
        {
            if(entityDetails.Count>=primitiveDetails.Count)entityDetails.RemoveAt(entityDetails.Count-1);
            else primitiveDetails.RemoveAt(primitiveDetails.Count-1);
            json=Serialize();
        }
        if(Encoding.UTF8.GetByteCount(json)>MaxBytes)throw new InvalidDataException("Advisor context limit.");
        return new(json);
    }

    /// <summary>Keep optional user-visible labels short and remove invisible formatting and control characters.</summary>
    private static string Label(string? value)=>new((value??"").Take(48).Select(ch=>
        char.IsControl(ch)||char.GetUnicodeCategory(ch)==UnicodeCategory.Format?' ':ch).ToArray());
}
