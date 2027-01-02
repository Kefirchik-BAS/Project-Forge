using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Generate two ordered shared conditions and one terminal outcome as a single graph edit.</summary>
    internal Guid AttachCompositeGate(ForgeSceneEntity entity,CompositeGateSettings options)
    {
        Guid trigger=entity.Id;
        if(!ObjectiveGateSettings.SupportsEntity(entity)||!_triggers.Contains(trigger)||!_sceneEntities.Contains(trigger))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptObjectiveIneligible"));
        if(!options.IsValid)throw new InvalidOperationException(EditorLocalization.Get("ScriptCompositeInvalid"));
        if(!options.TargetsValid(_sceneTargets))throw new InvalidOperationException(EditorLocalization.Get("GraphSceneInvalid"));
        // Direct authoring cannot silently replace an existing entry; the main editor opens that entry instead.
        if(Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&ReadId(n,"entity_id")==trigger))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptCompositeOccupied"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+360;
        if(y>99400||Document.Connections.Length+11>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var entry=next.AddNode(GraphNodeTypes.TriggerEnter,40,y);next.SetProperties(entry,"",trigger,0);
        var first=Condition(options.FirstKey,options.FirstThreshold,320);
        var second=Condition(options.SecondKey,options.SecondThreshold,600);
        var success=next.AddNode(GraphNodeTypes.Message,880,y);next.SetProperties(success,EditorLocalization.Get("ScriptObjectiveReached"),null,0);
        var terminal=next.AddNode(options.Action==ObjectiveGateAction.Win?GraphNodeTypes.Win:GraphNodeTypes.ChangeScene,1160,y);
        if(options.Action==ObjectiveGateAction.ChangeScene)next.SetProperties(terminal,"",options.Destination,0);
        var done=next.AddNode(GraphNodeTypes.End,1440,y);
        next.Connect(entry,"out",first);
        if(options.RequireBoth)next.Connect(first,"true",second);
        else { next.Connect(first,"true",success);next.Connect(first,"false",second); }
        next.Connect(second,"true",success);
        next.Connect(success,"out",terminal);next.Connect(terminal,"out",done);

        string root=EditorLocalization.Get("ScriptObjectiveSnapshot"),name=root;
        for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
        var current=next.AddVariable(name,0);
        var waiting=next.AddNode(GraphNodeTypes.End,1440,y+280);
        if(options.RequireBoth)Failure(first,options.FirstKey,options.FailurePrefix(false),y+280);
        Failure(second,options.SecondKey,options.FailurePrefix(true),y+(options.RequireBoth?520:280));
        if(next.NotesEditable)
        {
            next.SetNodeNote(entry,EditorLocalization.Get("ScriptObjectiveEntryNote"));
            next.SetNodeNote(first,EditorLocalization.Get(options.RequireBoth?"ScriptCompositeNote":"ScriptCompositeAnyNote"));
        }
        _=next.Compile();Change(next.Document);return entry;

        Guid Condition(string key,int threshold,double x)
        {
            var id=next.AddNode(GraphNodeTypes.BranchSessionInt,x,y);
            next.SetProperties(id,key,null,threshold,sessionOperation:"ge");return id;
        }
        void Failure(Guid condition,string key,string prefix,double row)
        {
            var read=next.AddNode(GraphNodeTypes.LoadSessionInt,880,row);next.SetProperties(read,key,current,0);
            var message=next.AddNode(GraphNodeTypes.MessageInt,1160,row);next.SetProperties(message,prefix,current,0);
            next.Connect(condition,"false",read);next.Connect(read,"out",message);next.Connect(message,"out",waiting);
        }
    }
}
