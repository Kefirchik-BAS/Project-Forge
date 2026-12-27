namespace ProjectForge.Editor;

/// <summary>A bounded, observational copy of graph state at an event dispatch boundary.</summary>
internal sealed record LogicHistoryEntry(long Revision, long Tick, LogicDebugSnapshot Snapshot,
    KeyValuePair<string, int>[] Session);

internal sealed partial class EngineRuntimeService
{
    internal const int MaxLogicHistory = 32;
    private Queue<LogicHistoryEntry>? _logicHistory;
    internal bool LogicHistoryEnabled => _logicHistory is not null;
    internal long LogicHistoryRevision { get; private set; }

    /// <summary>Opt in for this preview only; disable releases all snapshots immediately.</summary>
    internal void SetLogicHistoryEnabled(bool enabled)
    {
        if (enabled == LogicHistoryEnabled) return;
        _logicHistory = enabled ? new(MaxLogicHistory) : null;
        UpdateLogicFunctionTraceCapture();
        LogicHistoryRevision++;
    }

    /// <summary>Clear retained events without changing graph execution or the current recording choice.</summary>
    internal void ClearLogicHistory()
    {
        if (_logicHistory is not { Count: > 0 } history) return;
        history.Clear();
        LogicHistoryRevision++;
    }

    /// <summary>Return oldest-to-newest entries, never reconstructing past events from live state.</summary>
    internal LogicHistoryEntry[] InspectLogicHistory() => _logicHistory?.ToArray() ?? [];

    /// <summary>Record after dispatch/commands or isolated fault; zero snapshot allocation when disabled.</summary>
    private void RecordLogicHistory()
    {
        if (_logicHistory is not { } history || InspectLogic() is not { } snapshot) return;
        if (history.Count == MaxLogicHistory) history.Dequeue();
        history.Enqueue(new(LogicRevision, _platformTick, snapshot, SessionState.Inspect()));
        LogicHistoryRevision++;
    }
}
