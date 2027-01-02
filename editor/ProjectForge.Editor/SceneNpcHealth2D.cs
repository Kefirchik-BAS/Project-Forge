using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Opt-in health of a standalone roaming NPC, using the existing persisted damage and one-way defeat latch.</summary>
internal readonly record struct SceneNpcHealth2D(int MaxHealth)
{
    internal const string TypeId="forge.npc_health2d";
    internal const int Limit=16;
    internal bool IsValid=>MaxHealth is >=1 and <=1_000_000;
    internal static string DamageKey(Guid id)=>SceneBreakable2D.DamageKey(id);
    internal static string LatchKey(Guid id)=>SceneBreakable2D.LatchKey(id);
    private static InvalidDataException Invalid()=>new(ProjectItems.L("Некорректное здоровье NPC.","Invalid NPC health."));
    internal static SceneNpcHealth2D? Read(ForgeSceneEntity entity)
    {
        var c=entity.Components.SingleOrDefault(x=>x.TypeId==TypeId);
        if(c is null)return null;
        if(c.SchemaVersion!=1||c.Data.Count!=1||!c.Data.TryGetValue("max_health",out var raw))throw Invalid();
        int amount=raw switch{int v=>v,long l when l is >=int.MinValue and <=int.MaxValue=>(int)l,
            JsonElement j when j.ValueKind==JsonValueKind.Number&&j.TryGetInt32(out int parsed)=>parsed,_=>0};
        var result=new SceneNpcHealth2D(amount);if(!result.IsValid)throw Invalid();return result;
    }
    internal static bool Supports(ForgeSceneEntity entity)=>entity.Enabled&&entity.Id!=Guid.Empty&&entity.ParentId is null&&entity.PrefabInstance is null&&
        ForgeSceneSprite2D.ReadAssetPath(entity) is not null&&SceneDecorBehaviour.Read(entity) is {Mode:"encounter",IsValid:true} movement&&
        !StringComparer.OrdinalIgnoreCase.Equals(movement.ActivationKey,DamageKey(entity.Id))&&
        !StringComparer.OrdinalIgnoreCase.Equals(movement.StateKey,DamageKey(entity.Id))&&
        entity.Components.All(c=>c.TypeId is "forge.transform2d" or "forge.sprite2d" or SceneSpritePresentation.TypeId or SceneSpriteRegion.TypeId or
            SceneSpriteAnimation.TypeId or SceneMaterials.TypeId or SceneShadow2D.TypeId or SceneDecorBehaviour.TypeId or TypeId)&&!ForgeSceneTransform2D.PersistWorld(entity);
    internal static bool Eligible(ForgeSceneEntity[] entities,Guid? player,ForgeSceneEntity entity)=>entity.Id!=player&&Supports(entity)&&
        !entities.Any(e=>e.ParentId==entity.Id||SceneDistanceJoint2D.Read(e) is {} joint&&joint.Target==entity.Id);
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity,SceneNpcHealth2D? settings)
    {
        var components=entity.Components.Where(c=>c.TypeId!=TypeId);
        if(settings is not {} value)return entity with{Components=components.ToArray()};
        if(!value.IsValid||!Supports(entity))throw Invalid();
        return entity with{Components=components.Append(new ForgeSceneComponent{TypeId=TypeId,SchemaVersion=1,Data=new(){["max_health"]=value.MaxHealth}}).ToArray()};
    }
    internal static void ValidateScene(ForgeSceneEntity[] entities,Guid? player)
    {
        var health=entities.Where(e=>Read(e).HasValue).ToArray();
        if(health.Length>Limit||health.Any(e=>!Eligible(entities,player,e)))throw Invalid();
        if(health.Length==0)return;
        var reserved=health.Select(e=>DamageKey(e.Id)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var e in entities)
            if(SceneDecorBehaviour.Read(e) is {} movement&&
                (movement.Mode=="encounter"&&reserved.Contains(movement.StateKey)||
                movement.Mode=="session_rotate"&&(reserved.Contains(movement.SpeedKey)||reserved.Contains(movement.AngleKey))))
                throw Invalid();
    }
}
