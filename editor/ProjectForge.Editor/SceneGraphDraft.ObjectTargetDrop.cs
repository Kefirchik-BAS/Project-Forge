using System.Text.Json;
using ProjectForge.VisualLogic;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    internal sealed record ObjectTargetSlot(string Field,string Caption,Guid? Current)
    {
        public override string ToString()=>Caption;
    }

    /// <summary>Only direct, typed action and condition fields are bindable; event subscriptions keep their own configuration.</summary>
    internal static bool SupportsObjectTargetDrop(string type)=>GraphObjectContextIndex.HasPrimary2D(type)&&!IsEvent(type);

    /// <summary>Use the exact authoring sets supplied by ProjectService to the inspector/compiler, preserving dependent IDs.</summary>
    internal ObjectTargetSlot[] ObjectTargetSlots(Guid nodeId,Guid entity)
    {
        if(Find(nodeId) is not {} node||!SupportsObjectTargetDrop(node.NodeTypeId)||!_sceneEntities.Contains(entity))return [];
        string type=node.NodeTypeId;
        string T(string key)=>EditorLocalization.Get(key);
        if(GraphObjectContextIndex.HasSecondary2D(type))
        {
            bool joint=type==GraphNodeTypes.CreateJoint2D;
            bool Pair(Guid first,Guid second)=>first!=second&&_sceneEntities.Contains(first)&&_sceneEntities.Contains(second)&&
                (!joint||(_solidBodies.Contains(first)&&_solidBodies.Contains(second)&&(_dynamicBodies.Contains(first)||_dynamicBodies.Contains(second))));
            var first=ReadId(node,"entity_id");var second=ReadId(node,"other_entity_id");
            var slots=new List<ObjectTargetSlot>();
            if(second is Guid b&&Pair(entity,b))slots.Add(new("entity_id",T(joint?"GraphJointOwner":type==GraphNodeTypes.BranchDistance2D?"GraphDistanceFirst":"GraphRayFrom"),first));
            if(first is Guid a&&Pair(a,entity))slots.Add(new("other_entity_id",T(joint?"JointTargetLabel":type==GraphNodeTypes.BranchDistance2D?"GraphDistanceSecond":"GraphRayTo"),second));
            return slots.ToArray();
        }
        bool compatible=type switch
        {
            _ when GraphNodeTypes.IsTransformCommand(type)=>_transformTargets.Contains(entity),
            _ when GraphNodeTypes.IsPhysics2DCommand(type)=>_dynamicBodies.Contains(entity)&&(GraphNodeTypes.IsPairPhysics2DCommand(type)||_angularBodies.Contains(entity)),
            GraphNodeTypes.BranchBodySpeed2D=>_dynamicBodies.Contains(entity),
            GraphNodeTypes.BranchJointLength2D or GraphNodeTypes.BreakJoint2D=>_solidBodies.Contains(entity),
            GraphNodeTypes.ReadAnimationState or GraphNodeTypes.ControlAnimation=>_sceneAnimations.Contains(entity),
            GraphNodeTypes.SelectAnimation or GraphNodeTypes.BranchAnimationClip=>ReadId(node,"clip_id") is Guid clip&&
                _animationClips.TryGetValue(entity,out var clips)&&clips.Contains(clip),
            GraphNodeTypes.SendBehaviourInt=>_behaviourKinds.TryGetValue(entity,out var kind)&&
                GraphIntEndpointCatalog.Supports(kind,ReadValue(node,"signal"),GraphIntEndpointDirection.Command),
            GraphNodeTypes.ParticleBurst=>_sceneEmitters.Contains(entity),
            GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or
                GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint=>_sceneLights.Contains(entity),
            GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetMirror or GraphNodeTypes.SetTint or
                GraphNodeTypes.FollowCamera or GraphNodeTypes.PlayMaterialAudio or GraphNodeTypes.ReadTransform2D or GraphNodeTypes.BranchArea2D=>true,
            _=>false
        };
        return compatible?[new("entity_id",T("GraphInspectorLinkPrimary"),ReadId(node,"entity_id"))]:[];
    }

    /// <summary>Atomic exact field rebind, retaining execution flow, parameters, metadata, clips and endpoint identifiers.</summary>
    internal bool BindObjectTarget(GraphDocument expected,Guid nodeId,Guid entity,ObjectTargetSlot slot)
    {
        if(!ReferenceEquals(expected,Document)||Find(nodeId) is not {} node||!ObjectTargetSlots(nodeId,entity).Contains(slot))
            throw new InvalidOperationException(EditorLocalization.Get("GraphObjectDropStale"));
        if(ReadId(node,slot.Field)==entity)return false;
        var properties=node.Properties.ToDictionary(pair=>pair.Key,pair=>pair.Value);
        properties[slot.Field]=JsonSerializer.SerializeToElement(entity);
        var next=Document with{Nodes=Document.Nodes.Select(n=>n.Id==nodeId?n with{Properties=properties}:n).ToArray()};
        // Same complete-graph guard as Int32 binding; incomplete drafts still require exact typed compatibility above.
        CommitVariableBinding(next);
        return true;
    }
}
