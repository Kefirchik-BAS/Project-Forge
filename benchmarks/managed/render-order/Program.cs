using System.Collections;
using System.Diagnostics;
using ProjectForge.Editor;

// The old DrawOrder algorithm and the actual new production helper use the same
// immutable frame shape and exact layer/depth semantics. Preparing input frames
// outside the measured region prevents snapshot construction from dominating.
const int frames=160,trials=5;
const int entities=4096;

var rows=Enumerable.Range(0,entities)
    .Select(i=>new RenderRow(i,new Pose(i%64,i*2,0,1,1),
        new Appearance((i*7)%13-6,i%5))).ToArray();
IReadOnlyList<RenderRow> MakeFrame(int frame,bool crossing,bool alreadySorted)
{
    var list=rows.ToList();
    list[0]=list[0] with {Transform=list[0].Transform with {
        X=frame,Y=crossing?(frame%2==0?0:entities*3):frame%2*.25}};
    if(alreadySorted)list=list.OrderBy(Layer).ThenBy(Depth).ToList();
    return new ImmutableFrame(list);
}
static int Layer(RenderRow row)=>row.Presentation?.Layer??0;
static double Depth(RenderRow row)=>row.Transform.Y+(row.Presentation?.SortOffset??0);
static PreviewPainterOrder<RenderRow> NewCache()=>new(Layer,Depth);
static LegacyOrder OldCache()=>new(Layer,Depth);

void Measure(string name,bool useDepth,bool crossing=false,bool staticFrame=false,bool alreadySorted=false)
{
    var input=Enumerable.Range(0,frames).Select(frame=>MakeFrame(frame,crossing,alreadySorted)).ToArray();
    if(staticFrame)Array.Fill(input,input[0]);
    var old=OldCache();var next=NewCache();
    // Verify exact sequence, not merely aggregate count, for every frame.
    foreach(var frame in input)
        if(!old.Order(frame,useDepth).SequenceEqual(next.Order(frame,useDepth,true)))
            throw new InvalidOperationException("Painter order mismatch.");
    long Checksum(IEnumerable<RenderRow> result)
    {
        long hash=17;
        foreach(var row in result)
            hash=unchecked(hash*31+row.Id+(long)row.Transform.X);
        return hash;
    }
    long expected=0;
    foreach(var frame in input)expected=unchecked(expected+Checksum(old.Order(frame,useDepth)));
    (double ms,long bytes) Timed(Func<IReadOnlyList<RenderRow>,IEnumerable<RenderRow>> order)
    {
        // Warm both JIT and cached permutation/arrays. Timing includes enumerating
        // every output row (the renderer's actual consumer), no graphics hardware.
        for(int j=0;j<2;j++)foreach(var frame in input)_=Checksum(order(frame));
        long before=GC.GetAllocatedBytesForCurrentThread();
        var start=Stopwatch.GetTimestamp();
        long checksum=0;
        foreach(var frame in input)checksum=unchecked(checksum+Checksum(order(frame)));
        double ms=Stopwatch.GetElapsedTime(start).TotalMilliseconds/frames;
        long bytes=(GC.GetAllocatedBytesForCurrentThread()-before)/frames;
        if(checksum!=expected)throw new InvalidOperationException("Painter checksum mismatch.");
        return(ms,bytes);
    }
    var oldResults=new (double ms,long bytes)[trials];
    var newResults=new (double ms,long bytes)[trials];
    for(int trial=0;trial<trials;trial++)
    {
        // Fresh cache each trial, alternate order to limit process/GC/frequency bias.
        old=OldCache();next=NewCache();
        if(trial%2==0){oldResults[trial]=Timed(frame=>old.Order(frame,useDepth));newResults[trial]=Timed(frame=>next.Order(frame,useDepth,true));}
        else {newResults[trial]=Timed(frame=>next.Order(frame,useDepth,true));oldResults[trial]=Timed(frame=>old.Order(frame,useDepth));}
    }
    Array.Sort(oldResults,(left,right)=>left.ms.CompareTo(right.ms));
    Array.Sort(newResults,(left,right)=>left.ms.CompareTo(right.ms));
    var a=oldResults[trials/2];var b=newResults[trials/2];
    Console.WriteLine($"{name}: {entities} rows, {frames} frames x {trials} trials | {a.ms:F6} -> {b.ms:F6} ms/frame ({a.ms/b.ms:F2}x) | {a.bytes} -> {b.bytes} bytes/frame");
}
Measure("changing pose, fixed layer order",false);
Measure("changing pose, stable depth order",true);
Measure("changing depth crossing",true,crossing:true);
Measure("same immutable mixed-layer frame",false,staticFrame:true);
Measure("same immutable naturally ordered frame",true,staticFrame:true,alreadySorted:true);

internal readonly record struct Pose(double X,double Y,double Rotation,double ScaleX,double ScaleY);
internal readonly record struct Appearance(int Layer,int SortOffset);
internal sealed record RenderRow(int Id,Pose Transform,Appearance? Presentation);
internal sealed class ImmutableFrame(List<RenderRow> rows):IReadOnlyList<RenderRow>
{
    public int Count=>rows.Count;
    public RenderRow this[int index]=>rows[index];
    public IEnumerator<RenderRow> GetEnumerator()=>rows.GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator()=>GetEnumerator();
}

/// <summary>Equivalent to the pre-change immutable runtime DrawOrder implementation.</summary>
internal sealed class LegacyOrder(Func<RenderRow,int> layer,Func<RenderRow,double> depth)
{
    private IReadOnlyList<RenderRow>? _source;
    private RenderRow[]? _sorted;
    private bool _depth;
    internal IEnumerable<RenderRow> Order(IReadOnlyList<RenderRow> rows,bool depthSort)
    {
        if(ReferenceEquals(rows,_source)&&_sorted is not null&&depthSort==_depth)return _sorted;
        int previousLayer=int.MinValue;
        double previousDepth=double.NaN;
        for(int i=0;i<rows.Count;i++)
        {
            var row=rows[i];
            int currentLayer=layer(row);
            double currentDepth=depthSort?depth(row):0;
            if(currentLayer<previousLayer||(currentLayer==previousLayer&&currentDepth.CompareTo(previousDepth)<0))
            {
                _sorted=rows.OrderBy(layer).ThenBy(value=>depthSort?depth(value):0).ToArray();
                _source=rows;_depth=depthSort;
                return _sorted;
            }
            previousLayer=currentLayer;previousDepth=currentDepth;
        }
        return rows;
    }
}
