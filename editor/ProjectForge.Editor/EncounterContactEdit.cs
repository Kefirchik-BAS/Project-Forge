using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact existing fictional game contact. The event, guards and endpoints are fixed.</summary>
internal sealed record EncounterContactEditShape(ForgeSceneManifest Scene,GraphDocument Source,EncounterContactSettings Settings,
    Guid Entry,Guid Distance,Guid Effect,Guid[] Nodes)
{
    internal bool Accepts(EncounterContactSettings settings)=>settings.IsValid&&
        (settings with{Radius=Settings.Radius,IntervalTicks=Settings.IntervalTicks,Damage=Settings.Damage})==Settings&&
        settings.SourcesAvailable(Scene,WithoutContact());
    private GraphDocument WithoutContact()
    {
        var ids=Nodes.ToHashSet();
        return Source with{Nodes=Source.Nodes.Where(n=>!ids.Contains(n.Id)).ToArray(),
            Events=Source.Events.Where(e=>!ids.Contains(e.EntryNodeId)).ToArray(),
            Connections=Source.Connections.Where(e=>!ids.Contains(e.FromNodeId)&&!ids.Contains(e.ToNodeId)).ToArray()};
    }
}

internal static class EncounterContactEdit
{
    internal static InvalidOperationException Unavailable()=>new(ProjectItems.L(
        "Контакт изменён вручную или его связи неполны. Откройте обычный граф.",
        "Contact has manual changes or incomplete links. Open the ordinary graph."));
    private static void Require(bool value){if(!value)throw Unavailable();}
    private static int Number(GraphNode node,string name)=>node.Properties.TryGetValue(name,out var v)&&
        v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out int n)?n:throw Unavailable();

    internal static EncounterContactEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? source,ForgeSceneEntity npc)
    {
        if(source is null||ScenePlayer.Read(scene).Id is not Guid player||
            SceneDecorBehaviour.Read(npc) is not {Mode:"encounter",IsValid:true} movement)return null;
        try
        {
            var known=EncounterContactSettings.Existing(source).Where(c=>c.Npc==npc.Id).ToArray();
            Require(known.Length==1);
            Guid entry=known[0].Entry;
            Require(NpcRelationshipSettings.TryContact(source,entry,npc.Id,player,movement.StateKey,out _,out Guid endId,
                movement.ActivationKey,healthy:SceneNpcHealth2D.Read(npc).HasValue));
            var nodes=source.Nodes.ToDictionary(n=>n.Id);var timer=nodes[entry];var route=new HashSet<Guid>{entry,endId};
            GraphNode Out(GraphNode from,string port)
            {
                var links=source.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).ToArray();
                Require(links.Length==1&&links[0].ToPortId=="in");
                return nodes[links[0].ToNodeId];
            }
            var node=Out(timer,"out");
            while(node.NodeTypeId==GraphNodeTypes.BranchSessionInt)
            {
                _=Number(node,"value");Require(route.Add(node.Id)&&Out(node,"false").Id==endId);
                node=Out(node,"true");
            }
            var distance=node;Require(route.Add(distance.Id)&&Out(distance,"false").Id==endId);
            node=Out(distance,"true");bool obstacles=node.NodeTypeId==GraphNodeTypes.BranchRay2D;
            if(obstacles)
            {
                Require(route.Add(node.Id)&&Out(node,"true").Id==endId);
                _=Number(node,"layer");_=Number(node,"mask");
                EncounterContactSettings.ValidateObstacleGuards(scene,source);
                node=Out(node,"false");
            }
            var effect=node;Require(route.Add(effect.Id)&&Out(effect,"out").Id==endId);
            Require(!source.Connections.Any(e=>route.Contains(e.FromNodeId)!=route.Contains(e.ToNodeId))&&
                source.Connections.Where(e=>route.Contains(e.FromNodeId)).All(e=>e.ToPortId=="in"));
            var events=source.Events.Where(e=>route.Contains(e.EntryNodeId)).ToArray();
            Require(events.Length==1&&events[0].EntryNodeId==entry&&events[0].EventTypeId==GraphNodeTypes.Timer&&events[0].PayloadParameters.Length==0&&
                SceneGraphDraft.TryReadObjectRuleOwners(source,out var owners)&&!owners.Keys.Any(route.Contains));
            // No other node may hold a graph-local reference to this exact private contour.
            bool Reference(JsonElement v)=>v.ValueKind switch
            {
                JsonValueKind.String=>Guid.TryParse(v.GetString(),out Guid id)&&route.Contains(id),
                JsonValueKind.Array=>v.EnumerateArray().Any(Reference),
                JsonValueKind.Object=>v.EnumerateObject().Any(p=>Reference(p.Value)),_=>false
            };
            Require(source.Nodes.Where(n=>!route.Contains(n.Id)).All(n=>!n.Properties.Values.Any(Reference))&&
                !source.ExposedParameters.Any(Reference)&&!source.Functions.Any(Reference));
            var settings=new EncounterContactSettings(npc.Id,player,Number(distance,"radius"),
                Number(timer,"interval_ticks"),checked(-Number(effect,"value")),movement.ActivationKey,movement.StateKey,obstacles);
            var shape=new EncounterContactEditShape(scene,source,settings,entry,distance.Id,effect.Id,route.ToArray());
            Require(shape.Accepts(settings));
            return shape;
        }
        catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException or KeyNotFoundException or
            OverflowException or FormatException or JsonException or GraphDiagnosticException){return null;}
    }

    /// <summary>Compile the same graph with exactly three numeric literals changed. A single undo restores the source.</summary>
    internal static EncounterContactAuthoring.Prepared Apply(EncounterContactEditShape shape,EncounterContactSettings settings,ForgeSceneManifest[] catalog)
    {
        var npc=shape.Scene.Entities.Single(e=>e.Id==shape.Settings.Npc);
        var verified=Recognize(shape.Scene,shape.Source,npc)??throw Unavailable();
        Require(verified.Entry==shape.Entry&&verified.Accepts(settings));shape=verified;
        var draft=GearEdit.Draft(shape.Scene,catalog,shape.Source);
        draft.SetDestructionTargets(ProjectService.GraphDestructionTargets(shape.Scene));
        if(settings==shape.Settings)return new(draft,shape.Source,shape.Entry);
        var changes=new Dictionary<Guid,(string Field,int Value)>{
            [shape.Entry]=("interval_ticks",settings.IntervalTicks),[shape.Distance]=("radius",settings.Radius),[shape.Effect]=("value",-settings.Damage)};
        var document=shape.Source with{Nodes=shape.Source.Nodes.Select(n=>{
            if(!changes.TryGetValue(n.Id,out var change))return n;
            var properties=new Dictionary<string,JsonElement>(n.Properties){[change.Field]=JsonSerializer.SerializeToElement(change.Value)};
            return n with{Properties=properties};
        }).ToArray()};
        var post=Recognize(shape.Scene,document,npc)??throw Unavailable();
        Require(post.Settings==settings&&post.Entry==shape.Entry&&post.Nodes.ToHashSet().SetEquals(shape.Nodes));
        draft.ApplyGearDocument(shape.Source,document);
        return new(draft,shape.Source,shape.Entry);
    }
}
