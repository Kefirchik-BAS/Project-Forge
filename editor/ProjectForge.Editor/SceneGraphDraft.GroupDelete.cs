using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact immutable selection, affected links and resulting draft; no changes occur during review.</summary>
internal sealed record GraphGroupDeletePlan(GraphDocument Source, GraphDocument Result,
    GraphNode[] Nodes, GraphConnection[] Incident, int BoundaryCount, int NotesRemoved,
    int RegionsChanged, int RegionsRemoved);

internal sealed partial class SceneGraphDraft
{
    /// <summary>Only ordinary scene-flow cards may be removed by a group action; keep event and function anchors.</summary>
    internal bool CanDeleteGroup(IReadOnlyCollection<Guid> selected) =>
        selected.Count is >= 2 and <= MaxGroupNodes && selected.Distinct().Count() == selected.Count &&
        selected.All(CanGroupSelect) && Notes() is not null && CommentRegions() is not null;

    /// <summary>Prepare group removal, including incident links and only selected annotation members.</summary>
    internal GraphGroupDeletePlan PrepareGroupDelete(IReadOnlyCollection<Guid> selected)
    {
        if (!CanDeleteGroup(selected))
            throw new InvalidOperationException(EditorLocalization.Get("GraphGroupDeleteUnavailable"));
        var ids = selected.ToHashSet();
        var nodes = Document.Nodes.Where(node => ids.Contains(node.Id)).ToArray();
        if (nodes.Length != ids.Count || Document.Events.Any(e => ids.Contains(e.EntryNodeId)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphGroupDeleteUnavailable"));
        var incident = Document.Connections.Where(edge => ids.Contains(edge.FromNodeId) || ids.Contains(edge.ToNodeId)).ToArray();
        int boundary = incident.Count(edge => ids.Contains(edge.FromNodeId) != ids.Contains(edge.ToNodeId));
        var result = Document with
        {
            Nodes = Document.Nodes.Where(node => !ids.Contains(node.Id)).ToArray(),
            Connections = Document.Connections.Where(edge => !ids.Contains(edge.FromNodeId) && !ids.Contains(edge.ToNodeId)).ToArray()
        };
        var notes = new Dictionary<Guid,string>(Notes()!);
        int removedNotes = ids.Count(notes.Remove);
        if (removedNotes != 0) result = GraphNodeNotes.Write(result, notes, pruneStale: false);
        var regions = CommentRegions()!;
        int changed = 0, removed = 0;
        var retained = new List<GraphCommentRegion>();
        foreach (var region in regions)
        {
            var members = region.Nodes.Where(id => !ids.Contains(id)).ToArray();
            if (members.Length == region.Nodes.Length) retained.Add(region);
            else
            {
                changed++;
                if (members.Length == 0) removed++;
                else retained.Add(region with { Nodes = members });
            }
        }
        if (changed != 0) result = GraphCommentRegions.Write(result, retained.ToArray());
        return new(Document, result, nodes, incident, boundary, removedNotes, changed, removed);
    }

    /// <summary>Apply exactly the reviewed immutable draft and selected UUIDs; one history step, no automatic reconnection.</summary>
    internal void ApplyGroupDelete(GraphGroupDeletePlan plan, IReadOnlyCollection<Guid> selected)
    {
        if (!ReferenceEquals(plan.Source, Document) || !CanDeleteGroup(selected) ||
            !selected.ToHashSet().SetEquals(plan.Nodes.Select(node => node.Id)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphInlineLiteralStale"));
        Change(plan.Result);
    }
}
