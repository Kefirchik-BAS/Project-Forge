using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Latest actual observation of a node in this world, including the precise dispatch identity.</summary>
internal readonly record struct LatestLogicNodeValue(GraphNodeValueTrace Value, string NodeType, string EventType,
    long Revision, long Tick);

internal sealed partial class EngineRuntimeService
{
    internal bool LogicNodeValueTraceEnabled { get; private set; }
    private Dictionary<Guid,LatestLogicNodeValue>? _latestNodeValues;

    /// <summary>Keep at most one exact observation per compiled node, and only while recording is explicitly enabled.</summary>
    private void ObserveLatestNodeValues(GraphDispatchResult result,string eventType)
    {
        if(!LogicNodeValueTraceEnabled||_logic is not { } graph)return;
        if(result.NodeValues.Length>0)
        {
            var trace=graph.DescribeTrace(result.Trace);
            foreach(var value in result.NodeValues)
            {
                if(value.Step<1||value.Step>trace.Length||trace[value.Step-1].Id!=value.NodeId)continue;
                (_latestNodeValues??=new())[value.NodeId]=new(value,trace[value.Step-1].Type,eventType,LogicRevision,_platformTick);
            }
        }
        // If a capped dispatch executed a node again without recording that occurrence,
        // its older value is no longer the latest. Retain other nodes' exact observations.
        if(result.OmittedNodeValues>0&&_latestNodeValues is { } latest)
        {
            var visited=new HashSet<Guid>();
            for(int i=result.Trace.Length-1;i>=0;i--)
                if(visited.Add(result.Trace[i])&&latest.TryGetValue(result.Trace[i],out var previous)&&
                    (previous.Revision!=LogicRevision||previous.Value.Step!=i+1))latest.Remove(result.Trace[i]);
        }
    }

    /// <summary>Look up the exact current world identity rather than a stale render frame.</summary>
    internal string? InspectLogicOwnerName(Guid id) => _entityHandles.FirstOrDefault(entity=>entity.Key==id).Name;

    /// <summary>Copy only on debugger request; no world-state mutation or capture in exported games.</summary>
    internal LatestLogicNodeValue[] InspectLatestLogicNodeValues() =>
        _latestNodeValues?.Values.OrderBy(v=>v.Value.NodeId).ToArray()??[];

    /// <summary>Record prospective integer observations only; never fabricate prior values or mutate authored data.</summary>
    internal void SetLogicNodeValueTraceEnabled(bool enabled)
    {
        if (enabled == LogicNodeValueTraceEnabled) return;
        LogicNodeValueTraceEnabled = enabled;
        if (_logic is { } graph) graph.CaptureNodeValues = enabled;
        if (!enabled)
        {
            _latestNodeValues=null;
            if (_logicLast is { NodeValues.Length: > 0 } last)
                _logicLast = last with { NodeValues = [], OmittedNodeValues = 0 };
            if (_logicStoppedSnapshot is { NodeValues.Length: > 0 } stopped)
                _logicStoppedSnapshot = stopped with { NodeValues = [], OmittedNodeValues = 0 };
            // Explicitly retained event history and breakpoint hits remain independent snapshots.
        }
        LogicRevision++;
    }
}
