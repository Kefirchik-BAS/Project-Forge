using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Compile the existing portable dialogue plan to ordinary object trigger and HUD events, one Undo.</summary>
    internal Guid InsertObjectDialogue(ObjectDialoguePlan plan)
    {
        var dialogue=plan.Dialogue;dialogue.Check();
        if(!_triggers.Contains(plan.Owner)||!_sceneEntities.Contains(plan.Owner)||!_hudTexts.Contains(plan.Caption)||
            !plan.Elements.All(_hudElements.Contains)||!plan.Buttons.All(_sceneButtons.Contains)||
            plan.Replies.Length!=dialogue.Pages.Max(p=>p.Answers.Count)||plan.Elements.Distinct().Count()!=plan.Elements.Length||
            plan.ClickToStart!=plan.Prompt.HasValue||Document.Nodes.Any(n=>(n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit)&&ReadId(n,"entity_id")==plan.Owner))
            throw ObjectDialogueAuthoring.Unavailable();
        var next=CreateIsolatedDraft();double row=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+320);
        Guid Local(string prefix){string name=prefix+" "+plan.Owner.ToString("N")[..8];for(int i=2;next.Document.Variables.Any(v=>v.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=prefix+" "+plan.Owner.ToString("N")[..8]+" "+i;return next.AddVariable(name,0);}
        var near=Local("Dialogue near");var stage=Local("Dialogue page");var events=new List<Guid>();
        Guid Node(string type,int col,string text="",Guid? reference=null,int value=0,bool visible=true,string? operation=null)
        {if(row>99500)throw ObjectDialogueAuthoring.Unavailable();var id=next.AddNode(type,40+col*290,row);next.SetProperties(id,text,reference,value,visible:visible,sessionOperation:operation);return id;}
        Guid Show(Guid id,bool visible,int col)=>Node(GraphNodeTypes.SetHudVisible,col,reference:id,visible:visible);
        Guid Set(Guid id,int value,int col)=>Node(GraphNodeTypes.SetInt,col,reference:id,value:value);
        Guid Is(Guid id,int value,int col)=>Node(GraphNodeTypes.BranchIntEq,col,reference:id,value:value);
        Guid Event(string type,Guid id,int col=0){var n=Node(type,col,reference:id);events.Add(n);return n;}
        void Connect(Guid from,string port,Guid to)=>next.Connect(from,port,to);
        void Chain(params Guid[] ids){for(int i=1;i<ids.Length;i++)Connect(ids[i-1],"out",ids[i]);}
        Guid end=Node(GraphNodeTypes.End,20);row+=260;
        Guid HideAll(bool includePrompt){var reset=Set(stage,0,0);var tail=reset;int col=1;
            foreach(var id in plan.Replies.Prepend(plan.Caption)){var hide=Show(id,false,col++);Chain(tail,hide);tail=hide;}
            if(includePrompt&&plan.Prompt is Guid p){var hide=Show(p,false,col);Chain(tail,hide);tail=hide;}
            Chain(tail,end);row+=260;return reset;}
        Guid close=end;bool hasEnding=dialogue.Pages.SelectMany(p=>p.Answers).Any(a=>a.Next==0);if(hasEnding&&plan.Prompt is Guid prompt){ // On ordinary ending, offer another interaction while still nearby.
            Guid reset=Set(stage,0,0);var tail=reset;int col=1;foreach(var id in plan.Replies.Prepend(plan.Caption)){var h=Show(id,false,col++);Chain(tail,h);tail=h;}Chain(tail,Show(prompt,true,col),end);close=reset;row+=260;
        }else if(hasEnding)close=HideAll(false);
        Guid exit=Event(GraphNodeTypes.TriggerExit,plan.Owner);var outside=Set(near,0,1);Chain(exit,outside);row+=260;Chain(outside,HideAll(true));
        var targets=new List<Guid>();
        for(int i=0;i<dialogue.Pages.Count;i++)
        {
            var page=dialogue.Pages[i];var target=Set(stage,i+1,0);targets.Add(target);Guid tail=target;int col=1;
            if(plan.Prompt is Guid p){var hide=Show(p,false,col++);Chain(tail,hide);tail=hide;}
            string text=DialogueGateText.ObjectCaption(page);
            var label=Node(GraphNodeTypes.SetHudText,col++,text,plan.Caption);Chain(tail,label);var display=Show(plan.Caption,true,col++);Chain(label,display);tail=display;
            for(int j=0;j<plan.Replies.Length;j++)
            {
                bool enabled=j<page.Answers.Count;if(enabled){var button=Node(GraphNodeTypes.SetHudButtonText,col++,DialogueGateText.Label(page.Answers[j]),plan.Replies[j]);Chain(tail,button);tail=button;}
                var visibility=Show(plan.Replies[j],enabled,col++);Chain(tail,visibility);tail=visibility;
            }
            Chain(tail,end);row+=280;
        }
        Guid enter=Event(GraphNodeTypes.TriggerEnter,plan.Owner);Guid inside=Set(near,1,1);Chain(enter,inside);
        Guid start=inside;string startPort="out";
        if(plan.Prompt is Guid startButton)
        {
            Chain(inside,Show(startButton,true,2),end);row+=260;
            Guid click=Event(GraphNodeTypes.UiClick,startButton);var inZone=Is(near,1,1);var idle=Is(stage,0,2);Chain(click,inZone);Connect(inZone,"false",end);Connect(inZone,"true",idle);Connect(idle,"false",end);start=idle;startPort="true";
        }
        if(dialogue.Condition.Length!=0){var gate=Node(GraphNodeTypes.BranchSessionInt,3,dialogue.Condition,value:dialogue.Required,operation:dialogue.Comparison);Connect(start,startPort,gate);Connect(gate,"false",end);start=gate;startPort="true";}
        Connect(start,startPort,targets[0]);row+=260;
        for(int slot=0;slot<plan.Replies.Length;slot++)
        {
            Guid click=Event(GraphNodeTypes.UiClick,plan.Replies[slot]);var inZone=Is(near,1,1);Chain(click,inZone);Connect(inZone,"false",end);Guid previous=inZone;string port="true";
            for(int i=0;i<dialogue.Pages.Count;i++)
            {
                if(dialogue.Pages[i].Answers.Count<=slot)continue;
                var answer=dialogue.Pages[i].Answers[slot];Guid test=Is(stage,i+1,2);Connect(previous,port,test);previous=test;port="false";Guid tail=test;string output="true";int col=3;
                if(answer.Requirement is {} requirement)
                {
                    var gate=Node(GraphNodeTypes.BranchSessionInt,col++,requirement.Key,value:requirement.Value,operation:requirement.Operation);
                    Connect(tail,output,gate);
                    var denied=Node(GraphNodeTypes.SetHudText,col++,DialogueGateText.Failure(DialogueGateText.ObjectCaption(dialogue.Pages[i]),requirement.Caption),plan.Caption);
                    Connect(gate,"false",denied);Connect(denied,"out",end);
                    tail=gate;output="true";
                }
                foreach(var effect in answer.Actions){var command=Node(GraphNodeTypes.CommandSessionInt,col++,effect.Key,value:effect.Amount,operation:effect.Operation);Connect(tail,output,command);tail=command;output="out";}
                Connect(tail,output,answer.Next==0?close:targets[answer.Next-1]);row+=260;
            }
            Connect(previous,port,end);
        }
        var owned=WithObjectRuleOwners(next.Document,events.Select(id=>new KeyValuePair<Guid,Guid>(id,plan.Owner)));
        var final=CreateIsolatedDraft(owned);_=final.Compile();Change(owned);return enter;
    }
}
