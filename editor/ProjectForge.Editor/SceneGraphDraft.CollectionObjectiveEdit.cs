using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Expand and rebalance an exact existing finite collection without rewriting saved stock or old pickup flags.</summary>
internal sealed record CollectionObjectiveEditValues(Guid[] Existing,Guid[] Added,int Amount,string Prefix);
internal sealed record CollectionObjectiveEditShape(GraphDocument Source,ObjectiveGateEditShape Gate,CollectibleEditShape[] Pickups,MissionHudEditShape? Hud,Guid[] Available)
{
    internal int Amount=>Pickups[0].Initial.Amount;
    internal string Prefix=>Pickups[0].Initial.Prefix;
    internal Guid[] Entities=>Pickups.Select(p=>p.Trigger).ToArray();
    internal int MaximumRequired(int amount,int added)=>Pickups.Length*Math.Min(Amount,Math.Clamp(amount,0,100))+Math.Clamp(added,0,16)*Math.Clamp(amount,0,100);
    internal bool Accepts(ObjectiveGateEditValues values)=>values.IsValid&&values.Collection is {} group&&group.Existing.SequenceEqual(Entities)&&
        group.Added.Distinct().Count()==group.Added.Length&&group.Added.All(Available.Contains)&&group.Added.Length+Pickups.Length<=CollectibleGroupSettings.MaximumItems&&
        new CollectibleScriptSettings(Gate.Key,group.Amount,group.Prefix).IsValid&&values.Threshold<=MaximumRequired(group.Amount,group.Added.Length)&&
        (Hud is null?values.Hud is null:values.Hud is {} edit&&edit.Entry==Hud.Entry&&Hud.Accepts(edit.Apply(Hud,values.Threshold)));
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Resolve the local finite group and all its known writers/condition readers; reject custom or incompatible sources.</summary>
    internal CollectionObjectiveEditShape? LinkedCollectionObjective(ForgeSceneManifest scene,ObjectiveGateEditShape gate)
    {
        if(!ReferenceEquals(gate.Source,Document)||gate.Action!=ObjectiveGateAction.Win||
            ScenePlayer.Read(scene).Id is not Guid actorId||scene.Entities.SingleOrDefault(e=>e.Id==actorId&&e.Enabled) is not {} actor||
            SceneBox2D.Read(actor) is not {} body)return null;
        bool Compatible(Guid id)=>scene.Entities.SingleOrDefault(e=>e.Id==id&&e.Enabled) is {} e&&ObjectiveGateSettings.PassiveShape(e) is {} zone&&body.CanCollide(zone);
        if(!Compatible(gate.Trigger)||ObjectiveGateEdits(scene).Count(g=>g.Key==gate.Key)!=1)return null;
        var group=CollectibleEdits(scene).Where(p=>p.Initial.CounterKey==gate.Key).OrderBy(p=>p.Trigger).ToArray();
        if(group.Length is <2 or >CollectibleGroupSettings.MaximumItems||group.Any(p=>p.Initial.Capacity.HasValue||p.Initial.Amount!=group[0].Initial.Amount||p.Initial.Prefix!=group[0].Initial.Prefix||!Compatible(p.Trigger))||
            gate.Threshold>group.Length*group[0].Initial.Amount||SceneSessionKeyCatalog.Collect(Document,SceneHud.Read(scene),scene.Entities).Any(k=>k.Key==gate.Key&&k.BehaviourWrites>0)||
            !Document.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt&&ReadValue(n,"key")==gate.Key).Select(n=>n.Id).ToHashSet().SetEquals(group.Select(p=>p.Award)))return null;
        var huds=LinkedObjectiveHuds(scene,gate);if(huds.Length>1)return null;
        var conditions=new HashSet<Guid>{gate.Condition};
        if(huds.SingleOrDefault() is {} hud){conditions.Add(hud.ReadyCondition);conditions.Add(hud.ProgressCondition);}
        if(!Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&ReadValue(n,"key")==gate.Key).Select(n=>n.Id).ToHashSet().SetEquals(conditions))return null;
        var available=CollectibleGroupSettings.AvailableEntities(scene,Document).Where(e=>e.Id!=gate.Trigger&&Compatible(e.Id)).Select(e=>e.Id).ToArray();
        return new(Document,gate,group,huds.SingleOrDefault(),available);
    }

    /// <summary>Apply old awards, newly selected existing objects and the goal/HUD as one checked history entry.</summary>
    internal bool ApplyCollectionObjectiveEdit(ForgeSceneManifest scene,ObjectiveGateEditShape shape,ObjectiveGateEditValues values)
    {
        if(!ReferenceEquals(shape.Source,Document)||ObjectiveGateEdits(scene).SingleOrDefault(g=>g.Entry==shape.Entry) is not {} recognized||recognized.Trigger!=shape.Trigger||LinkedCollectionObjective(scene,recognized) is not {} current||!current.Accepts(values)||values.Collection is not {} group)
            throw new InvalidOperationException(EditorLocalization.Get("GraphCollectionObjectiveExpandInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        bool changed=next.ApplyCollectibleEdit(scene,next.Document,new(current.Entities,group.Amount,group.Prefix));
        foreach(Guid id in group.Added)
        {
            next.AttachPersistentCollectible(scene.Entities.Single(e=>e.Id==id),new(current.Gate.Key,group.Amount,group.Prefix));changed=true;
        }
        var gate=next.ObjectiveGateEdits(scene).Single(g=>g.Entry==current.Gate.Entry);
        bool gateChanged=next.ApplyObjectiveGateEdit(scene,gate,values with{Collection=null});
        if(!changed&&!gateChanged)return false;
        _=next.Compile();Change(next.Document);return true;
    }
}
