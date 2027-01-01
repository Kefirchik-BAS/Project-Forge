using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>A bounded, independent rectangular proximity zone owned by one existing 2D entity.
/// It is observed by the controlled-player and exact graph-pair trigger systems and never creates a physical body.</summary>
internal readonly record struct SceneTriggerZone2D(double Width,double Height,double OffsetX=0,double OffsetY=0,
    int Layer=1,int CollidesWith=255)
{
    internal const string TypeId="forge.trigger_zone2d";
    internal const int Limit=64;
    internal static SceneTriggerZone2D Default=>new(64,64);

    internal bool IsValid=>Width is >=.1 and <=20000&&Height is >=.1 and <=20000&&
        OffsetX is >=-10000 and <=10000&&OffsetY is >=-10000 and <=10000&&
        Layer is >=1 and <=8&&CollidesWith is >=0 and <=255;

    /// <summary>Reuse the existing oriented-box and reciprocal-layer geometry, not AttachPhysics.</summary>
    internal SceneBox2D SensorShape()=>new(Width,Height,OffsetX:OffsetX,OffsetY:OffsetY,
        Layer:Layer,CollidesWith:CollidesWith,IsTrigger:true);
    internal WorldBox[] Parts(ForgeTransform2D pose)=>SensorShape().Parts(pose);

    /// <summary>Strict v1, exact authored numbers. Legacy sensor collider and independent zone cannot share one event UUID.</summary>
    internal static SceneTriggerZone2D? Read(ForgeSceneEntity entity)
    {
        ForgeSceneComponent? component=null;
        foreach(var item in entity.Components)
        {
            if(item.TypeId!=TypeId)continue;
            if(component is not null)throw Invalid();
            component=item;
        }
        if(component is null)return null;
        if(component.SchemaVersion!=1||component.Data.Count!=6||
            SceneBox2D.Read(entity) is {IsTrigger:true})throw Invalid();
        var data=component.Data;
        var zone=new SceneTriggerZone2D(Number(data.GetValueOrDefault("width")),Number(data.GetValueOrDefault("height")),
            Number(data.GetValueOrDefault("offset_x")),Number(data.GetValueOrDefault("offset_y")),
            Integer(data.GetValueOrDefault("layer")),Integer(data.GetValueOrDefault("collides_with")));
        if(!zone.IsValid)throw Invalid();
        return zone;
    }

    /// <summary>Replace only the independent zone. Ordinary collider/body/sprite and the entity UUID remain unchanged.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity,SceneTriggerZone2D? settings)
    {
        var components=entity.Components.Where(component=>component.TypeId!=TypeId);
        if(settings is not {} zone)return entity with{Components=components.ToArray()};
        if(!zone.IsValid||SceneBox2D.Read(entity) is {IsTrigger:true})throw Invalid();
        return entity with{Components=components.Append(new ForgeSceneComponent
        {
            TypeId=TypeId,SchemaVersion=1,Data=new()
            {
                ["width"]=zone.Width,["height"]=zone.Height,["offset_x"]=zone.OffsetX,["offset_y"]=zone.OffsetY,
                ["layer"]=zone.Layer,["collides_with"]=zone.CollidesWith
            }
        }).ToArray()};
    }

    /// <summary>Validate every authored zone including dormant owners, with a bounded per-scene count.</summary>
    internal static void ValidateScene(IEnumerable<ForgeSceneEntity> entities)
    {
        int count=0;
        foreach(var entity in entities)
            if(Read(entity).HasValue&&++count>Limit)throw new InvalidDataException(EditorLocalization.Get("TriggerZoneLimit"));
    }

    private static double Number(object? raw)=>raw switch
    {
        double value=>value,float value=>value,int value=>value,long value=>value,
        JsonElement{ValueKind:JsonValueKind.Number} json when json.TryGetDouble(out double value)=>value,
        _=>double.NaN
    };

    private static int Integer(object? raw)
    {
        double value=Number(raw);
        return value>=int.MinValue&&value<=int.MaxValue&&value==Math.Truncate(value)?(int)value:int.MinValue;
    }

    private static InvalidDataException Invalid()=>new(EditorLocalization.Get("TriggerZoneInvalid"));
}
