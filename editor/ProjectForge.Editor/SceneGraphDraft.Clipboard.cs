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

    /// <summary>Recognize only independent local Int32 operations and exact shared-key operations;
    /// all scene, function, resource and event identities remain excluded. Declarations are never inferred from names.</summary>
    internal bool TryPortableVariables(out GraphVariable[] variables)
    {
        variables = [];
        if (Nodes.Length is < 1 or > SceneGraphDraft.MaxGroupNodes || Parameters.Length != 0 ||
            Variables.Length > 32 || Variables.Any(v => v.Id == Guid.Empty) || Variables.Select(v => v.Id).Distinct().Count() != Variables.Length)
            return false;
        var referenced = new HashSet<Guid>();
        foreach (var node in Nodes)
        {
            if (PortableNode(node)) continue;
            if (node.NodeVersion != 1) return false;
            bool Exact(params string[] keys) => node.Properties.Count == keys.Length && keys.All(node.Properties.ContainsKey);
            bool Variable(string key) => node.Properties.TryGetValue(key, out var item) &&
                item.ValueKind == JsonValueKind.String && item.TryGetGuid(out var id) && id != Guid.Empty && Add(id);
            bool Add(Guid id) { referenced.Add(id); return true; }
            string? Text(string key) => node.Properties.TryGetValue(key, out var item) && item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            bool Value() => node.Properties.TryGetValue("value", out var item) && item.ValueKind == JsonValueKind.Number &&
                item.TryGetInt32(out int value) && (!GraphNodeTypes.RequiresNonZero(node.NodeTypeId) || value != 0);
            bool valid;
            if (GraphNodeTypes.IsInteger(node.NodeTypeId))
                valid = (Exact("variable_id", "value") && Variable("variable_id") && Value()) ||
                    (Exact("variable_id", "operand_variable_id") && Variable("variable_id") && Variable("operand_variable_id"));
            else if (node.NodeTypeId == GraphNodeTypes.MessageInt)
                valid = Exact("text", "variable_id") && Text("text") is { Length: <= 280 } && Variable("variable_id");
            else if (GraphNodeTypes.IsSession(node.NodeTypeId))
                valid = Exact("key", "variable_id") && GraphSessionState.IsValidKey(Text("key")) && Variable("variable_id");
            else if (GraphNodeTypes.IsSessionDirect(node.NodeTypeId))
                valid = Exact("key", "operation", "operand_variable_id") && GraphSessionState.IsValidKey(Text("key")) &&
                    GraphNodeTypes.IsSessionOperation(node.NodeTypeId, Text("operation")) && Variable("operand_variable_id");
            else valid = false;
            if (!valid) return false;
        }
        if (referenced.Count == 0) return false;
        var selected = Variables.Where(v => referenced.Contains(v.Id)).ToArray();
        if (selected.Length != referenced.Count || selected.Any(v => v.DataType != "Int32" || v.Exposed == true ||
            string.IsNullOrWhiteSpace(v.Name) || v.Name.Length > 80 || v.Name != v.Name.Trim() ||
            (v.DefaultValue is JsonElement def && (def.ValueKind != JsonValueKind.Number || !def.TryGetInt32(out _))))) return false;
        variables = selected;
        return true;
    }

    /// <summary>Match exact compiler property names, types and bounds; unknown nodes and operand UUIDs stay local.</summary>
    internal static bool PortableNode(GraphNode node)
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

/// <summary>Reviewed source and exact target draft, with fresh independent declarations only.</summary>
internal sealed record GraphVariableClipboardPlan(GraphDocument Target, GraphNodeClipboard Clip,
    (GraphVariable Source, GraphVariable Copy)[] Variables);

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
        if(clip.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.EmitUserEvent&&
            !UserEvents().Any(e=>e.EntryNodeId==ReadId(n,"event_id"))))
            throw new InvalidOperationException(EditorLocalization.Get("GraphUserEventInvalid"));
        return PasteClipboardCore(clip, dx, dy, []);
    }

    /// <summary>Prepare fresh local variables for a portable block. Conflicting names get a deterministic numeric suffix.</summary>
    internal GraphVariableClipboardPlan PrepareVariableClipboard(GraphNodeClipboard clip)
    {
        if (clip.GraphId == Document.GraphId || !clip.TryPortableVariables(out var source) ||
            Document.Variables.Length + source.Length > 32 || Document.Nodes.Length + clip.Nodes.Length > GraphCompiler.MaxGraphNodes ||
            Document.Connections.Length + clip.Links.Length > GraphCompiler.MaxGraphConnections || Notes() is null)
            throw new InvalidOperationException(EditorLocalization.Get("GraphClipboardVariableDenied"));
        var names = Document.Variables.Select(v => v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var copies = new List<(GraphVariable Source, GraphVariable Copy)>();
        foreach (var variable in source)
        {
            string name = variable.Name;
            for (int n = 2; !names.Add(name); n++)
            {
                string suffix = " (" + n.ToString(System.Globalization.CultureInfo.InvariantCulture) + ")";
                name = variable.Name[..Math.Min(variable.Name.Length, 80 - suffix.Length)].TrimEnd() + suffix;
            }
            copies.Add((variable, variable with { Id = Guid.NewGuid(), Name = name }));
        }
        return new(Document, clip, copies.ToArray());
    }

    /// <summary>Apply a reviewed copy only against its exact target snapshot; remap direct variable fields and no other identities.</summary>
    internal Guid[] PasteVariableClipboard(GraphVariableClipboardPlan plan, double dx, double dy)
    {
        if (!ReferenceEquals(plan.Target, Document) || plan.Clip.GraphId == Document.GraphId ||
            !plan.Clip.TryPortableVariables(out var source) || !source.SequenceEqual(plan.Variables.Select(row => row.Source)) ||
            Document.Variables.Length + source.Length > 32)
            throw new InvalidOperationException(EditorLocalization.Get("GraphClipboardStale"));
        var ids = Document.Variables.Select(v => v.Id).Concat(Document.Nodes.Select(n => n.Id)).Concat(Document.Events.Select(e => e.Id)).ToHashSet();
        var names = Document.Variables.Select(v => v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var (original, copy) in plan.Variables)
            if (copy.Id == Guid.Empty || copy.Id == original.Id || !ids.Add(copy.Id) || !names.Add(copy.Name) ||
                copy.Name.Length is < 1 or > 80 || copy.Name != copy.Name.Trim() ||
                (original with { Id = copy.Id, Name = copy.Name }) != copy)
                throw new InvalidOperationException(EditorLocalization.Get("GraphClipboardStale"));
        var map = plan.Variables.ToDictionary(row => row.Source.Id, row => row.Copy.Id);
        var nodes = plan.Clip.Nodes.Select(node =>
        {
            var properties = new Dictionary<string, JsonElement>(node.Properties);
            foreach (string key in new[] { "variable_id", "operand_variable_id" })
                if (properties.TryGetValue(key, out var item) && item.TryGetGuid(out var old))
                    properties[key] = JsonSerializer.SerializeToElement(map[old]);
            return node with { Properties = properties };
        }).ToArray();
        return PasteClipboardCore(plan.Clip with { Nodes = nodes }, dx, dy, plan.Variables.Select(row => row.Copy).ToArray());
    }

    /// <summary>One atomic graph history entry for the copied cards, links, notes and optional reviewed declarations.</summary>
    private Guid[] PasteClipboardCore(GraphNodeClipboard clip, double dx, double dy, GraphVariable[] variables)
    {
        if (clip.Nodes.Length is < 1 or > MaxGroupNodes || Document.Nodes.Length + clip.Nodes.Length > GraphCompiler.MaxGraphNodes ||
            Document.Connections.Length + clip.Links.Length > GraphCompiler.MaxGraphConnections || Notes() is not { } original)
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
            Connections = Document.Connections.Concat(edges).ToArray(),
            Variables = variables.Length == 0 ? Document.Variables : Document.Variables.Concat(variables).ToArray() };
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
