namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Build a countdown, indicator and gated exit privately; expose exactly one Undo after complete validation.</summary>
    internal Guid InsertTimedPuzzle(ForgeSceneManifest scene,TimedPuzzleSettings options)
    {
        if(!options.SourcesAvailable(scene,Document,_sceneTargets)||!_triggers.Contains(options.Station)||!_triggers.Contains(options.Exit)||!_sceneEntities.Contains(options.Indicator))
            throw new InvalidOperationException(EditorLocalization.Get("GraphTimedPuzzleInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        next.AttachTimedActivation(scene,scene.Entities.Single(e=>e.Id==options.Station),options.Timer);
        next.InsertStateIndicatorRecipe(scene,options.Lamp);
        var exit=next.AttachObjectiveGate(scene.Entities.Single(e=>e.Id==options.Exit),options.Gate);
        _=next.Compile();Change(next.Document);return exit;
    }
}
