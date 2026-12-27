using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

/// <summary>One observed phase of a typed graph/C# message, not a replay command.</summary>
internal enum CSharpExchangePhase { Accepted, Rejected, Queued, Delivered, Unsubscribed, Overflow, Faulted }
internal readonly record struct CSharpExchangeEntry(long Sequence,long Tick,Guid Entity,string Endpoint,int Value,
    GraphIntEndpointDirection Direction,CSharpExchangePhase Phase);

internal sealed partial class EngineRuntimeService
{
    internal const int MaxCSharpExchange=64;
    private Queue<CSharpExchangeEntry>? _csharpExchange;
    private bool _csharpExchangeEnabled;
    private long _csharpExchangeRevision;
    private int _csharpExchangeDropped;
    internal bool CSharpExchangeEnabled=>_csharpExchangeEnabled;
    internal long CSharpExchangeRevision=>_csharpExchangeRevision;
    internal int CSharpExchangeDropped=>_csharpExchangeDropped;

    /// <summary>Opt-in editor recording. Disabling freezes the existing trace; stock games never allocate it.</summary>
    internal void SetCSharpExchangeEnabled(bool enabled)
    {
        if(enabled==_csharpExchangeEnabled)return;
        _csharpExchangeEnabled=enabled;
        if(enabled)_csharpExchange??=new(MaxCSharpExchange);
        _csharpExchangeRevision++;
    }

    /// <summary>Clear retained rows and omitted count without replaying or changing gameplay.</summary>
    internal void ClearCSharpExchange()
    {
        _csharpExchange?.Clear();
        _csharpExchangeDropped=0;
        _csharpExchangeRevision++;
    }

    /// <summary>Detached bounded snapshot, ordered from oldest to newest.</summary>
    internal CSharpExchangeEntry[] InspectCSharpExchange()=>_csharpExchange?.ToArray()??[];

    /// <summary>Record at the actual host dispatch boundary; no snapshots or formatting during simulation.</summary>
    private void RecordCSharpExchange(Guid entity,string name,int value,GraphIntEndpointDirection direction,CSharpExchangePhase phase)
    {
        if(!_csharpExchangeEnabled||_csharpExchange is not { } rows)return;
        if(rows.Count==MaxCSharpExchange)
        {
            rows.Dequeue();
            if(_csharpExchangeDropped<int.MaxValue)_csharpExchangeDropped++;
        }
        rows.Enqueue(new(++_csharpExchangeRevision,CompletedFixedTicks,entity,name,value,direction,phase));
    }
}
