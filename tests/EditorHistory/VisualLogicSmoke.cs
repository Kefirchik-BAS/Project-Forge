using System.Text.Json;
using ProjectForge.VisualLogic;

/// <summary>Portable compiler and runtime smoke without an editor window or native runtime.</summary>
internal static class VisualLogicSmoke
{
    internal static void Run()
    {
        Guid variable = Guid.NewGuid(), trigger = Guid.NewGuid();
        GraphNode Node(string type, params (string Key, object Value)[] props) => new()
        {
            Id = Guid.NewGuid(), NodeTypeId = type, NodeVersion = 1,
            Position = new() { X = 0, Y = 0 },
            Properties = props.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value)),
            Ports = GraphNodeTypes.Ports(type)
        };
        GraphConnection Connect(GraphNode from, string port, GraphNode to) => new()
        {
            Id = Guid.NewGuid(), FromNodeId = from.Id, FromPortId = port, ToNodeId = to.Id, ToPortId = "in"
        };
        GraphEvent Entry(GraphNode node) => new()
        {
            Id = Guid.NewGuid(), Name = node.NodeTypeId, EntryNodeId = node.Id, EventTypeId = node.NodeTypeId, PayloadParameters = []
        };
        var start = Node(GraphNodeTypes.Start);
        var set = Node(GraphNodeTypes.SetInt, ("variable_id", variable), ("value", 0));
        var intro = Node(GraphNodeTypes.Message, ("text", "Начало"));
        var enter = Node(GraphNodeTypes.TriggerEnter, ("entity_id", trigger));
        var add = Node(GraphNodeTypes.AddInt, ("variable_id", variable), ("value", 1));
        var branch = Node(GraphNodeTypes.BranchIntGe, ("variable_id", variable), ("value", 2));
        var win = Node(GraphNodeTypes.Message, ("text", "Собрано"));
        var keep = Node(GraphNodeTypes.Message, ("text", "Ещё один"));
        var end = Node(GraphNodeTypes.End);
        var blueprint = new GraphDocument
        {
            Format = "forge-graph", SchemaVersion = 1, GraphId = Guid.NewGuid(), Name = "Счётчик",
            Variables = [new GraphVariable { Id = variable, Name = "Count", DataType = "Int32", DefaultValue = JsonSerializer.SerializeToElement(10) }],
            Functions = [], ExposedParameters = [],
            Events = [Entry(start), Entry(enter)],
            Nodes = [start, set, intro, enter, add, branch, win, keep, end],
            Connections =
            [
                Connect(start, "out", set), Connect(set, "out", intro), Connect(intro, "out", end),
                Connect(enter, "out", add), Connect(add, "out", branch),
                Connect(branch, "true", win), Connect(branch, "false", keep),
                Connect(win, "out", end), Connect(keep, "out", end)
            ]
        };
        try { _ = GraphJson.Parse("""{"format":"forge-graph","format":"forge-graph"}"""u8); throw new Exception("Duplicate source key accepted"); }
        catch (JsonException) { }
        var graph = GraphJson.Parse(GraphJson.Serialize(blueprint));
        var compiled = GraphCompiler.Compile(graph, new HashSet<Guid> { trigger });
        var instance = compiled.Instantiate();
        var second = compiled.Instantiate();
        if (instance.Start().Message != "Начало" || instance.ReadInt(variable) != 0 ||
            instance.Start().Trace.Length != 0 || second.ReadInt(variable) != 10)
            throw new Exception("Graph start or isolated initial variables");
        second.Start();
        var valuesCopy = instance.InspectVariables();
        if (valuesCopy.Single().Id != variable || valuesCopy.Single().Value != 0 ||
            second.InspectVariables().Single().Value != 0) throw new Exception("Variable inspection");
        valuesCopy[0] = valuesCopy[0] with { Value = 999 };
        if (instance.ReadInt(variable) != 0) throw new Exception("Debug snapshot changed runtime");
        if (instance.DescribeTrace(new[] { start.Id, set.Id, Guid.NewGuid() }).Select(n => n.Type)
            .SequenceEqual(new[] { GraphNodeTypes.Start, GraphNodeTypes.SetInt }) == false)
            throw new Exception("Trace descriptions");
        if (instance.Enter(trigger).Message != "Ещё один" || instance.ReadInt(variable) != 1 ||
            instance.Enter(trigger).Message != "Собрано" || instance.ReadInt(variable) != 2 ||
            instance.Enter(Guid.NewGuid()).Trace.Length != 0 || second.ReadInt(variable) != 0)
            throw new Exception("Graph typed branch or world isolation");

        static void Reject(Action operation, string code)
        {
            try { operation(); }
            catch (GraphDiagnosticException error) when (error.Code == code) { return; }
            throw new Exception("Expected graph diagnostic: " + code);
        }
        Reject(() => GraphCompiler.Compile(graph, new HashSet<Guid>()), "GRAPH_REFERENCE");
        var badVersion = graph with { Nodes = graph.Nodes.Select(n => n.Id == start.Id ? n with { NodeVersion = 2 } : n).ToArray() };
        Reject(() => GraphCompiler.Compile(badVersion), "GRAPH_NODE");
        var wrongDirection = graph with { Connections = graph.Connections.Select((e, i) => i == 0 ? e with { ToPortId = "out" } : e).ToArray() };
        Reject(() => GraphCompiler.Compile(wrongDirection), "GRAPH_CONNECTION");
        var duplicate = graph with { Connections = graph.Connections.Append(Connect(start, "out", end)).ToArray() };
        Reject(() => GraphCompiler.Compile(duplicate), "GRAPH_CONNECTION");
        var cycle = graph with { Connections = graph.Connections.Select(e => e.FromNodeId == add.Id ? e with { ToNodeId = add.Id } : e).ToArray() };
        Reject(() => GraphCompiler.Compile(cycle), "GRAPH_CYCLE");
        var orphan = graph with { Nodes = graph.Nodes.Append(Node(GraphNodeTypes.End)).ToArray() };
        Reject(() => GraphCompiler.Compile(orphan), "GRAPH_UNREACHABLE");
        var incomplete = graph with { Connections = graph.Connections.Skip(1).ToArray() };
        Reject(() => GraphCompiler.Compile(incomplete), "GRAPH_CONNECTION");
        var unknown = graph with { Nodes = graph.Nodes.Select(n => n.Id == intro.Id ? n with { NodeTypeId = "example.custom" } : n).ToArray() };
        var loadedUnknown = GraphJson.Parse(GraphJson.Serialize(unknown));
        if (loadedUnknown.Nodes.Single(n => n.Id == intro.Id).Properties["text"].GetString() != "Начало")
            throw new Exception("Unknown source node lost data");
        Reject(() => GraphCompiler.Compile(loadedUnknown), "GRAPH_NODE_TYPE");
        var limited = compiled.Instantiate(2);
        Reject(() => limited.Start(), "GRAPH_BUDGET");
        if (limited.ReadInt(variable) != 10) throw new Exception("Failed event partially committed state");
        Reject(() => instance.Enter(trigger, 2), "GRAPH_BUDGET");
        if (instance.ReadInt(variable) != 2) throw new Exception("Shared tick budget mutated state");
        var overflow = graph with
        {
            Nodes = graph.Nodes.Select(n => n.Id == add.Id ? n with
            { Properties = new(n.Properties) { ["value"] = JsonSerializer.SerializeToElement(int.MaxValue) } } : n).ToArray()
        };
        var arithmetic = GraphCompiler.Compile(overflow).Instantiate();
        arithmetic.Start();
        arithmetic.Enter(trigger);
        Reject(() => arithmetic.Enter(trigger), "GRAPH_OVERFLOW");
        if (arithmetic.ReadInt(variable) != int.MaxValue) throw new Exception("Overflow mutated state");

        // Gameplay commands are inert typed results until the whole bounded event succeeds.
        var health = Node(GraphNodeTypes.ChangeHealth, ("value", -25));
        var finish = Node(GraphNodeTypes.Win);
        var exit = Node(GraphNodeTypes.TriggerExit, ("entity_id", trigger));
        var exitHealth = Node(GraphNodeTypes.ChangeHealth, ("value", 5));
        var actions = graph with
        {
            Nodes = graph.Nodes.Append(health).Append(finish).Append(exit).Append(exitHealth).ToArray(),
            Events = graph.Events.Append(Entry(exit)).ToArray(),
            Connections = graph.Connections.Where(edge => edge.FromNodeId != start.Id && edge.FromNodeId != win.Id)
                .Append(Connect(start, "out", health)).Append(Connect(health, "out", set))
                .Append(Connect(win, "out", finish)).Append(Connect(finish, "out", end))
                .Append(Connect(exit, "out", exitHealth)).Append(Connect(exitHealth, "out", end)).ToArray()
        };
        var actionProgram = GraphCompiler.Compile(actions);
        if (!actionProgram.HasHealthCommands) throw new Exception("Health command declaration");
        var actionInstance = actionProgram.Instantiate();
        if (!actionInstance.Start().Commands.SequenceEqual(new[] { new GraphGameCommand(GraphGameCommandKind.ChangeHealth, -25) }) ||
            !actionInstance.Exit(trigger).Commands.SequenceEqual(new[] { new GraphGameCommand(GraphGameCommandKind.ChangeHealth, 5) }) ||
            actionInstance.Enter(trigger).Commands.Length != 0 ||
            !actionInstance.Enter(trigger).Commands.SequenceEqual(new[] { new GraphGameCommand(GraphGameCommandKind.Win) }))
            throw new Exception("Graph command sequence");
        var bounded = actionProgram.Instantiate(2);
        Reject(() => bounded.Start(), "GRAPH_BUDGET");
        if (bounded.ReadInt(variable) != 10) throw new Exception("Failed command event mutated variables");
        Reject(() => GraphCompiler.Compile(actions with
        {
            Nodes = actions.Nodes.Select(n => n.Id == health.Id
                ? n with { Properties = new() { ["value"] = JsonSerializer.SerializeToElement(-101) } } : n).ToArray()
        }), "GRAPH_TYPE");

        var timerA = Node(GraphNodeTypes.Timer, ("interval_ticks", 2), ("repeat", true));
        var timerB = Node(GraphNodeTypes.Timer, ("interval_ticks", 2), ("repeat", false));
        var clockGraph = graph with
        {
            Nodes = graph.Nodes.Append(timerA).Append(timerB).ToArray(),
            Events = graph.Events.Append(Entry(timerA)).Append(Entry(timerB)).ToArray(),
            Connections = graph.Connections.Append(Connect(timerA, "out", add)).Append(Connect(timerB, "out", add)).ToArray()
        };
        var clockProgram = GraphCompiler.Compile(clockGraph);
        if (!clockProgram.HasTimers) throw new Exception("Timer declaration");
        var clock = clockProgram.Instantiate();
        if (clock.AdvanceTimerTick().Length != 0) throw new Exception("Unstarted graph clock advanced");
        clock.Start();
        if (clock.AdvanceTimerTick().Length != 0 || !clock.AdvanceTimerTick().SequenceEqual(new[] { timerA.Id, timerB.Id }))
            throw new Exception("Timer interval or deterministic order");
        if (clock.FireTimer(timerA.Id, 256).Message != "Ещё один" ||
            clock.FireTimer(timerA.Id, 256).Trace.Length != 0 ||
            clock.FireTimer(timerB.Id, 256).Message != "Собрано" || clock.ReadInt(variable) != 2)
            throw new Exception("Timer dispatch or duplicate");
        if (clock.AdvanceTimerTick().Length != 0 || !clock.AdvanceTimerTick().SequenceEqual(new[] { timerA.Id }))
            throw new Exception("Repeated or one-shot timer");
        Reject(() => clock.FireTimer(timerA.Id, 2), "GRAPH_BUDGET");
        if (clock.ReadInt(variable) != 2) throw new Exception("Timer fault mutated variables");
        var separateClock = clockProgram.Instantiate();
        separateClock.Start();
        if (separateClock.AdvanceTimerTick().Length != 0 || separateClock.ReadInt(variable) != 0)
            throw new Exception("Timer state shared between worlds");
        Reject(() => GraphCompiler.Compile(clockGraph with
        {
            Nodes = clockGraph.Nodes.Select(n => n.Id == timerA.Id
                ? n with { Properties = new(n.Properties) { ["interval_ticks"] = JsonSerializer.SerializeToElement(0) } } : n).ToArray()
        }), "GRAPH_TYPE");
        Reject(() => GraphCompiler.Compile(clockGraph with
        {
            Nodes = clockGraph.Nodes.Select(n => n.Id == timerB.Id
                ? n with { Properties = new(n.Properties) { ["repeat"] = JsonSerializer.SerializeToElement("yes") } } : n).ToArray()
        }), "GRAPH_TYPE");

        var destination = Guid.NewGuid();
        var go = Node(GraphNodeTypes.ChangeScene, ("scene_id", destination));
        var transition = graph with
        {
            Nodes = graph.Nodes.Append(go).ToArray(),
            Connections = graph.Connections.Where(edge => edge.FromNodeId != intro.Id)
                .Append(Connect(intro, "out", go)).Append(Connect(go, "out", end)).ToArray()
        };
        var travel = GraphCompiler.Compile(transition, new HashSet<Guid> { trigger }, new HashSet<Guid> { destination }).Instantiate();
        if (!travel.Start().Commands.SequenceEqual(new[] { new GraphGameCommand(GraphGameCommandKind.ChangeScene, SceneId: destination) }))
            throw new Exception("Graph scene transition typed command");
        Reject(() => GraphCompiler.Compile(transition, new HashSet<Guid> { trigger }, new HashSet<Guid>()), "GRAPH_REFERENCE");
        Reject(() => GraphCompiler.Compile(transition with
        {
            Nodes = transition.Nodes.Select(n => n.Id == go.Id
                ? n with { Properties = new() { ["scene_id"] = JsonSerializer.SerializeToElement(Guid.Empty) } } : n).ToArray()
        }), "GRAPH_REFERENCE");

        var pressed = Node(GraphNodeTypes.KeyDown, ("key", "A"));
        var released = Node(GraphNodeTypes.KeyUp, ("key", "A"));
        var keys = graph with
        {
            Nodes = graph.Nodes.Append(pressed).Append(released).ToArray(),
            Events = graph.Events.Append(Entry(pressed)).Append(Entry(released)).ToArray(),
            Connections = graph.Connections.Append(Connect(pressed, "out", add)).Append(Connect(released, "out", add)).ToArray()
        };
        var keyProgram = GraphCompiler.Compile(keys);
        var keyInstance = keyProgram.Instantiate();
        keyInstance.Start();
        if (!keyProgram.HasKeyBindings || !keyInstance.HasKeyEvent("A", true) || !keyInstance.HasKeyEvent("A", false) ||
            keyInstance.KeyChanged("B", true, 256).Trace.Length != 0 ||
            keyInstance.KeyChanged("A", true, 256).Message != "Ещё один" ||
            keyInstance.KeyChanged("A", false, 256).Message != "Собрано" || keyInstance.ReadInt(variable) != 2)
            throw new Exception("Graph keyboard bindings");
        var duplicateKey = Node(GraphNodeTypes.KeyDown, ("key", "A"));
        Reject(() => GraphCompiler.Compile(keys with
        {
            Nodes = keys.Nodes.Append(duplicateKey).ToArray(), Events = keys.Events.Append(Entry(duplicateKey)).ToArray(),
            Connections = keys.Connections.Append(Connect(duplicateKey, "out", end)).ToArray()
        }), "GRAPH_EVENT");
        Reject(() => GraphCompiler.Compile(keys with
        {
            Nodes = keys.Nodes.Select(n => n.Id == pressed.Id
                ? n with { Properties = new() { ["key"] = JsonSerializer.SerializeToElement("Escape") } } : n).ToArray()
        }), "GRAPH_TYPE");
    }
}
