using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One bounded, static, independent 2D breakable decoration. Runtime damage and its one-way
/// destruction latch are stored in the existing shared session, not in this authored component.</summary>
internal readonly record struct SceneBreakable2D(int Durability)
{
    internal const string TypeId="forge.breakable2d";
    internal const int Limit=16;
    internal const int MaximumDurability=1_000_000;
    internal const string DamagePrefix="Breakable.";
    internal const string LatchPrefix="ForgeBreak.";
    internal static SceneBreakable2D Default=>new(100);
    internal bool IsValid=>Durability is >=1 and <=MaximumDurability;
    internal static string DamageKey(Guid id)=>DamagePrefix+id.ToString("N");
    internal static string LatchKey(Guid id)=>LatchPrefix+id.ToString("N");
    internal static bool IsLatchKey(string? key)=>key?.StartsWith(LatchPrefix,StringComparison.OrdinalIgnoreCase)==true;
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    private static InvalidDataException Invalid()=>new(L("Некорректный разрушаемый объект.","Invalid breakable object."));

    /// <summary>Strict version-one component, exactly one integral durability value.</summary>
    internal static SceneBreakable2D? Read(ForgeSceneEntity entity)
    {
        ForgeSceneComponent? component=null;
        foreach(var c in entity.Components)
        {
            if(c.TypeId!=TypeId)continue;
            if(component is not null)throw Invalid();
            component=c;
        }
        if(component is null)return null;
        if(component.SchemaVersion!=1||component.Data is null||component.Data.Count!=1||!component.Data.TryGetValue("durability",out var raw))
            throw Invalid();
        int value=raw switch
        {
            int v=>v,
            long v when v is >=int.MinValue and <=int.MaxValue=>(int)v,
            JsonElement {ValueKind:JsonValueKind.Number} j when j.TryGetInt32(out int v)=>v,
            _=>0
        };
        var settings=new SceneBreakable2D(value);
        if(!settings.IsValid)throw Invalid();
        return settings;
    }
    /// <summary>Modify only this component, preserving UUID, other components and attached sprite references.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity,SceneBreakable2D? settings)
    {
        if(settings is not {} value)return Remove(entity);
        if(!value.IsValid||!SupportsEntity(entity))throw Invalid();
        return entity with{Components=entity.Components.Where(c=>c.TypeId!=TypeId).Append(new ForgeSceneComponent
        {TypeId=TypeId,SchemaVersion=1,Data=new(){["durability"]=value.Durability}}).ToArray()};
    }
    internal static ForgeSceneEntity Remove(ForgeSceneEntity entity)=>entity with{Components=entity.Components.Where(c=>c.TypeId!=TypeId).ToArray()};

    /// <summary>Allow only inert visual components and one static solid collider. A break must never
    /// invisibly disable a controlled actor, joint, trigger, scripted behaviour, light or emitter.</summary>
    internal static bool SupportsEntity(ForgeSceneEntity entity)=>
        entity.Id!=Guid.Empty&&entity.Enabled&&entity.PrefabInstance is null&&!entity.ParentId.HasValue&&
        ForgeSceneSprite2D.ReadAssetPath(entity) is not null&&
        SceneBox2D.Read(entity) is {IsTrigger:false,Dynamic:false,Moving:false,OneWay:false}&&
        entity.Components.All(c=>c.TypeId is "forge.transform2d" or "forge.sprite2d" or SceneBox2D.TypeId or
            SceneSpritePresentation.TypeId or SceneSpriteRegion.TypeId or SceneSpriteAnimation.TypeId or SceneMaterials.TypeId or
            SceneShadow2D.TypeId or TypeId);

    private static bool Independent(ForgeSceneEntity[] entities,Guid? player,ForgeSceneEntity entity)=>
        entity.Id!=player&&SupportsEntity(entity)&&!entities.Any(e=>e.ParentId==entity.Id||
            SceneDistanceJoint2D.Read(e) is {} joint&&(e.Id==entity.Id||joint.Target==entity.Id));

    internal static string? UnavailableReason(ForgeSceneManifest scene,ForgeSceneEntity entity)
    {
        if(!scene.Entities.Any(e=>ReferenceEquals(e,entity)))return L("Объект больше не находится в текущей сцене.","Object is no longer in the current scene.");
        if(entity.Id==ScenePlayer.Read(scene).Id)return L("Игрок не может быть разрушаемой преградой.","The player cannot be a breakable obstacle.");
        if(!entity.Enabled||entity.PrefabInstance is not null||entity.ParentId.HasValue||scene.Entities.Any(e=>e.ParentId==entity.Id))
            return L("Нужен включённый независимый объект без родителя, потомков или связанного префаба.",
                "Choose an enabled independent object without parent, children or linked prefab.");
        if(ForgeSceneSprite2D.ReadAssetPath(entity) is null||SceneBox2D.Read(entity) is not {IsTrigger:false,Dynamic:false,Moving:false,OneWay:false})
            return L("Нужен спрайт с неподвижным сплошным коллайдером.","A sprite with a stationary solid collider is required.");
        if(scene.Entities.Any(e=>SceneDistanceJoint2D.Read(e) is {} joint&&(e.Id==entity.Id||joint.Target==entity.Id)))
            return L("Сначала удалите физическое соединение с этим объектом.","Remove the physical joint involving this object first.");
        if(!SupportsEntity(entity))
            return L("У объекта есть несовместимый компонент (зона, поведение, свет, частицы или др.).",
                "This object has an incompatible component (zone, behaviour, light, particles, etc.).");
        if(Read(entity) is null&&scene.Entities.Count(e=>Read(e).HasValue)>=Limit)
            return L("На сцене уже есть 16 разрушаемых объектов.","This scene already has 16 breakable objects.");
        return null;
    }
    internal static bool CanAttach(ForgeSceneManifest scene,ForgeSceneEntity entity)=>UnavailableReason(scene,entity) is null;

    /// <summary>Validate all owners, including relationships across the complete authored entity set.</summary>
    internal static void ValidateScene(ForgeSceneEntity[] entities,Guid? player)
    {
        int count=0;
        foreach(var entity in entities)
            if(Read(entity).HasValue&&(!Independent(entities,player,entity)||++count>Limit))throw Invalid();
    }

    /// <summary>Runtime-created joint endpoints cannot be admitted by this authoring operation either.</summary>
    internal static bool HasGraphJointReference(GraphDocument? graph,Guid id)=>graph?.Nodes?.Any(n=>
        n is not null && n.Properties is not null && n.NodeTypeId==GraphNodeTypes.CreateJoint2D&&
        (SceneGraphDraft.ReadId(n,"entity_id")==id||SceneGraphDraft.ReadId(n,"other_entity_id")==id))==true;
}
