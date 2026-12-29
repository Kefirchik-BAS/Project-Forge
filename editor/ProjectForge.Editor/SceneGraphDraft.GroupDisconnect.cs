using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal enum GraphGroupDisconnectMode { Boundary, Internal, All }

/// <summary>Frozen link inventory for one exact group; the preview never edits the draft.</summary>
internal sealed record GraphGroupDisconnectPlan(GraphDocument Source, Guid[] Selected,
    GraphConnection[] Boundary, GraphConnection[] Internal)
{
    /// <summary>Return the chosen subset in original connection order, including full endpoint identities.</summary>
    internal GraphConnection[] Links(GraphGroupDisconnectMode mode) => mode switch
    {
        GraphGroupDisconnectMode.Boundary => Boundary,
        GraphGroupDisconnectMode.Internal => Internal,
        GraphGroupDisconnectMode.All => Source.Connections.Where(edge =>
            Selected.Contains(edge.FromNodeId) || Selected.Contains(edge.ToNodeId)).ToArray(),
        _ => throw new InvalidOperationException(EditorLocalization.Get("GraphGroupDisconnectUnavailable"))
    };
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Ordinary scene-flow group only; never treat an event or function body as a selected card.</summary>
    internal bool CanDisconnectGroup(IReadOnlyCollection<Guid> selected)
    {
        if (selected.Count is < 2 or > MaxGroupNodes || selected.Distinct().Count() != selected.Count ||
            !selected.All(CanGroupSelect) || Document.Events.Any(e => selected.Contains(e.EntryNodeId))) return false;
        var ids = selected.ToHashSet();
        return Document.Connections.Any(edge => ids.Contains(edge.FromNodeId) || ids.Contains(edge.ToNodeId));
    }

    /// <summary>Classify existing links without removing a node, note, region, event or variable.</summary>
    internal GraphGroupDisconnectPlan PrepareGroupDisconnect(IReadOnlyCollection<Guid> selected)
    {
        if (!CanDisconnectGroup(selected))
            throw new InvalidOperationException(EditorLocalization.Get("GraphGroupDisconnectUnavailable"));
        var ids = selected.ToHashSet();
        return new(Document, Document.Nodes.Where(n => ids.Contains(n.Id)).Select(n => n.Id).ToArray(),
            Document.Connections.Where(e => ids.Contains(e.FromNodeId) != ids.Contains(e.ToNodeId)).ToArray(),
            Document.Connections.Where(e => ids.Contains(e.FromNodeId) && ids.Contains(e.ToNodeId)).ToArray());
    }

    /// <summary>Apply exactly the reviewed link subset with one undo step; stale review and empty modes are refused.</summary>
    internal int ApplyGroupDisconnect(GraphGroupDisconnectPlan plan, IReadOnlyCollection<Guid> selected,
        GraphGroupDisconnectMode mode)
    {
        if (!ReferenceEquals(plan.Source, Document) || !CanDisconnectGroup(selected) ||
            !selected.ToHashSet().SetEquals(plan.Selected))
            throw new InvalidOperationException(EditorLocalization.Get("GraphInlineLiteralStale"));
        var links = plan.Links(mode);
        if (links.Length == 0) throw new InvalidOperationException(EditorLocalization.Get("GraphGroupDisconnectUnavailable"));
        var ids = plan.Selected.ToHashSet();
        // Re-evaluate the exact endpoint predicate; other connections retain their values and order.
        bool Remove(GraphConnection edge)
        {
            bool from = ids.Contains(edge.FromNodeId), to = ids.Contains(edge.ToNodeId);
            return mode switch
            {
                GraphGroupDisconnectMode.Boundary => from != to,
                GraphGroupDisconnectMode.Internal => from && to,
                GraphGroupDisconnectMode.All => from || to,
                _ => false
            };
        }
        var actual = Document.Connections.Where(Remove).ToArray();
        if (!actual.SequenceEqual(links))
            throw new InvalidOperationException(EditorLocalization.Get("GraphInlineLiteralStale"));
        Change(Document with { Connections = Document.Connections.Where(e => !Remove(e)).ToArray() });
        return links.Length;
    }
}
