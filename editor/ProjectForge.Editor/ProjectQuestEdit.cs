using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact literal controls of an existing quest; stage count, targets, keys and identities are never rebuilt.</summary>
internal sealed record QuestEditGoal(Guid CaptionNode,string Text,Guid? Condition,string? Key,string? Operation,int Amount,int Minimum,int Maximum,string? FixedTargetLabel=null);
internal sealed record QuestEditReward(Guid Command,Guid Room,string Key,string Name,int Amount,int Capacity);
internal sealed record QuestEditValues(string Title,string[] GoalText,int[] GoalAmount,int[] RewardAmount);
internal sealed record ProjectQuestEditShape(GraphDocument Source,string State,Guid Entry,Guid Caption,Guid Progress,Guid Claim,string Title,
    QuestEditGoal[] Goals,Guid[] ProgressNodes,QuestEditReward[] Rewards)
{
    internal bool RequiresAcceptance {get;init;}
    internal QuestEditValues Initial=>new(Title,Goals.Select(g=>g.Text).ToArray(),Goals.Select(g=>g.Amount).ToArray(),Rewards.Select(r=>r.Amount).ToArray());
    internal bool Accepts(QuestEditValues v)=>v.Title.Length<=40&&v.Title==v.Title.Trim()&&!v.Title.Any(char.IsControl)&&
        v.GoalText.Length==Goals.Length&&v.GoalAmount.Length==Goals.Length&&v.RewardAmount.Length==Rewards.Length&&
        v.GoalText.All(t=>t.Length is >=1 and <=280&&t==t.Trim()&&!t.Any(char.IsControl))&&
        Goals.Select((g,i)=>g.Condition is null?v.GoalAmount[i]==g.Amount:v.GoalAmount[i]>=g.Minimum&&v.GoalAmount[i]<=g.Maximum).All(x=>x)&&
        Rewards.Select((r,i)=>v.RewardAmount[i]>=1&&v.RewardAmount[i]<=Math.Min(1_000_000,r.Capacity)).All(x=>x);
    internal string ProgressText(int stage,string title)=>stage==Goals.Length+2?(title.Length==0?"":title+" · ")+ProjectQuestAuthoring.L("Цели: ?","Goals: ?"):
        ProjectQuestAuthoring.Progress(Math.Min(stage,Goals.Length),Goals.Length,title.Length==0?null:title);
    internal ForgeSceneManifest UpdateScene(ForgeSceneManifest scene,QuestEditValues v)
    {
        if(!Accepts(v))throw ProjectQuestAuthoring.Unavailable();
        var hud=SceneHud.Read(scene);var changed=hud.Texts.Select(t=>t.Id==Caption?t with{Text=v.GoalText[0]}:
            t.Id==Progress?t with{Text=ProgressText(0,v.Title)}:t).ToArray();
        return SceneHud.Write(scene,hud with{Texts=changed});
    }
}
internal static class ProjectQuestEdit
{
    internal static string[] Screens(ForgeSceneManifest scene)=>SceneHud.Elements(scene).Select(e=>e.Screen)
        .OfType<string>().Where(s=>s.StartsWith("Quest ",StringComparison.Ordinal)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();

    /// <summary>Show an authored quest name from its initial progress caption, never use a fuzzy lookup to choose its identity.</summary>
    internal static (string Screen,string Label)[] NamedScreens(ForgeSceneManifest scene)
    {
        var hud=SceneHud.Read(scene);
        string? Title(string screen)
        {
            var names=hud.Texts.Where(t=>t.Screen==screen&&t.Binding is null).SelectMany(t=>
                Enumerable.Range(1,ProjectQuestSettings.MaximumGoals).SelectMany(count=>new[]{" · Цели: 0/"+count," · Goals: 0/"+count})
                    .Where(suffix=>t.Text.EndsWith(suffix,StringComparison.Ordinal))
                    .Select(suffix=>t.Text[..^suffix.Length]))
                .Where(name=>name.Length is >0 and <=40).Distinct(StringComparer.Ordinal).ToArray();
            return names.Length==1?names[0]:null;
        }
        var entries=Screens(scene).Select(screen=>(Screen:screen,Title:Title(screen))).ToArray();
        return entries.Select(item=>(item.Screen,item.Title is null?item.Screen[6..]:
            entries.Count(other=>string.Equals(other.Title,item.Title,StringComparison.CurrentCultureIgnoreCase))>1?
                item.Title+" · "+item.Screen[6..]:item.Title!)).ToArray();
    }

    /// <summary>Follow actual typed edges of the generated renderer, evaluator and award route. Unknown shapes stay in the graph editor.</summary>
    internal static ProjectQuestEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? graph,string screen,ForgeItemDefinition[] items)
    {
        if(graph is null||!screen.StartsWith("Quest ",StringComparison.Ordinal))return null;
        try
        {
            void Require(bool good){if(!good)throw new InvalidDataException();}
            var state=screen[6..];Require(GraphNodeTypes.IsSessionWatchKey(state));
            var hud=SceneHud.Read(scene);
            var claim=hud.Buttons.Single(b=>b.Screen==screen&&b.HiddenAtStart);
            var texts=hud.Texts.Where(t=>t.Screen==screen&&t.Binding is null).ToArray();
            Require(texts.Length==2&&texts[0].HiddenAtStart==texts[1].HiddenAtStart&&SceneHud.Elements(scene).Count(e=>e.Screen==screen)==3);
            bool gated=texts[0].HiddenAtStart;string flag=ProjectQuestSettings.AcceptanceFlag(state);
            var nodes=graph.Nodes.ToDictionary(n=>n.Id);
            GraphNode Next(GraphNode n,string port="out")=>nodes[graph.Connections.Single(e=>e.FromNodeId==n.Id&&e.FromPortId==port&&e.ToPortId=="in").ToNodeId];
            string Text(GraphNode n,string key)=>n.Properties[key].ValueKind==System.Text.Json.JsonValueKind.String?
                n.Properties[key].GetString()??throw new InvalidDataException():throw new InvalidDataException();
            int Num(GraphNode n)=>n.Properties["value"].ValueKind==System.Text.Json.JsonValueKind.Number&&n.Properties["value"].TryGetInt32(out int v)?v:throw new InvalidDataException();
            Guid Ref(GraphNode n,string key)=>SceneGraphDraft.ReadId(n,key)??throw new InvalidDataException();
            void Shape(GraphNode n,string type,params string[] fields)=>Require(n.NodeTypeId==type&&n.NodeVersion==1&&n.Properties.Keys.ToHashSet().SetEquals(fields));
            void Branch(GraphNode n,string key,string op,int amount)
            {Shape(n,GraphNodeTypes.BranchSessionInt,"key","operation","value");Require(Text(n,"key")==key&&Text(n,"operation")==op&&Num(n)==amount);}
            void Command(GraphNode n,string key,string op,int amount)
            {Shape(n,GraphNodeTypes.CommandSessionInt,"key","operation","value");Require(Text(n,"key")==key&&Text(n,"operation")==op&&Num(n)==amount);}
            var functions=graph.Functions.Select(f=>GraphFunction.TryRead(f,out var fn)?fn:null).OfType<GraphFunction>().ToArray();
            GraphFunction Called(GraphNode call)
            {Require(call.NodeTypeId==GraphNodeTypes.CallFunction);var fn=functions.Single(f=>f.Id==Ref(call,"function_id"));Require(fn.Inputs.Length==0&&fn.Outputs.Length==0);return fn;}
            var click=graph.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id")==claim.Id);
            var claimGate=Next(click);int pending=Num(claimGate);Require(pending is >=1 and <=ProjectQuestSettings.MaximumGoals);Branch(claimGate,state,"eq",pending);
            var evaluate=Called(Next(claimGate,"true"));
            var evalEntry=nodes[evaluate.EntryNodeId];
            // Traverse all paths, including converging branches.
            HashSet<Guid> Body(Guid entry)
            {
                var visited=new HashSet<Guid>();var queue=new Stack<Guid>();queue.Push(entry);
                while(queue.TryPop(out Guid id)){if(!visited.Add(id))continue;foreach(var e in graph.Connections.Where(e=>e.FromNodeId==id))queue.Push(e.ToNodeId);}
                return visited;
            }
            var eval=Body(evalEntry.Id);
            var ready=nodes[eval.Single(id=>nodes[id].NodeTypeId==GraphNodeTypes.BranchSessionInt&&SceneGraphDraft.ReadValue(nodes[id],"key")==state&&
                SceneGraphDraft.ReadValue(nodes[id],"operation")=="eq"&&SceneGraphDraft.ReadValue(nodes[id],"value")==pending.ToString(System.Globalization.CultureInfo.InvariantCulture))];
            var display=Next(ready,"false");var render=Called(display);Require(render.Id!=evaluate.Id);
            var renderBody=Body(render.EntryNodeId);
            Require(!renderBody.Overlaps(eval));
            Guid captionId=Guid.Empty,progressId=Guid.Empty,returnId=Guid.Empty;
            var captionNodes=new List<GraphNode>();var progressNodes=new List<Guid>();var progressText=new List<string>();
            void Display(GraphNode label,bool visible)
            {
                Shape(label,GraphNodeTypes.SetHudText,"element_id","text");var detail=Next(label);Shape(detail,GraphNodeTypes.SetHudText,"element_id","text");
                var show=Next(detail);Shape(show,GraphNodeTypes.SetHudVisible,"element_id","visible");
                Require(Ref(show,"element_id")==claim.Id&&show.Properties["visible"].ValueKind==(visible?System.Text.Json.JsonValueKind.True:System.Text.Json.JsonValueKind.False));
                var ret=Next(show);Require(ret.NodeTypeId==GraphNodeTypes.ReturnFunction);
                if(captionId==Guid.Empty){captionId=Ref(label,"element_id");progressId=Ref(detail,"element_id");returnId=ret.Id;}
                Require(captionId==Ref(label,"element_id")&&progressId==Ref(detail,"element_id")&&ret.Id==returnId);
                captionNodes.Add(label);progressNodes.Add(detail.Id);progressText.Add(Text(detail,"text"));
            }
            var row=Next(nodes[render.EntryNodeId]);Guid shownCaption=Guid.Empty,shownProgress=Guid.Empty;
            if(gated)
            {
                Branch(row,flag,"eq",1);
                var showCaption=Next(row,"true");var showProgress=Next(showCaption);
                var hideCaption=Next(row,"false");var hideProgress=Next(hideCaption);var hideClaim=Next(hideProgress);
                void Visibility(GraphNode n,bool visible,Guid target)
                {
                    Shape(n,GraphNodeTypes.SetHudVisible,"element_id","visible");Require(Ref(n,"element_id")==target&&
                        n.Properties["visible"].ValueKind==(visible?System.Text.Json.JsonValueKind.True:System.Text.Json.JsonValueKind.False));
                }
                shownCaption=Ref(showCaption,"element_id");shownProgress=Ref(showProgress,"element_id");
                Visibility(showCaption,true,shownCaption);Visibility(showProgress,true,shownProgress);
                Visibility(hideCaption,false,shownCaption);Visibility(hideProgress,false,shownProgress);Visibility(hideClaim,false,claim.Id);
                Require(Next(hideClaim).NodeTypeId==GraphNodeTypes.ReturnFunction);
                row=Next(showProgress);
                var accepted=Next(evalEntry);Branch(accepted,flag,"eq",1);var condition=Next(accepted,"false");
                Shape(condition,GraphNodeTypes.BranchSessionInt,"key","operation","value");Require(Text(condition,"operation")=="eq"&&Text(condition,"key")!=flag&&Num(condition)!=0);
                var mark=Next(condition,"true");Command(mark,flag,"set",1);Require(Next(mark).Id==Next(accepted,"true").Id&&Next(condition,"false").Id==display.Id);
            }
            for(int i=0;i<=pending+1;i++){Branch(row,state,"eq",i);Display(Next(row,"true"),i==pending);row=Next(row,"false");}
            Display(row,false);
            Require(texts.Select(t=>t.Id).ToHashSet().SetEquals([captionId,progressId])&&(!gated||shownCaption==captionId&&shownProgress==progressId));
            string ru="Цели: 0/"+pending,en="Goals: 0/"+pending;
            var first=progressText[0];string suffix=first.EndsWith(ru,StringComparison.Ordinal)?ru:first.EndsWith(en,StringComparison.Ordinal)?en:throw new InvalidDataException();
            string title=first==suffix?"":first.EndsWith(" · "+suffix,StringComparison.Ordinal)?first[..^(suffix.Length+3)]:throw new InvalidDataException();
            Require(title.Length<=40);
            for(int i=0;i<progressText.Count;i++)
            {
                string count=i==pending+2?"?":Math.Min(i,pending)+"/"+pending;
                string prefix=title.Length>0?title+" · ":"";
                Require(progressText[i]==prefix+"Цели: "+count||progressText[i]==prefix+"Goals: "+count);
            }
            var goals=new List<QuestEditGoal>();
            for(int i=0;i<pending;i++)
            {
                string label=Text(captionNodes[i],"text");var matches=eval.Select(id=>nodes[id]).Where(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&
                    SceneGraphDraft.ReadValue(n,"key")==state&&SceneGraphDraft.ReadValue(n,"operation")=="eq"&&SceneGraphDraft.ReadValue(n,"value")==i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                if(matches.Length==0)
                {
                    var triggers=graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter).Where(n=>{
                        var n2=graph.Connections.FirstOrDefault(e=>e.FromNodeId==n.Id&&e.FromPortId=="out");
                        if(n2 is not {} e||nodes[e.ToNodeId] is not {NodeTypeId:GraphNodeTypes.BranchSessionInt} gate)return false;
                        if(gated&&SceneGraphDraft.ReadValue(gate,"key")==flag)gate=Next(gate,"true");
                        return gate.NodeTypeId==GraphNodeTypes.BranchSessionInt&&SceneGraphDraft.ReadValue(gate,"key")==state&&SceneGraphDraft.ReadValue(gate,"value")==i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }).ToArray();
                    Require(triggers.Length==1);var gate=Next(triggers[0]);if(gated){Branch(gate,flag,"eq",1);gate=Next(gate,"true");}Branch(gate,state,"eq",i);var advance=Next(gate,"true");Command(advance,state,"set",i+1);
                    Require(Called(Next(advance)).Id==evaluate.Id);
                    goals.Add(new(captionNodes[i].Id,label,null,null,null,0,0,0));continue;
                }
                Require(matches.Length==1);var match=matches[0];var cond=Next(match,"true");Shape(cond,GraphNodeTypes.BranchSessionInt,"key","operation","value");
                string key=Text(cond,"key"),op=Text(cond,"operation");int amount=Num(cond);
                bool destruction=GraphNodeTypes.TryGetDestructionEventTarget(key,out Guid destroyed);
                Require(key!=state&&(destruction?op=="eq"&&amount==1&&ProjectService.GraphDestructionTargets(scene).Contains(destroyed):
                    GraphNodeTypes.IsSessionWatchKey(key)&&op is "eq" or "ge"));
                var advanceNode=Next(cond,"true");Command(advanceNode,state,"set",i+1);Require(Next(advanceNode).Id==Next(match,"false").Id&&Next(cond,"false").Id==Next(match,"false").Id);
                var item=items.SingleOrDefault(x=>x.QuantityKey==key);
                int min=destruction?1:item is null?int.MinValue:1,max=destruction?1:item?.Capacity??(item is null?int.MaxValue:1_000_000);
                string? fixedTarget=destruction?SceneSessionKeyCatalog.DestructionEvents(scene).SingleOrDefault(e=>e.Key==key)?.Caption:null;
                Require(amount>=min&&amount<=max&&(!destruction||fixedTarget is not null));goals.Add(new(captionNodes[i].Id,label,cond.Id,key,op,amount,min,max,fixedTarget));
            }
            var bounds=new List<(string Key,GraphNode Room,int Capacity)>();
            var rewardNode=Next(ready,"true");
            while(rewardNode.NodeTypeId==GraphNodeTypes.BranchSessionInt)
            {
                Require(bounds.Count<6);
                string key=Text(rewardNode,"key");Branch(rewardNode,key,"ge",0);
                var room=Next(rewardNode,"true");Shape(room,GraphNodeTypes.BranchSessionInt,"key","operation","value");Require(Text(room,"key")==key&&Text(room,"operation")=="le");
                Require(Next(rewardNode,"false").Id==display.Id&&Next(room,"false").Id==display.Id);
                var item=items.SingleOrDefault(x=>x.QuantityKey==key);int cap=item?.Capacity??int.MaxValue;
                bounds.Add((key,room,cap));rewardNode=Next(room,"true");
            }
            var rewards=new List<QuestEditReward>();
            foreach(var (key,room,capacity) in bounds)
            {
                int amount=Num(rewardNode);Command(rewardNode,key,"add",amount);
                Require(key!=state&&amount is >=1 and <=1_000_000&&amount<=capacity&&Num(room)==capacity-amount);
                rewards.Add(new(rewardNode.Id,room.Id,key,items.SingleOrDefault(x=>x.QuantityKey==key)?.Name??key,amount,capacity));
                rewardNode=Next(rewardNode);
            }
            Command(rewardNode,state,"set",pending+1);Require(Next(rewardNode).Id==display.Id);
            Require(rewards.Select(r=>r.Key).Distinct(StringComparer.Ordinal).Count()==rewards.Count);
            // A manually shared function or HUD field must not be changed by this wizard.
            var allEdited=goals.Select(g=>g.CaptionNode).Concat(goals.Select(g=>g.Condition).OfType<Guid>()).Concat(progressNodes)
                .Concat(rewards.SelectMany(r=>new[]{r.Room,r.Command})).ToHashSet();
            Require(!graph.Connections.Any(e=>allEdited.Contains(e.ToNodeId)&&!eval.Contains(e.FromNodeId)&&!renderBody.Contains(e.FromNodeId)));
            Require(!graph.Nodes.Any(n=>!renderBody.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.SetHudText&&
                (SceneGraphDraft.ReadId(n,"element_id")==captionId||SceneGraphDraft.ReadId(n,"element_id")==progressId)));
            return new(graph,state,render.EntryNodeId,captionId,progressId,claim.Id,title,goals.ToArray(),progressNodes.ToArray(),rewards.ToArray()){RequiresAcceptance=gated};
        }
        catch(Exception e) when(e is InvalidDataException or InvalidOperationException or KeyNotFoundException or ArgumentException or OverflowException or System.Text.Json.JsonException){return null;}
    }
}
internal sealed partial class SceneGraphDraft
{
    internal void UpdateProjectQuest(ProjectQuestEditShape shape,QuestEditValues values)
    {
        if(!ReferenceEquals(Document,shape.Source)||!shape.Accepts(values))throw ProjectQuestAuthoring.Unavailable();
        var next=CreateIsolatedDraft();
        for(int i=0;i<shape.Goals.Length;i++)
        {
            var g=shape.Goals[i];next.SetProperties(g.CaptionNode,values.GoalText[i],shape.Caption,0);
            if(g.Condition is Guid condition)next.SetProperties(condition,g.Key!,null,values.GoalAmount[i],sessionOperation:g.Operation);
        }
        for(int i=0;i<shape.ProgressNodes.Length;i++)next.SetProperties(shape.ProgressNodes[i],shape.ProgressText(i,values.Title),shape.Progress,0);
        for(int i=0;i<shape.Rewards.Length;i++)
        {
            var r=shape.Rewards[i];int amount=values.RewardAmount[i];next.SetProperties(r.Room,r.Key,null,r.Capacity-amount,sessionOperation:"le");
            next.SetProperties(r.Command,r.Key,null,amount,sessionOperation:"add");
        }
        _=next.Compile();Change(next.Document);
    }
}
