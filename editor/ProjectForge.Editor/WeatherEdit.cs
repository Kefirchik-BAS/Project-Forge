using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact generated weather states. Only names, existing target composition and existing timer duration can change.</summary>
internal sealed record WeatherEditShape(GraphDocument Source,Guid Entry,Guid Caption,WeatherSettings Initial,
    Guid[][] VisualNodes,Guid[] CaptionNodes,Guid? Timer,int WriteCount)
{
    internal bool Accepts(WeatherSettings settings)=>settings.IsValid&&settings.StateKey==Initial.StateKey&&
        settings.States.Length==Initial.States.Length&&settings.Targets.SequenceEqual(Initial.Targets)&&
        settings.CycleSeconds.HasValue==Initial.CycleSeconds.HasValue&&settings.RandomOrder==Initial.RandomOrder;
    internal bool SourcesAvailable(ForgeSceneManifest scene,ProjectSharedKeyReport report)
    {
        if(report.Incomplete||!Initial.Targets.All(WeatherSettings.AvailableObjects(scene,null).Select(e=>e.Id).ToHashSet().Contains))return false;
        var state=report.Rows.SingleOrDefault(r=>r.Key==Initial.StateKey);
        if(state is null||state.ItemName is not null)return false;
        if(!Initial.CycleSeconds.HasValue)return true;
        return state.References.Sum(r=>r.Usage.GraphWrites)==WriteCount&&state.References.All(r=>r.Usage.BehaviourWrites==0&&(r.SceneId==scene.SceneId||r.Usage.GraphWrites==0));
    }
    internal static string NameText(string existing,string name)=>existing.StartsWith("Погода / окружение: ",StringComparison.Ordinal)
        ?"Погода / окружение: "+name:"Weather / scenery: "+name;
    internal ForgeSceneManifest UpdateScene(ForgeSceneManifest scene,WeatherSettings values)
    {
        if(!Accepts(values))throw WeatherAuthoring.Unavailable();
        var hud=SceneHud.Read(scene);
        return SceneHud.Write(scene,hud with{Texts=hud.Texts.Select(t=>t.Id==Caption?t with{Text=NameText(t.Text,values.States[0].Name)}:t).ToArray()});
    }
    internal static bool Same(WeatherSettings a,WeatherSettings b)=>a.StateKey==b.StateKey&&a.CycleSeconds==b.CycleSeconds&&a.RandomOrder==b.RandomOrder&&
        a.States.Length==b.States.Length&&a.States.Zip(b.States).All(pair=>pair.First.Name==pair.Second.Name&&pair.First.Visible.ToHashSet().SetEquals(pair.Second.Visible));
}
internal static class WeatherEdit
{
    internal static WeatherEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? graph)
    {
        if(graph is null||ScenePrimitives3D.Read(scene).Length!=0)return null;
        var texts=SceneHud.Read(scene).Texts.Where(t=>t.Screen==WeatherAuthoring.Screen("")&&t.Binding is null&&!t.HiddenAtStart).ToArray();
        if(texts.Length!=1||SceneHud.Elements(scene).Count(e=>e.Screen==WeatherAuthoring.Screen(""))!=1)return null;
        var shapes=new List<WeatherEditShape>();
        foreach(var fn in graph.Functions.Select(f=>GraphFunction.TryRead(f,out var function)?function:null).OfType<GraphFunction>())
        {
            try{shapes.Add(Read(scene,graph,fn,texts[0].Id,texts[0].Text));}
            catch(Exception e)when(e is InvalidDataException or InvalidOperationException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException){}
        }
        return shapes.Count==1?shapes[0]:null;
    }
    private static WeatherEditShape Read(ForgeSceneManifest scene,GraphDocument graph,GraphFunction fn,Guid caption,string initialText)
    {
        void Require(bool good){if(!good)throw new InvalidDataException();}
        Require(fn.Inputs.Length==0&&fn.Outputs.Length==0);
        var nodes=graph.Nodes.ToDictionary(n=>n.Id);var outgoing=graph.Connections.ToLookup(e=>e.FromNodeId);
        var incoming=graph.Connections.ToLookup(e=>e.ToNodeId);var visited=new HashSet<Guid>();var edges=new HashSet<Guid>();
        GraphNode Shape(GraphNode n,string type,params string[] keys)
        {Require(n.NodeTypeId==type&&n.NodeVersion==1&&n.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(keys));visited.Add(n.Id);return n;}
        GraphNode Next(GraphNode n,string port="out")
        {
            var links=outgoing[n.Id].Where(e=>e.FromPortId==port).Take(2).ToArray();
            Require(links.Length==1&&links[0].ToPortId=="in"&&nodes.ContainsKey(links[0].ToNodeId));
            edges.Add(links[0].Id);return nodes[links[0].ToNodeId];
        }
        Guid Id(GraphNode n,string field)=>SceneGraphDraft.ReadId(n,field)??throw new InvalidDataException();
        int Num(GraphNode n,string field="value")=>n.Properties[field].ValueKind==JsonValueKind.Number&&n.Properties[field].TryGetInt32(out int v)?v:throw new InvalidDataException();
        string Word(GraphNode n,string field)=>n.Properties[field].ValueKind==JsonValueKind.String?n.Properties[field].GetString()??throw new InvalidDataException():throw new InvalidDataException();
        GraphNode T(GraphNode n)=>Next(n,"true");GraphNode F(GraphNode n)=>Next(n,"false");
        var entry=Shape(nodes[fn.EntryNodeId],GraphNodeTypes.FunctionEntry);var cursor=Next(entry);
        string key=Word(cursor,"key");Require(GraphNodeTypes.IsSessionWatchKey(key));
        GraphNode Shared(GraphNode n,string type,string op,int amount)
        {Shape(n,type,"key","operation","value");Require(Word(n,"key")==key&&Word(n,"operation")==op&&Num(n)==amount);return n;}
        GraphNode Call(GraphNode n)
        {Shape(n,GraphNodeTypes.CallFunction,"function_id");Require(Id(n,"function_id")==fn.Id);return n;}
        Guid? ret=null,end=null;
        void Return(GraphNode n){Shape(n,GraphNodeTypes.ReturnFunction);Require(!outgoing[n.Id].Any());if(ret.HasValue)Require(ret.Value==n.Id);else ret=n.Id;}
        void End(GraphNode n){Shape(n,GraphNodeTypes.End);Require(!outgoing[n.Id].Any());if(end.HasValue)Require(end.Value==n.Id);else end=n.Id;}
        var states=new List<WeatherState>();var fields=new List<Guid[]>();var captions=new List<Guid>();Guid[]? targets=null;
        (Guid[] Visuals,Guid[] Visible,string Caption,Guid CaptionNode) Composition(GraphNode first)
        {
            var ids=new List<Guid>();var visible=new List<Guid>();var visualNodes=new List<Guid>();var n=first;
            while(n.NodeTypeId==GraphNodeTypes.SetVisible)
            {
                Shape(n,GraphNodeTypes.SetVisible,"entity_id","visible");Guid id=Id(n,"entity_id");
                Require(ids.Count<WeatherSettings.MaximumTargets&&!ids.Contains(id)&&n.Properties["visible"].ValueKind is JsonValueKind.True or JsonValueKind.False);
                ids.Add(id);visualNodes.Add(n.Id);if(n.Properties["visible"].GetBoolean())visible.Add(id);n=Next(n);
            }
            Require(ids.Count>0&&ids.SequenceEqual(ids.Order()));
            targets??=ids.ToArray();Require(targets.SequenceEqual(ids));
            Shape(n,GraphNodeTypes.SetHudText,"element_id","text");Require(Id(n,"element_id")==caption);Return(Next(n));
            return(visualNodes.ToArray(),visible.ToArray(),Word(n,"text"),n.Id);
        }
        while(cursor.NodeTypeId==GraphNodeTypes.BranchSessionInt)
        {
            Require(states.Count<WeatherSettings.MaximumStates);
            var match=Shared(cursor,GraphNodeTypes.BranchSessionInt,"eq",states.Count);cursor=F(match);
            var data=Composition(T(match));string prefix=data.Caption.StartsWith("Погода / окружение: ",StringComparison.Ordinal)?"Погода / окружение: ":"Weather / scenery: ";
            Require(data.Caption.StartsWith(prefix,StringComparison.Ordinal));
            states.Add(new(data.Caption[prefix.Length..],data.Visible));fields.Add(data.Visuals);captions.Add(data.CaptionNode);
        }
        var unknown=Composition(cursor);Require(unknown.Visible.Length==0&&
            unknown.Caption is "Неизвестное состояние окружения · скрыто" or "Unknown environment state · hidden");
        Require(states.Count>=2&&initialText==WeatherEditShape.NameText(initialText,states[0].Name));
        var eligible=WeatherSettings.AvailableObjects(scene,null).Select(e=>e.Id).ToHashSet();Require(targets!.All(eligible.Contains));
        var watch=Shape(graph.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged&&SceneGraphDraft.ReadValue(n,"key")==key&&
            outgoing[n.Id].Any(e=>nodes.TryGetValue(e.ToNodeId,out var target)&&target.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(target,"function_id")==fn.Id)),
            GraphNodeTypes.SessionIntChanged,"key","change_direction");
        Require(Num(watch,"change_direction")==0);End(Next(Call(Next(watch))));
        // The timer is identified by its exact first shared-state guard, never its position or caption.
        var clocks=graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Timer&&outgoing[n.Id].Any(e=>nodes.TryGetValue(e.ToNodeId,out var target)&&
            target.NodeTypeId==GraphNodeTypes.BranchSessionInt&&SceneGraphDraft.ReadValue(target,"key")==key)).ToArray();
        Require(clocks.Length<=1);Guid? timerId=null;int? seconds=null;bool random=false;Guid roll=Guid.Empty;int writes=0;
        if(clocks.Length==1)
        {
            var timer=Shape(clocks[0],GraphNodeTypes.Timer,"interval_ticks","repeat");timerId=timer.Id;
            int ticks=Num(timer,"interval_ticks");Require(ticks is >=60 and <=36000&&ticks%60==0&&timer.Properties["repeat"].ValueKind==JsonValueKind.True);seconds=ticks/60;
            cursor=Next(timer);random=SceneGraphDraft.ReadValue(cursor,"operation")=="ge";
            if(random)
            {
                var lower=Shared(cursor,GraphNodeTypes.BranchSessionInt,"ge",0);End(F(lower));
                var upper=Shared(T(lower),GraphNodeTypes.BranchSessionInt,"le",states.Count-1);End(F(upper));
                var draw=Shape(T(upper),GraphNodeTypes.RandomInt,"variable_id","value");roll=Id(draw,"variable_id");Require(Num(draw)==states.Count-1);
                var v=graph.Variables.Single(v=>v.Id==roll);Require(v.DataType=="Int32"&&v.Exposed!=true&&v.DefaultValue is {} value&&value.TryGetInt32(out int initial)&&initial==0);
                var skip=Shape(Next(draw),GraphNodeTypes.BranchSessionInt,"key","operation","operand_variable_id");
                Require(Word(skip,"key")==key&&Word(skip,"operation")=="le"&&Id(skip,"operand_variable_id")==roll);
                var inc=Shape(T(skip),GraphNodeTypes.AddInt,"variable_id","value");Require(Id(inc,"variable_id")==roll&&Num(inc)==1);
                var store=Shape(Next(inc),GraphNodeTypes.StoreSessionInt,"key","variable_id");Require(Word(store,"key")==key&&Id(store,"variable_id")==roll&&F(skip).Id==store.Id);
                End(Next(Call(Next(store))));writes=1;
            }
            else
            {
                for(int i=0;i<states.Count;i++)
                {
                    var match=Shared(cursor,GraphNodeTypes.BranchSessionInt,"eq",i);cursor=F(match);
                    var advance=Shared(T(match),GraphNodeTypes.CommandSessionInt,"set",(i+1)%states.Count);End(Next(Call(Next(advance))));writes++;
                }
                End(cursor);
            }
        }
        var startCall=Call(graph.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(n,"function_id")==fn.Id&&!visited.Contains(n.Id)));_=Next(startCall);
        var parent=startCall;var traced=new HashSet<Guid>();
        while(parent.NodeTypeId!=GraphNodeTypes.Start)
        {
            Require(traced.Add(parent.Id));var links=incoming[parent.Id].ToArray();
            Require(links.Length==1&&links[0].FromPortId=="out"&&links[0].ToPortId=="in");if(parent.Id==startCall.Id)edges.Add(links[0].Id);
            parent=nodes[links[0].FromNodeId];Require(!visited.Contains(parent.Id)&&outgoing[parent.Id].Count()==1);
        }
        var owners=SceneGraphDraft.ObjectRuleOwners(graph);Require(!owners.ContainsKey(watch.Id)&&graph.Events.Count(e=>e.EntryNodeId==watch.Id)==1);
        if(timerId is Guid t)Require(!owners.ContainsKey(t)&&graph.Events.Count(e=>e.EntryNodeId==t)==1);
        Require(graph.Events.Where(e=>visited.Contains(e.EntryNodeId)).All(e=>e.EntryNodeId==watch.Id||e.EntryNodeId==timerId));
        Require(graph.Connections.Where(e=>visited.Contains(e.FromNodeId)||visited.Contains(e.ToNodeId)).All(e=>edges.Contains(e.Id)));
        bool PrivateRef(JsonElement v)=>v.ValueKind switch
        {JsonValueKind.String=>Guid.TryParse(v.GetString(),out Guid id)&&(id==caption||roll!=Guid.Empty&&id==roll||id==fn.Id),
            JsonValueKind.Array=>v.EnumerateArray().Any(PrivateRef),JsonValueKind.Object=>v.EnumerateObject().Any(p=>PrivateRef(p.Value)),_=>false};
        Require(graph.Nodes.Where(n=>!visited.Contains(n.Id)).All(n=>!n.Properties.Any(p=>PrivateRef(p.Value))&&
            !((n.NodeTypeId is GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.ParticleBurst)&&SceneGraphDraft.ReadId(n,"entity_id") is Guid target&&targets!.Contains(target))&&
            !(timerId.HasValue&&(n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&SceneGraphDraft.ReadValue(n,"key")==key)));
        var settings=new WeatherSettings(key,states.ToArray(),seconds,random);Require(settings.IsValid&&settings.Targets.SequenceEqual(targets!));
        return new(graph,entry.Id,caption,settings,fields.ToArray(),captions.ToArray(),timerId,writes);
    }
}
