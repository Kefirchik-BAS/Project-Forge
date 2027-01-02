using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Create an explicit 2–4-line conversation from existing graph nodes, committing exactly one undoable edit.</summary>
    internal Guid AttachStagedConversation(ForgeSceneManifest scene,ForgeSceneEntity entity,StagedConversationSettings options)
    {
        Guid trigger=entity.Id;
        if(!options.IsValid)throw new InvalidOperationException(EditorLocalization.Get("ScriptStagesInvalid"));
        if(!options.SourcesAvailable(scene,entity,Document)||!_triggers.Contains(trigger)||!_sceneEntities.Contains(trigger)||
            options.Button is Guid buttonId&&!_sceneButtons.Contains(buttonId))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptStagesUnavailable"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+360;
        if(y>98500||Document.Connections.Length+36>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string root=EditorLocalization.Get("ScriptInteractionNear")+" "+trigger.ToString("N"),name=root;
        for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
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

        // Both explicit inputs converge on a single decision. Descending comparisons select
        // exactly one stage from committed shared progress; no write on completion or outside.
        y+=440;
        var near=Node(GraphNodeTypes.BranchIntEq,320,y,"",inside,1);
        if(options.Key is { } key)next.Connect(Node(GraphNodeTypes.KeyDown,40,y,key),"out",near);
        if(options.Button is Guid button)next.Connect(Node(GraphNodeTypes.UiClick,40,y+180,"",button),"out",near);
        var outside=Node(GraphNodeTypes.Message,600,y+180,EditorLocalization.Get("ScriptStagesOutside"));
        var done=next.AddNode(GraphNodeTypes.End,2600,y+260);
        next.Connect(near,"false",outside);next.Connect(outside,"out",done);

        Guid previous=near;string port="true";
        for(int completed=options.Lines.Length;completed>=1;completed--)
        {
            double x=600+(options.Lines.Length-completed)*280;
            double row=y+240+(options.Lines.Length-completed)*180;
            Guid condition=Session(GraphNodeTypes.BranchSessionInt,"ge",completed,x,y);
            next.Connect(previous,port,condition);
            if(completed==options.Lines.Length)
            {
                var revisit=Node(GraphNodeTypes.Message,x+280,row,options.RevisitText);
                next.Connect(condition,"true",revisit);next.Connect(revisit,"out",done);
                if(next.NotesEditable)next.SetNodeNote(condition,EditorLocalization.Get("ScriptStagesCompleteNote"));
            }
            else Stage(condition,"true",completed+1,x+280,row);
            previous=condition;port="false";
        }
        // Zero or a carried negative value takes the first line and normalizes to one.
        Stage(previous,port,1,600+options.Lines.Length*280,y+240+options.Lines.Length*180);
        _=next.Compile();Change(next.Document);return enter;

        void Stage(Guid source,string output,int number,double x,double row)
        {
            var set=Session(GraphNodeTypes.CommandSessionInt,"set",number,x,row);
            var message=Node(GraphNodeTypes.Message,x+280,row,options.Lines[number-1]);
            next.Connect(source,output,set);next.Connect(set,"out",message);next.Connect(message,"out",done);
        }
        Guid Node(string type,double x,double py,string text,Guid? id=null,int value=0)
        {
            var node=next.AddNode(type,x,py);next.SetProperties(node,text,id,value);return node;
        }
        Guid Session(string type,string operation,int value,double x,double py)
        {
            var node=next.AddNode(type,x,py);next.SetProperties(node,options.ProgressKey,null,value,sessionOperation:operation);return node;
        }
    }
}
