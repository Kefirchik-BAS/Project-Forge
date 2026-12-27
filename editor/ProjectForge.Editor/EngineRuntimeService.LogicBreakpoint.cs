using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>First committed event reaching the watched node in one advance, before later same-tick events.</summary>
internal sealed record LogicBreakpointHit(Guid Node, LogicHistoryEntry Event);

internal sealed partial class EngineRuntimeService
{
    internal Guid? LogicBreakpointNode { get; private set; }
    internal LogicBreakpointHit? LastLogicBreakpointHit { get; private set; }
    internal bool LogicBreakpointHitThisAdvance { get; private set; }
    internal bool LogicBreakpointAvailable => _logic is not null;
    internal bool LogicBreakpointArmed => LogicBreakpointNode.HasValue && LogicBreakpointAvailable;

    /// <summary>Copy the compiled catalog only when the editor opens the debugger.</summary>
    internal GraphTraceNode[] InspectLogicNodes() => _logic?.DescribeNodes() ?? [];

    /// <summary>Select one node for this world only; reject unknown UUIDs without changing the existing watch.</summary>
    internal bool SetLogicBreakpoint(Guid? node)
    {
        if (node.HasValue && (_logic is null || _logic.DescribeTrace([node.Value]).Length != 1)) return false;
        if (LogicBreakpointNode == node) return true;
        LogicBreakpointNode = node;
        LastLogicBreakpointHit = null;
        LogicBreakpointHitThisAdvance = false;
        return true;
    }

    /// <summary>Resume or single-step is not blocked by a previous hit.</summary>
    private void BeginLogicBreakpointAdvance() => LogicBreakpointHitThisAdvance = false;

    /// <summary>Check only successful committed routes, preserving the first hit while the tick finishes.</summary>
    private void ObserveLogicBreakpoint(Guid[] trace)
    {
        if (LogicBreakpointHitThisAdvance || LogicBreakpointNode is not Guid node ||
            Array.IndexOf(trace, node) < 0 || InspectLogic() is not { } snapshot) return;
        LastLogicBreakpointHit = new(node, new(LogicRevision, _platformTick, snapshot, SessionState.Inspect()));
        LogicBreakpointHitThisAdvance = true;
    }
}
