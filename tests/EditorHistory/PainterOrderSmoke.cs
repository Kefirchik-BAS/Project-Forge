using ProjectForge.Editor;

/// <summary>Exercise production painter cache independently of the graphics API.</summary>
internal static class PainterOrderSmoke
{
    private sealed record Row(int Id,int Layer,double Depth,int Pose=0);
    private static PreviewPainterOrder<Row> Cache()=>new(row=>row.Layer,row=>row.Depth);
    private static Row[] Expected(IEnumerable<Row> source,bool depth)=>source.OrderBy(row=>row.Layer)
        .ThenBy(row=>depth?row.Depth:0).ToArray();

    internal static void Run()
    {
        var cache=Cache();
        Row[] original=[new(0,2,2),new(1,-1,0),new(2,2,1),new(3,-1,0)];
        var ordered=cache.Order(original,true,true);
        if(!ordered.SequenceEqual(Expected(original,true)) || !ReferenceEquals(ordered,cache.Order(original,true,true)))
            throw new Exception("Painter initial stable layer/depth sort");
        // New immutable frame, changed visual pose, unchanged ordering.
        Row[] moved=[original[0] with {Pose=30},original[1],original[2],original[3]];
        var current=cache.Order(moved,true,true);
        if(!current.SequenceEqual(Expected(moved,true)) || ReferenceEquals(current,ordered) ||
            !ordered.SequenceEqual(Expected(original,true)) || ordered.Single(row=>row.Id==0).Pose!=0)
            throw new Exception("Painter changed-frame view or previously published mutation");
        // A depth crossing and a newly equal key must re-establish stable authored tie order.
        Row[] tied=[moved[0] with {Depth=1},moved[1],moved[2],moved[3]];
        if(!cache.Order(tied,true,true).SequenceEqual(Expected(tied,true)))
            throw new Exception("Painter depth tie invalidation");
        Row[] layerChanged=[tied[0] with {Layer=-2},tied[1],tied[2],tied[3]];
        if(!cache.Order(layerChanged,true,true).SequenceEqual(Expected(layerChanged,true)) ||
            !cache.Order(layerChanged,false,true).SequenceEqual(Expected(layerChanged,false)))
            throw new Exception("Painter layer or depth-mode invalidation");
        // Same count but a different authored order; valid permutations are determined
        // by current source indices and keys, not by UUIDs or stale records.
        Row[] reordered=[layerChanged[3],layerChanged[2],layerChanged[1],layerChanged[0]];
        if(!cache.Order(reordered,false,true).SequenceEqual(Expected(reordered,false)))
            throw new Exception("Painter authored reordering");
        Row[] removed=[reordered[1],reordered[0],reordered[3]];
        if(!cache.Order(removed,true,true).SequenceEqual(Expected(removed,true)) ||
            cache.Order(Array.Empty<Row>(),true,true).Any())
            throw new Exception("Painter count or empty invalidation");
        Row[] one=[removed[0]];
        if(!ReferenceEquals(cache.Order(one,true,true),one))
            throw new Exception("Painter single/identity fast path");
        var already=Expected(removed,true);
        if(!ReferenceEquals(cache.Order(already,true,true),already) ||
            !ReferenceEquals(cache.Order(already,true,true),already))
            throw new Exception("Painter sorted identity");

        // Synthetic mutable inputs remain uncached and deferred when a sort is needed.
        List<Row> mutable=[new(10,5,0),new(11,0,0)];
        var deferred=cache.Order(mutable,false,false);
        mutable[0]=mutable[0] with {Layer=-5};
        if(!deferred.SequenceEqual(Expected(mutable,false)) ||
            !ReferenceEquals(cache.Order(mutable,false,false),mutable))
            throw new Exception("Painter mutable source semantics");
        if(!ReferenceEquals(cache.Order(already,true,true),already))
            throw new Exception("Mutable input poisoned immutable cache");

        cache.Clear();
        if (!ordered.SequenceEqual(Expected(original,true)) || !current.SequenceEqual(Expected(moved,true)) ||
            !cache.Order(reordered,false,true).SequenceEqual(Expected(reordered,false)))
            throw new Exception("Painter world disposal changed detached orders");

        // Deterministic stress: varying layers, depths, ties, NaN and source count/order.
        var random=new Random(7319);
        for(int frame=0;frame<500;frame++)
        {
            var rows=Enumerable.Range(0,random.Next(0,130)).Select(index=>
                new Row(index,random.Next(-3,4),index%11==0?double.NaN:random.Next(-5,6),frame))
                .OrderBy(_=>random.Next()).ToArray();
            bool depthSort=frame%3!=0;
            var expected=Expected(rows,depthSort);
            var view=cache.Order(rows,depthSort,true);
            if(!view.SequenceEqual(expected)||!ReferenceEquals(cache.Order(rows,depthSort,true),view))
                throw new Exception($"Painter stress frame {frame}");
            if(frame%17==0)
            {
                _=cache.Order(Array.Empty<Row>(),depthSort,true);
                if(!view.SequenceEqual(expected))
                    throw new Exception("Painter detached view");
            }
        }
        Console.WriteLine("2D painter order: immutable reuse, current keys/ties, modes, count, mutable isolation PASS");
    }
}
