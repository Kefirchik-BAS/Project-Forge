using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Resize both exact visibility branches without replacing retained nodes, the private state or input events.</summary>
    internal bool ResizeHudPanel(ForgeSceneManifest scene,HudPanelEdit shape,Guid[] elements)
    {
        var settings=shape.Initial with{Elements=elements};
        if(!ReferenceEquals(shape.Source,Document)||!settings.IsValid||!elements.All(_hudElements.Contains))throw QuestJournalAuthoring.Unavailable();
        if(shape.Initial.Elements.SequenceEqual(elements))return false;
        var doc=Document;
        var branch=doc.Nodes.Single(n=>n.Id==doc.Connections.Single(e=>e.FromNodeId==shape.Entry&&e.FromPortId=="out").ToNodeId);
        var result=doc.Nodes.Single(n=>shape.Nodes.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.ReturnFunction);
        var old=doc.Nodes.Where(n=>shape.Nodes.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.SetHudVisible).ToArray();
        if(old.Length!=shape.Initial.Elements.Length*2)throw QuestJournalAuthoring.Unavailable();
        var oldIds=old.Select(n=>n.Id).ToHashSet();
        var nodes=new List<GraphNode>();var edges=new List<GraphConnection>();
        var oldEdges=doc.Connections.Where(e=>oldIds.Contains(e.FromNodeId)||oldIds.Contains(e.ToNodeId)).ToArray();
        foreach(bool shown in new[]{true,false})
        {
            var chain=old.Where(n=>n.Properties["visible"].GetBoolean()==shown).ToDictionary(n=>ReadId(n,"element_id")!.Value);
            if(!chain.Keys.ToHashSet().SetEquals(shape.Initial.Elements))throw QuestJournalAuthoring.Unavailable();
            var template=chain[shape.Initial.Elements[0]];
            double x=Math.Max(result.Position.X,chain.Values.Max(n=>n.Position.X))+280;
            Guid previous=branch.Id;string port=shown?"true":"false";
            void Link(Guid target)
            {
                var existing=oldEdges.SingleOrDefault(e=>e.FromNodeId==previous&&e.FromPortId==port&&e.ToNodeId==target&&e.ToPortId=="in");
                edges.Add(existing??new GraphConnection{Id=Guid.NewGuid(),FromNodeId=previous,FromPortId=port,ToNodeId=target,ToPortId="in"});
                previous=target;port="out";
            }
            foreach(Guid id in elements)
            {
                if(!chain.TryGetValue(id,out var node))
                {
                    if(x>100000)throw QuestJournalAuthoring.Unavailable();
                    node=template with{Id=Guid.NewGuid(),Position=Position(x,template.Position.Y),Properties=new Dictionary<string,JsonElement>{["element_id"]=JsonSerializer.SerializeToElement(id),["visible"]=JsonSerializer.SerializeToElement(shown)}};
                    x+=280;
                }
                nodes.Add(node);Link(node.Id);
            }
            Link(result.Id);
        }
        var retained=nodes.Select(n=>n.Id).ToHashSet();
        var removed=oldIds.Where(id=>!retained.Contains(id)).Concat(oldEdges.Where(e=>!edges.Any(a=>a.Id==e.Id)).Select(e=>e.Id)).ToArray();
        if(doc.Metadata is {} metadata&&removed.Any(id=>metadata.GetRawText().Contains(id.ToString("D"),StringComparison.OrdinalIgnoreCase)||metadata.GetRawText().Contains(id.ToString("N"),StringComparison.OrdinalIgnoreCase)))
            throw QuestJournalAuthoring.Unavailable();
        var byId=nodes.ToDictionary(n=>n.Id);
        var candidate=doc with{Nodes=doc.Nodes.Where(n=>!oldIds.Contains(n.Id)||byId.ContainsKey(n.Id)).Select(n=>byId.GetValueOrDefault(n.Id,n)).Concat(nodes.Where(n=>!oldIds.Contains(n.Id))).ToArray(),
            Connections=doc.Connections.Where(e=>!oldIds.Contains(e.FromNodeId)&&!oldIds.Contains(e.ToNodeId)).Concat(edges).ToArray()};
        var check=CreateIsolatedDraft(candidate);_=check.Compile();
        var actual=check.HudPanelEdits(scene).SingleOrDefault(p=>p.Function==shape.Function&&p.Entry==shape.Entry);
        if(actual is null||actual.State!=shape.State||actual.Initial.ToggleKey!=shape.Initial.ToggleKey||actual.Initial.OpenButton!=shape.Initial.OpenButton||actual.Initial.CloseButton!=shape.Initial.CloseButton||actual.Initial.InitiallyVisible!=shape.Initial.InitiallyVisible||!actual.Initial.Elements.SequenceEqual(elements))throw QuestJournalAuthoring.Unavailable();
        Change(candidate);return true;
    }
}
