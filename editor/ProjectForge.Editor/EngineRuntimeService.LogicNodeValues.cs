namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    internal bool LogicNodeValueTraceEnabled { get; private set; }

    /// <summary>Record prospective integer observations only; never fabricate prior values or mutate authored data.</summary>
    internal void SetLogicNodeValueTraceEnabled(bool enabled)
    {
        if (enabled == LogicNodeValueTraceEnabled) return;
        LogicNodeValueTraceEnabled = enabled;
        if (_logic is { } graph) graph.CaptureNodeValues = enabled;
        if (!enabled)
        {
            if (_logicLast is { NodeValues.Length: > 0 } last)
                _logicLast = last with { NodeValues = [], OmittedNodeValues = 0 };
            if (_logicStoppedSnapshot is { NodeValues.Length: > 0 } stopped)
                _logicStoppedSnapshot = stopped with { NodeValues = [], OmittedNodeValues = 0 };
            // Explicitly retained event history and breakpoint hits remain independent snapshots.
        }
        LogicRevision++;
    }
}
