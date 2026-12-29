using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Find exactly two adjacent single-input/single-output actions and their three distinct links.
    /// No event, condition, join, terminal or cycle is crossed.</summary>
    private (GraphConnection Before, GraphConnection Between, GraphConnection After)? RuleMove(Guid id, bool down)
    {
        if (!CanBypassNode(id)) return null;
        var incoming = Document.Connections.Single(e => e.ToNodeId == id);
        var outgoing = Document.Connections.Single(e => e.FromNodeId == id);
        Guid other = down ? outgoing.ToNodeId : incoming.FromNodeId;
        if (!CanBypassNode(other)) return null;
        var before = down ? incoming : Document.Connections.Single(e => e.ToNodeId == other);
        var between = down ? outgoing : incoming;
        var after = down ? Document.Connections.Single(e => e.FromNodeId == other) : outgoing;
        if (new[] { before.FromNodeId, between.FromNodeId, between.ToNodeId, after.ToNodeId }.Distinct().Count() != 4 ||
            new[] { before.Id, between.Id, after.Id }.Distinct().Count() != 3 || after.Id == Guid.Empty ||
            Document.Connections.Count(e => e.ToNodeId == after.ToNodeId) != 1) return null;
        return (before, between, after);
    }

    /// <summary>Report whether a move can preserve the original route without making choices for the author.</summary>
    internal bool CanMoveRuleStep(Guid id, bool down) => RuleMove(id, down) is not null;

    /// <summary>Swap adjacent action order without changing their identities, parameters, layout or notes; one undo.</summary>
    internal void MoveRuleStep(Guid id, bool down)
    {
        if (RuleMove(id, down) is not { } route)
            throw new InvalidOperationException(EditorLocalization.Get("RuleMoveUnavailable"));
        var (before, between, after) = route;
        var first = between.FromNodeId; var second = between.ToNodeId;
        Change(Document with { Connections = Document.Connections.Select(e =>
            ReferenceEquals(e, before) ? e with { ToNodeId = second } :
            ReferenceEquals(e, between) ? e with { FromNodeId = second, ToNodeId = first } :
            ReferenceEquals(e, after) ? e with { FromNodeId = first } : e).ToArray() });
    }
}
