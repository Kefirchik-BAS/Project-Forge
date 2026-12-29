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

    /// <summary>Guard tick-local eligibility, fresh due snapshots, exact traces, budget rollback and world isolation.</summary>
    internal static void Run()
    {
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
