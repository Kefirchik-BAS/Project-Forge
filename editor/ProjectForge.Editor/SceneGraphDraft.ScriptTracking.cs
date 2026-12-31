using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Read-only projection of an exact tracked instance, even when some of its local nodes have disappeared.</summary>
    internal sealed record ScriptTrackingInstance(Guid Anchor,Guid Owner,Guid[] SourceNodes,Guid[] LocalEntries,
        int NodeCount,int MissingNodes,int MissingVariables,int ChangedValues,bool MissingOwner)
    {
        internal bool Incomplete=>MissingOwner||MissingNodes>0||MissingVariables>0||LocalEntries.Length==0;
    }

    /// <summary>A candidate traced by original event UUID, never inferred from names or a filename.</summary>
    internal sealed record ScriptUsageInstance(Guid Anchor,Guid Owner,Guid[] SourceEvents,Guid[] LocalEvents,int MissingEvents);

    /// <summary>Find recorded links to the selected source's exact events. Compatibility is a separate review.</summary>
    internal static ScriptUsageInstance[] FindScriptUsages(GraphDocument graph,IReadOnlySet<Guid> sourceEvents)
    {
        if(sourceEvents.Count==0)return [];
        var nodes=graph.Nodes.Select(n=>n.Id).ToHashSet();
        var live=graph.Events.Select(e=>e.EntryNodeId).Where(nodes.Contains).ToHashSet();
        return ReadLinks(graph).Select(link=>
        {
            var matched=link.Nodes.Where(pair=>sourceEvents.Contains(pair.Key)).OrderBy(pair=>pair.Key).ToArray();
            var local=matched.Select(pair=>pair.Value).Where(live.Contains).ToArray();
            return new ScriptUsageInstance(link.Nodes.Values.Order().First(),link.Owner,matched.Select(pair=>pair.Key).ToArray(),
                local,matched.Length-local.Length);
        }).Where(candidate=>candidate.SourceEvents.Length>0).OrderBy(candidate=>candidate.Owner).ThenBy(candidate=>candidate.Anchor).ToArray();
    }

    /// <summary>The source reference prevents a stale management dialog from unlinking later graph revisions.</summary>
    internal sealed record ScriptTrackingReview(GraphDocument Source,ScriptTrackingInstance[] Instances);

    /// <summary>Find instances and changed literal/default values by exact stored IDs, not names or file paths.</summary>
    internal ScriptTrackingReview InspectScriptTracking()
    {
        var source=Document;
        var nodes=source.Nodes.ToDictionary(n=>n.Id);
        var variables=source.Variables.ToDictionary(v=>v.Id);
        var links=ReadLinks(source);
        var entries=links.Select(link=>
        {
            var members=link.Nodes.Values.ToHashSet();
            int missingNodes=members.Count(id=>!nodes.ContainsKey(id));
            int missingVariables=0,changed=0;
            foreach(var pair in link.Nodes)
            {
                if(!nodes.TryGetValue(pair.Value,out var node)||!link.Values.TryGetValue(pair.Key,out var baseline))continue;
                foreach(var field in baseline.Where(field=>SyncLiteral(field.Key)))
                    if(!node.Properties.TryGetValue(field.Key,out var current)||!JsonElement.DeepEquals(field.Value,current))changed++;
            }
            if(link.Defaults is {} defaults)
                foreach(var binding in defaults.Values)
                {
                    if(!variables.TryGetValue(binding.Local,out var local)){missingVariables++;continue;}
                    var current=local.DefaultValue??JsonSerializer.SerializeToElement(0);
                    if(!JsonElement.DeepEquals(binding.Baseline,current))changed++;
                }
            return new ScriptTrackingInstance(members.Order().First(),link.Owner,link.Nodes.Keys.Order().ToArray(),
                source.Events.Where(e=>members.Contains(e.EntryNodeId)&&nodes.ContainsKey(e.EntryNodeId)).Select(e=>e.EntryNodeId).ToArray(),
                members.Count,missingNodes,missingVariables,changed,!_sceneEntities.Contains(link.Owner));
        }).OrderBy(entry=>entry.Owner).ThenBy(entry=>entry.Anchor).ToArray();
        return new(source,entries);
    }

    /// <summary>Forget only the selected source bindings; all actual behavior, variables, resources and files remain intact.</summary>
    internal void ForgetScriptTracking(ScriptTrackingReview review,IReadOnlyCollection<Guid> selected)
    {
        var ids=selected.ToHashSet();
        if(!ReferenceEquals(review.Source,Document)||ids.Count==0||ids.Count!=selected.Count||
            ids.Any(id=>review.Instances.All(instance=>instance.Anchor!=id)))
            throw GraphObjectScriptPackageFile.Invalid();
        var links=ReadLinks(Document);
        var retained=links.Where(link=>!ids.Contains(link.Nodes.Values.Order().First())).ToList();
        if(links.Count-retained.Count!=ids.Count)throw GraphObjectScriptPackageFile.Invalid();
        Change(WriteLinks(Document,retained));
    }
}
