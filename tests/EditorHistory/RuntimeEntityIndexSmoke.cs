using ProjectForge.Editor;

/// <summary>Identity maps are bidirectional, world-local and independent of authored order.</summary>
internal static class RuntimeEntityIndexSmoke
{
    internal static void Run()
    {
        Guid first=Guid.NewGuid(), second=Guid.NewGuid(), foreign=Guid.NewGuid();
        var index=new RuntimeEntityIndex();
        index.Add(first,11); index.Add(second,22);
        if(!index.TryGetHandle(first,out ulong firstHandle)||firstHandle!=11||
            !index.TryGetId(22,out Guid secondId)||secondId!=second||
            index.HandleOrDefault(second)!=22||index.IdOrDefault(11)!=first||
            index.RequiredHandle(first)!=11)
            throw new Exception("Runtime entity index round-trip");
        if(index.TryGetHandle(Guid.Empty,out ulong invalid)||invalid!=0||
            index.TryGetHandle(foreign,out ulong missing)||missing!=0||
            index.TryGetId(0,out Guid zero)||zero!=Guid.Empty||
            index.TryGetId(ulong.MaxValue,out Guid stale)||stale!=Guid.Empty||
            index.HandleOrDefault(foreign)!=0||index.IdOrDefault(ulong.MaxValue)!=Guid.Empty)
            throw new Exception("Runtime entity index invalid/missing identity");
        try { index.Add(Guid.Empty,33); throw new Exception("Empty UUID registered"); }
        catch(ArgumentException) { }
        try { index.Add(foreign,0); throw new Exception("Zero handle registered"); }
        catch(ArgumentException) { }
        try { index.Add(first,33); throw new Exception("Duplicate UUID replaced"); }
        catch(InvalidOperationException) { }
        try { index.Add(foreign,11); throw new Exception("Duplicate native handle replaced"); }
        catch(InvalidOperationException) { }
        if(index.HandleOrDefault(first)!=11||index.IdOrDefault(11)!=first||
            index.HandleOrDefault(foreign)!=0||index.IdOrDefault(33)!=Guid.Empty)
            throw new Exception("Failed registration mutated the index");
        try { _=index.RequiredHandle(foreign); throw new Exception("Missing required identity accepted"); }
        catch(KeyNotFoundException) { }

        // Opaque native values may legitimately repeat in separate engine worlds.
        var other=new RuntimeEntityIndex();
        other.Add(foreign,11); other.Add(first,99);
        if(other.IdOrDefault(11)!=foreign||other.HandleOrDefault(first)!=99||
            index.IdOrDefault(11)!=first||index.HandleOrDefault(first)!=11)
            throw new Exception("Runtime entity index cross-world leakage");
        index.Clear();
        if(index.TryGetId(11,out _)||index.TryGetHandle(first,out _)||
            index.TryGetId(22,out _)||index.TryGetHandle(second,out _)||
            other.IdOrDefault(11)!=foreign||other.HandleOrDefault(first)!=99)
            throw new Exception("Runtime entity index stale disposal or cross-world clear");
        index.Add(second,44);
        if(index.IdOrDefault(22)!=Guid.Empty||index.IdOrDefault(44)!=second||
            index.HandleOrDefault(second)!=44)
            throw new Exception("Runtime entity index leaked old handle after clear");
        Console.WriteLine("2D runtime entity index: distinct worlds, round-trip, duplicate/invalid/stale handles and clear PASS");
    }
}
