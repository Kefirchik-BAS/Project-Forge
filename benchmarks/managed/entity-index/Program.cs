using System.Diagnostics;
using ProjectForge.Editor;

const int entities=4096, pairs=128, ticks=100, trials=5;
var ordered=Enumerable.Range(0,entities)
    .Select(i=>(Key:new Guid(i+1,0,0,new byte[8]),Value:10000ul+(ulong)i,Name:$"Entity {i}")).ToList();
var index=new RuntimeEntityIndex();
foreach(var item in ordered)index.Add(item.Key,item.Value);

// Exactly the old capturing LINQ scans used by graph/body and animation marker callers.
ulong OldHandle(Guid id)=>ordered.FirstOrDefault(item=>item.Key==id).Value;
Guid OldId(ulong handle)=>ordered.FirstOrDefault(item=>item.Value==handle).Key;

var random=new Random(7319);
void Measure(string name,int missPercent)
{
    // One representative fixed-tick workload, repeated identically in both paths.
    // 128 forward and 128 reverse lookups; distinct positions and misses are deterministic.
    var queries=Enumerable.Range(0,pairs).Select(i=>
    {
        var item=ordered[random.Next(entities)];
        bool miss=i*100/pairs<missPercent;
        return miss?(new Guid(100000+i,0,0,new byte[8]),90000ul+(ulong)i):(item.Key,item.Value);
    }).ToArray();
    foreach(var query in queries)
        if(OldHandle(query.Item1)!=index.HandleOrDefault(query.Item1)||
            OldId(query.Item2)!=index.IdOrDefault(query.Item2))
            throw new InvalidOperationException("Bidirectional identity mismatch.");

    ulong Run(Func<Guid,ulong> forward,Func<ulong,Guid> reverse)
    {
        ulong checksum=17;
        foreach(var query in queries)
        {
            checksum=unchecked(checksum*31+forward(query.Item1));
            checksum=unchecked(checksum*31+(uint)reverse(query.Item2).GetHashCode());
        }
        return checksum;
    }
    ulong expected=Run(OldHandle,OldId);
    if(Run(index.HandleOrDefault,index.IdOrDefault)!=expected)
        throw new InvalidOperationException("Identity checksum mismatch.");
    (double ms,long bytes) Timed(Func<Guid,ulong> forward,Func<ulong,Guid> reverse)
    {
        for(int i=0;i<20;i++)_ = Run(forward,reverse);
        long before=GC.GetAllocatedBytesForCurrentThread();
        long started=Stopwatch.GetTimestamp();
        for(int tick=0;tick<ticks;tick++)
            if(Run(forward,reverse)!=expected)throw new InvalidOperationException("Tick checksum mismatch.");
        return(Stopwatch.GetElapsedTime(started).TotalMilliseconds/ticks,
            (GC.GetAllocatedBytesForCurrentThread()-before)/ticks);
    }
    var oldResults=new (double ms,long bytes)[trials];
    var newResults=new (double ms,long bytes)[trials];
    for(int trial=0;trial<trials;trial++)
    {
        if(trial%2==0)
        {
            oldResults[trial]=Timed(OldHandle,OldId);
            newResults[trial]=Timed(index.HandleOrDefault,index.IdOrDefault);
        }
        else
        {
            newResults[trial]=Timed(index.HandleOrDefault,index.IdOrDefault);
            oldResults[trial]=Timed(OldHandle,OldId);
        }
    }
    Array.Sort(oldResults,(left,right)=>left.ms.CompareTo(right.ms));
    Array.Sort(newResults,(left,right)=>left.ms.CompareTo(right.ms));
    var a=oldResults[trials/2];var b=newResults[trials/2];
    Console.WriteLine($"{name}: {entities} entities, {pairs*2} lookups/tick, {ticks} ticks x {trials} trials | {a.ms:F6} -> {b.ms:F6} ms/tick ({a.ms/b.ms:F2}x) | {a.bytes} -> {b.bytes} bytes/tick | checksum {expected:X16}");
}
Measure("all present",0);
Measure("half missing",50);
Measure("all missing",100);
