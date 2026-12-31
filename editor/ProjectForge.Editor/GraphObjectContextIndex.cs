using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact authored object roles for one selected node; no name matching or inferred ownership.</summary>
[Flags]
internal enum GraphObjectLinkRole { Primary=1, Secondary=2, EventOwner=4, ConnectedEventOwner=8, ParameterOwner=16 }
internal sealed record GraphObjectContextLink(Guid Entity,GraphObjectLinkRole Roles);
internal sealed record GraphObjectContextReview(GraphObjectContextLink[] Links,bool HasUnownedEventPath);

/// <summary>Build a reverse connection index once per exact document; reviewing a node never executes its graph.</summary>
internal sealed class GraphObjectContextIndex
{
    internal GraphDocument Document{get;}
    private readonly Dictionary<Guid,GraphNode> _nodes;
    private readonly ILookup<Guid,Guid> _incoming;
    private readonly Dictionary<Guid,Guid> _owners;
    private readonly Dictionary<Guid,SceneGraphDraft.ParameterOwner> _parameters;
    private Guid _lastNode;private GraphObjectContextReview? _lastReview;
    internal GraphObjectContextIndex(GraphDocument document)
    {
        Document=document;
        _nodes=document.Nodes.ToDictionary(node=>node.Id);
        _incoming=document.Connections.Where(edge=>_nodes.ContainsKey(edge.FromNodeId)&&_nodes.ContainsKey(edge.ToNodeId))
            .ToLookup(edge=>edge.ToNodeId,edge=>edge.FromNodeId);
        _owners=SceneGraphDraft.ObjectRuleOwners(document);
        _parameters=SceneGraphDraft.ParameterOwners(document);
    }

    /// <summary>Read only known typed object fields, declared parameter owners and paths to actual event entries.
    /// A shared node retains every explicitly declared owner and also reports unowned event paths.</summary>
    internal GraphObjectContextReview Describe(Guid nodeId)
    {
        if(_lastReview is not null&&_lastNode==nodeId)return _lastReview;
        if(!_nodes.TryGetValue(nodeId,out var node))return new([],false);
        var links=new Dictionary<Guid,GraphObjectLinkRole>();
        void Add(Guid id,GraphObjectLinkRole role)=>links[id]=links.GetValueOrDefault(id)|role;
        if(SceneGraphDraft.ReadId(node,"entity_id") is Guid primary)Add(primary,GraphObjectLinkRole.Primary);
        if(SceneGraphDraft.ReadId(node,"other_entity_id") is Guid secondary)Add(secondary,GraphObjectLinkRole.Secondary);
        var visited=new HashSet<Guid>();var pending=new Stack<Guid>();pending.Push(nodeId);
        while(pending.TryPop(out var id))
        {
            if(!visited.Add(id))continue;
            foreach(var prior in _incoming[id])if(!visited.Contains(prior))pending.Push(prior);
        }
        bool unowned=false;
        foreach(var evt in Document.Events)
        {
            if(!visited.Contains(evt.EntryNodeId))continue;
            if(_owners.TryGetValue(evt.EntryNodeId,out var owner))
                Add(owner,evt.EntryNodeId==nodeId?GraphObjectLinkRole.EventOwner:GraphObjectLinkRole.ConnectedEventOwner);
            else unowned=true;
        }
        foreach(var reference in SceneGraphDraft.VariableReferences(node))
            if(_parameters.TryGetValue(reference.Id,out var parameter))Add(parameter.Entity,GraphObjectLinkRole.ParameterOwner);
        _lastNode=nodeId;return _lastReview=new(links.Select(pair=>new GraphObjectContextLink(pair.Key,pair.Value)).ToArray(),unowned);
    }
}
