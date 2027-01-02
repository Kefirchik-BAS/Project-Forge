using System.Text.Json;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact literal nodes for one existing weighted outcome.</summary>
internal sealed record LootOfferEdit(LootOffer Offer,Guid Room,Guid? Cutoff,Guid Give,Guid Notice);
internal sealed record LootEditShape(GraphDocument Source,LootPlan Plan,Guid Entry,Guid Draw,Guid Roll,LootOfferEdit[] Rows,HashSet<Guid> Nodes)
{
    internal LootSettings Settings=>Plan.Settings;
    internal bool Accepts(LootSettings settings)=>settings.IsValid&&settings.Offers.Length==Settings.Offers.Length&&
        (settings.EmptyWeight>0)==(Settings.EmptyWeight>0)&&settings.Offers.Select(o=>o.Item).SequenceEqual(Settings.Offers.Select(o=>o.Item));
}
internal sealed record LootEditResult(LootPlan Plan,SceneGraphDraft Draft,GraphDocument Baseline,GraphDocument Expected,Guid Entry);

internal static class LootEdit
{
    internal static InvalidOperationException Unavailable()=>new(LootAuthoring.L(
        "Эта таблица добычи изменена вручную либо связана с неизвестной логикой. Мастер не заменяет её структуру.",
        "This loot table has manual changes or unknown links. The editor does not replace its structure."));
    private static void Require(bool valid){if(!valid)throw Unavailable();}
    private static string Word(GraphNode n,string field)=>n.Properties[field].ValueKind==JsonValueKind.String?
        n.Properties[field].GetString()??throw Unavailable():throw Unavailable();
    private static int Num(GraphNode n,string field)=>n.Properties[field].ValueKind==JsonValueKind.Number&&n.Properties[field].TryGetInt32(out int v)?v:throw Unavailable();
    private static Guid Id(GraphNode n,string field)=>SceneGraphDraft.ReadId(n,field)??throw Unavailable();
    private static GraphNode One(IEnumerable<GraphNode> list)=>list.Take(2).ToArray() is [var n]?n:throw Unavailable();
    private static bool Text(string actual,string ru,string en)=>actual==ru||actual==en;
    private static string Notice(LootOffer offer,bool english)=>(english?"Found: ":"Найдено: ")+offer.Item.Name+" × "+offer.Amount;

    /// <summary>Recognize the exact one-shot, all-capacities-before-draw generated route and its Start restore diamond.
    /// No metadata/name guessing or inference from a random node alone.</summary>
    internal static LootEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? graph,Guid owner,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(graph is null)return null;
        try
        {
            string flag=CollectibleScriptSettings.FlagKey(owner);
            var entity=scene.Entities.Single(e=>e.Id==owner);
            bool afterDefeat=LootAuthoring.IsDefeatSource(entity);
            var nodes=graph.Nodes.ToDictionary(n=>n.Id);var outgoing=graph.Connections.ToLookup(e=>e.FromNodeId);
            var incoming=graph.Connections.ToLookup(e=>e.ToNodeId);
            var recognized=new HashSet<Guid>();var edges=new HashSet<Guid>();var owners=SceneGraphDraft.ObjectRuleOwners(graph);
            GraphNode Shape(GraphNode n,string type,params string[] fields)
            {Require(n.NodeTypeId==type&&n.NodeVersion==1&&n.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(fields));recognized.Add(n.Id);return n;}
            GraphConnection Edge(GraphNode n,string port="out")
            {
                var links=outgoing[n.Id].Where(e=>e.FromPortId==port).Take(2).ToArray();
                Require(links.Length==1&&links[0].ToPortId=="in"&&nodes.ContainsKey(links[0].ToNodeId));edges.Add(links[0].Id);return links[0];
            }
            GraphNode Next(GraphNode n,string port="out")=>nodes[Edge(n,port).ToNodeId];
            GraphNode Yes(GraphNode n)=>Next(n,"true");
            GraphNode No(GraphNode n)=>Next(n,"false");
            GraphNode Shared(GraphNode n,string type,string key,string operation,int value)
            {Shape(n,type,"key","operation","value");Require(Word(n,"key")==key&&Word(n,"operation")==operation&&Num(n,"value")==value);return n;}
            GraphNode Check(GraphNode n,string key,string op,int amount)=>Shared(n,GraphNodeTypes.BranchSessionInt,key,op,amount);
            GraphNode Mark(GraphNode n)=>Shared(n,GraphNodeTypes.CommandSessionInt,flag,"set",1);
            GraphNode Hide(GraphNode n)
            {Shape(n,GraphNodeTypes.SetVisible,"entity_id","visible");Require(Id(n,"entity_id")==owner&&n.Properties["visible"].ValueKind==JsonValueKind.False);return n;}
            Guid? end=null;
            void End(GraphNode n)
            {Shape(n,GraphNodeTypes.End);Require(!outgoing[n.Id].Any());if(end.HasValue)Require(end.Value==n.Id);else end=n.Id;}
            void Message(GraphNode n,string ru,string en)
            {Shape(n,GraphNodeTypes.Message,"text");Require(Text(Word(n,"text"),ru,en));End(Next(n));}
            GraphNode entry;
            if(afterDefeat)
            {
                entry=Shape(One(graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Timer&&owners.GetValueOrDefault(n.Id)==owner&&
                    outgoing[n.Id].Any(e=>e.FromPortId=="out"&&nodes.TryGetValue(e.ToNodeId,out var guard)&&
                        SceneGraphDraft.ReadValue(guard,"key")==flag))),GraphNodeTypes.Timer,"interval_ticks","repeat");
                Require(Num(entry,"interval_ticks") is >=31 and <=60&&entry.Properties["repeat"].ValueKind==JsonValueKind.True);
            }
            else entry=Shape(One(graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==owner)),
                GraphNodeTypes.TriggerEnter,"entity_id");
            Require(owners.GetValueOrDefault(entry.Id)==owner&&graph.Events.Count(e=>e.EntryNodeId==entry.Id&&e.EventTypeId==entry.NodeTypeId)==1);
            var unused=Check(Next(entry),flag,"eq",0);End(No(unused));
            var current=Yes(unused);
            if(afterDefeat)
            {
                var defeated=Check(current,SceneBreakable2D.LatchKey(owner),"eq",1);End(No(defeated));current=Yes(defeated);
            }
            // Every candidate is checked, in authored order, before ANY draw/flag mutation.
            var guards=new List<(ForgeItemDefinition Item,int Amount,Guid Room)>();Guid? full=null;
            while(current.NodeTypeId==GraphNodeTypes.BranchSessionInt)
            {
                Require(guards.Count<LootSettings.MaximumOffers);
                string key=Word(current,"key");var item=items.Single(i=>i.QuantityKey==key);
                Check(current,key,"ge",0);
                var nonnegativeFail=No(current);
                if(full.HasValue)Require(full.Value==nonnegativeFail.Id);else full=nonnegativeFail.Id;
                if(afterDefeat)End(nonnegativeFail);
                else Message(nonnegativeFail,"Освободите место для любого возможного предмета.","Make room for every possible item first.");
                var room=Yes(current);long amount=(long)(item.Capacity??int.MaxValue)-Num(room,"value");
                Require(amount is >=1 and <=1_000_000&&amount<=(item.Capacity??int.MaxValue));
                Check(room,key,"le",(item.Capacity??int.MaxValue)-(int)amount);Require(No(room).Id==nonnegativeFail.Id);
                guards.Add((item,(int)amount,room.Id));current=Yes(room);
            }
            Require(guards.Count is >=1 and <=LootSettings.MaximumOffers&&guards.Select(g=>g.Item.Id).Distinct().Count()==guards.Count);
            var draw=Shape(current,GraphNodeTypes.RandomInt,"variable_id","value");Guid roll=Id(draw,"variable_id");int total=Num(draw,"value");
            Require(total is >=1 and <=1_000_000&&graph.Variables.Any(v=>v.Id==roll&&v.DataType=="Int32"&&v.Exposed!=true&&
                v.DefaultValue is {} value&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int zero)&&zero==0));
            current=Next(draw);int floor=0;var rows=new List<LootOfferEdit>();
            for(int i=0;i<guards.Count;i++)
            {
                var guard=guards[i];GraphNode? cutoff=null;bool last=i==guards.Count-1;
                if(current.NodeTypeId==GraphNodeTypes.BranchIntLt)
                {
                    cutoff=Shape(current,GraphNodeTypes.BranchIntLt,"variable_id","value");Require(Id(cutoff,"variable_id")==roll);
                }
                else Require(last);
                int ceiling=cutoff is null?total:Num(cutoff,"value");
                Require(ceiling>floor&&ceiling<=total&&(!last||cutoff is null||ceiling<total));
                var offer=new LootOffer(guard.Item,guard.Amount,ceiling-floor);Require(offer.IsValid);
                var mark=Mark(cutoff is null?current:Yes(cutoff));
                var give=Shared(Next(mark),GraphNodeTypes.CommandSessionInt,offer.Item.QuantityKey,"add",offer.Amount);
                var notice=afterDefeat?Next(give):Next(Hide(Next(give)));Message(notice,Notice(offer,false),Notice(offer,true));
                rows.Add(new(offer,guard.Room,cutoff?.Id,give.Id,notice.Id));floor=ceiling;
                if(cutoff is not null)current=No(cutoff);
            }
            int empty=total-floor;
            if(rows[^1].Cutoff.HasValue)
            {
                Require(empty>0);var mark=Mark(current);Message(afterDefeat?Next(mark):Next(Hide(Next(mark))),"Ничего не найдено.","Nothing found.");
            }
            else Require(empty==0);
            var settings=new LootSettings(rows.Select(r=>r.Offer).ToArray(),empty);Require(settings.IsValid&&settings.TotalWeight==total);
            var plan=LootAuthoring.Create(scene,owner,settings);Require(plan.AfterDefeat==afterDefeat);
            var literals=rows.SelectMany(r=>new Guid?[]{r.Room,r.Cutoff,r.Give,r.Notice}).OfType<Guid>().Append(draw.Id).ToArray();
            Require(literals.Distinct().Count()==literals.Length);

            if(!afterDefeat)
            {
                // Restore must really be executed from Start, not just exist somewhere in the graph.
                var restore=One(graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&SceneGraphDraft.ReadValue(n,"key")==flag&&
                    SceneGraphDraft.ReadValue(n,"operation")=="eq"&&SceneGraphDraft.ReadValue(n,"value")=="1"));
                Check(restore,flag,"eq",1);var restoreHide=Hide(Yes(restore));var continuation=No(restore);
                Require(Next(restoreHide).Id==continuation.Id&&!recognized.Contains(continuation.Id));
                var start=One(graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Start));
                Require(start.Properties.Count==0&&graph.Events.Count(e=>e.EntryNodeId==start.Id&&e.EventTypeId==GraphNodeTypes.Start)==1&&!owners.ContainsKey(start.Id));
                var seen=new HashSet<Guid>();GraphNode position=start;var allowedIncoming=new HashSet<Guid>();
                // Before the exact restore, allow linear Start additions and the known preceding pickup restore diamonds.
                // Every path through those diamonds reconverges; unknown divergent paths fail closed.
                GraphConnection StartupEdge(GraphNode n,string port)
                {
                    var links=outgoing[n.Id].Where(e=>e.FromPortId==port).Take(2).ToArray();
                    Require(links.Length==1&&links[0].ToPortId=="in"&&nodes.ContainsKey(links[0].ToNodeId));return links[0];
                }
                while(position.Id!=restore.Id)
                {
                    Require(seen.Add(position.Id)&&!recognized.Contains(position.Id)&&incoming[position.Id].Select(e=>e.Id).ToHashSet().SetEquals(allowedIncoming));
                    if(position.NodeTypeId==GraphNodeTypes.BranchSessionInt&&position.Properties.Count==3&&
                        SceneGraphDraft.ReadValue(position,"operation")=="eq"&&SceneGraphDraft.ReadValue(position,"value")=="1")
                    {
                        var yes=StartupEdge(position,"true");var no=StartupEdge(position,"false");var priorHide=nodes[yes.ToNodeId];
                        Require(outgoing[position.Id].Count()==2&&priorHide.NodeTypeId==GraphNodeTypes.SetVisible&&priorHide.Properties.Count==2&&
                            priorHide.Properties.TryGetValue("visible",out var visible)&&visible.ValueKind==JsonValueKind.False&&
                            SceneGraphDraft.ReadId(priorHide,"entity_id") is Guid other&&SceneGraphDraft.ReadValue(position,"key")==CollectibleScriptSettings.FlagKey(other)&&
                            incoming[priorHide.Id].Select(e=>e.Id).ToHashSet().SetEquals(new[]{yes.Id})&&seen.Add(priorHide.Id)&&!recognized.Contains(priorHide.Id));
                        var merged=StartupEdge(priorHide,"out");Require(outgoing[priorHide.Id].Count()==1&&merged.ToNodeId==no.ToNodeId);
                        allowedIncoming=[no.Id,merged.Id];position=nodes[no.ToNodeId];
                    }
                    else
                    {
                        Require(position.Id==start.Id||!SceneGraphDraft.IsEvent(position.NodeTypeId)&&
                            position.NodeTypeId is not (GraphNodeTypes.FunctionEntry or GraphNodeTypes.ReturnFunction or GraphNodeTypes.Win or GraphNodeTypes.Lose or GraphNodeTypes.ChangeScene)&&
                            GraphNodeTypes.Ports(position.NodeTypeId).Count(p=>p.Direction=="output")==1);
                        var next=StartupEdge(position,"out");Require(outgoing[position.Id].Count()==1);
                        allowedIncoming=[next.Id];position=nodes[next.ToNodeId];
                    }
                }
                Require(incoming[restore.Id].Select(e=>e.Id).ToHashSet().SetEquals(allowedIncoming));
                edges.UnionWith(allowedIncoming);
            }
            Require(graph.Connections.Where(e=>recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId)).All(e=>edges.Contains(e.Id))&&
                graph.Events.Where(e=>recognized.Contains(e.EntryNodeId)).Select(e=>e.EntryNodeId).SequenceEqual(new[]{entry.Id})&&
                owners.Keys.Where(recognized.Contains).SequenceEqual(new[]{entry.Id})&&
                graph.Functions.All(raw=>GraphFunction.TryRead(raw,out var f)&&f is not null&&!recognized.Contains(f.EntryNodeId)));
            bool RollOrFlag(JsonElement value)=>value.ValueKind switch
            {
                JsonValueKind.String=>value.GetString()==flag||Guid.TryParse(value.GetString(),out Guid id)&&id==roll,
                JsonValueKind.Array=>value.EnumerateArray().Any(RollOrFlag),
                JsonValueKind.Object=>value.EnumerateObject().Any(p=>RollOrFlag(p.Value)),_=>false
            };
            Require(graph.Nodes.Where(n=>!recognized.Contains(n.Id)).All(n=>
                !(!afterDefeat&&(n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit or GraphNodeTypes.SetVisible)&&
                    SceneGraphDraft.ReadId(n,"entity_id")==owner)&&!n.Properties.Any(p=>RollOrFlag(p.Value)))&&
                !SceneHud.Elements(scene).Any(h=>h.Binding is {Source:HudValueSource.GraphInt,VariableId:var id}&&id==roll||
                    h.Binding is {Source:HudValueSource.SessionInt,SessionKey:var key}&&key==flag));
            return new(graph,plan,entry.Id,draw.Id,roll,rows.ToArray(),recognized);
        }
        catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or OverflowException or FormatException or JsonException)
        {return null;}
    }

    internal static bool SourcesAvailable(LootEditShape shape,ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items)=>
        shape.Settings.SourcesAvailable(report,items);

    internal static LootEditResult Apply(LootEditShape shape,LootSettings settings,ForgeSceneManifest[] catalog,IReadOnlyList<ForgeItemDefinition> items)
    {
        Require(shape.Accepts(settings));
        var verified=Recognize(shape.Plan.Scene,shape.Source,shape.Plan.Owner,items)??throw Unavailable();
        Require(verified.Accepts(settings)&&verified.Entry==shape.Entry);shape=verified;
        var replacements=new Dictionary<Guid,GraphNode>();GraphNode Original(Guid id)=>shape.Source.Nodes.Single(n=>n.Id==id);
        void Value(Guid id,int amount)
        {var n=Original(id);replacements[id]=n with{Properties=new(n.Properties){["value"]=JsonSerializer.SerializeToElement(amount)}};}
        Value(shape.Draw,settings.TotalWeight);int ceiling=0;
        for(int i=0;i<shape.Rows.Length;i++)
        {
            var row=shape.Rows[i];var offer=settings.Offers[i];
            Value(row.Room,offer.Capacity-offer.Amount);Value(row.Give,offer.Amount);
            ceiling+=offer.Weight;if(row.Cutoff is Guid cutoff)Value(cutoff,ceiling);
            var notice=Original(row.Notice);bool english=Word(notice,"text")==Notice(row.Offer,true);
            replacements[notice.Id]=notice with{Properties=new(notice.Properties){["text"]=JsonSerializer.SerializeToElement(Notice(offer,english))}};
        }
        var document=shape.Source with{Nodes=shape.Source.Nodes.Select(n=>replacements.GetValueOrDefault(n.Id,n)).ToArray()};
        var post=Recognize(shape.Plan.Scene,document,shape.Plan.Owner,items)??throw Unavailable();
        Require(post.Settings.EmptyWeight==settings.EmptyWeight&&post.Settings.Offers.SequenceEqual(settings.Offers)&&post.Entry==shape.Entry&&post.Nodes.SetEquals(shape.Nodes));
        var scene=shape.Plan.Scene;var c=ProjectService.GraphColliderTargets(scene);var a=ProjectService.GraphAnimationTargets(scene);
        var draft=new SceneGraphDraft(shape.Source,c.Triggers,ProjectService.GraphSceneTargets(scene,catalog),ProjectService.GraphEntities(scene),
            ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),a.Animations,a.Clips,c.Dynamic,c.Solid,c.Angular,
            ProjectService.GraphTransformTargets(scene),ProjectService.GraphLights(scene),ProjectService.GraphEmitters(scene),
            ProjectService.GraphObjects3D(scene),ProjectService.GraphDynamicBodies3D(scene),ProjectService.GraphPhysicalBodies3D(scene),
            ProjectService.GraphPositionTargets3D(scene),a.Markers,ProjectService.GraphHudTexts(scene),ProjectService.GraphBehaviourKinds(scene),nativeSensors:c.NativeSensors);
        draft.SetDestructionTargets(ProjectService.GraphDestructionTargets(scene));
        draft.ApplyLootDocument(shape.Source,document);
        return new(shape.Plan with{Settings=settings},draft,shape.Source,document,shape.Entry);
    }

    internal static void RequireActions(GraphDocument document,LootEditResult result,IReadOnlyList<ForgeItemDefinition> items)
    {
        var actual=Recognize(result.Plan.Scene,document,result.Plan.Owner,items)??throw Unavailable();
        var expected=Recognize(result.Plan.Scene,result.Expected,result.Plan.Owner,items)??throw Unavailable();
        var nodes=document.Nodes.ToDictionary(n=>n.Id);
        Require(actual.Entry==expected.Entry&&actual.Settings.EmptyWeight==expected.Settings.EmptyWeight&&actual.Settings.Offers.SequenceEqual(expected.Settings.Offers)&&
            actual.Nodes.SetEquals(expected.Nodes)&&document.Nodes.Length==result.Expected.Nodes.Length&&result.Expected.Nodes.All(n=>nodes.TryGetValue(n.Id,out var current)&&
                current.NodeTypeId==n.NodeTypeId&&current.NodeVersion==n.NodeVersion&&current.Properties.Count==n.Properties.Count&&
                n.Properties.All(p=>current.Properties.TryGetValue(p.Key,out var value)&&value.GetRawText()==p.Value.GetRawText()))&&
            document.Connections.ToHashSet().SetEquals(result.Expected.Connections));
    }
}

internal sealed partial class SceneGraphDraft
{
    internal void ApplyLootDocument(GraphDocument source,GraphDocument document)
    {
        if(!ReferenceEquals(source,Document))throw LootEdit.Unavailable();
        _=CreateIsolatedDraft(document).Compile();Change(document);
    }
}
