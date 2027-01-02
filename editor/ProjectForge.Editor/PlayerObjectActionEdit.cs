using System.Text.Json;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed record PlayerObjectActionEditRow(Guid Target,Guid Radius,Guid Value,Guid Limit);
internal sealed record PlayerObjectActionEditShape(GraphDocument Source,ForgeSceneManifest Scene,Guid Entry,
    PlayerObjectActionSettings Settings,PlayerObjectActionEditRow[] Rows,Guid? CostGuard,Guid? CostSpend,HashSet<Guid> Nodes)
{
    internal bool Accepts(PlayerObjectActionSettings s)=>s.IsValid&&s.Player==Settings.Player&&s.Targets.SequenceEqual(Settings.Targets)&&
        s.Key==Settings.Key&&s.Button==Settings.Button&&s.CostItem==Settings.CostItem;
}

/// <summary>Recognize only the canonical generated gameplay action. Never recreate its graph or infer a manual branch from a caption.</summary>
internal static class PlayerObjectActionEdit
{
    internal static InvalidOperationException Unavailable()=>new(ProjectItems.L(
        "Структура действия изменена или недоступна. Настройте её в графе.","The action structure changed or is unavailable. Edit it in the graph."));
    private static void Require(bool valid){if(!valid)throw Unavailable();}
    private static string Word(GraphNode n,string field)=>n.Properties[field].ValueKind==JsonValueKind.String?
        n.Properties[field].GetString()??throw Unavailable():throw Unavailable();
    private static int Num(GraphNode n,string field)=>n.Properties[field].TryGetInt32(out int v)?v:throw Unavailable();
    private static Guid Id(GraphNode n,string field)=>SceneGraphDraft.ReadId(n,field)??throw Unavailable();
    internal static PlayerObjectActionEditShape[] Recognize(ForgeSceneManifest scene,GraphDocument? graph,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(graph is null||graph.Nodes.Length>GraphCompiler.MaxGraphNodes||graph.Connections.Length>GraphCompiler.MaxGraphConnections)return [];
        return graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.ReadGameInt&&SceneGraphDraft.ReadValue(n,"source")=="health")
            .Select(n=>RecognizeOne(scene,graph,n,items)).OfType<PlayerObjectActionEditShape>().ToArray();
    }
    private static PlayerObjectActionEditShape? RecognizeOne(ForgeSceneManifest scene,GraphDocument graph,GraphNode read,IReadOnlyList<ForgeItemDefinition> items)
    {
        try
        {
            var nodes=graph.Nodes.ToDictionary(n=>n.Id);var outgoing=graph.Connections.ToLookup(e=>e.FromNodeId);
            var incoming=graph.Connections.ToLookup(e=>e.ToNodeId);var visited=new HashSet<Guid>();var edges=new HashSet<Guid>();
            GraphNode Shape(GraphNode n,string type,params string[] fields)
            {
                Require(visited.Add(n.Id)&&n.NodeTypeId==type&&n.NodeVersion==1&&n.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(fields)&&
                    n.Ports is {} ports&&ports.SequenceEqual(GraphNodeTypes.Ports(type)));
                return n;
            }
            GraphNode Next(GraphNode n,string port="out")
            {
                var links=outgoing[n.Id].Where(e=>e.FromPortId==port).Take(2).ToArray();
                Require(links.Length==1&&links[0].ToPortId=="in");edges.Add(links[0].Id);return nodes[links[0].ToNodeId];
            }
            GraphNode Yes(GraphNode n)=>Next(n,"true");GraphNode No(GraphNode n)=>Next(n,"false");
            GraphNode Shared(GraphNode n,string kind,string key,string op,int amount)
            {Shape(n,kind,"key","operation","value");Require(Word(n,"key")==key&&Word(n,"operation")==op&&Num(n,"value")==amount);return n;}
            GraphNode Check(GraphNode n,string key,string op,int v)=>Shared(n,GraphNodeTypes.BranchSessionInt,key,op,v);
            GraphNode Write(GraphNode n,string key,string op,int v)=>Shared(n,GraphNodeTypes.CommandSessionInt,key,op,v);
            Shape(read,GraphNodeTypes.ReadGameInt,"source","variable_id");Require(Word(read,"source")=="health");Guid local=Id(read,"variable_id");
            var variable=graph.Variables.Single(v=>v.Id==local);Require(variable.DataType=="Int32"&&variable.Exposed!=true&&
                variable.DefaultValue is {} value&&value.TryGetInt32(out int zero)&&zero==0);
            var entries=incoming[read.Id].ToArray();Require(entries.Length is >=1 and <=2);
            string? key=null;Guid? button=null,keyEntry=null,buttonEntry=null;
            foreach(var edge in entries)
            {
                var entry=nodes[edge.FromNodeId];
                if(entry.NodeTypeId==GraphNodeTypes.KeyDown){Shape(entry,GraphNodeTypes.KeyDown,"key");Require(key is null);key=Word(entry,"key");keyEntry=entry.Id;}
                else{Shape(entry,GraphNodeTypes.UiClick,"button_id");Require(button is null);button=Id(entry,"button_id");buttonEntry=entry.Id;}
                Require(Next(entry).Id==read.Id&&graph.Events.Count(e=>e.EntryNodeId==entry.Id&&e.EventTypeId==entry.NodeTypeId&&
                    e.Name==entry.NodeTypeId&&e.PayloadParameters.Length==0)==1);
            }
            var alive=Shape(Next(read),GraphNodeTypes.BranchIntGt,"variable_id","value");Require(Id(alive,"variable_id")==local&&Num(alive,"value")==0);
            var end=Shape(No(alive),GraphNodeTypes.End);var current=Yes(alive);ForgeItemDefinition? item=null;int cost=0;
            Guid? costGuard=null,costSpend=null;var success=end;
            if(current.NodeTypeId==GraphNodeTypes.BranchSessionInt&&Word(current,"operation")=="ge")
            {
                item=items.Single(i=>i.QuantityKey==Word(current,"key"));cost=Num(current,"value");
                Check(current,item.QuantityKey,"ge",cost);Require(No(current).Id==end.Id);costGuard=current.Id;current=Yes(current);
            }
            var rows=new List<PlayerObjectActionEditRow>();int radius=0,effect=0;Guid player=ScenePlayer.Read(scene).Id??throw Unavailable();
            var available=PlayerObjectActionSettings.EligibleTargets(scene);
            while(current.Id!=end.Id)
            {
                Require(rows.Count<PlayerObjectActionSettings.MaximumTargets);
                var target=available.Single(e=>SceneBreakable2D.LatchKey(e.Id)==Word(current,"key"));
                Require(!rows.Any(r=>r.Target==target.Id));Check(current,SceneBreakable2D.LatchKey(target.Id),"eq",0);
                var next=No(current);string state=SceneBreakable2D.DamageKey(target.Id);
                var nonnegative=Check(Yes(current),state,"ge",0);Require(No(nonnegative).Id==next.Id);
                var safe=Check(Yes(nonnegative),state,"lt",int.MaxValue);Require(No(safe).Id==next.Id);
                var near=Shape(Yes(safe),GraphNodeTypes.BranchDistance2D,"entity_id","other_entity_id","radius");
                Require(Id(near,"entity_id")==player&&Id(near,"other_entity_id")==target.Id&&No(near).Id==next.Id);
                var limit=Yes(near);var add=No(limit);int points=Num(add,"value"),r=Num(near,"radius");
                Require(points is >=1 and <=1_000_000&&r is >=1 and <=500);
                Check(limit,state,"ge",int.MaxValue-points);Write(add,state,"add",points);var set=Write(Yes(limit),state,"set",int.MaxValue);
                if(rows.Count==0){radius=r;effect=points;if(item is not null){success=Write(Next(add),item.QuantityKey,"subtract",cost);costSpend=success.Id;Require(Next(success).Id==end.Id);}}
                Require(r==radius&&points==effect&&Next(add).Id==success.Id&&Next(set).Id==success.Id);
                rows.Add(new(target.Id,near.Id,add.Id,limit.Id));current=next;
            }
            var settings=new PlayerObjectActionSettings(player,rows.Select(r=>r.Target).ToArray(),radius,effect,key,button,item,cost);
            Require(settings.IsValid&&visited.Count==3+entries.Length+2*(item is null?0:1)+rows.Count*7);
            Require(graph.Connections.Where(e=>visited.Contains(e.FromNodeId)||visited.Contains(e.ToNodeId)).All(e=>edges.Contains(e.Id))&&
                graph.Events.Where(e=>visited.Contains(e.EntryNodeId)).Select(e=>e.EntryNodeId).ToHashSet().SetEquals(entries.Select(e=>e.FromNodeId))&&
                graph.Events.Count(e=>visited.Contains(e.EntryNodeId))==entries.Length&&SceneGraphDraft.ActionEditUnowned(graph,visited,local));
            bool LocalRef(JsonElement v)=>v.ValueKind switch{JsonValueKind.String=>Guid.TryParse(v.GetString(),out Guid id)&&id==local,
                JsonValueKind.Array=>v.EnumerateArray().Any(LocalRef),JsonValueKind.Object=>v.EnumerateObject().Any(p=>LocalRef(p.Value)),_=>false};
            Require(graph.Nodes.Where(n=>!visited.Contains(n.Id)).All(n=>!n.Properties.Values.Any(LocalRef))&&
                !graph.ExposedParameters.Any(LocalRef)&&!SceneHud.Elements(scene).Any(h=>h.Binding is {Source:HudValueSource.GraphInt,VariableId:var id}&&id==local));
            var trimmed=graph with{Nodes=graph.Nodes.Where(n=>!visited.Contains(n.Id)).ToArray(),Connections=graph.Connections.Where(e=>!edges.Contains(e.Id)).ToArray(),
                Events=graph.Events.Where(e=>!visited.Contains(e.EntryNodeId)).ToArray(),Variables=graph.Variables.Where(v=>v.Id!=local).ToArray()};
            Require(settings.SourcesAvailable(scene,trimmed,items));
            return new(graph,scene,keyEntry??buttonEntry??throw Unavailable(),settings,rows.ToArray(),costGuard,costSpend,visited);
        }
        catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or OverflowException or FormatException or JsonException or GraphDiagnosticException){return null;}
    }
    internal static PlayerObjectActionAuthoring.Prepared Apply(PlayerObjectActionEditShape shape,PlayerObjectActionSettings settings,
        ForgeSceneManifest[] catalog,IReadOnlyList<ForgeItemDefinition> items)
    {
        shape=Recognize(shape.Scene,shape.Source,items).SingleOrDefault(x=>x.Entry==shape.Entry)??throw Unavailable();Require(shape.Accepts(settings));
        var replacements=new Dictionary<Guid,GraphNode>();
        void Value(Guid id,string field,int value){var n=shape.Source.Nodes.Single(n=>n.Id==id);replacements[id]=n with{Properties=new(n.Properties){[field]=JsonSerializer.SerializeToElement(value)}};}
        foreach(var row in shape.Rows){Value(row.Radius,"radius",settings.Radius);Value(row.Value,"value",settings.Damage);Value(row.Limit,"value",int.MaxValue-settings.Damage);}
        if(shape.CostGuard is Guid guard&&shape.CostSpend is Guid spend){Value(guard,"value",settings.Cost);Value(spend,"value",settings.Cost);}
        var document=shape.Source with{Nodes=shape.Source.Nodes.Select(n=>replacements.GetValueOrDefault(n.Id,n)).ToArray()};
        var post=Recognize(shape.Scene,document,items).SingleOrDefault(x=>x.Entry==shape.Entry)??throw Unavailable();
        Require(post.Accepts(settings)&&post.Settings.Radius==settings.Radius&&post.Settings.Damage==settings.Damage&&post.Settings.Cost==settings.Cost&&post.Nodes.SetEquals(shape.Nodes));
        var draft=QuestJournalAuthoring.MakeDraft(shape.Scene,catalog,new(shape.Source,GraphJson.Serialize(shape.Source)));
        draft.ApplyLootDocument(shape.Source,document);return new(draft,shape.Source,shape.Entry);
    }
}

internal sealed partial class SceneGraphDraft
{
    internal static bool ActionEditUnowned(GraphDocument graph,HashSet<Guid> nodes,Guid local)=>
        TryReadObjectRuleOwners(graph,out var owners)&&!owners.Keys.Any(nodes.Contains)&&!ParameterOwners(graph).ContainsKey(local)&&
        graph.Functions.All(raw=>GraphFunction.TryRead(raw,out var f)&&f is not null&&!nodes.Contains(f.EntryNodeId)&&
            !f.Inputs.Concat(f.Outputs).Any(p=>p.Id==local))&&
        ReadLinks(graph).All(l=>!l.Nodes.Values.Any(nodes.Contains)&&!(l.Defaults?.Values.Any(v=>v.Local==local)??false));
}
