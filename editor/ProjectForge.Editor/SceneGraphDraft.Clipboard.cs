using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One bounded authoring snapshot; no system clipboard, source files, or runtime data.</summary>
internal sealed record GraphNodeClipboard(Guid GraphId, GraphVariable[] Variables,
    System.Text.Json.JsonElement[] Functions, System.Text.Json.JsonElement[] Parameters,
    GraphNode[] Nodes, GraphConnection[] Links, IReadOnlyDictionary<Guid, string> Notes)
{
    /// <summary>Cross-scene paste is restricted to literal operations with no scene or graph-local identity.</summary>
    internal bool IsScenePortable() => Nodes.Length is >= 1 and <= SceneGraphDraft.MaxGroupNodes &&
        Nodes.All(PortableNode);

    /// <summary>Match exact compiler property names, types and bounds; unknown nodes and operand UUIDs stay local.</summary>
    private static bool PortableNode(GraphNode node)
    {
        bool Exact(params string[] keys) => node.Properties.Count == keys.Length && keys.All(node.Properties.ContainsKey);
        bool LiteralInt(string key, int min, int max) => node.Properties.TryGetValue(key, out var item) &&
            item.ValueKind == JsonValueKind.Number && item.TryGetInt32(out int value) && value >= min && value <= max;
        string? LiteralText(string key) => node.Properties.TryGetValue(key, out var item) &&
            item.ValueKind == JsonValueKind.String ? item.GetString() : null;
        return node.NodeVersion == 1 && (node.NodeTypeId switch
        {
            GraphNodeTypes.Message => Exact("text") && LiteralText("text") is { Length: > 0 and <= 300 },
            GraphNodeTypes.ClearMessage or GraphNodeTypes.End or GraphNodeTypes.Win or GraphNodeTypes.Lose or GraphNodeTypes.ResetCamera => Exact(),
            GraphNodeTypes.ChangeHealth => Exact("value") && LiteralInt("value", -100, 100),
            GraphNodeTypes.PlayerSpeed => Exact("percent") && LiteralInt("percent", 0, 400),
            GraphNodeTypes.ZoomCamera => Exact("percent") && LiteralInt("percent", 15, 400),
            GraphNodeTypes.SetAmbientLight => Exact("percent") && LiteralInt("percent", 0, 100),
            GraphNodeTypes.CommandSessionInt or GraphNodeTypes.BranchSessionInt =>
                Exact("key", "operation", "value") && GraphSessionState.IsValidKey(LiteralText("key")) &&
                GraphNodeTypes.IsSessionOperation(node.NodeTypeId, LiteralText("operation")) &&
                LiteralInt("value", int.MinValue, int.MaxValue),
            _ => false
        });
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Capture the selected ordinary scene-flow cards and only their induced links.</summary>
    internal GraphNodeClipboard CaptureNodeClipboard(IReadOnlyCollection<Guid> selected)
    {
        if (selected.Count is < 1 or > MaxGroupNodes || selected.Distinct().Count() != selected.Count ||
            !selected.All(CanGroupSelect) || Document.Events.Any(e => selected.Contains(e.EntryNodeId)) || Notes() is not { } notes)
            throw new InvalidOperationException(EditorLocalization.Get("GraphClipboardUnavailable"));
        var ids = selected.ToHashSet();
        var nodes = Document.Nodes.Where(n => ids.Contains(n.Id)).Select(n => n with
            { Properties = new(n.Properties), Ports = GraphNodeTypes.Ports(n.NodeTypeId) }).ToArray();
        // One card is disconnected just like the normal Duplicate command.
        var links = nodes.Length == 1 ? [] : Document.Connections.Where(e => ids.Contains(e.FromNodeId) &&
            ids.Contains(e.ToNodeId)).ToArray();
        // Capturing does not consume source capacity; only the eventual destination must have room.
        if (links.Select(e => e.Id).Distinct().Count() != links.Length ||
            links.Select(e => (e.FromNodeId, e.FromPortId)).Distinct().Count() != links.Length ||
            links.Any(e => e.Id == Guid.Empty ||
                !GraphNodeTypes.Ports(Find(e.FromNodeId)!.NodeTypeId).Any(p => p.Id == e.FromPortId && p.Direction == "output" && p.DataType == "Flow") ||
                !GraphNodeTypes.Ports(Find(e.ToNodeId)!.NodeTypeId).Any(p => p.Id == e.ToPortId && p.Direction == "input" && p.DataType == "Flow")))
            throw new InvalidOperationException(EditorLocalization.Get("GraphClipboardUnavailable"));
        return new(Document.GraphId, Document.Variables, Document.Functions, Document.ExposedParameters,
            nodes, links, notes.Where(p => ids.Contains(p.Key)).ToDictionary());
    }

    /// <summary>Same-graph paste retains unchanged local declarations; cross-scene paste accepts only verified literal operations.</summary>
    internal Guid[] PasteNodeClipboard(GraphNodeClipboard clip, double dx, double dy, bool acrossScene = false)
    {
        if (acrossScene)
        {
            if (clip.GraphId == Document.GraphId || !clip.IsScenePortable())
                throw new InvalidOperationException(EditorLocalization.Get("GraphClipboardCrossDenied"));
        }
        else if (clip.GraphId != Document.GraphId || !ReferenceEquals(clip.Variables, Document.Variables) ||
            !ReferenceEquals(clip.Functions, Document.Functions) || !ReferenceEquals(clip.Parameters, Document.ExposedParameters))
            throw new InvalidOperationException(EditorLocalization.Get("GraphClipboardStale"));
        if (clip.Nodes.Length is < 1 or > MaxGroupNodes || Document.Nodes.Length + clip.Nodes.Length > GraphCompiler.MaxNodes ||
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
