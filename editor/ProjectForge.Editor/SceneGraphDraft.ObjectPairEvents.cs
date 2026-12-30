using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>The selected object owns the rule independently of the physical event's required role order.</summary>
    internal sealed record ObjectPairBinding(Guid Other,Guid First,Guid Second);

    /// <summary>List unoccupied, enabled 2D contact or sensor pairs involving the exact owner.</summary>
    internal ObjectPairBinding[] ObjectPairTargets(Guid owner,string type)
    {
        if(!_sceneEntities.Contains(owner)||!IsContactEvent(type))return [];
        bool sensor=GraphNodeTypes.IsSensorEvent(type);
        bool Dynamic(Guid id)=>_dynamicBodies.Contains(id)&&_solidBodies.Contains(id);
        bool ownerFirst=sensor?_triggers.Contains(owner):Dynamic(owner);
        if(!ownerFirst&&!(sensor?Dynamic(owner):_solidBodies.Contains(owner)))return [];
        var candidates=sensor
            ?ownerFirst?_dynamicBodies.Where(_solidBodies.Contains):_triggers
            :ownerFirst?_solidBodies:_dynamicBodies.Where(_solidBodies.Contains);
        var used=Document.Nodes.Where(n=>n.NodeTypeId==type)
            .Select(n=>(First:ReadId(n,"entity_id"),Second:ReadId(n,"other_entity_id")))
            .Where(p=>p.First.HasValue&&p.Second.HasValue)
            .Select(p=>GraphContactPair.Create(p.First!.Value,p.Second!.Value,sensor)).ToHashSet();
        return candidates.Where(id=>id!=owner&&_sceneEntities.Contains(id)).Order()
            .Select(id=>ownerFirst?new ObjectPairBinding(id,owner,id):new ObjectPairBinding(id,id,owner))
            .Where(p=>!used.Contains(GraphContactPair.Create(p.First,p.Second,sensor))).ToArray();
    }
}
