using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Animation references are symbolic slots in a detached script, never target identities.</summary>
internal static class GraphObjectScriptAnimationBindings
{
    internal const string MetadataKey="forge_script_animation_slots_v1";
    internal readonly record struct Key(string Field,Guid Source)
    {
        internal string Code=>Field+":"+Source.ToString("D");
    }
    internal sealed record Slot(Key Key,bool Completion,bool Event,string Caption);

    /// <summary>Only these typed properties are animation references; unrelated UUIDs are not interpreted.</summary>
    internal static bool IsReference(string field)=>field is "clip_id" or "marker_id";
    internal static Key? Reference(GraphNode node)
    {
        string? field=node.NodeTypeId switch
        {
            GraphNodeTypes.AnimationCompleted or GraphNodeTypes.SelectAnimation or GraphNodeTypes.BranchAnimationClip=>"clip_id",
            GraphNodeTypes.AnimationMarker=>"marker_id",
            _=>null
        };
        if(field is null)return null;
        if(SceneGraphDraft.ReadId(node,field) is not Guid id||id==Guid.Empty||id==GraphObjectScriptPackageFile.Self)
            throw GraphObjectScriptPackageFile.Invalid();
        return new Key(field,id);
    }

    /// <summary>Each source clip or marker is one shared slot, even if several nodes use it.</summary>
    internal static Slot[] Slots(IEnumerable<GraphNode> nodes,IReadOnlyDictionary<Key,string>? captions=null)
        =>nodes.Select(n=>(Node:n,Reference:Reference(n))).Where(p=>p.Reference.HasValue)
            .GroupBy(p=>p.Reference!.Value).Select(g=>new Slot(g.Key,
                g.Any(p=>p.Node.NodeTypeId==GraphNodeTypes.AnimationCompleted),
                g.Any(p=>p.Node.NodeTypeId is GraphNodeTypes.AnimationCompleted or GraphNodeTypes.AnimationMarker),
                captions?.GetValueOrDefault(g.Key)??g.Key.Source.ToString("D"))).ToArray();

    /// <summary>Accepted labels are bounded display text only. Source slot keys must match the graph exactly.</summary>
    internal static Slot[] Read(GraphDocument package)
    {
        var slots=Slots(package.Nodes);
        var hasMeta=package.Metadata is {ValueKind:JsonValueKind.Object} meta&&meta.TryGetProperty(MetadataKey,out _);
        if(!hasMeta)
        {
            if(slots.Length!=0)throw GraphObjectScriptPackageFile.Invalid();
            return [];
        }
        var raw=package.Metadata!.Value.GetProperty(MetadataKey);
        if(raw.ValueKind!=JsonValueKind.Object||slots.Length is <1 or >64)throw GraphObjectScriptPackageFile.Invalid();
        var expected=slots.ToDictionary(s=>s.Key.Code,StringComparer.Ordinal);
        var labels=new Dictionary<Key,string>();
        foreach(var p in raw.EnumerateObject())
        {
            if(!expected.TryGetValue(p.Name,out var slot)||p.Value.ValueKind!=JsonValueKind.String||
                p.Value.GetString() is not {Length:>=1 and <=160} caption||string.IsNullOrWhiteSpace(caption)||
                caption.Any(char.IsControl)||!labels.TryAdd(slot.Key,caption))throw GraphObjectScriptPackageFile.Invalid();
        }
        if(labels.Count!=slots.Length)throw GraphObjectScriptPackageFile.Invalid();
        return slots.Select(s=>s with{Caption=labels[s.Key]}).ToArray();
    }

    /// <summary>Save the labels as hints only, with no asset paths or lookup-by-name contract.</summary>
    internal static GraphDocument Write(GraphDocument package,Slot[] slots)
    {
        var metadata=package.Metadata!.Value.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
        metadata[MetadataKey]=JsonSerializer.SerializeToElement(slots.ToDictionary(s=>s.Key.Code,s=>s.Caption));
        return package with{Metadata=JsonSerializer.SerializeToElement(metadata)};
    }
}
