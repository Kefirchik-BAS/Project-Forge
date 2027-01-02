using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Two mirrored authored conditions; identity and activation links remain unchanged.</summary>
internal sealed record NpcRelationshipEditShape(ForgeSceneManifest Scene,GraphDocument Source,NpcRelationshipSettings Settings,
    Guid Entry,Guid StartBranch,Guid WatchBranch)
{
    internal bool Accepts(NpcRelationshipSettings next)=>next.IsValid&&next.Npc==Settings.Npc&&
        next.Reputation==Settings.Reputation&&next.Activation==Settings.Activation;
}
internal static class NpcRelationshipEdit
{
    internal static InvalidOperationException Unavailable()=>new(ProjectItems.L(
        "Структура отношения изменена или общий параметр занят. Используйте обычный граф.",
        "The relationship structure has changed or its shared value is occupied. Use the ordinary graph."));
    private static void Require(bool ok){if(!ok)throw Unavailable();}
    private static string Value(GraphNode n,string name)=>n.Properties.TryGetValue(name,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()!:throw Unavailable();
    private static int Number(GraphNode n,string name)=>n.Properties.TryGetValue(name,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out int x)?x:throw Unavailable();

    internal static NpcRelationshipEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? graph,ForgeSceneEntity npc)
    {
        if(graph is null||SceneDecorBehaviour.Read(npc) is not {Mode:"encounter",IsValid:true,ActivationKey.Length:>0} movement||
            !npc.Enabled||npc.PrefabInstance is not null||SceneBox2D.Read(npc) is not null||ScenePrimitives3D.Read(scene).Length!=0||
            ScenePlayer.Read(scene).Id is not Guid player||player==npc.Id||!scene.Entities.Any(e=>e.Id==player&&e.Enabled&&SceneBox2D.Read(e) is {IsTrigger:false}))return null;
        try
        {
            Guid watchId=NpcRelationshipSettings.Existing(graph,npc)??throw Unavailable();
            var nodes=graph.Nodes.ToDictionary(n=>n.Id);
            var incoming=graph.Connections.ToLookup(e=>e.ToNodeId);
            var outgoing=graph.Connections.ToLookup(e=>e.FromNodeId);
            GraphNode Out(GraphNode from,string port)
            {
                var links=outgoing[from.Id].Where(e=>e.FromPortId==port).ToArray();
                Require(links.Length==1&&links[0].ToPortId=="in");return nodes[links[0].ToNodeId];
            }
            var watch=nodes[watchId];
            Require(watch.Properties.Count==2&&Number(watch,"change_direction")==0&&incoming[watchId].Count()==0&&outgoing[watchId].Count()==1);
            string reputation=Value(watch,"key");
            var branch=Out(watch,"out");
            Require(branch.NodeTypeId==GraphNodeTypes.BranchSessionInt);
            string operation=Value(branch,"operation");int threshold=Number(branch,"value");
            var settings=new NpcRelationshipSettings(npc.Id,reputation,movement.ActivationKey,operation,threshold);
            Require(settings.IsValid);
            (GraphNode On,GraphNode Off,GraphNode Done) Route(GraphNode gate)
            {
                Require(gate.NodeTypeId==GraphNodeTypes.BranchSessionInt&&gate.Properties.Count==3&&
                    Value(gate,"key")==reputation&&Value(gate,"operation")==operation&&Number(gate,"value")==threshold&&outgoing[gate.Id].Count()==2);
                GraphNode Writer(string port,int expected)
                {
                    var n=Out(gate,port);
                    Require(n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&n.Properties.Count==3&&Value(n,"key")==settings.Activation&&
                        Value(n,"operation")=="set"&&Number(n,"value")==expected&&incoming[n.Id].Count()==1&&outgoing[n.Id].Count()==1);
                    return n;
                }
                var on=Writer("true",1);var off=Writer("false",0);var done=Out(on,"out");
                Require(on.Id!=off.Id&&Out(off,"out").Id==done.Id);
                return(on,off,done);
            }
            var w=Route(branch);
            Require(incoming[branch.Id].Count()==1&&w.Done.NodeTypeId==GraphNodeTypes.End&&w.Done.Properties.Count==0&&
                incoming[w.Done.Id].Count()==2&&outgoing[w.Done.Id].Count()==0);
            bool Writes(GraphNode n)=>(n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&
                SceneGraphDraft.ReadValue(n,"key")==settings.Activation;
            var writers=graph.Nodes.Where(Writes).Select(n=>n.Id).ToHashSet();
            Require(writers.Count==4&&writers.Contains(w.On.Id)&&writers.Contains(w.Off.Id));
            var other=nodes[writers.Single(id=>id!=w.On.Id&&id!=w.Off.Id&&Number(nodes[id],"value")==1)];
            var startBranch=nodes[incoming[other.Id].Single().FromNodeId];var a=Route(startBranch);
            Require(writers.SetEquals(new[]{w.On.Id,w.Off.Id,a.On.Id,a.Off.Id})&&startBranch.Id!=branch.Id&&a.Done.Id!=w.Done.Id);
            var owned=new[]{watchId,branch.Id,w.On.Id,w.Off.Id,w.Done.Id,startBranch.Id,a.On.Id,a.Off.Id}.ToHashSet();
            Require(owned.Count==8&&!owned.Contains(a.Done.Id)&&SceneGraphDraft.TryReadObjectRuleOwners(graph,out var owners)&&!owners.Keys.Any(owned.Contains));
            var registered=graph.Events.Where(e=>owned.Contains(e.EntryNodeId)).ToArray();
            Require(registered.Length==1&&registered[0].EntryNodeId==watchId&&registered[0].EventTypeId==GraphNodeTypes.SessionIntChanged&&registered[0].PayloadParameters.Length==0);

            // The startup condition must be reached only from Start, on every preceding flow path.
            // Subsequent generators may prepend more ordinary Start routes, including converging branches.
            var start=graph.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start);
            var ancestors=new HashSet<Guid>{startBranch.Id};var pending=new Stack<Guid>();pending.Push(startBranch.Id);
            while(pending.TryPop(out Guid id))
                foreach(var edge in incoming[id])
                {
                    Require(edge.ToPortId=="in"&&!owned.Contains(edge.FromNodeId));
                    if(ancestors.Add(edge.FromNodeId))pending.Push(edge.FromNodeId);
                }
            Require(ancestors.Contains(start.Id)&&incoming[start.Id].Count()==0&&ancestors.Where(id=>id!=startBranch.Id).All(id=>
                (id==start.Id||!SceneGraphDraft.IsEvent(nodes[id].NodeTypeId)&&nodes[id].NodeTypeId!=GraphNodeTypes.FunctionEntry)&&
                (id==start.Id||incoming[id].Any())&&outgoing[id].Any()&&outgoing[id].All(e=>ancestors.Contains(e.ToNodeId))));
            Require(graph.Events.Where(e=>ancestors.Contains(e.EntryNodeId)).Count()==1&&
                graph.Events.Any(e=>e.EntryNodeId==start.Id&&e.EventTypeId==GraphNodeTypes.Start));
            // No outside graph-local references to the authored condition contour.
            bool Reference(JsonElement v)=>v.ValueKind switch
            {
                JsonValueKind.String=>Guid.TryParse(v.GetString(),out Guid id)&&owned.Contains(id),
                JsonValueKind.Array=>v.EnumerateArray().Any(Reference),
                JsonValueKind.Object=>v.EnumerateObject().Any(p=>Reference(p.Value)),_=>false
            };
            Require(graph.Nodes.Where(n=>!owned.Contains(n.Id)).All(n=>!n.Properties.Values.Any(Reference))&&
                !graph.ExposedParameters.Any(Reference)&&!graph.Functions.Any(Reference));
            return new(scene,graph,settings,watchId,startBranch.Id,branch.Id);
        }
        catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException or KeyNotFoundException or
            OverflowException or FormatException or JsonException or GraphDiagnosticException){return null;}
    }

    internal static bool SourcesAvailable(NpcRelationshipEditShape shape,ProjectSharedKeyReport report)
    {
        if(report.Incomplete)return false;
        var npc=shape.Scene.Entities.Single(e=>e.Id==shape.Settings.Npc);
        if(!NpcRelationshipSettings.Choices(report,npc).Contains(shape.Settings.Reputation,StringComparer.Ordinal))return false;
        var row=report.Rows.SingleOrDefault(r=>r.Key==shape.Settings.Activation);
        return row is not null&&row.ItemName is null&&row.References.All(r=>r.SceneId==shape.Scene.SceneId&&r.Usage.BehaviourWrites==0)&&
            row.References.Sum(r=>r.Usage.BehaviourReads)==1&&row.References.Sum(r=>r.Usage.GraphWrites)==4;
    }

    internal static NpcRelationshipAuthoring.Prepared Apply(NpcRelationshipEditShape shape,NpcRelationshipSettings settings,ForgeSceneManifest[] catalog)
    {
        var npc=shape.Scene.Entities.Single(e=>e.Id==shape.Settings.Npc);
        var verified=Recognize(shape.Scene,shape.Source,npc)??throw Unavailable();
        Require(verified.Entry==shape.Entry&&verified.Accepts(settings));shape=verified;
        var draft=GearEdit.Draft(shape.Scene,catalog,shape.Source);
        draft.SetDestructionTargets(ProjectService.GraphDestructionTargets(shape.Scene));
        if(settings==shape.Settings)return new(draft,shape.Source,shape.Source,shape.Entry,shape.Settings.Activation);
        var document=shape.Source with{Nodes=shape.Source.Nodes.Select(node=>{
            if(node.Id!=shape.StartBranch&&node.Id!=shape.WatchBranch)return node;
            var props=new Dictionary<string,JsonElement>(node.Properties){
                ["operation"]=JsonSerializer.SerializeToElement(settings.Operation),["value"]=JsonSerializer.SerializeToElement(settings.Threshold)};
            return node with{Properties=props};
        }).ToArray()};
        var post=Recognize(shape.Scene,document,npc)??throw Unavailable();
        Require(post.Settings==settings&&post.Entry==shape.Entry&&post.StartBranch==shape.StartBranch&&post.WatchBranch==shape.WatchBranch);
        draft.ApplyGearDocument(shape.Source,document);
        return new(draft,shape.Source,document,shape.Entry,shape.Settings.Activation);
    }
}
