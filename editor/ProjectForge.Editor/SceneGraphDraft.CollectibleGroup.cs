using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Insert independent existing pickup scripts in a private draft, publishing exactly one graph history entry.</summary>
    internal Guid InsertCollectibleGroup(ForgeSceneManifest scene,CollectibleGroupSettings settings)
    {
        if(!settings.SourcesAvailable(scene,Document)||settings.Entities.Any(id=>!_triggers.Contains(id)||!_sceneEntities.Contains(id)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphCollectibleGroupInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        // Keep the existing per-item UUID flag and transactional award/hide semantics. A failing
        // later item (e.g. graph/event budget exceeded) never publishes any of the earlier ones.
        Guid first=Guid.Empty;
        foreach(Guid id in settings.Entities)
        {
            Guid entry=next.AttachPersistentCollectible(scene.Entities.Single(e=>e.Id==id),settings.Item);
            if(first==Guid.Empty)first=entry;
        }
        _=next.Compile();Change(next.Document);return first;
    }
}
