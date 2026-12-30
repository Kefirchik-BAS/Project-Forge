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

    /// <summary>Intersect free exact participants for every subscription in one symbolic slot.</summary>
    internal Guid[] ObjectPairBindingChoices(Guid owner,GraphObjectScriptPairBindings.Slot slot)
    {
        HashSet<Guid>? choices=null;
        foreach(var use in slot.Uses)
        {
            var legal=ObjectPairTargets(owner,use.Type).Where(p=>
                // Solid contacts are symmetric; directed sensor roles cannot be swapped.
                !GraphNodeTypes.IsSensorEvent(use.Type)||(p.First==owner)==use.OwnerFirst).Select(p=>p.Other).ToHashSet();
            if(choices is null)choices=legal;else choices.IntersectWith(legal);
        }
        return choices?.Order().ToArray()??[];
    }

    /// <summary>All symbolic slots resolve explicitly to distinct scene objects, never to Self or by name.</summary>
    private void ValidatePairBindings(Guid target,GraphObjectScriptPairBindings.Slot[] slots,IReadOnlyDictionary<Guid,Guid>? mapping)
    {
        if(slots.Length==0)
        {
            if(mapping is {Count:>0})throw GraphObjectScriptPackageFile.Invalid();
            return;
        }
        if(mapping is null||mapping.Count!=slots.Length||mapping.Values.Distinct().Count()!=mapping.Count||
            slots.Any(slot=>!mapping.TryGetValue(slot.Source,out var id)||id==target||id==GraphObjectScriptPackageFile.Self||
                !ObjectPairBindingChoices(target,slot).Contains(id)))
            throw new InvalidOperationException(EditorLocalization.Get("ObjPairBindingInvalid"));
    }
}
