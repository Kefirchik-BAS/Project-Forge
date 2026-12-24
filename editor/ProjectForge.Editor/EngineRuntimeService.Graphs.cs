using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private GraphInstance? _logic;
    private int _logicBudget = GraphCompiler.MaxNodes;
    private string? _logicMessage, _logicFault;

    /// <summary>Last graph-authored text or the isolated runtime fault, visible in the preview and standalone HUD.</summary>
    internal string? LogicStatus => _logicFault ?? _logicMessage;

    /// <summary>Creates one graph instance per world and executes its start event before trigger observation.</summary>
    private void StartLogic(CompiledGraph? graph)
    {
        if (graph is null) return;
        _logic = graph.Instantiate();
        try { ApplyLogicResult(_logic.Start()); }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }

    /// <summary>Resets a shared budget once per managed update or explicit F6 step.</summary>
    private void ResetLogicBudget() => _logicBudget = GraphCompiler.MaxNodes;

    /// <summary>Dispatches a trigger event without exposing any native or editor authority to the graph.</summary>
    private void ObserveLogicEnter(Guid other)
    {
        if (_logic is null) return;
        try { ApplyLogicResult(_logic.Enter(other, _logicBudget)); }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }

    /// <summary>Commits the graph presentation result only after the compiler runtime accepts the whole event.</summary>
    private void ApplyLogicResult(GraphDispatchResult result)
    {
        _logicBudget -= result.Trace.Length;
        if (result.Message is not null) _logicMessage = result.Message;
    }

    /// <summary>Terminates only the faulty graph instance, never the existing native game world.</summary>
    private void StopFaultedLogic(GraphDiagnosticException error)
    {
        _logicFault = EditorLocalization.Format("LogicFault", error.Code, error.NodeId?.ToString("D") ?? "-");
        _logic = null;
        Console.Error.WriteLine(error);
    }
}
