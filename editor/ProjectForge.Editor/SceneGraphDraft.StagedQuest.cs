using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Compile a complete sequential quest in an isolated draft. Each interaction can complete only one stage.</summary>
    internal Guid AttachStagedQuest(ForgeSceneManifest scene,StagedQuestSettings options)
    {
        if(!options.SourcesAvailable(scene,Document,_sceneTargets)||!_triggers.Contains(options.TriggerId)||
            !_sceneEntities.Contains(options.TriggerId)||options.Button is Guid button&&!_sceneButtons.Contains(button))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptStagedQuestUnavailable"));
        var next=CreateIsolatedDraft();double y=Document.Nodes.Length==0?50:Math.Max(50,Document.Nodes.Max(n=>n.Position.Y)+360);
        double inputY=y+(options.Steps.Length+2)*220,endY=inputY+(options.Steps.Length+1)*480;
        if(endY>100000)throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string root=EditorLocalization.Get("ScriptInteractionNear")+" "+options.TriggerId.ToString("N"),name=root;
        for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
        Guid inside=next.AddVariable(name,0);
        string amountName=EditorLocalization.Get("ScriptObjectiveSnapshot")+" "+options.TriggerId.ToString("N"),snapshot=amountName;
        for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,snapshot,StringComparison.OrdinalIgnoreCase));i++)snapshot=amountName+" "+i;
        Guid amount=next.AddVariable(snapshot,0);
        Guid done=next.AddNode(GraphNodeTypes.End,3800,endY);

        // Entry renders the carried stage without resetting it. Unknown state never becomes a valid stage.
        Guid enter=Node(GraphNodeTypes.TriggerEnter,40,y,"",options.TriggerId);
        Guid prior=Node(GraphNodeTypes.SetInt,320,y,"",inside,1);next.Connect(enter,"out",prior);
        string port="out";
        for(int i=0;i<options.Steps.Length;i++)
        {
            double row=y+i*220;
            Guid check=Session(GraphNodeTypes.BranchSessionInt,options.StateKey,"eq",i,600,row);
            next.Connect(prior,port,check);next.Connect(check,"true",Notice(options.Prompt(i),880,row));
            prior=check;port="false";
        }
        FinishDispatch(prior,port,600,y+options.Steps.Length*220);
        Guid exit=Node(GraphNodeTypes.TriggerExit,40,y+(options.Steps.Length+1)*220,"",options.TriggerId);
        Chain(exit,Node(GraphNodeTypes.SetInt,320,y+(options.Steps.Length+1)*220,"",inside,0),done);

        Guid input=options.Key is { } key?Node(GraphNodeTypes.KeyDown,40,inputY,key):Node(GraphNodeTypes.UiClick,40,inputY,"",options.Button);
        Guid guard=Node(GraphNodeTypes.BranchIntEq,320,inputY,"",inside,1);
        Chain(input,guard);next.Connect(guard,"false",Notice(EditorLocalization.Get("ScriptQuestOutside"),600,inputY-120));
        prior=guard;port="true";
        for(int i=0;i<options.Steps.Length;i++)
        {
            var step=options.Steps[i];double row=inputY+i*480;
            Guid match=Session(GraphNodeTypes.BranchSessionInt,options.StateKey,"eq",i,600,row);
            next.Connect(prior,port,match);prior=match;port="false";
            Guid enough=Session(GraphNodeTypes.BranchSessionInt,step.StockKey,"ge",step.Required,880,row);
            next.Connect(match,"true",enough);
            Guid read=Node(GraphNodeTypes.LoadSessionInt,1160,row+180,step.StockKey,amount);
            Guid missing=Node(GraphNodeTypes.MessageInt,1440,row+180,options.Missing(i),amount);
            next.Connect(enough,"false",read);Chain(read,missing,done);
            Guid spend=Session(GraphNodeTypes.CommandSessionInt,step.StockKey,"subtract",step.Required,1720,row);
            Guid tail=spend;
            if(step.RewardKey is string reward)
            {
                Guid capacity=Session(GraphNodeTypes.BranchSessionInt,reward,"le",int.MaxValue-step.RewardAmount,1160,row);
                next.Connect(enough,"true",capacity);next.Connect(capacity,"false",Notice(EditorLocalization.Get("ScriptQuestRewardFull"),1440,row-140));
                next.Connect(capacity,"true",spend);
                Guid award=Session(GraphNodeTypes.CommandSessionInt,reward,"add",step.RewardAmount,2000,row);
                Chain(spend,award);tail=award;
            }
            else next.Connect(enough,"true",spend);
            // Stock, reward and progress share one transaction; failure never leaves a half-completed stage.
            Guid mark=Session(GraphNodeTypes.CommandSessionInt,options.StateKey,"set",i+1,2280,row);Chain(tail,mark);
            bool last=i+1==options.Steps.Length;
            Guid success=Node(GraphNodeTypes.Message,2560,row,last?options.CompletionText:options.Prompt(i+1));
            Chain(mark,success);
            if(last&&options.Action!=QuestTurnInAction.Stay)
            {
                Guid terminal=Node(options.Action==QuestTurnInAction.Win?GraphNodeTypes.Win:GraphNodeTypes.ChangeScene,2840,row,"",options.Destination);
                Chain(success,terminal,done);
            }
            else Chain(success,done);
            if(next.NotesEditable)next.SetNodeNote(mark,EditorLocalization.Get("ScriptStagedQuestAtomic"));
        }
        FinishDispatch(prior,port,600,inputY+options.Steps.Length*480);
        _=next.Compile();Change(next.Document);return enter;

        void FinishDispatch(Guid source,string output,double x,double row)
        {
            Guid complete=Session(GraphNodeTypes.BranchSessionInt,options.StateKey,"eq",options.Steps.Length,x,row);
            next.Connect(source,output,complete);
            next.Connect(complete,"true",Notice(options.CompletionText,x+280,row));
            next.Connect(complete,"false",Notice(EditorLocalization.Get("ScriptStagedQuestUnknown"),x+280,row+180));
        }
        Guid Notice(string text,double x,double py){Guid id=Node(GraphNodeTypes.Message,x,py,text);Chain(id,done);return id;}
        void Chain(params Guid[] nodes){for(int i=1;i<nodes.Length;i++)next.Connect(nodes[i-1],"out",nodes[i]);}
        Guid Node(string type,double x,double py,string text,Guid? id=null,int value=0)
        {Guid n=next.AddNode(type,x,py);next.SetProperties(n,text,id,value);return n;}
        Guid Session(string type,string key,string operation,int value,double x,double py)
        {Guid n=next.AddNode(type,x,py);next.SetProperties(n,key,null,value,sessionOperation:operation);return n;}
    }
}
