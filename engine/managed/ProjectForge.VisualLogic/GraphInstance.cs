namespace ProjectForge.VisualLogic;

/// <summary>Bounded dispatch result for the HUD and a future visual debugger.</summary>
public sealed record GraphDispatchResult(string? Message, Guid[] Trace);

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

    /// <summary>Gets a graph-local Int32 value for inspection, not mutation.</summary>
    public int ReadInt(Guid variableId) => _values[_graph.VariableSlots[variableId]];

    /// <summary>Executes a bounded acyclic chain; state commits only after a successful event.</summary>
    private GraphDispatchResult Dispatch(int index, int budget)
    {
        if (index < 0) return new(null, []);
        var values = (int[])_values.Clone();
        var trace = new List<Guid>();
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
        return new(message, trace.ToArray());
    }
}
