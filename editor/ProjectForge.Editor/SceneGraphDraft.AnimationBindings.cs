using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Offer exact target identities only, excluding occupied subscriptions for event slots.</summary>
    internal Guid[] ObjectAnimationBindingChoices(Guid owner,GraphObjectScriptAnimationBindings.Slot slot)
    {
        if(!_sceneEntities.Contains(owner)||!_sceneAnimations.Contains(owner))return [];
        if(slot.Event)return ObjectAnimationEvents(owner,slot.Completion?GraphNodeTypes.AnimationCompleted:GraphNodeTypes.AnimationMarker);
        return (slot.Key.Field=="clip_id"?_animationClips:_animationMarkers).GetValueOrDefault(owner)?.Order().ToArray()??[];
    }

    /// <summary>Every slot must be explicitly assigned; distinct slots of the same kind cannot collide.</summary>
    private void ValidateAnimationBindings(Guid target,GraphObjectScriptAnimationBindings.Slot[] slots,
        IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,Guid>? mapping)
    {
        if(slots.Length==0)
        {
            if(mapping is {Count:>0})throw GraphObjectScriptPackageFile.Invalid();
            return;
        }
        if(mapping is null||mapping.Count!=slots.Length||slots.Any(slot=>
            !mapping.TryGetValue(slot.Key,out var id)||!ObjectAnimationBindingChoices(target,slot).Contains(id))||
            mapping.GroupBy(p=>(p.Key.Field,p.Value)).Any(g=>g.Count()>1))
            throw new InvalidOperationException(EditorLocalization.Get("ObjAnimationBindingInvalid"));
    }
}
