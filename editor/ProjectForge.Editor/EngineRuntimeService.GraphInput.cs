using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private const int GraphKeyQueueLimit = 128;
    private readonly HashSet<string> _heldGraphKeys = new(StringComparer.Ordinal);
    private readonly Queue<(string? Key, bool Pressed, Guid Button)> _graphKeyQueue = new();
    private bool _graphKeyOverflow;

    /// <summary>Accepts a supported physical key only if bound in this world, coalescing OS keyboard repeat.</summary>
    internal bool SetGraphKey(string key, bool pressed)
    {
        if (!_hasFocus || GameEnded || PendingScene is not null || _logic is not { HasKeyBindings: true } graph ||
            !GraphInputKeys.IsSupported(key) || (!graph.HasKeyEvent(key, true) && !graph.HasKeyEvent(key, false))) return false;
        bool changed = pressed ? _heldGraphKeys.Add(key) : _heldGraphKeys.Remove(key);
        if (!changed || !graph.HasKeyEvent(key, pressed) || _graphKeyOverflow) return true;
        if (_graphKeyQueue.Count >= GraphKeyQueueLimit)
            _graphKeyOverflow = true;
        else
            _graphKeyQueue.Enqueue((key, pressed, Guid.Empty));
        return true;
    }

    /// <summary>Accepts one actual UI activation into the shared bounded input queue.</summary>
    internal bool QueueHudClick(Guid button)
    {
        if (!_hasFocus || GameEnded || PendingScene is not null || _logic is not { HasUiBindings: true } graph ||
            !graph.HasUiEvent(button) || !IsHudVisible(button) || !IsHudButtonEnabled(button) || !Hud.Buttons.Any(b => b.Id == button)) return false;
        if (_graphKeyQueue.Count >= GraphKeyQueueLimit) _graphKeyOverflow = true;
        else if (!_graphKeyOverflow) _graphKeyQueue.Enqueue((null, false, button));
        return true;
    }

    /// <summary>Focus loss discards held/pending edges without inventing releases or firing gameplay actions.</summary>
    private void ClearGraphInput()
    {
        _heldGraphKeys.Clear();
        _graphKeyQueue.Clear();
        _graphKeyOverflow = false;
    }

    /// <summary>Executes pending edges once at the first successful tick, with the shared graph budget.</summary>
    private void AdvanceGraphInput(uint steps)
    {
        if (steps == 0 || _logic is not { } graph || (!graph.HasKeyBindings && !graph.HasUiBindings) || GameEnded || PendingScene is not null) return;
        try
        {
            if (_graphKeyOverflow)
                throw new GraphDiagnosticException("GRAPH_INPUT_OVERFLOW", graph.GraphId, null, "Graph input transition queue overflow.");
            while (!GameEnded && PendingScene is null && _graphKeyQueue.TryDequeue(out var edge))
                if (edge.Key is { } key)
                    ApplyLogicResult(graph.KeyChanged(key, edge.Pressed, _logicBudget, CaptureGraphGameSnapshot()), edge.Pressed ? "GraphKeyDown" : "GraphKeyUp", null, key);
                // An earlier event may have hidden or disabled this button after its click was queued.
                else if (IsHudVisible(edge.Button) && IsHudButtonEnabled(edge.Button))
                    ApplyLogicResult(graph.ClickUi(edge.Button, _logicBudget, CaptureGraphGameSnapshot()), "GraphUiClick", edge.Button);
        }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }
}
