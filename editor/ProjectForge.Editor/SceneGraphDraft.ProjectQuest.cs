using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Build a persistent sequence from real shared values and future trigger entries.
    /// No item consumption, and the final award and done marker commit as one graph transaction.</summary>
    internal Guid InsertProjectQuest(ProjectQuestPlan plan)
    {
        var settings=plan.Settings;
        if(!settings.IsValid||!ConsumableRecipeSettings.HasPlayer(plan.Scene)||!settings.TriggersAvailable(plan.Scene,Document)||!settings.DestructionGoalsAvailable(plan.Scene)||
            ProjectQuestSettings.ConflictingGraph(Document,settings.StateKey)||settings.RequiresAcceptance&&ProjectQuestSettings.ConflictingGraph(Document,settings.AcceptedKey)||
            settings.ExperienceKey is not null&&ProgressionAuthoring.ExperienceKey(plan.Scene,Document)!=settings.ExperienceKey||
            plan.Elements.Distinct().Count()!=plan.Elements.Length||!plan.Elements.All(_hudElements.Contains)||
            !_hudTexts.Contains(plan.Caption)||!_hudTexts.Contains(plan.Progress)||!_sceneButtons.Contains(plan.Claim)||
            !settings.Goals.Select(g=>g.TriggerId).OfType<Guid>().All(_triggers.Contains)||
            Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(n,"button_id")==plan.Claim))
            throw ProjectQuestAuthoring.Unavailable();
        var hud=SceneHud.Read(plan.Scene);string screen=ProjectQuestAuthoring.Screen(settings.StateKey);
        if(!new[]{plan.Caption,plan.Progress}.All(id=>hud.Texts.Any(t=>t.Id==id&&t.Screen==screen&&t.Binding is null&&t.HiddenAtStart==settings.RequiresAcceptance))||
            !hud.Buttons.Any(b=>b.Id==plan.Claim&&b.Screen==screen&&b.HiddenAtStart))throw ProjectQuestAuthoring.Unavailable();
        var next=CreateIsolatedDraft();double row=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+360);
        string L(string ru,string en)=>ProjectQuestAuthoring.L(ru,en);
        Guid Node(string type,int col,string text="",Guid? id=null,int value=0,bool visible=true,string? operation=null)
        {
            if(row>99500)throw ProjectQuestAuthoring.Unavailable();
            Guid n=next.AddNode(type,40+col*290,row,type==GraphNodeTypes.CallFunction?id:null);
            if(type!=GraphNodeTypes.End&&type!=GraphNodeTypes.CallFunction&&type!=GraphNodeTypes.Start)
                next.SetProperties(n,text,id,value,visible:visible,sessionOperation:operation);
            return n;
        }
        Guid Shared(string type,string key,string op,int amount,int col)=>Node(type,col,key,value:amount,operation:op);
        Guid Branch(string key,string op,int amount,int col)=>Shared(GraphNodeTypes.BranchSessionInt,key,op,amount,col);
        Guid State(int amount,int col)=>Shared(GraphNodeTypes.CommandSessionInt,settings.StateKey,"set",amount,col);
        Guid Call(Guid fn,int col)=>Node(GraphNodeTypes.CallFunction,col,id:fn);
        Guid Caption(string value,Guid target,int col)=>Node(GraphNodeTypes.SetHudText,col,value,target);
        Guid Claim(bool visible,int col)=>Node(GraphNodeTypes.SetHudVisible,col,id:plan.Claim,visible:visible);
        void Link(Guid from,string port,Guid to)=>next.Connect(from,port,to);
        void Chain(params Guid[] ids){for(int i=1;i<ids.Length;i++)Link(ids[i-1],"out",ids[i]);}
        (Guid Entry,Guid Function,Guid Return) Function(string label)
        {
            string root=label,name=root;for(int i=2;next.LocalFunctions().Any(f=>f.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            Guid entry=next.AddFunction(name,40,row,3000);
            Guid fn=next.LocalFunctions().Single(f=>f.EntryNodeId==entry).Id;
            return(entry,fn,next.Document.Connections.Single(e=>e.FromNodeId==entry&&e.FromPortId=="out").ToNodeId);
        }

        // Pure display function for exact state and claim visibility. It does not write any watched shared key.
        var render=Function(L("Показать цель задания","Show quest objective"));
        Guid Display(string caption,string progress,bool claim)
        {
            Guid first=Caption(caption,plan.Caption,3);
            Chain(first,Caption(progress,plan.Progress,4),Claim(claim,5),render.Return);
            return first;
        }
        Guid prior=render.Entry;string port="out";
        if(settings.RequiresAcceptance)
        {
            Guid accepted=Branch(settings.AcceptedKey,"eq",1,1);
            Guid Hide(Guid id,int col)=>Node(GraphNodeTypes.SetHudVisible,col,id:id,visible:false);
            Guid Show(Guid id,int col)=>Node(GraphNodeTypes.SetHudVisible,col,id:id,visible:true);
            Chain(render.Entry,accepted);var hideCaption=Hide(plan.Caption,2);
            Link(accepted,"false",hideCaption);Chain(hideCaption,Hide(plan.Progress,3),Claim(false,4),render.Return);
            var showCaption=Show(plan.Caption,2);var showProgress=Show(plan.Progress,3);
            Link(accepted,"true",showCaption);Chain(showCaption,showProgress);prior=showProgress;row+=260;
        }
        for(int i=0;i<settings.Goals.Length;i++)
        {
            Guid match=Branch(settings.StateKey,"eq",i,1);Link(prior,port,match);prior=match;port="false";
            Link(match,"true",Display(ProjectQuestAuthoring.GoalCaption(settings.Goals[i]),ProjectQuestAuthoring.Progress(i,settings.Goals.Length,settings.Title),false));
            row+=260;
        }
        Guid pending=Branch(settings.StateKey,"eq",settings.Pending,1);Link(prior,port,pending);
        Link(pending,"true",Display(ProjectQuestAuthoring.Waiting(settings),ProjectQuestAuthoring.Progress(settings.Pending,settings.Pending,settings.Title),true));row+=260;
        Guid done=Branch(settings.StateKey,"eq",settings.Done,1);Link(pending,"false",done);
        Link(done,"true",Display(ProjectQuestAuthoring.Completed(settings),ProjectQuestAuthoring.Progress(settings.Pending,settings.Pending,settings.Title),false));row+=260;
        Link(done,"false",Display(ProjectQuestAuthoring.Unknown,(settings.Title is null?"":settings.Title+" · ")+L("Цели: ?","Goals: ?"),false));row+=260;

        // Shared-value event progression. Already satisfied consecutive conditions can advance in one dispatch.
        // Trigger objectives are never evaluated retrospectively: only a real entry at their active stage advances them.
        var evaluate=Function(L("Проверить цели задания","Evaluate quest objectives"));
        var route=new List<(Guid Match,Guid Condition,Guid Advance)>();
        for(int i=0;i<settings.Goals.Length;i++)
        {
            var goal=settings.Goals[i];if(goal.Key is not string key)continue;
            Guid match=Branch(settings.StateKey,"eq",i,1);
            Guid check=Branch(key,goal.Exact?"eq":"ge",goal.Required,2);
            Guid advance=State(i+1,3);
            Link(match,"true",check);Link(check,"true",advance);
            route.Add((match,check,advance));row+=260;
        }
        // Award only from exact pending state. Capacity failure leaves pending intact for explicit retry.
        Guid ready=Branch(settings.StateKey,"eq",settings.Pending,1);
        Guid display=Call(render.Function,Math.Max(7,3+2*(settings.ItemRewards.Length+(settings.ExperienceKey is null?0:1)+(settings.ParameterRewardKey is null?0:1))));Chain(display,evaluate.Return);
        Link(ready,"false",display);
        // All selected reward bounds are checked before any write, even if only experience is granted.
        Guid checkTail=ready;string checkPort="true";
        var rewards=new List<(string Key,int Amount)>();
        void Reward(string key,int capacity,int amount,int col)
        {
            Guid nonnegative=Branch(key,"ge",0,col),room=Branch(key,"le",capacity-amount,col+1);
            Link(checkTail,checkPort,nonnegative);Link(nonnegative,"false",display);
            Link(nonnegative,"true",room);Link(room,"false",display);
            checkTail=room;checkPort="true";
            rewards.Add((key,amount));
        }
        foreach(var award in settings.ItemRewards)
        {
            Reward(award.Item.QuantityKey,award.Capacity,award.Amount,2+rewards.Count*2);
        }
        if(settings.ExperienceKey is string xp)Reward(xp,int.MaxValue,settings.ExperienceAmount,2+rewards.Count*2);
        if(settings.ParameterRewardKey is string parameter)Reward(parameter,int.MaxValue,settings.ParameterRewardAmount,2+rewards.Count*2);
        row+=260;
        var grants=rewards.Select((reward,index)=>Shared(GraphNodeTypes.CommandSessionInt,reward.Key,"add",reward.Amount,2+index)).ToArray();
        Guid finish=State(settings.Done,2+grants.Length);
        var completion=grants.Append(finish).Append(display).ToArray();
        Link(checkTail,checkPort,completion[0]);Chain(completion);
        Guid first=route.Count>0?route[0].Match:ready;
        if(settings.RequiresAcceptance)
        {
            Guid accepted=Branch(settings.AcceptedKey,"eq",1,1),condition=Branch(settings.AcceptanceKey!,"eq",settings.AcceptanceValue,2);
            Guid mark=Shared(GraphNodeTypes.CommandSessionInt,settings.AcceptedKey,"set",1,3);
            Chain(evaluate.Entry,accepted);Link(accepted,"true",first);Link(accepted,"false",condition);
            Link(condition,"false",display);Link(condition,"true",mark);Chain(mark,first);row+=260;
        }
        else Chain(evaluate.Entry,first);
        for(int i=0;i<route.Count;i++)
        {
            Guid target=i+1<route.Count?route[i+1].Match:ready;
            Link(route[i].Match,"false",target);Link(route[i].Condition,"false",target);Chain(route[i].Advance,target);
        }
        row+=260;

        // Start resumes current state without replacing previous Start continuation.
        var existing=next.Document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Start);
        Guid start=existing?.Id??Node(GraphNodeTypes.Start,0);
        Guid continuation=next.Document.Connections.SingleOrDefault(e=>e.FromNodeId==start&&e.FromPortId=="out")?.ToNodeId
            ??(existing is null?Node(GraphNodeTypes.End,6):throw ProjectQuestAuthoring.Unavailable());
        Chain(start,Call(evaluate.Function,2),continuation);row+=260;
        Guid end=Node(GraphNodeTypes.End,12);row+=260;
        // Observation of state itself is display-only, preventing any write-back cycle.
        void Observe(string key,Guid function)
        {
            bool destruction=GraphNodeTypes.IsDestructionEventKey(key);
            Guid watch=Node(GraphNodeTypes.SessionIntChanged,0,key,value:destruction?1:0,operation:destruction?"3":"0");
            Chain(watch,Call(function,2),end);row+=260;
        }
        Observe(settings.StateKey,render.Function);
        foreach(string key in settings.GoalKeys.Concat(settings.RequiresAcceptance?new[]{settings.AcceptanceKey!}:Array.Empty<string>()).Distinct(StringComparer.Ordinal))
            Observe(key,evaluate.Function);
        for(int i=0;i<settings.Goals.Length;i++)
            if(settings.Goals[i].TriggerId is Guid zone)
            {
                Guid enter=Node(GraphNodeTypes.TriggerEnter,0,id:zone),active=Branch(settings.StateKey,"eq",i,1);
                if(settings.RequiresAcceptance)
                {
                    Guid accepted=Branch(settings.AcceptedKey,"eq",1,1);Chain(enter,accepted);
                    Link(accepted,"false",end);Link(accepted,"true",active);
                }
                else Chain(enter,active);
                Link(active,"false",end);
                Guid advance=State(i+1,2);Link(active,"true",advance);Chain(advance,Call(evaluate.Function,3),end);
                row+=260;
            }
        Guid click=Node(GraphNodeTypes.UiClick,0,id:plan.Claim),canClaim=Branch(settings.StateKey,"eq",settings.Pending,1);
        Guid claimCall=Call(evaluate.Function,2);
        Chain(click,canClaim);Link(canClaim,"false",end);Link(canClaim,"true",claimCall);Chain(claimCall,end);
        _=next.Compile();ProjectQuestAuthoring.RequireActions(next.Document,plan);
        Change(next.Document);return render.Entry;
    }
}
