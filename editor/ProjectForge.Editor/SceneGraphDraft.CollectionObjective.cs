namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Compose existing recipes privately. A failure at any phase leaves the original source and history untouched.</summary>
    internal Guid InsertCollectionObjective(ForgeSceneManifest scene,CollectionObjectiveSettings options)
    {
        if(!options.SourcesAvailable(scene,Document)||!_triggers.Contains(options.Exit)||!_sceneEntities.Contains(options.Exit))
            throw new InvalidOperationException(EditorLocalization.Get("GraphCollectionObjectiveInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        // Insert the status function first so the new pickup restoration chain remains uninterrupted from Start.
        if(options.Mission is {} mission)next.InsertMissionHudRecipe(scene,mission);
        next.InsertCollectibleGroup(scene,options.Group);
        var exit=next.AttachObjectiveGate(scene.Entities.Single(e=>e.Id==options.Exit),options.Gate);
        _=next.Compile();Change(next.Document);return exit;
    }
}
