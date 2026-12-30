using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact external participants in detached object-pair events; names are display hints, not identity.</summary>
internal static class GraphObjectScriptPairBindings
{
    internal const string MetadataKey="forge_script_pair_slots_v1";
    internal sealed record Use(string Type,bool OwnerFirst);
    internal sealed record Slot(Guid Source,Use[] Uses,string Caption);

    /// <summary>Each event has exactly one Self and one symbolic counterpart, reused by all related events.</summary>
    internal static Slot[] Slots(IEnumerable<GraphNode> nodes,IReadOnlyDictionary<Guid,string>? captions=null)
    {
        var self=GraphObjectScriptPackageFile.Self;
        return nodes.Where(n=>GraphNodeTypes.IsPairEvent(n.NodeTypeId)).Select(n=>
        {
            if(SceneGraphDraft.ReadId(n,"entity_id") is not Guid first||SceneGraphDraft.ReadId(n,"other_entity_id") is not Guid second||
                first==Guid.Empty||second==Guid.Empty||(first==self)==(second==self))
                throw GraphObjectScriptPackageFile.Invalid();
            return (Other:first==self?second:first,Role:new Use(n.NodeTypeId,first==self));
        }).GroupBy(p=>p.Other).Select(g=>new Slot(g.Key,g.Select(p=>p.Role).Distinct().ToArray(),
            captions?.GetValueOrDefault(g.Key)??g.Key.ToString("D"))).ToArray();
    }

    /// <summary>Reject omitted, extra, duplicate or unbounded slots; older formats cannot contain pair events.</summary>
    internal static Slot[] Read(GraphDocument package)
    {
        var slots=Slots(package.Nodes);
        if(package.Metadata is not {ValueKind:JsonValueKind.Object} meta||!meta.TryGetProperty(MetadataKey,out var raw))
        {
            if(slots.Length!=0)throw GraphObjectScriptPackageFile.Invalid();
            return [];
        }
        if(raw.ValueKind!=JsonValueKind.Object||slots.Length is <1 or >32)throw GraphObjectScriptPackageFile.Invalid();
        var expected=slots.ToDictionary(s=>s.Source);
        var labels=new Dictionary<Guid,string>();
        foreach(var p in raw.EnumerateObject())
        {
            if(!Guid.TryParseExact(p.Name,"D",out var id)||!expected.ContainsKey(id)||p.Value.ValueKind!=JsonValueKind.String||
                p.Value.GetString() is not {Length:>=1 and <=160} name||string.IsNullOrWhiteSpace(name)||name.Any(char.IsControl)||
                !labels.TryAdd(id,name))throw GraphObjectScriptPackageFile.Invalid();
        }
        if(labels.Count!=slots.Length)throw GraphObjectScriptPackageFile.Invalid();
        return slots.Select(s=>s with{Caption=labels[s.Source]}).ToArray();
    }

    /// <summary>Store symbolic slot labels only; never paths or automatic matching instructions.</summary>
    internal static GraphDocument Write(GraphDocument package,Slot[] slots)
    {
        var metadata=package.Metadata!.Value.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
        metadata[MetadataKey]=JsonSerializer.SerializeToElement(slots.ToDictionary(s=>s.Source,s=>s.Caption));
        return package with{Metadata=JsonSerializer.SerializeToElement(metadata)};
    }
}
