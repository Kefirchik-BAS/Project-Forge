using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed record GraphGroupValueRow(Guid Node, string Before, string After);
internal sealed record GraphGroupValueEdit(GraphDocument Source, GraphDocument Candidate, GraphGroupValueRow[] Rows)
{
    internal int Changed => Rows.Count(row => row.Before != row.After);
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Offer one existing field on 2–32 nodes of the same ordinary scene-flow type; never replace a variable operand.</summary>
    internal GraphNode[] GroupValueTargets(IReadOnlyCollection<Guid> selected)
    {
        if (selected.Count is < 2 or > MaxGroupNodes || selected.Distinct().Count() != selected.Count) return [];
        var ids = selected.ToHashSet();
        var nodes = Document.Nodes.Where(node => ids.Contains(node.Id)).ToArray();
        if (nodes.Length != ids.Count || !nodes.All(node => CanGroupSelect(node.Id)) ||
            nodes.Any(node => node.NodeTypeId != nodes[0].NodeTypeId)) return [];
        if (nodes[0].NodeTypeId is GraphNodeTypes.Message or GraphNodeTypes.MessageInt)
            return nodes.All(node => node.Properties.TryGetValue("text", out var value) && value.ValueKind == JsonValueKind.String) ? nodes : [];
        // Generated shared-state transactions deliberately remain in their reviewed recipe-specific editors.
        return (IsInteger(nodes[0].NodeTypeId) || nodes[0].NodeTypeId is GraphNodeTypes.PlayerSpeed or GraphNodeTypes.ChangeHealth) &&
            nodes.All(node => TryReadInlineLiteral(node, out _)) ? nodes : [];
    }

    /// <summary>Validate all proposed values on a separate draft, preserving every field except the reviewed constant or message.</summary>
    internal GraphGroupValueEdit PrepareGroupValueEdit(IReadOnlyCollection<Guid> selected, string input, bool relative)
    {
        var nodes = GroupValueTargets(selected);
        if (nodes.Length == 0) throw new InvalidOperationException(EditorLocalization.Get("GraphGroupValueUnavailable"));
        var source = Document;
        var scratch = new SceneGraphDraft(source, _triggers, _sceneTargets, _sceneEntities, _sceneButtons, _hudElements, _sceneAnimations,
            _animationClips, _dynamicBodies, _solidBodies, _angularBodies, _transformTargets, _sceneLights, _sceneEmitters,
            _sceneObjects3D, _dynamicBodies3D, _physicalBodies3D, _positionTargets3D, _animationMarkers, _hudTexts, _behaviourKinds);
        bool message = nodes[0].NodeTypeId is GraphNodeTypes.Message or GraphNodeTypes.MessageInt;
        if (message && relative) throw new InvalidOperationException(EditorLocalization.Get("GraphGroupValueUnavailable"));
        int value = 0;
        if (!message && !int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
            throw new InvalidOperationException(EditorLocalization.Get("GraphIntInvalid"));
        string key = message ? "text" : nodes[0].NodeTypeId == GraphNodeTypes.PlayerSpeed ? "percent" : "value";
        var changes = new Dictionary<Guid, JsonElement>();
        var rows = new List<GraphGroupValueRow>(nodes.Length);
        foreach (var node in nodes)
        {
            string before;
            string after;
            if (message)
            {
                before = ReadValue(node, key);
                after = input;
                if (before != after)
                    scratch.SetProperties(node.Id, input, ReadId(node, "variable_id"), 0);
            }
            else
            {
                _ = TryReadInlineLiteral(node, out int current);
                int next = relative ? checked(current + value) : value;
                before = current.ToString(CultureInfo.InvariantCulture);
                after = next.ToString(CultureInfo.InvariantCulture);
                if (before != after) scratch.SetInlineLiteral(scratch.Find(node.Id)!, next);
            }
            rows.Add(new(node.Id, before, after));
            if (before != after) changes.Add(node.Id, scratch.Find(node.Id)!.Properties[key]);
        }
        // Copy only the literal from the checked scratch. Never normalize unrelated fields or ports of an incomplete source.
        var candidate = changes.Count == 0 ? source : source with
        {
            Nodes = source.Nodes.Select(node => changes.TryGetValue(node.Id, out var replacement) ? node with
            { Properties = new Dictionary<string, JsonElement>(node.Properties) { [key] = replacement } } : node).ToArray()
        };
        return new(source, candidate, rows.ToArray());
    }

    /// <summary>Commit exactly the reviewed candidate with one undo record; a stale selection or source is refused.</summary>
    internal bool ApplyGroupValueEdit(GraphGroupValueEdit review, IReadOnlyCollection<Guid> selected)
    {
        if (!ReferenceEquals(review.Source, Document) || !GroupValueTargets(selected).Select(node => node.Id).SequenceEqual(review.Rows.Select(row => row.Node)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphInlineLiteralStale"));
        if (review.Changed == 0) return false;
        Change(review.Candidate);
        return true;
    }
}
