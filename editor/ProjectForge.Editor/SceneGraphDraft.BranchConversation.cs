using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Create one persistent, exclusive choice using ordinary trigger/input/session nodes. One Undo.</summary>
    internal Guid AttachBranchConversation(ForgeSceneManifest scene,ForgeSceneEntity entity,BranchConversationSettings options)
    {
        if(!options.SourcesAvailable(scene,entity,Document)||!_triggers.Contains(entity.Id)||!_sceneEntities.Contains(entity.Id)||
            new[]{options.FirstButton,options.SecondButton}.OfType<Guid>().Any(id=>!_sceneButtons.Contains(id)))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptBranchUnavailable"));
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        double y=Document.Nodes.Length==0?50:Document.Nodes.Max(n=>n.Position.Y)+360;
        if(y>98500)throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string root=EditorLocalization.Get("ScriptInteractionNear")+" "+entity.Id.ToString("N"),name=root;
        for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
        Guid inside=next.AddVariable(name,0);
        Guid enter=Node(GraphNodeTypes.TriggerEnter,40,y,"",entity.Id);
        Guid enterFlag=Node(GraphNodeTypes.SetInt,320,y,"",inside,1);
        next.Connect(enter,"out",enterFlag);
        Chain(Node(GraphNodeTypes.TriggerExit,40,y+200,"",entity.Id),Node(GraphNodeTypes.SetInt,320,y+200,"",inside,0),next.AddNode(GraphNodeTypes.End,600,y+200));
        // Converging inputs preserve exactly one committed choice. Repeated or contrary inputs
        // display the selected result rather than rewriting the decision. Unknown nonzero saves
        // remain intact, rather than silently normalizing potentially authored data.
        y+=440;
        Guid done=next.AddNode(GraphNodeTypes.End,2320,y+220);
        Guid first=Node(GraphNodeTypes.Message,2040,y,options.FirstText),second=Node(GraphNodeTypes.Message,2040,y+180,options.SecondText);
        Guid outside=Node(GraphNodeTypes.Message,2040,y+360,EditorLocalization.Get("ScriptStagesOutside"));
        Guid unknown=Node(GraphNodeTypes.Message,2040,y+540,EditorLocalization.Get("ScriptBranchUnknown"));
        Guid prompt=Node(GraphNodeTypes.Message,2040,y-440,options.Prompt);
        foreach(var message in new[]{first,second,outside,unknown,prompt})next.Connect(message,"out",done);
        Guid entryUnchosen=Session(GraphNodeTypes.BranchSessionInt,"eq",0,600,y-440);
        Guid entryFirst=Session(GraphNodeTypes.BranchSessionInt,"eq",1,880,y-440);
        Guid entrySecond=Session(GraphNodeTypes.BranchSessionInt,"eq",2,1160,y-440);
        next.Connect(enterFlag,"out",entryUnchosen);next.Connect(entryUnchosen,"true",prompt);
        next.Connect(entryUnchosen,"false",entryFirst);next.Connect(entryFirst,"true",first);
        next.Connect(entryFirst,"false",entrySecond);next.Connect(entrySecond,"true",second);next.Connect(entrySecond,"false",unknown);
        Choice(1,options.FirstKey,options.FirstButton,y,first);
        Choice(2,options.SecondKey,options.SecondButton,y+720,second);
        _=next.Compile();Change(next.Document);return enter;

        void Choice(int value,string? key,Guid? button,double row,Guid selected)
        {
            Guid near=Node(GraphNodeTypes.BranchIntEq,320,row,"",inside,1);
            if(key is not null)next.Connect(Node(GraphNodeTypes.KeyDown,40,row,key),"out",near);
            if(button is Guid id)next.Connect(Node(GraphNodeTypes.UiClick,40,row+180,"",id),"out",near);
            next.Connect(near,"false",outside);
            Guid unchosen=Session(GraphNodeTypes.BranchSessionInt,"eq",0,600,row);
            next.Connect(near,"true",unchosen);
            Guid write=Session(GraphNodeTypes.CommandSessionInt,"set",value,880,row);
            next.Connect(unchosen,"true",write);next.Connect(write,"out",selected);
            Guid wasFirst=Session(GraphNodeTypes.BranchSessionInt,"eq",1,880,row+220);
            Guid wasSecond=Session(GraphNodeTypes.BranchSessionInt,"eq",2,1160,row+420);
            next.Connect(unchosen,"false",wasFirst);next.Connect(wasFirst,"true",first);
            next.Connect(wasFirst,"false",wasSecond);next.Connect(wasSecond,"true",second);next.Connect(wasSecond,"false",unknown);
        }
        void Chain(params Guid[] nodes){for(int i=1;i<nodes.Length;i++)next.Connect(nodes[i-1],"out",nodes[i]);}
        Guid Node(string type,double x,double py,string text,Guid? id=null,int value=0)
        {var node=next.AddNode(type,x,py);next.SetProperties(node,text,id,value);return node;}
        Guid Session(string type,string operation,int value,double x,double py)
        {var node=next.AddNode(type,x,py);next.SetProperties(node,options.StateKey,null,value,sessionOperation:operation);return node;}
    }
}
