using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Read-only structural findings for one immutable, possibly incomplete graph draft.</summary>
internal static class GraphConnectionAudit
{
    internal enum Kind { InvalidLink, DuplicateOutput, MissingOutput, Unreachable }
    internal sealed record Finding(Kind Type, Guid? Node, string? Port = null, Guid? Edge = null);

    /// <summary>Index actual valid flow links, report every required output and traverse from declared event/function entries.</summary>
    internal static Finding[] Inspect(SceneGraphDraft draft)
    {
        var document = draft.Document;
        var nodes = document.Nodes.ToDictionary(node => node.Id);
        var ports = nodes.ToDictionary(pair => pair.Key, pair => GraphNodeTypes.Ports(pair.Value.NodeTypeId));
        var findings = new List<Finding>();
        var candidates = new Dictionary<(Guid Node, string Port), List<Guid>>();
        var edgeIds = document.Connections.GroupBy(edge => edge.Id).ToDictionary(group => group.Key, group => group.Count());
        foreach (var edge in document.Connections)
        {
            if (edge.Id == Guid.Empty || edgeIds[edge.Id] != 1 ||
                !ports.TryGetValue(edge.FromNodeId, out var from) ||
                !ports.TryGetValue(edge.ToNodeId, out var to) ||
                !from.Any(port => port.Id == edge.FromPortId && port.Direction == "output" && port.DataType == "Flow") ||
                !to.Any(port => port.Id == edge.ToPortId && port.Direction == "input" && port.DataType == "Flow"))
            {
                findings.Add(new(Kind.InvalidLink, nodes.ContainsKey(edge.FromNodeId) ? edge.FromNodeId :
                    nodes.ContainsKey(edge.ToNodeId) ? edge.ToNodeId : null, edge.FromPortId, edge.Id));
                continue;
            }
            var key = (edge.FromNodeId, edge.FromPortId);
            if (!candidates.TryGetValue(key, out var destinations))
                candidates.Add(key, destinations = []);
            destinations.Add(edge.ToNodeId);
        }
        foreach (var node in document.Nodes)
        {
            foreach (var port in ports[node.Id].Where(port => port.Direction == "output"))
            {
                if (!candidates.TryGetValue((node.Id, port.Id), out var destinations))
                    findings.Add(new(Kind.MissingOutput, node.Id, port.Id));
                else if (destinations.Count > 1)
                    findings.Add(new(Kind.DuplicateOutput, node.Id, port.Id));
            }
        }
        // Ambiguous links do not define reliable flow. Walk only unique, valid connections.
        var next = candidates.Where(pair => pair.Value.Count == 1)
            .ToLookup(pair => pair.Key.Node, pair => pair.Value[0]);
        var pending = new Queue<Guid>();
        var reached = new HashSet<Guid>();
        foreach (var id in document.Events.Select(entry => entry.EntryNodeId)
            .Concat(draft.LocalFunctions().Select(function => function.EntryNodeId)))
            if (nodes.ContainsKey(id) && reached.Add(id)) pending.Enqueue(id);
        while (pending.TryDequeue(out var node))
            foreach (var target in next[node])
                if (reached.Add(target)) pending.Enqueue(target);
        // Only reachable event actions can terminate implicitly. Keep diagnostics for orphan drafts.
        findings.RemoveAll(f=>f.Type==Kind.MissingOutput&&f.Port=="out"&&f.Node is Guid id&&reached.Contains(id)&&
            !document.Events.Any(e=>e.EntryNodeId==id)&&nodes[id].NodeTypeId!=GraphNodeTypes.FunctionEntry&&
            draft.FunctionScope(id) is null&&!document.Connections.Any(edge=>edge.FromNodeId==id&&edge.FromPortId=="out"));
        foreach (var node in document.Nodes)
            if (!reached.Contains(node.Id)) findings.Add(new(Kind.Unreachable, node.Id));
        return findings.ToArray();
    }
}
