using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Translate a reusable conversation to ordinary game events. Publish only one compiled undo snapshot.</summary>
    internal Guid InsertDialogue(DialoguePlan plan)
    {
        plan.Check();
        var available=FreeInputKeys(null,GraphNodeTypes.KeyDown).ToHashSet();
        foreach(var key in plan.ReplyKeys.Take(plan.Pages.Max(p=>p.Answers.Count)).Select(c=>c.ToString()).Append(plan.Key))
            if(!available.Contains(key))throw new InvalidOperationException(EditorLocalization.Get("GraphKeyInvalid")+" · "+key);
        var next=new SceneGraphDraft(Document,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);

        double y=Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+320;
        if(y+plan.Pages.Count*3600>98000)throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var state=next.AddVariable("Dialogue_"+Guid.NewGuid().ToString("N")[..8],0);
        Guid Node(string type,int col,double row,string text="",Guid? id=null,int value=0,string? op=null)
        {
            var n=next.AddNode(type,40+col*290,row);
            next.SetProperties(n,text,id,value,sessionOperation:op);
            return n;
        }
        var end=next.AddNode(GraphNodeTypes.End,3800,y);
        var targets=new List<Guid>();
        for(int i=0;i<plan.Pages.Count;i++)
        {
            var p=plan.Pages[i];
            var set=Node(GraphNodeTypes.SetInt,10,y+320*i,"",state,i+1);
            targets.Add(set);
            var say=Node(GraphNodeTypes.Message,11,y+320*i,p.Caption(plan.ReplyKeys));
            next.Connect(set,"out",say);next.Connect(say,"out",end);
        }
        var entry=Node(GraphNodeTypes.KeyDown,0,y,plan.Key);
        if(plan.Condition.Length>0)
        {
            var gate=Node(GraphNodeTypes.BranchSessionInt,1,y,plan.Condition,null,plan.Required,plan.Comparison);
            next.Connect(entry,"out",gate);next.Connect(gate,"true",targets[0]);next.Connect(gate,"false",end);
        }
        else next.Connect(entry,"out",targets[0]);
        y+=340;
        int count=plan.Pages.Max(p=>p.Answers.Count);
        for(int j=0;j<count;j++)
        {
            var previous=Node(GraphNodeTypes.KeyDown,0,y,plan.ReplyKeys[j].ToString());
            string port="out";
            for(int i=0;i<plan.Pages.Count;i++)
            {
                if(plan.Pages[i].Answers.Count<=j)continue;
                var answer=plan.Pages[i].Answers[j];
                var test=Node(GraphNodeTypes.BranchIntEq,1,y,"",state,i+1);
                next.Connect(previous,port,test);
                previous=test;port="false";
                Guid tail=test;string output="true";int column=2;
                if(answer.Requirement is {} requirement)
                {
                    var gate=Node(GraphNodeTypes.BranchSessionInt,column++,y,requirement.Key,null,requirement.Value,requirement.Operation);
                    var denied=Node(GraphNodeTypes.Message,column++,y,DialogueGateText.Failure(plan.Pages[i].Caption(plan.ReplyKeys),requirement.Caption));
                    next.Connect(tail,output,gate);next.Connect(gate,"false",denied);next.Connect(denied,"out",end);
                    tail=gate;output="true";
                }
                foreach(var effect in answer.Actions)
                {
                    var action=Node(GraphNodeTypes.CommandSessionInt,column++,y,effect.Key,null,effect.Amount,effect.Operation);
                    next.Connect(tail,output,action);tail=action;output="out";
                }
                if(answer.Next==0)
                {
                    var reset=Node(GraphNodeTypes.SetInt,column++,y,"",state,0);
                    next.Connect(tail,output,reset);
                    var clear=next.AddNode(GraphNodeTypes.ClearMessage,40+column*290,y);
                    next.Connect(reset,"out",clear);next.Connect(clear,"out",end);
                }
                else next.Connect(tail,output,targets[answer.Next-1]);
                y+=360;
            }
            next.Connect(previous,port,end);
        }
        _=next.Compile();Change(next.Document);return entry;
    }
}
