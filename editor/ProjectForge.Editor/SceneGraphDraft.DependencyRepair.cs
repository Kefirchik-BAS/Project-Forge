using System.Text.Json;
using ProjectForge.VisualLogic;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Repair only direct typed 2D fields, never an owner's identity, a parameter, a clip binding or arbitrary UUID text.</summary>
    internal bool CanRepairDependencyTarget(GraphNode expected,string field,Guid oldTarget,Guid target)
    {
        if(!ReferenceEquals(Find(expected.Id),expected)||field is not ("entity_id" or "other_entity_id")||
            ReadId(expected,field)!=oldTarget||oldTarget==target||!_sceneEntities.Contains(target))return false;
        // An explicitly owned script must not lose its Self binding through a single-row repair.
        if(ObjectRuleOwners(Document).Any(owner=>owner.Value==oldTarget&&
            GraphObjectScriptPackageFile.Reachable(Document,owner.Key).Contains(expected.Id)))return false;
        string type=expected.NodeTypeId;
        Guid? first=field=="entity_id"?target:ReadId(expected,"entity_id");
        Guid? second=field=="other_entity_id"?target:ReadId(expected,"other_entity_id");
        bool Pair()=>first is Guid a&&second is Guid b&&a!=b&&_sceneEntities.Contains(a)&&_sceneEntities.Contains(b);
        if(type==GraphNodeTypes.BranchRay2D||GraphNodeTypes.IsTileRoute2D(type))return Pair();
        if(type==GraphNodeTypes.CreateJoint2D)
            return Pair()&&_solidBodies.Contains(first!.Value)&&_solidBodies.Contains(second!.Value)&&
                (_dynamicBodies.Contains(first.Value)||_dynamicBodies.Contains(second.Value));
        if(IsContactEvent(type))
        {
            if(!Pair())return false;
            Guid a=first!.Value,b=second!.Value;
            bool sensor=GraphNodeTypes.IsSensorEvent(type);
            return _dynamicBodies.Contains(sensor?b:a)&&_solidBodies.Contains(b)&&
                (sensor?_triggers.Contains(a):_solidBodies.Contains(a))&&!ContactPairUsed(type,a,b,expected.Id);
        }
        if(field!="entity_id")return false;
        if(IsTrigger(type))return _triggers.Contains(target)&&
            !Document.Nodes.Any(n=>n.Id!=expected.Id&&n.NodeTypeId==type&&ReadId(n,"entity_id")==target);
        if(GraphNodeTypes.IsTransformCommand(type))return _transformTargets.Contains(target);
        if(GraphNodeTypes.IsPhysics2DCommand(type))return _dynamicBodies.Contains(target)&&
            (GraphNodeTypes.IsPairPhysics2DCommand(type)||_angularBodies.Contains(target));
        if(type==GraphNodeTypes.BranchBodySpeed2D)return _dynamicBodies.Contains(target);
        if(type is GraphNodeTypes.BranchJointLength2D or GraphNodeTypes.BreakJoint2D)return _solidBodies.Contains(target);
        if(type is GraphNodeTypes.ControlAnimation or GraphNodeTypes.ReadAnimationState)return _sceneAnimations.Contains(target);
        if(type==GraphNodeTypes.ParticleBurst)return _sceneEmitters.Contains(target);
        if(type is GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or
            GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint)return _sceneLights.Contains(target);
        if(type is GraphNodeTypes.SendBehaviourInt or GraphNodeTypes.BehaviourIntEvent)
        {
            string signal=ReadValue(expected,"signal");
            bool isEvent=type==GraphNodeTypes.BehaviourIntEvent;
            return _behaviourKinds.TryGetValue(target,out var mode)&&
                GraphIntEndpointCatalog.Supports(mode,signal,isEvent?GraphIntEndpointDirection.Event:GraphIntEndpointDirection.Command)&&
                (!isEvent||!BehaviourEventUsed(target,signal,expected.Id));
        }
        // Animation clip/marker pairs and unknown node types intentionally stay in the full inspector.
        return type is GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetMirror or
            GraphNodeTypes.SetTint or GraphNodeTypes.FollowCamera or GraphNodeTypes.PlayMaterialAudio or
            GraphNodeTypes.ReadTransform2D or GraphNodeTypes.BranchArea2D;
    }

    /// <summary>Apply exactly one validated field in one undo snapshot; other properties, metadata and connections retain identity.</summary>
    internal void RepairDependencyTarget(GraphNode expected,string field,Guid oldTarget,Guid target)
    {
        if(!CanRepairDependencyTarget(expected,field,oldTarget,target))
            throw new InvalidOperationException(EditorLocalization.Get("GraphDependencyRepairInvalid"));
        var properties=new Dictionary<string,JsonElement>(expected.Properties){[field]=JsonSerializer.SerializeToElement(target)};
        Change(Document with{Nodes=Document.Nodes.Select(n=>n.Id==expected.Id?n with{Properties=properties}:n).ToArray()});
    }
}
