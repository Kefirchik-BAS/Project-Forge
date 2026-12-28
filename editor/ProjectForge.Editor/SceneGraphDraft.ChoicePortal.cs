using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Construct an automatic read-only branching exit using exact equality rather than overlapping thresholds.</summary>
    internal Guid AttachChoicePortal(ForgeSceneEntity entity,ChoicePortalSettings options)
    {
        Guid trigger=entity.Id;
        if(!ObjectiveGateSettings.SupportsEntity(entity)||!_triggers.Contains(trigger)||!_sceneEntities.Contains(trigger)||
            Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&ReadId(n,"entity_id")==trigger))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptObjectiveIneligible"));
        if(!options.TargetsValid(_sceneTargets))throw new InvalidOperationException(EditorLocalization.Get("ScriptChoicePortalInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+360;
        if(y>99400)throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var entry=next.AddNode(GraphNodeTypes.TriggerEnter,40,y);next.SetProperties(entry,"",trigger,0);
        var first=Condition(1,320,y);var second=Condition(2,600,y+200);
        var one=Destination(options.FirstScene,880,y);var two=Destination(options.SecondScene,880,y+200);
        var blocked=next.AddNode(GraphNodeTypes.Message,880,y+400);next.SetProperties(blocked,options.BlockMessage,null,0);
        var done=next.AddNode(GraphNodeTypes.End,1160,y+200);
        next.Connect(entry,"out",first);next.Connect(first,"true",one);next.Connect(first,"false",second);
        next.Connect(second,"true",two);next.Connect(second,"false",blocked);
        next.Connect(one,"out",done);next.Connect(two,"out",done);next.Connect(blocked,"out",done);
        if(next.NotesEditable)next.SetNodeNote(entry,EditorLocalization.Get("ScriptChoicePortalHelp"));
        _=next.Compile();Change(next.Document);return entry;
        Guid Condition(int value,double x,double row)
        {var id=next.AddNode(GraphNodeTypes.BranchSessionInt,x,row);next.SetProperties(id,options.ChoiceKey,null,value,sessionOperation:"eq");return id;}
        Guid Destination(Guid scene,double x,double row)
        {var id=next.AddNode(GraphNodeTypes.ChangeScene,x,row);next.SetProperties(id,"",scene,0);return id;}
    }
}
