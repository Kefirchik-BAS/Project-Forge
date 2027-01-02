using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Build a proximity-gated shared switch as one validated, undoable graph edit.</summary>
    internal Guid AttachSharedSwitch(ForgeSceneManifest scene,ForgeSceneEntity entity,SharedSwitchSettings options)
    {
        Guid trigger=entity.Id;
        if(!options.IsValid)throw new InvalidOperationException(EditorLocalization.Get("ScriptSwitchInvalid"));
        if(!options.SourcesAvailable(scene,entity,Document)||!_triggers.Contains(trigger)||!_sceneEntities.Contains(trigger)||
            options.Button is Guid buttonId&&!_sceneButtons.Contains(buttonId))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptQuestUnavailable"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(node=>node.Position.Y)+360;
        if(y>99000||Document.Connections.Length+20>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string label=EditorLocalization.Get("ScriptInteractionNear")+" "+trigger.ToString("N"),name=label;
        for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=label+" "+i;
        Guid inside=next.AddVariable(name,0);
        var enter=Node(GraphNodeTypes.TriggerEnter,40,y,"",trigger);
        var enterFlag=Node(GraphNodeTypes.SetInt,320,y,"",inside,1);
        var prompt=Node(GraphNodeTypes.Message,600,y,options.NearPrompt);
        var enterEnd=next.AddNode(GraphNodeTypes.End,880,y);
        next.Connect(enter,"out",enterFlag);next.Connect(enterFlag,"out",prompt);next.Connect(prompt,"out",enterEnd);
        var exit=Node(GraphNodeTypes.TriggerExit,40,y+220,"",trigger);
        var exitFlag=Node(GraphNodeTypes.SetInt,320,y+220,"",inside,0);
        var exitEnd=next.AddNode(GraphNodeTypes.End,600,y+220);
        next.Connect(exit,"out",exitFlag);next.Connect(exitFlag,"out",exitEnd);

        // Independent inputs converge and read the committed shared value anew; no local toggle state.
        y+=440;
        var near=Node(GraphNodeTypes.BranchIntEq,320,y,"",inside,1);
        if(options.Key is { } key)next.Connect(Node(GraphNodeTypes.KeyDown,40,y,key),"out",near);
        if(options.Button is Guid button)next.Connect(Node(GraphNodeTypes.UiClick,40,y+180,"",button),"out",near);
        var outside=Node(GraphNodeTypes.Message,600,y+180,EditorLocalization.Get("ScriptSwitchOutside"));
        var state=Session(GraphNodeTypes.BranchSessionInt,"eq",0,600,y);
        var turnOn=Session(GraphNodeTypes.CommandSessionInt,"set",1,880,y);
        var turnOff=Session(GraphNodeTypes.CommandSessionInt,"set",0,880,y+180);
        var on=Node(GraphNodeTypes.Message,1160,y,options.OnText);
        var off=Node(GraphNodeTypes.Message,1160,y+180,options.OffText);
        var done=next.AddNode(GraphNodeTypes.End,1440,y);
        next.Connect(near,"false",outside);next.Connect(near,"true",state);
        next.Connect(state,"true",turnOn);next.Connect(state,"false",turnOff);
        next.Connect(turnOn,"out",on);next.Connect(turnOff,"out",off);
        next.Connect(on,"out",done);next.Connect(off,"out",done);next.Connect(outside,"out",done);
        if(next.NotesEditable)next.SetNodeNote(state,EditorLocalization.Get("ScriptSwitchNote"));
        _=next.Compile();Change(next.Document);return enter;

        Guid Node(string type,double x,double py,string text,Guid? id=null,int value=0)
        {
            var node=next.AddNode(type,x,py);next.SetProperties(node,text,id,value);return node;
        }
        Guid Session(string type,string operation,int value,double x,double py)
        {
            var node=next.AddNode(type,x,py);next.SetProperties(node,options.StateKey,null,value,sessionOperation:operation);return node;
        }
    }
}
