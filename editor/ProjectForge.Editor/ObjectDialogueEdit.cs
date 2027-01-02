using ProjectForge.VisualLogic;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Recognized ordinary dialogue graph. Its existing page, reply, effect, event and HUD identities survive an edit.</summary>
internal sealed record ObjectDialogueEditShape(GraphDocument Source,Guid Owner,Guid Entry,DialoguePlan Initial,Guid Caption,
    Guid? Condition,Guid? Close,Guid[] Pages,ObjectDialogueEditPage[] Rows,ObjectDialogueShopEffect[]? ProtectedShopEffects=null)
{
    internal bool Accepts(DialoguePlan plan)
    {
        try{plan.Check();}catch(InvalidOperationException){return false;}
        return plan.Pages.Count==Rows.Length&&(Condition.HasValue==(plan.Condition.Length>0))&&
            (!Close.HasValue||plan.Pages.SelectMany(p=>p.Answers).Any(a=>a.Next==0))&&
            plan.Pages.Select((p,i)=>p.Answers.Count==Rows[i].Answers.Length&&p.Answers.Select((a,j)=>
                a.Actions.Count==Rows[i].Answers[j].Effects.Length&&(a.Requirement is not null)==Rows[i].Answers[j].Gate.HasValue&&(a.Next!=0||Close.HasValue)).All(x=>x)).All(x=>x)&&PreservesShopSignal(plan);
    }
    internal string? ShopSignalKey=>ProtectedShopEffects?.FirstOrDefault()?.Key;
    internal bool PreservesShopSignal(DialoguePlan plan)
    {
        if(ProtectedShopEffects is not {Length:>0} expected)return true;
        string key=expected[0].Key;var actual=new List<ObjectDialogueShopEffect>();
        for(int i=0;i<plan.Pages.Count;i++)
            for(int j=0;j<plan.Pages[i].Answers.Count;j++)
            {
                var answer=plan.Pages[i].Answers[j];
                for(int k=0;k<answer.Actions.Count;k++)
                {
                    var effect=answer.Actions[k];if(effect.Key!=key)continue;
                    if(answer.Next!=0||effect.Operation!="add"||effect.Amount<=0)return false;
                    if(i>=Initial.Pages.Count||j>=Initial.Pages[i].Answers.Count)return false;
                    var original=Initial.Pages[i].Answers[j].Requirement;
                    var current=answer.Requirement;
                    if((original is null)!=(current is null)||original is not null&&current is not null&&
                        (original.Key!=current.Key||original.Operation!=current.Operation||original.Value!=current.Value))return false;
                    actual.Add(new(i,j,k,key,effect.Amount));
                }
            }
        return actual.SequenceEqual(expected);
    }
}
internal sealed record ObjectDialogueShopEffect(int Page,int Answer,int Effect,string Key,int Amount);
internal sealed record ObjectDialogueEditPage(Guid CaptionNode,ObjectDialogueEditAnswer[] Answers);
internal sealed record ObjectDialogueEditAnswer(Guid LabelNode,Guid[] Effects,Guid DestinationEdge,Guid? Gate=null,Guid? Rejection=null);

internal static class ObjectDialogueEdit
{
    /// <summary>Recognize only the complete known generated topology; customized or shared subgraphs stay in the regular graph editor.</summary>
    internal static ObjectDialogueEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? graph,Guid owner)
    {
        if(graph is null)return null;
        try
        {
            void Require(bool ok){if(!ok)throw new InvalidDataException();}
            var nodes=graph.Nodes.ToDictionary(n=>n.Id);
            var visited=new HashSet<Guid>();var edges=new HashSet<Guid>();
            GraphNode One(IEnumerable<GraphNode> list)=>list.Take(2).ToArray() is [var n]?n:throw new InvalidDataException();
            GraphNode Shape(GraphNode n,string type,params string[] keys)
            {Require(n.NodeTypeId==type&&n.NodeVersion==1&&n.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(keys));visited.Add(n.Id);return n;}
            GraphConnection Edge(GraphNode n,string port="out")
            {
                var links=graph.Connections.Where(e=>e.FromNodeId==n.Id&&e.FromPortId==port).Take(2).ToArray();
                Require(links.Length==1&&links[0].ToPortId=="in"&&nodes.ContainsKey(links[0].ToNodeId));
                edges.Add(links[0].Id);return links[0];
            }
            GraphNode Next(GraphNode n,string port="out")=>nodes[Edge(n,port).ToNodeId];
            Guid Ref(GraphNode n,string property)=>SceneGraphDraft.ReadId(n,property) is Guid id&&id!=Guid.Empty?id:throw new InvalidDataException();
            string Literal(GraphNode n,string property)=>n.Properties[property].ValueKind==JsonValueKind.String?
                n.Properties[property].GetString()??throw new InvalidDataException():throw new InvalidDataException();
            int Num(GraphNode n,string property)=>n.Properties[property].ValueKind==JsonValueKind.Number&&n.Properties[property].TryGetInt32(out int v)?v:throw new InvalidDataException();
            bool Flag(GraphNode n,string property)=>n.Properties[property].ValueKind is JsonValueKind.True or JsonValueKind.False?
                n.Properties[property].GetBoolean():throw new InvalidDataException();
            GraphNode Local(GraphNode n,string type,Guid variable,int value)
            {Shape(n,type,"variable_id","value");Require(Ref(n,"variable_id")==variable&&Num(n,"value")==value);return n;}
            GraphNode Visible(GraphNode n,Guid target,bool value)
            {Shape(n,GraphNodeTypes.SetHudVisible,"element_id","visible");Require(Ref(n,"element_id")==target&&Flag(n,"visible")==value);return n;}
            void Private(Guid variable)
            {
                var v=graph.Variables.Single(x=>x.Id==variable);
                Require(v.DataType=="Int32"&&v.Exposed!=true&&v.DefaultValue is {} value&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int initial)&&initial==0);
            }
            var ownerMap=SceneGraphDraft.ObjectRuleOwners(graph);var owners=new HashSet<Guid>();
            GraphNode Event(string type,string property,Guid id)
            {
                var n=Shape(One(graph.Nodes.Where(n=>n.NodeTypeId==type&&SceneGraphDraft.ReadId(n,property)==id)),type,property);
                Require(ownerMap.GetValueOrDefault(n.Id)==owner&&graph.Events.Count(e=>e.EntryNodeId==n.Id)==1);
                owners.Add(n.Id);return n;
            }
            var hud=SceneHud.Read(scene);string screen="Dialogue "+owner.ToString("N");
            var texts=hud.Texts.Where(t=>t.Screen==screen).ToArray();var buttons=hud.Buttons.Where(b=>b.Screen==screen).ToArray();
            Require(texts.Length==1&&texts[0].HiddenAtStart&&buttons.Length is >=1 and <=10&&buttons.All(b=>b.HiddenAtStart));
            Guid caption=texts[0].Id;var buttonIds=buttons.Select(b=>b.Id).ToHashSet();
            // The generated scene uses only one caption and these buttons, no unrelated control on this screen.
            Require(SceneHud.Elements(scene).Count(e=>e.Screen==screen)==1+buttons.Length);
            var enter=Event(GraphNodeTypes.TriggerEnter,"entity_id",owner);var inSet=Shape(Next(enter),GraphNodeTypes.SetInt,"variable_id","value");
            Guid near=Ref(inSet,"variable_id");Private(near);Local(inSet,GraphNodeTypes.SetInt,near,1);
            var exit=Event(GraphNodeTypes.TriggerExit,"entity_id",owner);var outSet=Local(Next(exit),GraphNodeTypes.SetInt,near,0);
            var hideRoot=Shape(Next(outSet),GraphNodeTypes.SetInt,"variable_id","value");
            Guid stage=Ref(hideRoot,"variable_id");Require(stage!=near);Private(stage);Local(hideRoot,GraphNodeTypes.SetInt,stage,0);
            var opening=Next(inSet);Guid? prompt=null;GraphNode? end=null;
            void End(GraphNode n){Shape(n,GraphNodeTypes.End);if(end is null)end=n;else Require(end.Id==n.Id);}
            GraphNode? condition=null;string conditionKey="",comparison="eq";int required=1;
            // Clicking a prompt or entering directly are both existing authoring modes.
            if(opening.NodeTypeId==GraphNodeTypes.SetHudVisible)
            {
                prompt=Ref(Shape(opening,GraphNodeTypes.SetHudVisible,"element_id","visible"),"element_id");
                Require(buttonIds.Contains(prompt.Value));Visible(opening,prompt.Value,true);End(Next(opening));
                var click=Event(GraphNodeTypes.UiClick,"button_id",prompt.Value);
                var inside=Local(Next(click),GraphNodeTypes.BranchIntEq,near,1);End(Next(inside,"false"));
                var idle=Local(Next(inside,"true"),GraphNodeTypes.BranchIntEq,stage,0);End(Next(idle,"false"));opening=Next(idle,"true");
            }
            if(opening.NodeTypeId==GraphNodeTypes.BranchSessionInt)
            {
                condition=Shape(opening,GraphNodeTypes.BranchSessionInt,"key","operation","value");
                comparison=Literal(condition,"operation");Require(DialoguePlan.CheckComparison(comparison));conditionKey=Literal(condition,"key");required=Num(condition,"value");
                End(Next(condition,"false"));opening=Next(condition,"true");
            }
            Local(opening,GraphNodeTypes.SetInt,stage,1);
            // The generator hides caption first, then replies in authored order and finally the prompt.
            var replies=new List<Guid>();var current=Next(Visible(Next(hideRoot),caption,false));
            while(current.NodeTypeId==GraphNodeTypes.SetHudVisible&&Ref(current,"element_id")!=prompt)
            {
                Guid id=Ref(current,"element_id");Require(buttonIds.Contains(id)&&!replies.Contains(id));
                Visible(current,id,false);replies.Add(id);current=Next(current);Require(replies.Count<=9);
            }
            Require(replies.Count>0&&replies.Count+(prompt.HasValue?1:0)==buttonIds.Count);
            if(prompt is Guid p)current=Next(Visible(current,p,false));End(current);
            // The stage variable uniquely identifies even an unreachable authored page; no raw layout guesses.
            var roots=graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetInt&&SceneGraphDraft.ReadId(n,"variable_id")==stage&&
                n.Properties.TryGetValue("value",out var value)&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int rank)&&rank>0)
                .OrderBy(n=>Num(n,"value")).ToArray();
            Require(roots.Length is >=1 and <=24&&roots[0].Id==opening.Id);
            var plan=new DialoguePlan{Condition=conditionKey,Required=required,Comparison=comparison,Pages=[]};
            var rowNodes=new List<(Guid Caption,List<Guid> Labels)>();
            for(int i=0;i<roots.Length;i++)
            {
                var row=Local(roots[i],GraphNodeTypes.SetInt,stage,i+1);var cursor=Next(row);
                if(prompt is Guid p1)cursor=Next(Visible(cursor,p1,false));
                var textNode=Shape(cursor,GraphNodeTypes.SetHudText,"element_id","text");Require(Ref(textNode,"element_id")==caption);
                string text=Literal(textNode,"text");int split=text.IndexOf(" · ",StringComparison.Ordinal);
                var page=new DialoguePlan.Page{Speaker=split is >0 and <=64?text[..split]:"",Line=split is >0 and <=64?text[(split+3)..]:text,Answers=[]};
                cursor=Next(Visible(Next(textNode),caption,true));var labels=new List<Guid>();
                foreach(Guid id in replies)
                {
                    bool show=cursor.NodeTypeId==GraphNodeTypes.SetHudButtonText;
                    if(show)
                    {
                        Require(labels.Count==replies.IndexOf(id));var label=Shape(cursor,GraphNodeTypes.SetHudButtonText,"button_id","text");
                        Require(Ref(label,"button_id")==id);labels.Add(label.Id);page.Answers.Add(new(){Text=Literal(label,"text")});cursor=Next(label);
                    }
                    cursor=Next(Visible(cursor,id,show));
                }
                Require(labels.Count>0);End(cursor);rowNodes.Add((textNode.Id,labels));plan.Pages.Add(page);
            }
            Require(plan.Pages.Max(p2=>p2.Answers.Count)==replies.Count);
            Guid? close=null;
            void Close(GraphNode candidate)
            {
                if(close is Guid previous){Require(previous==candidate.Id);return;}
                Require(candidate.Id!=hideRoot.Id);close=candidate.Id;
                var c=Next(Local(candidate,GraphNodeTypes.SetInt,stage,0));
                foreach(Guid id in replies.Prepend(caption))c=Next(Visible(c,id,false));
                if(prompt is Guid p2)c=Next(Visible(c,p2,true));End(c);
            }
            var rows=rowNodes.Select(row=>new ObjectDialogueEditPage(row.Caption,new ObjectDialogueEditAnswer[row.Labels.Count])).ToArray();
            for(int slot=0;slot<replies.Count;slot++)
            {
                var click=Event(GraphNodeTypes.UiClick,"button_id",replies[slot]);
                var inside=Local(Next(click),GraphNodeTypes.BranchIntEq,near,1);End(Next(inside,"false"));
                var branch=Next(inside,"true");
                for(int i=0;i<roots.Length;i++)
                {
                    if(slot>=rows[i].Answers.Length)continue;
                    var test=Local(branch,GraphNodeTypes.BranchIntEq,stage,i+1);branch=Next(test,"false");
                    var edge=Edge(test,"true");var target=nodes[edge.ToNodeId];var action=plan.Pages[i].Answers[slot];var effects=new List<Guid>();
                    Guid? gateId=null,rejectionId=null;
                    if(target.NodeTypeId==GraphNodeTypes.BranchSessionInt)
                    {
                        var gate=Shape(target,GraphNodeTypes.BranchSessionInt,"key","operation","value");
                        string op=Literal(gate,"operation");Require(DialoguePlan.CheckComparison(op));
                        action.Requirement=new(){Key=Literal(gate,"key"),Operation=op,Value=Num(gate,"value")};
                        Require(action.Text.EndsWith(" *",StringComparison.Ordinal));action.Text=action.Text[..^2];
                        var denial=Shape(Next(gate,"false"),GraphNodeTypes.SetHudText,"element_id","text");
                        Require(Ref(denial,"element_id")==caption&&Literal(denial,"text")==DialogueGateText.Failure(
                            DialogueGateText.ObjectCaption(plan.Pages[i]),action.Requirement.Caption));
                        End(Next(denial));gateId=gate.Id;rejectionId=denial.Id;
                        edge=Edge(gate,"true");target=nodes[edge.ToNodeId];
                    }
                    while(target.NodeTypeId==GraphNodeTypes.CommandSessionInt)
                    {
                        Require(effects.Count<6);Shape(target,GraphNodeTypes.CommandSessionInt,"key","operation","value");
                        action.Actions.Add(new(){Key=Literal(target,"key"),Operation=Literal(target,"operation"),Amount=Num(target,"value")});
                        effects.Add(target.Id);edge=Edge(target);target=nodes[edge.ToNodeId];
                    }
                    int idx=Array.FindIndex(roots,n=>n.Id==target.Id);
                    if(idx>=0)action.Next=idx+1;else Close(target);
                    rows[i].Answers[slot]=new(rowNodes[i].Labels[slot],effects.ToArray(),edge.Id,gateId,rejectionId);
                }
                End(branch);
            }
            // No extra flow, use of these two private locals, event owner or HUD use outside the recognized subgraph.
            Require(graph.Connections.Where(e=>visited.Contains(e.FromNodeId)||visited.Contains(e.ToNodeId)).All(e=>edges.Contains(e.Id)));
            Require(graph.Events.Where(e=>visited.Contains(e.EntryNodeId)).All(e=>owners.Contains(e.EntryNodeId)));
            var external=graph.Nodes.Where(n=>!visited.Contains(n.Id)&&n.Properties.Any(p=>ContainsPrivate(p.Value))).Select(n=>n.Id).ToHashSet();
            ObjectDialogueShopEffect[]? protectedEffects=null;
            if(external.Count>0)
            {
                Require(prompt.HasValue);
                string key=RecognizeShopLink(scene,graph,owner,near,stage,prompt!.Value,external);
                var effects=new List<ObjectDialogueShopEffect>();
                for(int i=0;i<plan.Pages.Count;i++)
                    for(int j=0;j<plan.Pages[i].Answers.Count;j++)
                    {
                        var answer=plan.Pages[i].Answers[j];
                        for(int k=0;k<answer.Actions.Count;k++)
                        {
                            var action=answer.Actions[k];if(action.Key!=key)continue;
                            Require(answer.Next==0&&action.Operation=="add"&&action.Amount>0);
                            effects.Add(new(i,j,k,key,action.Amount));
                        }
                    }
                Require(effects.Count>0&&ShopAuthoring.DialogueBinding(scene,owner,graph,key)?.Writers==effects.Count);
                protectedEffects=effects.ToArray();
            }
            bool ContainsPrivate(JsonElement value)=>value.ValueKind switch
            {
                JsonValueKind.String=>Guid.TryParse(value.GetString(),out Guid id)&&(id==near||id==stage||id==caption||buttonIds.Contains(id)),
                JsonValueKind.Array=>value.EnumerateArray().Any(ContainsPrivate),
                JsonValueKind.Object=>value.EnumerateObject().Any(p=>ContainsPrivate(p.Value)),
                _=>false
            };
            plan.Check();
            return new(graph,owner,enter.Id,plan,caption,condition?.Id,close,roots.Select(n=>n.Id).ToArray(),rows,protectedEffects);
        }
        catch(Exception ex) when(ex is InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException){return null;}
    }

    /// <summary>Recognize the complete generated sharing boundary, not a node-name allowlist.
    /// The shop's unrelated accounting branches may remain in their normal graph editor, but every
    /// control/edge reading dialogue locals or writing its prompt must be exactly the generated contour.</summary>
    private static string RecognizeShopLink(ForgeSceneManifest scene,GraphDocument graph,Guid owner,Guid near,Guid stage,Guid prompt,HashSet<Guid> external)
    {
        void Require(bool ok){if(!ok)throw new InvalidDataException();}
        var nodes=graph.Nodes.ToDictionary(n=>n.Id);var outgoing=graph.Connections.ToLookup(e=>e.FromNodeId);
        var checkedNodes=new HashSet<Guid>();var checkedEdges=new HashSet<Guid>();var eventOwners=SceneGraphDraft.ObjectRuleOwners(graph);
        GraphNode One(IEnumerable<GraphNode> list)=>list.Take(2).ToArray() is [var n]?n:throw new InvalidDataException();
        GraphNode Shape(GraphNode n,string type,params string[] keys)
        {Require(n.NodeTypeId==type&&n.NodeVersion==1&&n.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(keys));checkedNodes.Add(n.Id);return n;}
        GraphNode Next(GraphNode n,string port="out")
        {
            var edge=outgoing[n.Id].Where(e=>e.FromPortId==port).Take(2).ToArray();
            Require(edge.Length==1&&edge[0].ToPortId=="in"&&nodes.ContainsKey(edge[0].ToNodeId));
            checkedEdges.Add(edge[0].Id);return nodes[edge[0].ToNodeId];
        }
        bool Ref(GraphNode n,string key,Guid id)=>SceneGraphDraft.ReadId(n,key)==id;
        int Num(GraphNode n,string key)=>n.Properties[key].ValueKind==JsonValueKind.Number&&n.Properties[key].TryGetInt32(out int v)?v:throw new InvalidDataException();
        string Word(GraphNode n,string key)=>n.Properties[key].ValueKind==JsonValueKind.String?
            n.Properties[key].GetString()??throw new InvalidDataException():throw new InvalidDataException();
        GraphNode Local(GraphNode n,string type,Guid id,int value)
        {Shape(n,type,"variable_id","value");Require(Ref(n,"variable_id",id)&&Num(n,"value")==value);return n;}
        GraphNode Visible(GraphNode n,Guid id,bool visible)
        {Shape(n,GraphNodeTypes.SetHudVisible,"element_id","visible");Require(Ref(n,"element_id",id)&&
             n.Properties["visible"].ValueKind==(visible?JsonValueKind.True:JsonValueKind.False));return n;}
        Guid? end=null;
        void End(GraphNode n)
        {
            Require(n.NodeTypeId==GraphNodeTypes.End&&n.NodeVersion==1&&n.Properties.Count==0&&!outgoing[n.Id].Any());
            if(end.HasValue)Require(end.Value==n.Id);else end=n.Id;
        }
        void Event(GraphNode n,bool owned)
        {
            Require(graph.Events.Count(e=>e.EntryNodeId==n.Id&&e.EventTypeId==n.NodeTypeId)==1);
            Require(owned?eventOwners.GetValueOrDefault(n.Id)==owner:!eventOwners.ContainsKey(n.Id));
        }
        var hud=SceneHud.Read(scene);string screen=ShopAuthoring.Screen(owner);
        var panel=SceneHud.Elements(scene).Where(e=>e.Screen==screen).ToArray();
        var panelIds=panel.Select(e=>e.Id).ToHashSet();var buttons=hud.Buttons.Where(b=>b.Screen==screen).Select(b=>b.Id).ToHashSet();
        Require(panelIds.Count==panel.Length&&panel.Length>=7&&panel.All(e=>e.HiddenAtStart)&&buttons.Count>=2);
        Guid player=ScenePlayer.Read(scene).Id??throw new InvalidDataException();
        var watcher=One(graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&
            n.Properties.TryGetValue("key",out var keyValue)&&keyValue.ValueKind==JsonValueKind.String&&
            ShopAuthoring.DialogueBinding(scene,owner,graph,keyValue.GetString()??"") is {} binding&&binding.Near==near&&binding.Stage==stage&&binding.Prompt==prompt&&
            outgoing[n.Id].Any(e=>nodes.TryGetValue(e.ToNodeId,out var targetDistance)&&targetDistance.NodeTypeId==GraphNodeTypes.BranchDistance2D&&
                Ref(targetDistance,"entity_id",owner)&&Ref(targetDistance,"other_entity_id",player))));
        Shape(watcher,GraphNodeTypes.SessionIntChanged,"key","change_direction");Event(watcher,false);
        string key=Word(watcher,"key");Require(Num(watcher,"change_direction")==1);
        var distance=Shape(Next(watcher),GraphNodeTypes.BranchDistance2D,"entity_id","other_entity_id","radius");
        int radius=Num(distance,"radius");Require(GraphNodeTypes.ValidDistance2D(radius));
        GraphNode Distance(GraphNode n)
        {Shape(n,GraphNodeTypes.BranchDistance2D,"entity_id","other_entity_id","radius");
            Require(Ref(n,"entity_id",owner)&&Ref(n,"other_entity_id",player)&&Num(n,"radius")==radius);return n;}
        GraphNode True(GraphNode n)=>Next(n,"true");
        GraphNode False(GraphNode n)=>Next(n,"false");
        Distance(distance);End(False(distance));
        var inside=Local(True(distance),GraphNodeTypes.BranchIntEq,near,1);End(False(inside));
        var idle=Local(True(inside),GraphNodeTypes.BranchIntEq,stage,0);End(False(idle));
        var closed=Shape(True(idle),GraphNodeTypes.BranchIntEq,"variable_id","value");
        Guid opened=SceneGraphDraft.ReadId(closed,"variable_id")??throw new InvalidDataException();
        Require(opened!=near&&opened!=stage&&graph.Variables.Any(v=>v.Id==opened&&v.DataType=="Int32"&&v.Exposed!=true&&
            v.DefaultValue is {} value&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int zero)&&zero==0));
        Local(closed,GraphNodeTypes.BranchIntEq,opened,0);End(False(closed));
        var open=Local(True(closed),GraphNodeTypes.SetInt,opened,1);
        GraphNode PanelPath(GraphNode first,bool visible)
        {
            var cursor=first;var seen=new HashSet<Guid>();
            for(int i=0;i<panelIds.Count;i++)
            {
                Guid id=SceneGraphDraft.ReadId(cursor,"element_id")??throw new InvalidDataException();
                Require(panelIds.Contains(id)&&seen.Add(id));cursor=Next(Visible(cursor,id,visible));
            }
            return cursor;
        }
        var openedTail=PanelPath(Next(Visible(Next(open),prompt,false)),true);
        Shape(openedTail,GraphNodeTypes.SetHudText,"element_id","text");
        Guid status=SceneGraphDraft.ReadId(openedTail,"element_id")??throw new InvalidDataException();
        Require(hud.Texts.Any(t=>t.Id==status&&t.Screen==screen));_=Word(openedTail,"text");End(Next(openedTail));
        var shopEvents=graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id") is Guid b&&buttons.Contains(b)).ToArray();
        Require(shopEvents.Length==buttons.Count);
        foreach(var n in shopEvents){Shape(n,GraphNodeTypes.UiClick,"button_id");Event(n,true);}
        var close=One(shopEvents.Where(n=>outgoing[n.Id].Any(e=>nodes.TryGetValue(e.ToNodeId,out var target)&&target.NodeTypeId==GraphNodeTypes.BranchIntEq&&Ref(target,"variable_id",opened))));
        var closeGate=Local(Next(close),GraphNodeTypes.BranchIntEq,opened,1);End(False(closeGate));
        var hide=Local(True(closeGate),GraphNodeTypes.SetInt,opened,0);
        var nearAfter=Local(PanelPath(Next(hide),false),GraphNodeTypes.BranchIntEq,near,1);End(False(nearAfter));
        var idleAfter=Local(True(nearAfter),GraphNodeTypes.BranchIntEq,stage,0);End(False(idleAfter));
        End(Next(Visible(True(idleAfter),prompt,true)));
        var timer=One(graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Timer&&
            outgoing[n.Id].Any(e=>nodes.TryGetValue(e.ToNodeId,out var target)&&target.NodeTypeId==GraphNodeTypes.BranchIntEq&&Ref(target,"variable_id",opened))));
        Shape(timer,GraphNodeTypes.Timer,"interval_ticks","repeat");Event(timer,false);
        Require(Num(timer,"interval_ticks")==1&&timer.Properties["repeat"].ValueKind==JsonValueKind.True);
        var active=Local(Next(timer),GraphNodeTypes.BranchIntEq,opened,1);End(False(active));
        var range=Distance(True(active));Require(False(range).Id==hide.Id);
        var zone=Local(True(range),GraphNodeTypes.BranchIntEq,near,1);Require(False(zone).Id==hide.Id);
        var idleTimer=Local(True(zone),GraphNodeTypes.BranchIntEq,stage,0);Require(False(idleTimer).Id==hide.Id);
        End(Next(Visible(True(idleTimer),prompt,false)));
        // A shop click cannot borrow the dialogue locals from somewhere else. Verify the complete
        // live-distance/near/open prefix for every bought/sold offer before its own resource branch.
        foreach(var click in shopEvents.Where(n=>n.Id!=close.Id))
        {
            var reach=Distance(Next(click));End(False(reach));
            var inZone=Local(True(reach),GraphNodeTypes.BranchIntEq,near,1);End(False(inZone));
            var isOpen=Local(True(inZone),GraphNodeTypes.BranchIntEq,opened,1);End(False(isOpen));
            Require(True(isOpen).NodeTypeId==GraphNodeTypes.BranchSessionInt);
        }
        Require(external.All(checkedNodes.Contains));
        Require(graph.Connections.Where(e=>checkedNodes.Contains(e.FromNodeId)||checkedNodes.Contains(e.ToNodeId)).All(e=>checkedEdges.Contains(e.Id)));
        // No other event may acquire a checked non-entry node; no functions may share its flow.
        Require(graph.Events.Where(e=>checkedNodes.Contains(e.EntryNodeId)).All(e=>e.EntryNodeId==watcher.Id||e.EntryNodeId==timer.Id||shopEvents.Any(n=>n.Id==e.EntryNodeId)));
        return key;
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Replace only identified literals and existing answer edge destinations, preserving all UUIDs and history.</summary>
    internal void UpdateObjectDialogue(ForgeSceneManifest scene,ObjectDialogueEditShape shape,DialoguePlan plan)
    {
        if(!ReferenceEquals(shape.Source,Document)||!shape.Accepts(plan)||
            ObjectDialogueEdit.Recognize(scene,Document,shape.Owner) is not {} actual||actual.Entry!=shape.Entry||!actual.Accepts(plan))
            throw ObjectDialogueAuthoring.Unavailable();
        var next=CreateIsolatedDraft();var destinations=new Dictionary<Guid,Guid>();
        if(actual.Condition is Guid condition)next.SetProperties(condition,plan.Condition,null,plan.Required,sessionOperation:plan.Comparison);
        for(int i=0;i<actual.Rows.Length;i++)
        {
            var row=actual.Rows[i];var page=plan.Pages[i];
            next.SetProperties(row.CaptionNode,DialogueGateText.ObjectCaption(page),actual.Caption,0);
            for(int j=0;j<row.Answers.Length;j++)
            {
                var field=row.Answers[j];var answer=page.Answers[j];
                var label=Document.Nodes.Single(n=>n.Id==field.LabelNode);
                next.SetProperties(field.LabelNode,DialogueGateText.Label(answer),ReadId(label,"button_id"),0);
                if(field.Gate is Guid gate&&field.Rejection is Guid denial&&answer.Requirement is {} requirement)
                {
                    next.SetProperties(gate,requirement.Key,null,requirement.Value,sessionOperation:requirement.Operation);
                    next.SetProperties(denial,DialogueGateText.Failure(DialogueGateText.ObjectCaption(page),requirement.Caption),actual.Caption,0);
                }
                for(int k=0;k<field.Effects.Length;k++)
                {
                    var effect=answer.Actions[k];next.SetProperties(field.Effects[k],effect.Key,null,effect.Amount,sessionOperation:effect.Operation);
                }
                destinations.Add(field.DestinationEdge,answer.Next==0?actual.Close!.Value:actual.Pages[answer.Next-1]);
            }
        }
        var doc=next.Document with{Connections=next.Document.Connections.Select(e=>destinations.TryGetValue(e.Id,out Guid target)?e with{ToNodeId=target}:e).ToArray()};
        var edited=CreateIsolatedDraft(doc);_=edited.Compile();
        if(actual.ShopSignalKey is not null&&(ObjectDialogueEdit.Recognize(scene,doc,actual.Owner) is not {} updated||
            updated.Entry!=actual.Entry||updated.ShopSignalKey!=actual.ShopSignalKey||
            !updated.ProtectedShopEffects!.SequenceEqual(actual.ProtectedShopEffects!)))
            throw ObjectDialogueAuthoring.Unavailable();
        Change(doc);
    }
}
