using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Attach one existing-scene conversation with exact authored targets and persistent shared progress. One Undo.</summary>
    internal Guid AttachMultiStepDialogue(ForgeSceneManifest scene,MultiStepDialogueSettings options)
    {
        if(!options.IsValid)throw new InvalidOperationException(EditorLocalization.Get("ScriptMultiDialogueInvalid"));
        if(!options.SourcesAvailable(scene,Document)||!_triggers.Contains(options.TriggerId)||!_sceneEntities.Contains(options.TriggerId)||
            !_hudTexts.Contains(options.TextId)||!_hudElements.Contains(options.TextId)||
            new[]{options.FirstButton,options.SecondButton}.Any(id=>!_sceneButtons.Contains(id)||!_hudElements.Contains(id)))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptMultiDialogueUnavailable"));

        var next=CreateIsolatedDraft();
        var rows=options.Stages.OrderBy(stage=>stage.Id).ToArray();
        double y=Document.Nodes.Length==0?50:Math.Max(50,Document.Nodes.Max(node=>node.Position.Y)+360);
        // Reserve exact vertical room for the input dispatchers and the presentation dispatcher below them.
        double renderY=y+1440+rows.Length*240;
        double endY=renderY+(rows.Length+1)*240;
        if(endY>100000)throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string root=EditorLocalization.Get("ScriptInteractionNear")+" "+options.TriggerId.ToString("N"),name=root;
        for(int i=2;next.Document.Variables.Any(variable=>string.Equals(variable.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
        Guid inside=next.AddVariable(name,0);
        Guid done=next.AddNode(GraphNodeTypes.End,3800,endY);

        // Render starts with showing the caption. The selected stage never writes shared state; terminal
        // and unknown values hide both choice controls. Re-entry reads the current carried/saved value.
        Guid render=Hud(GraphNodeTypes.SetHudVisible,options.TextId,"",true,40,renderY);
        Guid previous=render;string port="out";
        for(int i=0;i<rows.Length;i++)
        {
            var stage=rows[i];double row=renderY+i*240;
            Guid condition=Session(GraphNodeTypes.BranchSessionInt,"eq",stage.Id,320,row);
            next.Connect(previous,port,condition);
            RenderStage(condition,"true",stage.Text,stage.Choices,row);
            previous=condition;port="false";
        }
        RenderStage(previous,port,EditorLocalization.Get("ScriptBranchUnknown"),[],renderY+rows.Length*240);

        // Outside is inert: both click and keyboard handlers check the same local proximity value.
        // No shared progress reset is performed by either entry or exit.
        Guid enter=Node(GraphNodeTypes.TriggerEnter,40,y,"",options.TriggerId);
        Chain(enter,Node(GraphNodeTypes.SetInt,320,y,"",inside,1),render);
        Guid exit=Node(GraphNodeTypes.TriggerExit,40,y+240,"",options.TriggerId);
        Chain(exit,Node(GraphNodeTypes.SetInt,320,y+240,"",inside,0),
            Hud(GraphNodeTypes.SetHudVisible,options.TextId,"",false,600,y+240),
            Hud(GraphNodeTypes.SetHudButtonEnabled,options.FirstButton,"",false,880,y+240),
            Hud(GraphNodeTypes.SetHudVisible,options.FirstButton,"",false,1160,y+240),
            Hud(GraphNodeTypes.SetHudButtonEnabled,options.SecondButton,"",false,1440,y+240),
            Hud(GraphNodeTypes.SetHudVisible,options.SecondButton,"",false,1720,y+240),done);

        AttachInput(0,options.FirstButton,options.FirstKey,40);
        AttachInput(1,options.SecondButton,options.SecondKey,2160);
        _=next.Compile();
        Change(next.Document);return enter;

        void AttachInput(int slot,Guid button,string? key,double x)
        {
            // Each slot has a single route through its own physical key and exact HUD click.
            // A slot absent from a row cannot execute a hidden/stale click or key event there.
            double row=y+720;
            Guid guard=Node(GraphNodeTypes.BranchIntEq,x+280,row,"",inside,1);
            next.Connect(Node(GraphNodeTypes.UiClick,x,row,"",button),"out",guard);
            if(key is not null)next.Connect(Node(GraphNodeTypes.KeyDown,x,row+240,key),"out",guard);
            next.Connect(guard,"false",done);
            Guid prior=guard;string output="true";
            foreach(var stage in rows.Where(stage=>stage.Choices.Length>slot))
            {
                row+=240;
                Guid condition=Session(GraphNodeTypes.BranchSessionInt,"eq",stage.Id,x+560,row);
                next.Connect(prior,output,condition);
                Guid set=Session(GraphNodeTypes.CommandSessionInt,"set",stage.Choices[slot].Destination,x+840,row);
                next.Connect(condition,"true",set);next.Connect(set,"out",render);
                prior=condition;output="false";
            }
            next.Connect(prior,output,done);
        }

        void RenderStage(Guid source,string output,string text,MultiStepDialogueChoice[] choices,double row)
        {
            double x=600;
            Guid caption=Hud(GraphNodeTypes.SetHudText,options.TextId,text,true,x,row);
            next.Connect(source,output,caption);Guid tail=caption;
            x+=280;
            for(int slot=0;slot<2;slot++)
            {
                Guid button=slot==0?options.FirstButton:options.SecondButton;
                bool available=choices.Length>slot;
                if(available)
                {
                    Guid label=Hud(GraphNodeTypes.SetHudButtonText,button,choices[slot].Text,true,x,row);
                    next.Connect(tail,"out",label);tail=label;x+=280;
                }
                Guid enabled=Hud(GraphNodeTypes.SetHudButtonEnabled,button,"",available,x,row);x+=280;
                Guid visible=Hud(GraphNodeTypes.SetHudVisible,button,"",available,x,row);x+=280;
                Chain(tail,enabled,visible);tail=visible;
            }
            next.Connect(tail,"out",done);
        }

        void Chain(params Guid[] nodes){for(int i=1;i<nodes.Length;i++)next.Connect(nodes[i-1],"out",nodes[i]);}
        Guid Node(string type,double x,double py,string text,Guid? reference=null,int value=0)
        {Guid id=next.AddNode(type,x,py);next.SetProperties(id,text,reference,value);return id;}
        Guid Session(string type,string operation,int value,double x,double py)
        {Guid id=next.AddNode(type,x,py);next.SetProperties(id,options.StateKey,null,value,sessionOperation:operation);return id;}
        Guid Hud(string type,Guid reference,string text,bool visible,double x,double py)
        {Guid id=next.AddNode(type,x,py);next.SetProperties(id,text,reference,0,visible:visible);return id;}
    }
}
