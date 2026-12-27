using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>First committed event reaching an armed node in one advance, before later same-tick events.</summary>
internal sealed record LogicBreakpointHit(Guid Node, LogicHistoryEntry Event);

internal sealed partial class EngineRuntimeService
{
    internal const int MaxLogicBreakpoints = 16;
    private HashSet<Guid>? _logicBreakpointNodes;
    internal int LogicBreakpointCount => _logicBreakpointNodes?.Count ?? 0;
    internal long LogicBreakpointRevision { get; private set; }
    internal LogicBreakpointHit? LastLogicBreakpointHit { get; private set; }
    internal bool LogicBreakpointHitThisAdvance { get; private set; }
    internal bool LogicBreakpointAvailable => _logic is not null;
    internal bool LogicBreakpointArmed => LogicBreakpointCount != 0 && LogicBreakpointAvailable;

    /// <summary>Copy the compiled catalog only when the editor opens the debugger.</summary>
    internal GraphTraceNode[] InspectLogicNodes() => _logic?.DescribeNodes() ?? [];

    /// <summary>Copy the currently armed UUIDs in stable order for the editor; no allocation when empty.</summary>
    internal Guid[] InspectLogicBreakpoints() => _logicBreakpointNodes?.Order().ToArray() ?? [];

    /// <summary>Check membership without constructing an inspector snapshot.</summary>
    internal bool IsLogicBreakpointEnabled(Guid node) => _logicBreakpointNodes?.Contains(node) == true;

    /// <summary>Arm or disarm a known node for this world only, enforcing a bounded set without partial changes.</summary>
    internal bool SetLogicBreakpointEnabled(Guid node, bool enabled)
    {
        if (IsLogicBreakpointEnabled(node) == enabled) return true;
        if (enabled)
        {
            if (_logic is null || LogicBreakpointCount >= MaxLogicBreakpoints ||
                _logic.DescribeTrace([node]).Length != 1) return false;
            (_logicBreakpointNodes ??= new()).Add(node);
        }
        else
        {
            _logicBreakpointNodes!.Remove(node);
            if (_logicBreakpointNodes.Count == 0) _logicBreakpointNodes = null;
            if (LastLogicBreakpointHit?.Node == node)
            {
                LastLogicBreakpointHit = null;
                LogicBreakpointHitThisAdvance = false;
            }
        }
        LogicBreakpointRevision++;
        UpdateLogicFunctionTraceCapture();
        return true;
    }

    /// <summary>Release all watches and their independently retained snapshot.</summary>
    internal void ClearLogicBreakpoints()
    {
        if (_logicBreakpointNodes is null) return;
        _logicBreakpointNodes = null;
        LastLogicBreakpointHit = null;
        LogicBreakpointHitThisAdvance = false;
        LogicBreakpointRevision++;
        UpdateLogicFunctionTraceCapture();
    }

    /// <summary>Resume or single-step is not blocked by a previous hit.</summary>
    private void BeginLogicBreakpointAdvance() => LogicBreakpointHitThisAdvance = false;

    /// <summary>Find the first watched UUID in actual route order, preserving the first event while the tick finishes.</summary>
    private void ObserveLogicBreakpoint(Guid[] trace)
    {
        if (LogicBreakpointHitThisAdvance || _logicBreakpointNodes is not { } armed) return;
        foreach (Guid node in trace)
        {
            if (!armed.Contains(node)) continue;
            if (InspectLogic() is not { } snapshot) return;
            LastLogicBreakpointHit = new(node, new(LogicRevision, _platformTick, snapshot, SessionState.Inspect()));
            LogicBreakpointHitThisAdvance = true;
            return;
        }
    }
}
