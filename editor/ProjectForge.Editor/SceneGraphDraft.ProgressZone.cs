using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Generate a bounded periodic progress zone, publishing one fully compiled graph edit.</summary>
    internal Guid AttachProgressZone(ForgeSceneManifest scene,ForgeSceneEntity entity,ProgressZoneSettings options)
    {
        Guid trigger=entity.Id;
        if(!options.IsValid)throw new InvalidOperationException(EditorLocalization.Get("ScriptProgressInvalid"));
        if(!options.CanAttach(scene,entity,Document)||!_triggers.Contains(trigger)||!_sceneEntities.Contains(trigger))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptQuestUnavailable"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+360;
        if(y>99000||Document.Connections.Length+24>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string label=EditorLocalization.Get("ScriptInteractionNear")+" "+trigger.ToString("N"),name=label;
        for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=label+" "+i;
        Guid inside=next.AddVariable(name,0);
        var enter=Node(GraphNodeTypes.TriggerEnter,40,y,"",trigger);
        var enterFlag=Node(GraphNodeTypes.SetInt,320,y,"",inside,1);
        var already=Session(GraphNodeTypes.BranchSessionInt,"ge",options.Target,600,y);
        var prompt=Node(GraphNodeTypes.Message,880,y+160,options.EnterText);
        var ready=Node(GraphNodeTypes.Message,880,y,options.CompleteText);
        var enterEnd=next.AddNode(GraphNodeTypes.End,1160,y);
        next.Connect(enter,"out",enterFlag);next.Connect(enterFlag,"out",already);
        next.Connect(already,"true",ready);next.Connect(already,"false",prompt);
        next.Connect(ready,"out",enterEnd);next.Connect(prompt,"out",enterEnd);
        var exit=Node(GraphNodeTypes.TriggerExit,40,y+320,"",trigger);
        var exitFlag=Node(GraphNodeTypes.SetInt,320,y+320,"",inside,0);
        var exitEnd=next.AddNode(GraphNodeTypes.End,600,y+320);
        next.Connect(exit,"out",exitFlag);next.Connect(exitFlag,"out",exitEnd);

        // Timers are global fixed ticks in this world; only a due tick while inside may add progress.
        // Check the cap before writing. If the remaining amount is smaller than the gain, set the
        // exact cap instead of adding, avoiding both overshoot and Int32 overflow.
        y+=640;
        var timer=next.AddNode(GraphNodeTypes.Timer,40,y);next.SetProperties(timer,"",null,options.IntervalTicks,repeat:true);
        var near=Node(GraphNodeTypes.BranchIntEq,320,y,"",inside,1);
        var full=Session(GraphNodeTypes.BranchSessionInt,"ge",options.Target,600,y);
        var safe=Session(GraphNodeTypes.BranchSessionInt,"le",options.Target-options.Gain,880,y);
        var add=Session(GraphNodeTypes.CommandSessionInt,"add",options.Gain,1160,y);
        var cap=Session(GraphNodeTypes.CommandSessionInt,"set",options.Target,1160,y+200);
        var completed=Session(GraphNodeTypes.BranchSessionInt,"ge",options.Target,1440,y);
        var complete=Node(GraphNodeTypes.Message,1720,y,options.CompleteText);
        var done=next.AddNode(GraphNodeTypes.End,2000,y);
        next.Connect(timer,"out",near);next.Connect(near,"false",done);next.Connect(near,"true",full);
        next.Connect(full,"true",done);next.Connect(full,"false",safe);
        next.Connect(safe,"true",add);next.Connect(safe,"false",cap);
        next.Connect(add,"out",completed);next.Connect(cap,"out",completed);
        next.Connect(completed,"true",complete);next.Connect(completed,"false",done);next.Connect(complete,"out",done);
        if(next.NotesEditable)
        {
            next.SetNodeNote(timer,EditorLocalization.Get("ScriptProgressTimerNote"));
            next.SetNodeNote(safe,EditorLocalization.Get("ScriptProgressCapNote"));
        }
        _=next.Compile();Change(next.Document);return enter;

        Guid Node(string type,double x,double py,string text,Guid? id=null,int value=0)
        {
            var node=next.AddNode(type,x,py);next.SetProperties(node,text,id,value);return node;
        }
        Guid Session(string type,string operation,int value,double x,double py)
        {
            var node=next.AddNode(type,x,py);next.SetProperties(node,options.CounterKey,null,value,sessionOperation:operation);return node;
        }
    }
}
