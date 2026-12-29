using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact, bounded, read-only steps from the authored graph, not a second script format.</summary>
internal static class GraphRuleProjection
{
    internal enum StepKind { Entry, Action, Condition, Reference, Missing }
    internal sealed record Step(Guid Node, string Port, int Depth, StepKind Kind);

    /// <summary>Follow an event or function in port order; show joins and cycles as explicit references.</summary>
    internal static Step[] Read(GraphDocument document, Guid entry)
    {
        var nodes = document.Nodes.ToDictionary(n => n.Id);
        var edges = document.Connections.ToLookup(c => c.FromNodeId);
        var seen = new HashSet<Guid>();
        var steps = new List<Step>();
        var pending = new Stack<(Guid Node, string Port, int Depth)>();
        pending.Push((entry, "", 0));
        while (pending.TryPop(out var item))
        {
            if (!nodes.TryGetValue(item.Node, out var node))
            {
                steps.Add(new(item.Node, item.Port, item.Depth, StepKind.Missing));
                continue;
            }
            if (!seen.Add(item.Node))
            {
                steps.Add(new(item.Node, item.Port, item.Depth, StepKind.Reference));
                continue;
            }
            var outgoing = edges[item.Node].OrderBy(e => e.FromPortId switch
                { "true" => 0, "false" => 1, _ => 2 }).ToArray();
            bool conditional = node.Ports?.Any(p => p.Id == "true" && p.Direction == "output") == true ||
                outgoing.Any(e => e.FromPortId is "true" or "false");
            steps.Add(new(item.Node, item.Port, item.Depth, item.Node == entry ? StepKind.Entry :
                conditional ? StepKind.Condition : StepKind.Action));
            // Linear actions stay at the same indentation; each named branch has its own indentation.
            for (int i = outgoing.Length - 1; i >= 0; i--)
            {
                var edge = outgoing[i];
                pending.Push((edge.ToNodeId, edge.FromPortId, item.Depth + (conditional ? 1 : 0)));
            }
        }
        return steps.ToArray();
    }
}
