using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Local-only object choice; IDs and display strings are never serialized as model context.</summary>
internal sealed record LocalAiFocusChoice(bool Is3D,Guid Id,string Display)
{
    /// <summary>Show the local UI label without rendering the object identifier.</summary>
    public override string ToString()=>Display;
}

/// <summary>Bounded, opt-in scene metadata for a read-only local advisor; no file or arbitrary component payload is sent.</summary>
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

    /// <summary>List bounded choices in the local UI, putting the editor's current 2D selection first.</summary>
    internal static LocalAiFocusChoice[] FocusChoices(ForgeSceneManifest scene,Guid? selected2D)
    {
        var two=(scene.Entities??[]).Take(EntityScanLimit).Where(e=>e is not null).ToArray();
        var choices=two.OrderByDescending(e=>e.Id==selected2D).Select(e=>new LocalAiFocusChoice(false,e.Id,"2D · "+Label(e.Name)))
            .Concat(ScenePrimitives3D.Read(scene).Select(p=>new LocalAiFocusChoice(true,p.Id,"3D · "+Label(p.Name))));
        return choices.ToArray();
    }

    /// <summary>Build a snapshot of the active in-memory scene only. Labels and detailed object focus are opt-in.</summary>
    internal static LocalAiContext Capture(ForgeSceneManifest scene,bool includeLabels,LocalAiFocusChoice? focus=null,
        GraphDocument? graph=null,Guid? selectedGraphNode=null)
    {
        var entities=scene.Entities??[];
        var primitives=ScenePrimitives3D.Read(scene);
        var sampled=entities.Take(EntityScanLimit).Where(e=>e is not null).ToArray();
        object? focused=focus is null?null:Focus(focus,sampled,primitives,includeLabels);
        JsonElement? graphSummary=graph is null?null:LocalAiGraphContext.Capture(graph,selectedGraphNode);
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
            schema=graphSummary.HasValue?"forge.advisor.scene.v3":focused is null?"forge.advisor.scene.v1":"forge.advisor.scene.v2",
            scope=graphSummary.HasValue?"active in-memory scene and graph draft; no file contents":"active in-memory scene; no file contents",
            focus=focused,graph=graphSummary,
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

    /// <summary>Resolve the chosen object in the same bounded snapshot; never silently focus another object.</summary>
    private static object Focus(LocalAiFocusChoice choice,ForgeSceneEntity[] entities,ScenePrimitive3D[] primitives,bool labels)
    {
        if(choice.Is3D)
        {
            var matches=primitives.Where(p=>p.Id==choice.Id).ToArray();
            if(matches.Length!=1)throw new InvalidDataException("Advisor focus unavailable.");
            var p=matches[0];
            return new
            {
                dimension="3d",enabled=p.Enabled,kind=p.Kind,label=labels?Label(p.Name):null,
                position=Vector(p.Position),rotation_degrees=Vector(p.Rotation),scale=Vector(p.Scale),
                body=p.Body is { } body?new {motion=body.Motion,shape=body.Shape,half_extent=Vector(body.HalfExtent),
                    radius=Round(body.Radius),density=Round(body.Density),friction=Round(body.Friction),
                    restitution=Round(body.Restitution),gravity=Round(body.GravityFactor),
                    collision_layer=body.CollisionLayer,collision_mask=body.CollisionMask,sensor=body.Sensor}:null,
                character=p.Character is { } ch?new {walk_speed=Round(ch.WalkSpeed),jump_speed=Round(ch.JumpSpeed),camera_relative=ch.CameraRelative}:null
            };
        }
        var found=entities.Where(e=>e.Id==choice.Id).ToArray();
        if(found.Length!=1)throw new InvalidDataException("Advisor focus unavailable.");
        var entity=found[0];
        var components=(entity.Components??[]).Take(ComponentScanLimit).Where(c=>c is not null).ToArray();
        var transform=Unique(components,"forge.transform2d");
        var collider=Unique(components,SceneBox2D.TypeId);
        return new
        {
            dimension="2d",enabled=entity.Enabled,label=labels?Label(entity.Name):null,
            components=components.Select(c=>ComponentKinds.TryGetValue(c.TypeId??"",out var known)?known:"other")
                .Distinct().OrderBy(x=>x,StringComparer.Ordinal).ToArray(),
            components_truncated=(entity.Components?.Length??0)>ComponentScanLimit,
            transform=transform is null?null:new {x=Number(transform,"position_x"),y=Number(transform,"position_y"),
                rotation_degrees=Number(transform,"rotation_degrees"),scale_x=Number(transform,"scale_x"),scale_y=Number(transform,"scale_y")},
            collider=collider?.Data is null?null:ColliderSummary(entity with{Components=[collider]})
        };
    }

    /// <summary>Malformed duplicate components are not assumed to be authoritative.</summary>
    private static ForgeSceneComponent? Unique(ForgeSceneComponent[] components,string type)
    {
        var matches=components.Where(c=>c.TypeId==type).Take(2).ToArray();
        return matches.Length==1?matches[0]:null;
    }

    /// <summary>Read validated collision settings, but never serialize the mask, target ID or other component values.</summary>
    private static object? ColliderSummary(ForgeSceneEntity entity)
    {
        try
        {
            if(SceneBox2D.Read(entity) is not { } box)return null;
            return new {width=Round(box.Width),height=Round(box.Height),layer=box.Layer,collides_with=box.CollidesWith,
                trigger=box.IsTrigger,dynamic=box.Dynamic,one_way=box.OneWay,moving=box.Moving,platformer=box.Platformer,
                density=Round(box.Density),friction=Round(box.Friction),bounce=Round(box.Bounce),gravity=Round(box.Gravity)};
        }
        catch(InvalidDataException){return new{invalid=true};}
    }

    /// <summary>Read only an explicitly named numeric field; malformed, missing or non-finite data stays absent.</summary>
    private static double? Number(ForgeSceneComponent component,string key)
    {
        if(component.Data is null||!component.Data.TryGetValue(key,out var raw))return null;
        double? value=raw switch
        {
            double d=>d,float f=>f,int i=>i,long l=>l,decimal m=>(double)m,
            JsonElement j when j.ValueKind==JsonValueKind.Number&&j.TryGetDouble(out var n)=>n,_=>null
        };
        return value is double d2&&double.IsFinite(d2)&&Math.Abs(d2)<=1e9?Round(d2):null;
    }

    /// <summary>Round numeric facts to three decimal places to retain a concise deterministic preview.</summary>
    private static double Round(double value)=>Math.Round(value,3);
    /// <summary>Represent a validated three-axis value as explicit rounded coordinates.</summary>
    private static double[] Vector(System.Numerics.Vector3 v)=>[Round(v.X),Round(v.Y),Round(v.Z)];

    /// <summary>Keep optional user-visible labels short and remove invisible formatting and control characters.</summary>
    private static string Label(string? value)=>new((value??"").Take(48).Select(ch=>
        char.IsControl(ch)||char.GetUnicodeCategory(ch)==UnicodeCategory.Format?' ':ch).ToArray());
}
