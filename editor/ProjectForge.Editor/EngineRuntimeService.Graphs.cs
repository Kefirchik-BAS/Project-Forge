using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private GraphInstance? _logic;
    private int _logicBudget = GraphCompiler.MaxNodes;
    private string? _logicMessage, _logicFault;
    private bool _logicHasHealth;

    /// <summary>Last graph-authored text or the isolated runtime fault, visible in the preview and standalone HUD.</summary>
    internal string? LogicStatus => _logicFault ?? _logicMessage;

    /// <summary>Creates one graph instance per world before movement/trigger configuration.</summary>
    private void InitializeLogic(CompiledGraph? graph)
    {
        _logic = graph?.Instantiate();
        _logicHasHealth = graph?.HasHealthCommands == true;
    }

    /// <summary>Executes Start after gameplay initialization but before the first trigger observation.</summary>
    private void StartLogic()
    {
        if (_logic is null) return;
        try { ApplyLogicResult(_logic.Start()); }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }

    /// <summary>Resets a shared budget once per managed update or explicit F6 step.</summary>
    private void ResetLogicBudget() => _logicBudget = GraphCompiler.MaxNodes;

    /// <summary>Dispatches a trigger event without exposing any native or editor authority to the graph.</summary>
    private void ObserveLogicTrigger(Guid other, bool entered)
    {
        if (_logic is null) return;
        try { ApplyLogicResult(entered ? _logic.Enter(other, _logicBudget) : _logic.Exit(other, _logicBudget)); }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }

    /// <summary>Commits the graph presentation result only after the compiler runtime accepts the whole event.</summary>
    private void ApplyLogicResult(GraphDispatchResult result)
    {
        _logicBudget -= result.Trace.Length;
        if (result.Message is not null) _logicMessage = result.Message;
        // Only a successful event publishes commands. The first terminal outcome wins.
        foreach (var command in result.Commands)
        {
            if (GameEnded || PendingScene is not null) break;
            switch (command.Kind)
            {
                case GraphGameCommandKind.ChangeHealth:
                    PlayerHealth = Math.Clamp(PlayerHealth + command.Value, 0, 100);
                    GameLost = PlayerHealth == 0;
                    break;
                case GraphGameCommandKind.Win: GameWon = true; _lockedFinish = false; break;
                case GraphGameCommandKind.Lose: PlayerHealth = 0; GameLost = true; break;
            }
        }
    }

    /// <summary>Terminates only the faulty graph instance, never the existing native game world.</summary>
    private void StopFaultedLogic(GraphDiagnosticException error)
    {
        _logicFault = EditorLocalization.Format("LogicFault", error.Code, error.NodeId?.ToString("D") ?? "-");
        _logic = null;
        Console.Error.WriteLine(error);
    }
}
