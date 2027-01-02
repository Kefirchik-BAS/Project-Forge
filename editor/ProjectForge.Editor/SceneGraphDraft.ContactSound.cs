using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Append a complete contact-entry→material voice→end chain, preserving authored events and one graph undo.</summary>
    internal Guid InsertContactSoundRecipe(ForgeSceneManifest scene,ForgeMaterial[] materials,ContactSoundRecipeSettings options)
    {
        var bodies=ContactSoundRecipeSettings.Bodies(scene,materials);
        if(options.Error(bodies,Document) is { } error)throw new InvalidOperationException(EditorLocalization.Get(error));
        if(!_dynamicBodies.Contains(options.DynamicBody)||!_solidBodies.Contains(options.DynamicBody)||!_solidBodies.Contains(options.OtherBody)||
            !_sceneEntities.Contains(options.SoundTarget)||ContactPairUsed(GraphNodeTypes.ContactEnter,options.DynamicBody,options.OtherBody))
            throw new InvalidOperationException(EditorLocalization.Get("GraphContactSoundPair"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+360;
        if(y>99400||Document.Connections.Length+2>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var contact=next.AddNode(GraphNodeTypes.ContactEnter,40,y);
        next.SetProperties(contact,"",options.DynamicBody,0,otherEntity:options.OtherBody);
        var audio=next.AddNode(GraphNodeTypes.PlayMaterialAudio,400,y);
        next.SetProperties(audio,"",options.SoundTarget,0);
        var end=next.AddNode(GraphNodeTypes.End,760,y);
        next.Connect(contact,"out",audio);next.Connect(audio,"out",end);
        _=next.Compile();Change(next.Document);return contact;
    }
}
