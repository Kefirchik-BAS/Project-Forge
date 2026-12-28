namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Compose the existing HUD, pickup and delivery graphs privately; publish only one complete valid source.</summary>
    internal Guid InsertCollectionDelivery(ForgeSceneManifest scene,CollectionDeliverySettings options)
    {
        if(!options.SourcesAvailable(scene,Document,_sceneTargets)||!_triggers.Contains(options.Receiver)||!_sceneEntities.Contains(options.Receiver))
            throw new InvalidOperationException(EditorLocalization.Get("GraphCollectionDeliveryInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        // Keep the pickup Start restore prefix recognizable for later balancing.
        if(options.Mission is {} hud)next.InsertMissionHudRecipe(scene,hud);
        next.InsertCollectibleGroup(scene,options.Group);
        var entry=next.AttachQuestTurnIn(scene,scene.Entities.Single(e=>e.Id==options.Receiver),options.Delivery);
        _=next.Compile();Change(next.Document);return entry;
    }
}
