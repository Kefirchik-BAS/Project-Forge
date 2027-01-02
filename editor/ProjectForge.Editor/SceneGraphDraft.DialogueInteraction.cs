using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Make a recognized proximity dialogue require an unused key. Rebinding edits only the existing two owned nodes.</summary>
    internal Guid? InsertDialogueInteraction(ForgeSceneManifest scene,DialogueTextShape source,DialogueInteractionSettings settings)
    {
        if(!ReferenceEquals(source.Source,Document)||DialogueText() is not { } shape||shape.Topology.Zone is not Guid zone||
            !settings.IsValid(scene,shape)||!_triggers.Contains(zone))
            throw new InvalidOperationException(EditorLocalization.Get("DialogueInteractionInvalid"));
        var t=shape.Topology;
        if(DialogueInteractionSettings.Current(shape)==settings)return null;
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        Guid caption=ReadId(Document.Nodes.Single(n=>n.Id==shape.Welcome),"element_id")!.Value;
        Guid entry;
        if(t.InteractionEntry is Guid current&&t.NearCaption is Guid near)
        {
            // Existing independent input events and captions remain untouched; normal graph validation rejects competing handlers.
            next.SetProperties(current,settings.Key,null,0);next.SetProperties(near,settings.NearText,caption,0);entry=current;
        }
        else
        {
            if(t.ZoneEnter is not Guid enter||t.OutsideDisableLeft is not Guid close)
                throw new InvalidOperationException(EditorLocalization.Get("DialogueInteractionInvalid"));
            double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+380;
            if(y>99400||Document.Nodes.Length+5>GraphCompiler.MaxGraphNodes||Document.Connections.Length+6>GraphCompiler.MaxGraphConnections)
                throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
            // -1 outside, -2 nearby waiting for an explicit input; already-authored 0–4 remain unchanged.
            // No new variable, no new HUD button, no extra state writer outside this recognized machine.
            var waiting=next.AddNode(GraphNodeTypes.SetInt,340,y);next.SetProperties(waiting,"",t.State,-2);
            var prompt=next.AddNode(GraphNodeTypes.SetHudText,640,y);next.SetProperties(prompt,settings.NearText,caption,0);
            next.Connect(enter,"out",waiting);next.Connect(waiting,"out",prompt);next.Connect(prompt,"out",close);
            entry=next.AddNode(GraphNodeTypes.KeyDown,40,y+260);next.SetProperties(entry,settings.Key,null,0);
            var guard=next.AddNode(GraphNodeTypes.BranchIntEq,340,y+260);next.SetProperties(guard,"",t.State,-2);
            var ignored=next.AddNode(GraphNodeTypes.End,640,y+260);
            next.Connect(entry,"out",guard);next.Connect(guard,"true",t.Reset);next.Connect(guard,"false",ignored);
        }
        _=next.Compile();
        if(next.DialogueText() is not { } checkedShape||checkedShape.Topology.Zone!=zone||DialogueInteractionSettings.Current(checkedShape)!=settings)
            throw new InvalidOperationException(EditorLocalization.Get("DialogueInteractionInvalid"));
        Change(next.Document);return entry;
    }
}
