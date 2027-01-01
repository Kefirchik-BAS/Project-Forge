using System.Diagnostics;
using System.Text.Json;
using ProjectForge.VisualLogic;

/// <summary>Exercise the actual compiled graph timer scheduler independently from UI or rendering.</summary>
internal static class GraphTimerSchedulingSmoke
{
    /// <summary>Create one bounded graph; all timers share an ordinary increment and end chain.</summary>
    private static (CompiledGraph Program, Guid Variable, Guid[] Timers, Guid Add, Guid End) Fixture(int count, bool mixed = false, bool commands = false, bool watch = false,int crossing=0,int delta=1)
    {
        Guid variable = Guid.NewGuid();
        GraphNode Node(string type, params (string Key, object Value)[] props) => new()
        {
            Id = Guid.NewGuid(), NodeTypeId = type, NodeVersion = 1, Position = new() { X = 0, Y = 0 },
            Properties = props.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value)),
            Ports = GraphNodeTypes.Ports(type)
        };
        GraphEvent Entry(GraphNode node) => new()
        {
            Id = Guid.NewGuid(), EventTypeId = node.NodeTypeId, EntryNodeId = node.Id, Name = node.NodeTypeId, PayloadParameters = []
        };
        GraphConnection Connect(GraphNode from, GraphNode to) => new()
        {
            Id = Guid.NewGuid(), FromNodeId = from.Id, FromPortId = "out", ToNodeId = to.Id, ToPortId = "in"
        };
        var start = Node(GraphNodeTypes.Start);
        var end = Node(GraphNodeTypes.End);
        var add = Node(GraphNodeTypes.AddInt, ("variable_id", variable), ("value", delta));
        var health = Node(GraphNodeTypes.ChangeHealth, ("value", -5));
        var speed = Node(GraphNodeTypes.PlayerSpeed, ("percent", 125));
        var timers = Enumerable.Range(0, count).Select(i => Node(GraphNodeTypes.Timer,
            ("interval_ticks", mixed && i % 2 != 0 ? 2 : 1), ("repeat", !mixed || i % 3 != 0))).ToArray();
        if(watch)
        {
            for(int i=0;i<3;i++)
            {
                timers[i].Properties["variable_id"]=JsonSerializer.SerializeToElement(variable);
                timers[i].Properties["change_direction"]=JsonSerializer.SerializeToElement(i-1);
            }
        }
        if(crossing!=0)
        {
            timers[0].Properties["variable_id"]=JsonSerializer.SerializeToElement(variable);
            timers[0].Properties["change_direction"]=JsonSerializer.SerializeToElement(crossing);
            timers[0].Properties["watch_threshold"]=JsonSerializer.SerializeToElement(Math.Sign(crossing)*5);
        }
        // Deliberately reverse event order relative to node order; scheduling follows Events, not Nodes or UUID sorting.
        var authored = timers.Reverse().ToArray();
        var graph = new GraphDocument
        {
            Format = "forge-graph", SchemaVersion = 1, GraphId = Guid.NewGuid(), Name = "Timer scheduling",
            Variables = [new GraphVariable { Id = variable, Name = "Count", DataType = "Int32", DefaultValue = JsonSerializer.SerializeToElement(0) }],
            Functions = [], ExposedParameters = [],
            Events = new[] { Entry(start) }.Concat(authored.Select(Entry)).ToArray(),
            Nodes = (commands ? new[] { start, add, health, speed, end } : new[] { start, add, end }).Concat(timers).ToArray(),
            Connections = (commands
                ? new[] { Connect(start, end), Connect(add, health), Connect(health, speed), Connect(speed, end) }
                : new[] { Connect(start, end), Connect(add, end) }).Concat(timers.Select(timer => Connect(timer, add))).ToArray()
        };
        return (GraphCompiler.Compile(graph), variable, authored.Select(timer => timer.Id).ToArray(), add.Id, end.Id);
    }

    /// <summary>Shared-key observations use committed tick-boundary values, independent of their writer.</summary>
    private static void VerifySharedKeyWatches()
    {
        const string keyA="Inventory.Stock",keyB="Quest.Stage";
        GraphNode Node(string type,params(string Key,object Value)[] props)=>new()
        {
            Id=Guid.NewGuid(),NodeTypeId=type,NodeVersion=1,Position=new(){X=0,Y=0},
            Properties=props.ToDictionary(p=>p.Key,p=>JsonSerializer.SerializeToElement(p.Value)),Ports=GraphNodeTypes.Ports(type)
        };
        GraphEvent Entry(GraphNode node)=>new(){Id=Guid.NewGuid(),EventTypeId=node.NodeTypeId,EntryNodeId=node.Id,Name=node.NodeTypeId,PayloadParameters=[]};
        GraphConnection Connect(GraphNode from,GraphNode to)=>new(){Id=Guid.NewGuid(),FromNodeId=from.Id,FromPortId="out",ToNodeId=to.Id,ToPortId="in"};
        var start=Node(GraphNodeTypes.Start);var end=Node(GraphNodeTypes.End);
        var normal=Node(GraphNodeTypes.Timer,("interval_ticks",1),("repeat",true));
        var writeA=Node(GraphNodeTypes.CommandSessionInt,("key",keyA),("operation","add"),("value",3));
        var writeB=Node(GraphNodeTypes.CommandSessionInt,("key",keyB),("operation","add"),("value",1));
        var changed=Node(GraphNodeTypes.SessionIntChanged,("key",keyA),("change_direction",0));
        var rise=Node(GraphNodeTypes.SessionIntChanged,("key",keyA),("change_direction",3),("watch_threshold",5));
        var fall=Node(GraphNodeTypes.SessionIntChanged,("key",keyA),("change_direction",-3),("watch_threshold",5));
        var other=Node(GraphNodeTypes.SessionIntChanged,("key",keyB),("change_direction",0));
        var graph=new GraphDocument
        {
            Format="forge-graph",SchemaVersion=1,GraphId=Guid.NewGuid(),Name="Shared key watches",
            Variables=[],Functions=[],ExposedParameters=[],
            Events=[Entry(start),Entry(rise),Entry(other),Entry(changed),Entry(fall),Entry(normal)],
            Nodes=[start,end,normal,writeA,writeB,changed,rise,fall,other],
            Connections=[Connect(start,end),Connect(normal,writeA),Connect(writeA,end),Connect(changed,writeB),
                Connect(writeB,end),Connect(rise,end),Connect(fall,end),Connect(other,end)]
        };
        var program=GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(graph)));
        var state=GraphSessionState.FromValues([new(keyA,2)]);
        var clock=program.Instantiate(session:state);
        void Due(params Guid[] expected)
        {
            if(!clock.AdvanceTimerTick().SequenceEqual(expected))throw new Exception("Shared watch schedule changed or fired too early.");
        }
        void Reject(Action operation,string code)
        {
            try{operation();}
            catch(GraphDiagnosticException error)when(error.Code==code){return;}
            throw new Exception("Expected shared watch diagnostic "+code);
        }
        Due();
        clock.Start();
        if(clock.SessionWatchKey(rise.Id)!=keyA||clock.SessionWatchKey(normal.Id) is not null)
            throw new Exception("Shared watch identity was lost.");
        Due(normal.Id);
        // A failed writer must not change the committed sample.
        Reject(()=>clock.FireTimer(normal.Id,2),"GRAPH_BUDGET");
        if(state.Read(keyA)!=2)throw new Exception("Faulted shared writer committed.");
        Due(normal.Id);clock.FireTimer(normal.Id,256);
        if(state.Read(keyA)!=5)throw new Exception("Shared writer did not commit the threshold.");
        Due(rise.Id,changed.Id,normal.Id);
        clock.FireTimer(rise.Id,256);clock.FireTimer(changed.Id,256);
        if(state.Read(keyB)!=1||clock.FireTimer(changed.Id,256).Trace.Length!=0)
            throw new Exception("Shared watch did not consume eligibility once.");
        // Acyclic A->B change becomes visible only after the next sample.
        Due(other.Id,normal.Id);clock.FireTimer(other.Id,256);
        Due(normal.Id);
        if(!state.TryWrite("inventory.Stock",99))throw new Exception("External writer fixture failed.");
        Due(normal.Id);
        if(!state.TryWrite(keyA,7))throw new Exception("External writer failed.");
        Due(changed.Id,normal.Id);
        if(!state.TryWrite(keyA,4))throw new Exception("External rearm failed.");
        Due(changed.Id,fall.Id,normal.Id);
        if(!state.TryWrite(keyA,5))throw new Exception("External threshold failed.");
        Due(rise.Id,changed.Id,normal.Id);
        // On transition/restore, inherited values form the baseline, not a phantom event.
        var inherited=program.Instantiate(session:state.Clone());inherited.Start();
        if(!inherited.AdvanceTimerTick().SequenceEqual(new[]{normal.Id}))
            throw new Exception("Inherited shared value fired on world entry.");
        // A legitimate Start write (not the seed itself) is observed on the first executed tick.
        var startWriter=graph with{Connections=graph.Connections.Where(e=>e.FromNodeId!=start.Id).Append(Connect(start,writeA)).ToArray()};
        var first=GraphCompiler.Compile(startWriter).Instantiate(session:GraphSessionState.FromValues([new(keyA,2)]));
        first.Start();if(!first.AdvanceTimerTick().SequenceEqual(new[]{rise.Id,changed.Id,normal.Id}))
            throw new Exception("Start's committed write was not observed.");

        GraphDocument Replace(GraphNode old,GraphNode replacement)=>graph with{Nodes=graph.Nodes.Select(n=>n.Id==old.Id?replacement:n).ToArray()};
        var selfProps=new Dictionary<string,JsonElement>(writeB.Properties){["key"]=JsonSerializer.SerializeToElement(keyA)};
        Reject(()=>GraphCompiler.Compile(Replace(writeB,writeB with{Properties=selfProps})),"GRAPH_SESSION_WATCH_CYCLE");
        var pair=graph with{Connections=graph.Connections.Where(e=>e.FromNodeId!=other.Id).Append(Connect(other,writeA)).ToArray()};
        Reject(()=>GraphCompiler.Compile(pair),"GRAPH_SESSION_WATCH_CYCLE");
        Guid fn=Guid.NewGuid();var fEntry=Node(GraphNodeTypes.FunctionEntry);var fReturn=Node(GraphNodeTypes.ReturnFunction);
        var call=Node(GraphNodeTypes.CallFunction,("function_id",fn));
        var fWrite=Node(GraphNodeTypes.CommandSessionInt,("key",keyA),("operation","set"),("value",0));
        var called=graph with
        {
            Functions=[new GraphFunction(fn,"Write shared value",fEntry.Id).Write()],
            Nodes=graph.Nodes.Concat(new[]{call,fEntry,fWrite,fReturn}).ToArray(),
            Connections=graph.Connections.Where(e=>e.FromNodeId!=other.Id)
                .Concat(new[]{Connect(other,call),Connect(call,end),Connect(fEntry,fWrite),Connect(fWrite,fReturn)}).ToArray()
        };
        Reject(()=>GraphCompiler.Compile(called),"GRAPH_SESSION_WATCH_CYCLE");
        var callback=Node(GraphNodeTypes.SendBehaviourInt,("entity_id",Guid.NewGuid()),("signal",GraphNodeTypes.RotationSetSpeedSignal),("value",1));
        var unknown=graph with{Nodes=graph.Nodes.Append(callback).ToArray(),Connections=graph.Connections.Where(e=>e.FromNodeId!=other.Id)
            .Concat(new[]{Connect(other,callback),Connect(callback,end)}).ToArray()};
        Reject(()=>GraphCompiler.Compile(unknown),"GRAPH_SESSION_WATCH_CALLBACK");
        var invalidKey=new Dictionary<string,JsonElement>(changed.Properties){["key"]=JsonSerializer.SerializeToElement("ForgePickup.private")};
        Reject(()=>GraphCompiler.Compile(Replace(changed,changed with{Properties=invalidKey})),"GRAPH_TYPE");
        var missingThreshold=new Dictionary<string,JsonElement>(rise.Properties);missingThreshold.Remove("watch_threshold");
        Reject(()=>GraphCompiler.Compile(Replace(rise,rise with{Properties=missingThreshold})),"GRAPH_PROPERTY");
        var owned=graph with{Metadata=JsonSerializer.SerializeToElement(new Dictionary<string,object>{[GraphEventOwnership.MetadataKey]=new Dictionary<string,string>{[rise.Id.ToString("D")]=Guid.NewGuid().ToString("D")}})};
        Reject(()=>GraphCompiler.Compile(owned),"GRAPH_EVENT_OWNER");
        // Two writes that land on the previous sample are not an event log.
        if(!state.TryWrite(keyA,9)||!state.TryWrite(keyA,5))throw new Exception("Coalesced writer failed.");
        Due(normal.Id);
    }

    /// <summary>Guard tick-local eligibility, fresh due snapshots, exact traces, budget rollback and world isolation.</summary>
    internal static void Run()
    {
        VerifySharedKeyWatches();
        foreach(int sign in new[]{-3,-2,2,3})
        {
            var edge=Fixture(2,crossing:sign,delta:Math.Sign(sign)*(Math.Abs(sign)==3?7:5));
            var runtime=edge.Program.Instantiate();
            runtime.Start();
            if(runtime.AdvanceTimerTick().Single()!=edge.Timers[0])throw new Exception("Premature crossing.");
            runtime.FireTimer(edge.Timers[0],256);
            if(!runtime.AdvanceTimerTick().SequenceEqual(edge.Timers))throw new Exception("Missed crossing.");
            runtime.FireTimer(edge.Timers[0],256);
            if(runtime.AdvanceTimerTick().Single()!=edge.Timers[0])throw new Exception("Repeated crossing.");
        }
        var changes=Fixture(4,watch:true);
        var observed=changes.Program.Instantiate();
        observed.Start();
        if(observed.AdvanceTimerTick().Single()!=changes.Timers[0])
            throw new Exception("Unchanged values fired on startup.");
        observed.FireTimer(changes.Timers[0],256);
        if(!observed.AdvanceTimerTick().SequenceEqual(changes.Timers.Take(3)))
            throw new Exception("Changed and increased events did not match committed writes.");
        if(observed.AdvanceTimerTick().Single()!=changes.Timers[0])
            throw new Exception("Repeated change without a new value.");
        var fixture = Fixture(6, mixed: true);
        var clock = fixture.Program.Instantiate();
        var separate = fixture.Program.Instantiate();
        if (clock.AdvanceTimerTick().Length != 0 || clock.FireTimer(fixture.Timers[0], 256).Trace.Length != 0)
            throw new Exception("Unstarted graph timer eligibility");
        clock.Start();
        separate.Start();
        var first = clock.AdvanceTimerTick();
        // Original timer indices 4,2,0 are due; original index 0 is one-shot.
        Guid[] expectedFirst = [fixture.Timers[1], fixture.Timers[3], fixture.Timers[5]];
        if (!first.SequenceEqual(expectedFirst)) throw new Exception("Authored timer order");
        first[0] = Guid.Empty; // Caller owns this array; it cannot change the pending entries.
        var result = clock.FireTimer(expectedFirst[0], 256);
        if (!result.Trace.SequenceEqual(new[] { expectedFirst[0], fixture.Add, fixture.End }) ||
            result.Commands.Length != 0 || clock.FireTimer(expectedFirst[0], 256).Trace.Length != 0)
            throw new Exception("Timer trace or duplicate");
        // A fault consumes eligibility just as before, and cannot commit the earlier increment.
        try
        {
            clock.FireTimer(expectedFirst[1], 2);
            throw new Exception("Timer budget not enforced");
        }
        catch (GraphDiagnosticException error) when (error.Code == "GRAPH_BUDGET") { }
        if (clock.ReadInt(fixture.Variable) != 1 || clock.FireTimer(expectedFirst[1], 256).Trace.Length != 0)
            throw new Exception("Timer fault rollback/eligibility");
        // Do not fire one-shot timer 0 in first tick. It is stale on the next tick.
        Guid[] expectedSecond = [fixture.Timers[0], fixture.Timers[1], fixture.Timers[2], fixture.Timers[3], fixture.Timers[4]];
        var second = clock.AdvanceTimerTick();
        if (!second.SequenceEqual(expectedSecond) || clock.FireTimer(expectedFirst[2], 256).Trace.Length != 0 ||
            clock.FireTimer(Guid.NewGuid(), 256).Trace.Length != 0)
            throw new Exception("Timer expiry or mixed interval order");
        foreach (var id in second.Reverse())
            if (!clock.FireTimer(id, 256).Trace.SequenceEqual(new[] { id, fixture.Add, fixture.End }))
                throw new Exception("Timer pending lookup order");
        if (clock.ReadInt(fixture.Variable) != 6 || separate.ReadInt(fixture.Variable) != 0 ||
            !separate.AdvanceTimerTick().SequenceEqual(expectedFirst) || first[0] != Guid.Empty)
            throw new Exception("Timer world isolation or immutable returned schedule");
        var third = clock.AdvanceTimerTick();
        if (!third.SequenceEqual(new[] { fixture.Timers[1], fixture.Timers[3] }) || !second.SequenceEqual(expectedSecond))
            throw new Exception("Timer repeat/one-shot or old due snapshot");

        VerifyDeferredCommands();
        if (Environment.GetEnvironmentVariable("FORGE_MEASURE_GRAPH_TIMERS") == "1") Measure();
        Console.WriteLine("Actual graph timer order, eligibility, immutable schedule, rollback and world isolation PASS.");
    }

    /// <summary>Events without world commands and those producing ordered commands must retain identical transactions.</summary>
    private static void VerifyDeferredCommands()
    {
        var f = Fixture(1, commands: true);
        var world = f.Program.Instantiate();
        if (world.Start().Commands.Length != 0) throw new Exception("Empty command result");
        var expected = new[] { new GraphGameCommand(GraphGameCommandKind.ChangeHealth, -5),
            new GraphGameCommand(GraphGameCommandKind.PlayerSpeed, 125) };
        var first = world.FireTimer(world.AdvanceTimerTick().Single(), 256);
        if (!first.Commands.SequenceEqual(expected) || first.Trace.Length != 5 || world.ReadInt(f.Variable) != 1)
            throw new Exception("Deferred command order or state");
        try
        {
            world.FireTimer(world.AdvanceTimerTick().Single(), 4);
            throw new Exception("Command event budget not enforced");
        }
        catch (GraphDiagnosticException error) when (error.Code == "GRAPH_BUDGET") { }
        if (world.ReadInt(f.Variable) != 1 || !first.Commands.SequenceEqual(expected))
            throw new Exception("Failed event published mutation");
        var next = world.FireTimer(world.AdvanceTimerTick().Single(), 256);
        if (!next.Commands.SequenceEqual(expected) || ReferenceEquals(first.Commands, next.Commands) ||
            !first.Commands.SequenceEqual(expected) || world.ReadInt(f.Variable) != 2)
            throw new Exception("Deferred command result retained mutable storage");
        // Mutating a returned array cannot change the next transaction.
        first.Commands[0] = new(GraphGameCommandKind.Win);
        if (!next.Commands.SequenceEqual(expected) ||
            !world.FireTimer(world.AdvanceTimerTick().Single(), 256).Commands.SequenceEqual(expected))
            throw new Exception("Caller-owned command array was reused");
    }

    /// <summary>Optional exact compiled runtime timing/allocation, including dispatch and shared budget accounting.</summary>
    private static void Measure()
    {
        foreach (var (count, commands) in new[] { (1, false), (4, false), (63, false), (4, true) })
        {
            var f = Fixture(count, commands: commands);
            var clock = f.Program.Instantiate();
            clock.Start();
            long Tick()
            {
                long checksum = 0;
                int budget = GraphCompiler.MaxNodes;
                var due = clock.AdvanceTimerTick();
                foreach (var id in due)
                {
                    var r = clock.FireTimer(id, budget);
                    budget -= r.Trace.Length;
                    checksum += r.Trace.Length;
                }
                return checksum;
            }
            for (int i = 0; i < 32; ++i) _ = Tick();
            for (int trial = 0; trial < 2; ++trial)
            {
                const int ticks = 1024;
                long checksum = 0, bytes = GC.GetAllocatedBytesForCurrentThread();
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < ticks; ++i) checksum += Tick();
                double elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds / ticks;
                bytes = (GC.GetAllocatedBytesForCurrentThread() - bytes) / ticks;
                if (checksum != (commands ? 5L : 3L) * count * ticks) throw new Exception("Timer measured trace count");
                Console.WriteLine($"Actual graph timers {count} commands={commands} trial={trial}: {elapsed:F6}ms/{bytes}B checksum={checksum}");
            }
            if (clock.ReadInt(f.Variable) != count * (32 + 2 * 1024)) throw new Exception("Timer measured variable");
        }
    }
}
