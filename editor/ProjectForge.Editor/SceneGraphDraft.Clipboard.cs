using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One bounded, graph-local authoring clipboard; no system clipboard, source files, or runtime data.</summary>
internal sealed record GraphNodeClipboard(Guid GraphId, GraphVariable[] Variables,
    System.Text.Json.JsonElement[] Functions, System.Text.Json.JsonElement[] Parameters,
    GraphNode[] Nodes, GraphConnection[] Links, IReadOnlyDictionary<Guid, string> Notes);

internal sealed partial class SceneGraphDraft
{
    /// <summary>Capture the selected ordinary scene-flow cards and only their induced links.</summary>
    internal GraphNodeClipboard CaptureNodeClipboard(IReadOnlyCollection<Guid> selected)
    {
        if (selected.Count is < 1 or > MaxGroupNodes || selected.Distinct().Count() != selected.Count ||
            !selected.All(CanGroupSelect) || Notes() is not { } notes ||
            (selected.Count > 1 && !CanDuplicateGroup(selected)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphClipboardUnavailable"));
        var ids = selected.ToHashSet();
        var nodes = Document.Nodes.Where(n => ids.Contains(n.Id)).Select(n => n with
            { Properties = new(n.Properties), Ports = GraphNodeTypes.Ports(n.NodeTypeId) }).ToArray();
        // One card is disconnected just like the normal Duplicate command.
        var links = nodes.Length == 1 ? [] : Document.Connections.Where(e => ids.Contains(e.FromNodeId) &&
            ids.Contains(e.ToNodeId)).ToArray();
        return new(Document.GraphId, Document.Variables, Document.Functions, Document.ExposedParameters,
            nodes, links, notes.Where(p => ids.Contains(p.Key)).ToDictionary());
    }

    /// <summary>Paste only into the captured graph and unchanged declarations. Recheck capacity and note ownership.</summary>
    internal Guid[] PasteNodeClipboard(GraphNodeClipboard clip, double dx, double dy)
    {
        if (clip.GraphId != Document.GraphId || !ReferenceEquals(clip.Variables, Document.Variables) ||
            !ReferenceEquals(clip.Functions, Document.Functions) || !ReferenceEquals(clip.Parameters, Document.ExposedParameters) ||
            clip.Nodes.Length is < 1 or > MaxGroupNodes || Document.Nodes.Length + clip.Nodes.Length > GraphCompiler.MaxNodes ||
            Document.Connections.Length + clip.Links.Length > GraphCompiler.MaxNodes * 2 || Notes() is not { } original)
            throw new InvalidOperationException(EditorLocalization.Get("GraphClipboardStale"));
        if (!double.IsFinite(dx) || !double.IsFinite(dy) || clip.Nodes.Any(n =>
            !double.IsFinite(n.Position.X + dx) || !double.IsFinite(n.Position.Y + dy) ||
            n.Position.X + dx is < -100000 or > 100000 || n.Position.Y + dy is < -100000 or > 100000))
            throw new InvalidOperationException(EditorLocalization.Get("GraphPlacementUnavailable"));
        var ids = clip.Nodes.ToDictionary(n => n.Id, _ => Guid.NewGuid());
        var copies = clip.Nodes.Select(n => n with { Id = ids[n.Id], Position = Position(n.Position.X + dx, n.Position.Y + dy),
            Properties = new(n.Properties), Ports = GraphNodeTypes.Ports(n.NodeTypeId) }).ToArray();
        var edges = clip.Links.Select(e => e with { Id = Guid.NewGuid(), FromNodeId = ids[e.FromNodeId], ToNodeId = ids[e.ToNodeId] }).ToArray();
        var next = Document with { Nodes = Document.Nodes.Concat(copies).ToArray(),
            Connections = Document.Connections.Concat(edges).ToArray() };
        if (clip.Notes.Count != 0)
        {
            var notes = new Dictionary<Guid, string>(original);
            foreach (var (source, note) in clip.Notes) notes.Add(ids[source], note);
            next = GraphNodeNotes.Write(next, notes);
        }
        Change(next);
        return copies.Select(n => n.Id).ToArray();
    }
}
