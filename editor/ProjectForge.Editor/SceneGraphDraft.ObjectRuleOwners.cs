using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    internal const string ObjectRuleOwnersKey=GraphEventOwnership.MetadataKey;

    /// <summary>Read exact event-entry association through the same parser as the compiler.</summary>
    internal static bool TryReadObjectRuleOwners(GraphDocument graph,out Dictionary<Guid,Guid> owners)=>
        GraphEventOwnership.TryRead(graph,out owners);

    /// <summary>Live associations only; a deleted event can never become an unrelated object's reference.</summary>
    internal static Dictionary<Guid,Guid> ObjectRuleOwners(GraphDocument graph)
    {
        if(!TryReadObjectRuleOwners(graph,out var owners))throw new InvalidDataException(EditorLocalization.Get("ObjScriptOwnerInvalid"));
        var live=graph.Events.Select(e=>e.EntryNodeId).ToHashSet();
        return owners.Where(p=>live.Contains(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
    }

    /// <summary>Write an authored association; distinct explicit ownership permits shared physical input subscriptions.</summary>
    internal static GraphDocument WithObjectRuleOwners(GraphDocument graph,IEnumerable<KeyValuePair<Guid,Guid>> additions)
    {
        var owners=ObjectRuleOwners(graph);
        var events=graph.Events.Select(e=>e.EntryNodeId).ToHashSet();
        foreach(var pair in additions)
        {
            if(!events.Contains(pair.Key)||pair.Value==Guid.Empty)throw new InvalidDataException(EditorLocalization.Get("ObjScriptOwnerInvalid"));
            if(graph.Events.Any(e=>e.EntryNodeId==pair.Key&&(e.EventTypeId is GraphNodeTypes.SessionIntChanged or GraphNodeTypes.UserEvent)))
                throw new InvalidDataException(EditorLocalization.Get("GraphDiagnostic_GRAPH_EVENT_OWNER"));
            owners[pair.Key]=pair.Value;
        }
        var meta=graph.Metadata is {ValueKind:JsonValueKind.Object} raw
            ?raw.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value):new Dictionary<string,JsonElement>();
        if(owners.Count==0)
        {
            if(!meta.Remove(ObjectRuleOwnersKey))return graph;
        }
        else meta[ObjectRuleOwnersKey]=JsonSerializer.SerializeToElement(owners);
        return graph with{Metadata=JsonSerializer.SerializeToElement(meta)};
    }

    /// <summary>Scene copies retain graph-local IDs but every known scene-local ownership association follows the copied UUID.</summary>
    internal static GraphDocument RemapSceneObjectMetadata(GraphDocument graph,IReadOnlyDictionary<Guid,Guid> entities)
    {
        Guid Map(Guid id)=>entities.TryGetValue(id,out var copied)?copied:id;
        var owners=ObjectRuleOwners(graph);
        if(owners.Count>0)graph=WithObjectRuleOwners(graph,owners.Select(pair=>new KeyValuePair<Guid,Guid>(pair.Key,Map(pair.Value))));
        var parameters=ParameterOwners(graph);
        if(parameters.Count>0)graph=WriteOwners(graph,parameters.ToDictionary(pair=>pair.Key,pair=>pair.Value with{Entity=Map(pair.Value.Entity)}));
        var links=ReadLinks(graph);
        if(links.Count>0)graph=WriteLinks(graph,links.Select(link=>link with{Owner=Map(link.Owner)}).ToList());
        return graph;
    }

    /// <summary>A portable event must have one exact owner across its explicit association, object fields and owned parameters.</summary>
    internal static Guid? ObjectRuleBranchOwner(GraphDocument graph,Guid entry)
    {
        if(graph.Events.Any(e=>e.EntryNodeId==entry&&(e.EventTypeId is GraphNodeTypes.SessionIntChanged or GraphNodeTypes.UserEvent)))return null;
        var ids=GraphObjectScriptPackageFile.Reachable(graph,entry);
        var owners=ObjectRuleOwners(graph);
        var parameters=ParameterOwners(graph);
        var targets=new HashSet<Guid>();
        if(owners.TryGetValue(entry,out var explicitOwner))targets.Add(explicitOwner);
        foreach(var node in graph.Nodes.Where(n=>ids.Contains(n.Id)))
        {
            if(GraphNodeTypes.IsPairEvent(node.NodeTypeId))
            {
                if(node.Id!=entry||!owners.TryGetValue(entry,out var pairOwner)||
                    ReadId(node,"entity_id")!=pairOwner&&ReadId(node,"other_entity_id")!=pairOwner)return null;
            }
            else if(ReadId(node,"entity_id") is Guid entity)targets.Add(entity);
            foreach(var reference in VariableReferences(node))
                if(parameters.TryGetValue(reference.Id,out var parameter))targets.Add(parameter.Entity);
        }
        return targets.Count==1?targets.Single():null;
    }
}
