using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Read-only, bounded topology of the graph draft already in memory. No graph property values are consulted.</summary>
internal static class LocalAiGraphContext
{
    internal const int MaxBytes=700;
    private const int NodeLimit=256, LinkLimit=512, NodeSampleLimit=10, LinkSampleLimit=12;
    private static readonly HashSet<string> Known=new(SceneGraphDraft.Types,StringComparer.Ordinal);
    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNamingPolicy=JsonNamingPolicy.SnakeCaseLower,
        DefaultIgnoreCondition=JsonIgnoreCondition.WhenWritingNull
    };
    private sealed record NodeHint(int N,string Kind);
    private sealed record LinkHint(int From,string Out,int To);

    /// <summary>Build anonymized graph-local ordinal samples and valid catalog flow edges; omit all IDs, names, properties and metadata.</summary>
    internal static JsonElement Capture(GraphDocument graph,Guid? selected)
    {
        var allNodes=graph.Nodes??[];
        var allLinks=graph.Connections??[];
        var nodes=allNodes.Take(NodeLimit).Where(n=>n is not null).ToArray();
        var links=allLinks.Take(LinkLimit).Where(l=>l is not null).ToArray();
        var groups=nodes.Select((node,index)=>(node,index)).GroupBy(x=>x.node.Id).ToArray();
        // Duplicates and empty IDs have no safe ordinal reference.
        var idMap=groups.Where(g=>g.Key!=Guid.Empty&&g.Count()==1).ToDictionary(g=>g.Key,g=>g.Single().index+1);
        var known=nodes.Select(n=>n.NodeVersion==1&&n.NodeTypeId is string type&&Known.Contains(type)).ToArray();
        int? focus=selected is Guid id&&idMap.TryGetValue(id,out int number)?number:null;
        var validLinks=new List<LinkHint>();
        int unresolved=0;
        var uniqueLinks=new HashSet<(int From,string Out,int To)>();
        foreach(var link in links)
        {
            if(!idMap.TryGetValue(link.FromNodeId,out int from)||!idMap.TryGetValue(link.ToNodeId,out int to)||
                !known[from-1]||!known[to-1]||
                !CatalogPort(nodes[from-1].NodeTypeId,link.FromPortId,"output")||
                !CatalogPort(nodes[to-1].NodeTypeId,link.ToPortId,"input")||
                !uniqueLinks.Add((from,link.FromPortId,to)))
            {unresolved++;continue;}
            validLinks.Add(new(from,link.FromPortId,to));
        }
        // Selected node and immediate neighbors come first; all ordinals are local to this one snapshot.
        var neighbors=focus is int f?validLinks.Where(l=>l.From==f||l.To==f)
            .SelectMany(l=>new[]{l.From,l.To}).ToHashSet():new HashSet<int>();
        var candidates=idMap.Values.OrderByDescending(n=>n==focus).ThenByDescending(neighbors.Contains).ThenBy(n=>n);
        var samples=candidates.Take(NodeSampleLimit).Select(n=>new NodeHint(n,known[n-1]?nodes[n-1].NodeTypeId[6..]:"other")).ToList();
        string Serialize()
        {
            var ids=samples.Select(n=>n.N).ToHashSet();
            var arcs=validLinks.Where(l=>ids.Contains(l.From)&&ids.Contains(l.To)).
                OrderByDescending(l=>l.From==focus||l.To==focus).Take(LinkSampleLimit).ToList();
            while(true)
            {
                string json=JsonSerializer.Serialize(new
                {
                    nodes=allNodes.Length,scanned_nodes=nodes.Length,connections=allLinks.Length,scanned_connections=links.Length,
                    events=graph.Events?.Length??0,variables=graph.Variables?.Length??0,unknown_nodes=known.Count(x=>!x),
                    ambiguous_nodes=nodes.Length-idMap.Count,unresolved_or_unscanned_links=unresolved,
                    selected_node=focus,selected_omitted=selected.HasValue&&!focus.HasValue,
                    sample_nodes=samples,sample_links=arcs,
                    truncated=nodes.Length!=allNodes.Length||links.Length!=allLinks.Length||
                        samples.Count!=allNodes.Length||arcs.Count!=allLinks.Length
                },Options);
                if(Encoding.UTF8.GetByteCount(json)<=MaxBytes||arcs.Count==0)return json;
                arcs.RemoveAt(arcs.Count-1);
            }
        }
        string json=Serialize();
        while(Encoding.UTF8.GetByteCount(json)>MaxBytes&&samples.Count>(focus.HasValue?1:0))
        {
            samples.RemoveAt(samples.Count-1);json=Serialize();
        }
        if(Encoding.UTF8.GetByteCount(json)>MaxBytes)throw new InvalidDataException("Advisor graph context limit.");
        using var parsed=JsonDocument.Parse(json);
        return parsed.RootElement.Clone();
    }

    /// <summary>Validate source/target port names against the fixed trusted catalog, not graph-supplied port declarations.</summary>
    private static bool CatalogPort(string type,string? port,string direction)=>port is not null&&
        GraphNodeTypes.Ports(type).Any(p=>p.Id==port&&p.Direction==direction);
}
