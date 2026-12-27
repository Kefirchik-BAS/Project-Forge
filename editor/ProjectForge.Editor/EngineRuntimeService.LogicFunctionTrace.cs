namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    internal bool LogicFunctionTraceEnabled { get; private set; }

    /// <summary>Capture completed calls for live inspection, without changing simulation or project data.</summary>
    internal void SetLogicFunctionTraceEnabled(bool enabled)
    {
        if (enabled == LogicFunctionTraceEnabled) return;
        LogicFunctionTraceEnabled = enabled;
        UpdateLogicFunctionTraceCapture();
        LogicRevision++;
    }

    /// <summary>History and breakpoints also retain argument/result snapshots; standalone is off by default.</summary>
    private void UpdateLogicFunctionTraceCapture()
    {
        bool capture = LogicFunctionTraceEnabled || LogicHistoryEnabled || LogicBreakpointCount != 0;
        if (_logic is { } graph) graph.CaptureFunctionCalls = capture;
        if (capture) return;
        if (_logicLast is { FunctionCalls.Length: > 0 } last)
            _logicLast = last with { FunctionCalls = [], OmittedFunctionCalls = 0 };
        if (_logicStoppedSnapshot is { FunctionCalls.Length: > 0 } stopped)
            _logicStoppedSnapshot = stopped with { FunctionCalls = [], OmittedFunctionCalls = 0 };
    }
}
