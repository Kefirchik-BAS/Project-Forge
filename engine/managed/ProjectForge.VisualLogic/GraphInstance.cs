namespace ProjectForge.VisualLogic;

/// <summary>Only these bounded game commands can leave the graph runtime.</summary>
public enum GraphGameCommandKind { ChangeHealth, Win, Lose }

/// <summary>Typed command produced by a successful graph event, not an arbitrary engine procedure.</summary>
public readonly record struct GraphGameCommand(GraphGameCommandKind Kind, int Value = 0);

/// <summary>Bounded dispatch result for the HUD, validated gameplay actions and a future debugger.</summary>
public sealed record GraphDispatchResult(string? Message, Guid[] Trace)
{
    public GraphGameCommand[] Commands { get; init; } = [];
}

/// <summary>A copied variable value and stable identity for read-only debugging.</summary>
public readonly record struct GraphVariableValue(Guid Id, string Name, int Value);

/// <summary>Maps a traced node UUID to its source node type without exposing compiled instructions.</summary>
public readonly record struct GraphTraceNode(Guid Id, string Type);

/// <summary>One world's state. No file, network, process, reflection or external execution capability.</summary>
public sealed class GraphInstance
{
    private readonly CompiledGraph _graph;
    private readonly int _maxSteps;
    private int[] _values;
    private bool _started;

    internal GraphInstance(CompiledGraph graph, int maxSteps)
    {
        if (maxSteps is < 1 or > GraphCompiler.MaxNodes) throw new ArgumentOutOfRangeException(nameof(maxSteps));
        _graph = graph;
        _maxSteps = maxSteps;
        _values = (int[])graph.InitialValues.Clone();
    }

    /// <summary>Dispatches the world start event at most once.</summary>
    public GraphDispatchResult Start()
    {
        if (_started) return new(null, []);
        var result = Dispatch(_graph.Start, _maxSteps);
        _started = true;
        return result;
    }

    /// <summary>Dispatches an authored trigger entry; absent event bindings perform no work.</summary>
    public GraphDispatchResult Enter(Guid triggerId, int? remainingBudget = null)
    {
        if (remainingBudget is < 0 or > GraphCompiler.MaxNodes) throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        return _graph.TriggerEntries.TryGetValue(triggerId, out int index)
            ? Dispatch(index, Math.Min(_maxSteps, remainingBudget ?? _maxSteps)) : new(null, []);
    }

    /// <summary>Dispatches a recorded trigger exit, with the same shared tick budget as entry.</summary>
    public GraphDispatchResult Exit(Guid triggerId, int? remainingBudget = null)
    {
        if (remainingBudget is < 0 or > GraphCompiler.MaxNodes) throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        return _graph.TriggerExits.TryGetValue(triggerId, out int index)
            ? Dispatch(index, Math.Min(_maxSteps, remainingBudget ?? _maxSteps)) : new(null, []);
    }

    /// <summary>Gets a graph-local Int32 value for inspection, not mutation.</summary>
    public int ReadInt(Guid variableId) => _values[_graph.VariableSlots[variableId]];

    /// <summary>Returns a fresh copy of the world's local values; callers cannot mutate the graph.</summary>
    public GraphVariableValue[] InspectVariables() => _graph.VariableSlots
        .OrderBy(item => item.Value)
        .Select(item => new GraphVariableValue(item.Key, _graph.VariableNames[item.Key], _values[item.Value])).ToArray();

    /// <summary>Describes only known graph-local trace IDs, preserving the execution order.</summary>
    public GraphTraceNode[] DescribeTrace(IReadOnlyList<Guid> trace) => trace.Take(GraphCompiler.MaxNodes)
        .Where(id => _graph.NodeTypes.ContainsKey(id)).Select(id => new GraphTraceNode(id, _graph.NodeTypes[id])).ToArray();

    /// <summary>Executes a bounded acyclic chain; state commits only after a successful event.</summary>
    private GraphDispatchResult Dispatch(int index, int budget)
    {
        if (index < 0) return new(null, []);
        var values = (int[])_values.Clone();
        var trace = new List<Guid>();
        var commands = new List<GraphGameCommand>();
        string? message = null;
        while (index >= 0)
        {
            var instruction = _graph.Instructions[index];
            if (trace.Count >= budget)
                throw new GraphDiagnosticException("GRAPH_BUDGET", _graph.GraphId, instruction.Node, "Execution budget exceeded.");
            trace.Add(instruction.Node);
            try
            {
                switch (instruction.Code)
                {
                    case Op.Message: message = instruction.Message; break;
                    case Op.ChangeHealth: commands.Add(new(GraphGameCommandKind.ChangeHealth, instruction.Value)); break;
                    case Op.Win: commands.Add(new(GraphGameCommandKind.Win)); break;
                    case Op.Lose: commands.Add(new(GraphGameCommandKind.Lose)); break;
                    case Op.SetInt: values[instruction.Slot] = instruction.Value; break;
                    case Op.AddInt: values[instruction.Slot] = checked(values[instruction.Slot] + instruction.Value); break;
                    case Op.BranchGe:
                        index = values[instruction.Slot] >= instruction.Value ? instruction.Next : instruction.FalseNext;
                        continue;
                }
            }
            catch (OverflowException)
            {
                throw new GraphDiagnosticException("GRAPH_OVERFLOW", _graph.GraphId, instruction.Node, "Int32 arithmetic overflow.");
            }
            index = instruction.Next;
        }
        _values = values;
        return new(message, trace.ToArray()) { Commands = commands.ToArray() };
    }
}
