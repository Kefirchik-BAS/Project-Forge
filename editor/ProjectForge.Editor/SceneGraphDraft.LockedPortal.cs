using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Insert an explicit proximity-gated, read-only portal into a private draft as one undoable edit.</summary>
    internal Guid AttachLockedPortal(ForgeSceneManifest scene,ForgeSceneEntity entity,LockedPortalSettings options)
    {
        Guid trigger=entity.Id;
        if(!options.SourcesAvailable(scene,entity,Document,_sceneTargets)||!_triggers.Contains(trigger)||!_sceneEntities.Contains(trigger)||
            options.Button is Guid buttonId&&!_sceneButtons.Contains(buttonId))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptLockedPortalInvalid"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(node=>node.Position.Y)+360;
        if(y>98800||Document.Connections.Length+20>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var inside=Local("ScriptInteractionNear");var amount=Local("ScriptObjectiveSnapshot");
        var enter=Node(GraphNodeTypes.TriggerEnter,40,y,id:trigger);
        var enterFlag=Node(GraphNodeTypes.SetInt,320,y,id:inside,value:1);
        var prompt=Node(GraphNodeTypes.Message,600,y,text:options.NearPrompt);
        var enterEnd=Node(GraphNodeTypes.End,920,y);
        next.Connect(enter,"out",enterFlag);next.Connect(enterFlag,"out",prompt);next.Connect(prompt,"out",enterEnd);
        var exit=Node(GraphNodeTypes.TriggerExit,40,y+220,id:trigger);
        var exitFlag=Node(GraphNodeTypes.SetInt,320,y+220,id:inside);
        var exitEnd=Node(GraphNodeTypes.End,600,y+220);
        next.Connect(exit,"out",exitFlag);next.Connect(exitFlag,"out",exitEnd);
        y+=480;
        var near=Node(GraphNodeTypes.BranchIntEq,320,y,id:inside,value:1);
        if(options.Key is { } key)next.Connect(Node(GraphNodeTypes.KeyDown,40,y,text:key),"out",near);
        if(options.Button is Guid button)next.Connect(Node(GraphNodeTypes.UiClick,40,y+200,id:button),"out",near);
        var outside=Node(GraphNodeTypes.Message,600,y+220,text:EditorLocalization.Get("ScriptLockedPortalOutside"));
        var enough=next.AddNode(GraphNodeTypes.BranchSessionInt,600,y);
        next.SetProperties(enough,options.CounterKey,null,options.Required,sessionOperation:"ge");
        next.Connect(near,"false",outside);next.Connect(near,"true",enough);
        var read=Node(GraphNodeTypes.LoadSessionInt,920,y+220,text:options.CounterKey,id:amount);
        var missing=Node(GraphNodeTypes.MessageInt,1240,y+220,text:options.Gate.FailurePrefix,id:amount);
        var transition=Node(GraphNodeTypes.ChangeScene,920,y,id:options.Destination);
        var end=Node(GraphNodeTypes.End,1560,y);
        next.Connect(enough,"false",read);next.Connect(read,"out",missing);next.Connect(enough,"true",transition);
        next.Connect(outside,"out",end);next.Connect(missing,"out",end);next.Connect(transition,"out",end);
        if(next.NotesEditable)next.SetNodeNote(enough,EditorLocalization.Get("ScriptLockedPortalNote"));
        _=next.Compile();Change(next.Document);return enter;

        Guid Local(string label)
        {
            string root=EditorLocalization.Get(label)+" "+trigger.ToString("N"),name=root;
            for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            return next.AddVariable(name,0);
        }
        Guid Node(string type,double x,double py,string text="",Guid? id=null,int value=0)
        {
            Guid node=next.AddNode(type,x,py);
            if(type!=GraphNodeTypes.End)next.SetProperties(node,text,id,value);
            return node;
        }
    }
}
