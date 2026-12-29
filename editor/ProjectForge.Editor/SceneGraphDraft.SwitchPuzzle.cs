namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Assemble the switch, lamp and terminal gate privately, publishing a single history entry after validation.</summary>
    internal Guid InsertSwitchPuzzle(ForgeSceneManifest scene,SwitchPuzzleSettings options)
    {
        if(!options.SourcesAvailable(scene,Document,_sceneTargets)||!_triggers.Contains(options.Station)||!_triggers.Contains(options.Exit)||!_sceneEntities.Contains(options.Indicator))
            throw new InvalidOperationException(EditorLocalization.Get("GraphSwitchPuzzleInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        var station=next.AttachSharedSwitch(scene,scene.Entities.Single(e=>e.Id==options.Station),options.Switch);
        next.InsertStateIndicatorRecipe(scene,options.Lamp);
        next.AttachObjectiveGate(scene.Entities.Single(e=>e.Id==options.Exit),options.Gate);
        _=next.Compile();Change(next.Document);return station;
    }
}
