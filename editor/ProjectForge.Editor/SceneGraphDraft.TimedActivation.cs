using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Generate a one-undo timed activation from existing proximity, input, local and shared graph nodes.</summary>
    internal Guid AttachTimedActivation(ForgeSceneManifest scene,ForgeSceneEntity entity,TimedActivationSettings options)
    {
        Guid trigger=entity.Id;
        if(!options.IsValid)throw new InvalidOperationException(EditorLocalization.Get("ScriptTimedInvalid"));
        if(!options.SourcesAvailable(scene,entity,Document)||!_triggers.Contains(trigger)||!_sceneEntities.Contains(trigger)||
            options.Button is Guid buttonId&&!_sceneButtons.Contains(buttonId))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptTimedUnavailable"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+360;
        if(y>98500||Document.Connections.Length+36>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        Guid Variable(string label)
        {
            string root=EditorLocalization.Get(label)+" "+trigger.ToString("N"),name=root;
            for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            return next.AddVariable(name,0);
        }
        Guid inside=Variable("ScriptInteractionNear"),phase=Variable("ScriptTimedPhase");
        var enter=Node(GraphNodeTypes.TriggerEnter,40,y,"",trigger);
        var enterFlag=Node(GraphNodeTypes.SetInt,320,y,"",inside,1);
        var prompt=Node(GraphNodeTypes.Message,600,y,options.NearPrompt);
        var enterEnd=next.AddNode(GraphNodeTypes.End,880,y);
        next.Connect(enter,"out",enterFlag);next.Connect(enterFlag,"out",prompt);next.Connect(prompt,"out",enterEnd);
        var exit=Node(GraphNodeTypes.TriggerExit,40,y+220,"",trigger);
        var exitFlag=Node(GraphNodeTypes.SetInt,320,y+220,"",inside,0);
        var exitEnd=next.AddNode(GraphNodeTypes.End,600,y+220);
        next.Connect(exit,"out",exitFlag);next.Connect(exitFlag,"out",exitEnd);

        // Only a new in-zone input starts an inactive countdown. Neither holding, clicking
        // again while active nor leaving the zone renews its remaining seconds.
        y+=440;
        var near=Node(GraphNodeTypes.BranchIntEq,320,y,"",inside,1);
        if(options.Key is { } key)next.Connect(Node(GraphNodeTypes.KeyDown,40,y,key),"out",near);
        if(options.Button is Guid button)next.Connect(Node(GraphNodeTypes.UiClick,40,y+180,"",button),"out",near);
        var outside=Node(GraphNodeTypes.Message,600,y+180,EditorLocalization.Get("ScriptTimedOutside"));
        var active=Session(GraphNodeTypes.BranchSessionInt,"ge",1,600,y);
        var running=Node(GraphNodeTypes.Message,880,y+180,EditorLocalization.Get("ScriptTimedAlready"));
        var start=Session(GraphNodeTypes.CommandSessionInt,"set",options.Seconds,880,y);
        var reset=Node(GraphNodeTypes.SetInt,1160,y,"",phase,0);
        var started=Node(GraphNodeTypes.Message,1440,y,options.StartText);
        var done=next.AddNode(GraphNodeTypes.End,1720,y);
        next.Connect(near,"false",outside);next.Connect(near,"true",active);
        next.Connect(active,"true",running);next.Connect(active,"false",start);
        next.Connect(start,"out",reset);next.Connect(reset,"out",started);
        next.Connect(started,"out",done);next.Connect(running,"out",done);next.Connect(outside,"out",done);

        // The global fixed tick checks an active countdown. A bounded local phase counts 60
        // due ticks per second; persisted shared seconds survive scene entry/checkpoint restore,
        // but the fractional second intentionally restarts. Never subtract from zero/negative.
        y+=440;
        var timer=next.AddNode(GraphNodeTypes.Timer,40,y);next.SetProperties(timer,"",null,1,repeat:true);
        var ticking=Session(GraphNodeTypes.BranchSessionInt,"ge",1,320,y);
        var increment=Node(GraphNodeTypes.AddInt,600,y,"",phase,1);
        var second=Node(GraphNodeTypes.BranchIntGe,880,y,"",phase,60);
        var resetPhase=Node(GraphNodeTypes.SetInt,1160,y,"",phase,0);
        var decrement=Session(GraphNodeTypes.CommandSessionInt,"subtract",1,1440,y);
        var remains=Session(GraphNodeTypes.BranchSessionInt,"ge",1,1720,y);
        var expired=Node(GraphNodeTypes.Message,2000,y,options.EndText);
        var wait=next.AddNode(GraphNodeTypes.End,2280,y);
        next.Connect(timer,"out",ticking);next.Connect(ticking,"true",increment);next.Connect(ticking,"false",wait);
        next.Connect(increment,"out",second);next.Connect(second,"true",resetPhase);next.Connect(second,"false",wait);
        next.Connect(resetPhase,"out",decrement);next.Connect(decrement,"out",remains);
        next.Connect(remains,"true",wait);next.Connect(remains,"false",expired);next.Connect(expired,"out",wait);
        if(next.NotesEditable)
        {
            next.SetNodeNote(active,EditorLocalization.Get("ScriptTimedActivationNote"));
            next.SetNodeNote(timer,EditorLocalization.Get("ScriptTimedTickNote"));
        }
        _=next.Compile();Change(next.Document);return enter;

        Guid Node(string type,double x,double py,string text,Guid? id=null,int value=0)
        {
            var node=next.AddNode(type,x,py);next.SetProperties(node,text,id,value);return node;
        }
        Guid Session(string type,string operation,int value,double x,double py)
        {
            var node=next.AddNode(type,x,py);next.SetProperties(node,options.RemainingKey,null,value,sessionOperation:operation);return node;
        }
    }
}
