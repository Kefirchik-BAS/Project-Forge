using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Compact dispatch metadata, independent of the full graph debugger's snapshots and variables.</summary>
internal readonly record struct PreviewGraphTimelineEvent(long Revision, long CompletedTick, string EventType,
    Guid? Entity, Guid? Other, Guid? Node, int NodeCount, string? FaultCode, string? Key, Guid? Clip, Guid? Marker);

internal sealed partial class EngineRuntimeService
{
    internal const int MaxGraphTimelinePending = 128;
    private Queue<PreviewGraphTimelineEvent>? _graphTimelinePending;
    private int _graphTimelineDropped;
    internal bool GraphTimelineEnabled => _graphTimelinePending is not null;

    /// <summary>Enable only while the editor's timeline is open; disabling discards queued observations.</summary>
    internal void SetGraphTimelineEnabled(bool enabled)
    {
        if (enabled == GraphTimelineEnabled) return;
        _graphTimelinePending = enabled ? new(MaxGraphTimelinePending) : null;
        _graphTimelineDropped = 0;
    }

    /// <summary>Observe successful committed dispatches without cloning trace arrays or graph state.</summary>
    private void RecordGraphTimeline(GraphDispatchResult result)
    {
        if (_graphTimelinePending is null || result.Trace.Length == 0) return;
        QueueGraphTimeline(new(LogicRevision, _platformTick, _logicEvent, _logicEventEntity, _logicOtherEntity,
            result.Trace[^1], result.Trace.Length, null, _logicEventKey, _logicClipId, _logicMarkerId));
    }

    /// <summary>Record an actual fault node/code; never misattribute a prior successful event to the fault.</summary>
    private void RecordGraphTimelineFault(GraphDiagnosticException exception)
    {
        if (_graphTimelinePending is null) return;
        QueueGraphTimeline(new(LogicRevision, _platformTick, "", null, null, exception.NodeId, 0,
            exception.Code, null, null, null));
    }

    private void QueueGraphTimeline(PreviewGraphTimelineEvent item)
    {
        if (_graphTimelinePending is not { } pending) return;
        if (pending.Count == MaxGraphTimelinePending)
        {
            pending.Dequeue();
            if (_graphTimelineDropped < int.MaxValue) _graphTimelineDropped++;
        }
        pending.Enqueue(item);
    }

    /// <summary>Drain only the compact observation stream; full debugger history is untouched.</summary>
    internal (PreviewGraphTimelineEvent[] Events, int Dropped) DrainGraphTimeline()
    {
        if (_graphTimelinePending is not { } pending) return ([], 0);
        var events = pending.ToArray();
        pending.Clear();
        int dropped = _graphTimelineDropped;
        _graphTimelineDropped = 0;
        return (events, dropped);
    }
}
