using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    internal sealed record VariableDropSlot(string Field,Guid? Parameter,string Caption,string Current,bool Writes)
    {
        public override string ToString()=>Caption+" · "+Current;
    }

    /// <summary>Explicit supported schema subset. No other node is implicitly treated as a variable receiver.</summary>
    internal static bool SupportsVariableDrop(string type)=>IsInteger(type)||type is GraphNodeTypes.MessageInt or GraphNodeTypes.ReadGameInt or
        GraphNodeTypes.ReadTransform2D or GraphNodeTypes.ReadAnimationState or GraphNodeTypes.CallFunction;

    /// <summary>Read the entire existing call interface, rejecting unknown, malformed or duplicate maps rather than normalizing data away.</summary>
    private bool ReadVariableDropCall(GraphNode node,out GraphFunction? function,out Dictionary<Guid,JsonElement> inputs,out Dictionary<Guid,Guid> outputs)
    {
        function=LocalFunctions().FirstOrDefault(f=>f.Id==ReadId(node,"function_id"));inputs=new();outputs=new();
        if(function is null||node.Properties.Keys.Any(k=>k is not ("function_id" or "inputs" or "outputs")))return false;
        var scope=VariablesForNode(node.Id).Where(v=>v.DataType=="Int32").Select(v=>v.Id).ToHashSet();
        if(node.Properties.TryGetValue("inputs",out var inputMap))
        {
            if(inputMap.ValueKind!=JsonValueKind.Object)return false;
            foreach(var p in inputMap.EnumerateObject())
            {
                if(!Guid.TryParse(p.Name,out Guid id)||!function.Inputs.Any(x=>x.Id==id)||
                    !(p.Value.ValueKind==JsonValueKind.Number&&p.Value.TryGetInt32(out _)||
                    p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var variable)&&scope.Contains(variable))||!inputs.TryAdd(id,p.Value))return false;
            }
        }
        if(node.Properties.TryGetValue("outputs",out var outputMap))
        {
            if(outputMap.ValueKind!=JsonValueKind.Object)return false;
            foreach(var p in outputMap.EnumerateObject())
                if(!Guid.TryParse(p.Name,out Guid id)||!function.Outputs.Any(x=>x.Id==id)||
                    p.Value.ValueKind!=JsonValueKind.String||!p.Value.TryGetGuid(out var variable)||!scope.Contains(variable)||!outputs.TryAdd(id,variable))return false;
        }
        return outputs.Values.Distinct().Count()==outputs.Count;
    }

    /// <summary>Never introduce a direct write into the parameter-change path that watches that same variable.</summary>
    private bool VariableDropSelfWrite(Guid node,Guid variable)=>Document.Events.Any(evt=>
        Find(evt.EntryNodeId) is {NodeTypeId:GraphNodeTypes.Timer} entry&&entry.Properties.ContainsKey("change_direction")&&
        ReadId(entry,"variable_id")==variable&&GraphRuleProjection.Read(Document,entry.Id).Any(step=>step.Node==node));

    /// <summary>List genuinely compatible exact Int32 destinations. Call results cannot alias another output.</summary>
    internal VariableDropSlot[] VariableDropSlots(Guid nodeId,Guid variable)
    {
        if(Find(nodeId) is not {} node||!SupportsVariableDrop(node.NodeTypeId)||
            !VariablesForNode(nodeId).Any(v=>v.Id==variable&&v.DataType=="Int32"))return [];
        string T(string key)=>EditorLocalization.Get(key);
        string Caption(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.TryGetGuid(out var id)?
            (VariableNameForNode(nodeId,id)??T("GraphMissing"))+" ["+id.ToString("N")[..8]+"]":
            value.ValueKind==JsonValueKind.Undefined?T("GraphVariableDropDefault"):value.GetRawText();
        JsonElement Field(string field)=>node.Properties.GetValueOrDefault(field);
        var slots=new List<VariableDropSlot>();
        bool selfWrite=VariableDropSelfWrite(nodeId,variable);
        if(node.NodeTypeId==GraphNodeTypes.CallFunction)
        {
            if(!ReadVariableDropCall(node,out var function,out var inputs,out var outputs)||function is null)return [];
            foreach(var p in function.Inputs)slots.Add(new("inputs",p.Id,T("GraphFunctionInput")+" · "+p.Name,
                inputs.TryGetValue(p.Id,out var value)?Caption(value):p.DefaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture),false));
            foreach(var p in function.Outputs)
                if(!selfWrite&&!outputs.Any(x=>x.Key!=p.Id&&x.Value==variable))
                    slots.Add(new("outputs",p.Id,T("GraphFunctionOutput")+" · "+p.Name,
                        outputs.TryGetValue(p.Id,out var id)?Caption(JsonSerializer.SerializeToElement(id)):T("GraphFunctionDiscard"),true));
            return slots.ToArray();
        }
        bool integer=IsInteger(node.NodeTypeId),writes=integer&&!GraphNodeTypes.IsBranch(node.NodeTypeId)||
            node.NodeTypeId is GraphNodeTypes.ReadGameInt or GraphNodeTypes.ReadTransform2D or GraphNodeTypes.ReadAnimationState;
        if(!writes||!selfWrite)
            slots.Add(new("variable_id",null,T(writes?"GraphVariableDropResult":"GraphVariableDropRead"),Caption(Field("variable_id")),writes));
        if(integer&&!(node.Properties.ContainsKey("value")&&node.Properties.ContainsKey("operand_variable_id")))
            slots.Add(new("operand_variable_id",null,T("GraphVariableDropOperand"),
                Caption(node.Properties.ContainsKey("operand_variable_id")?Field("operand_variable_id"):Field("value")),false));
        return slots.ToArray();
    }

    /// <summary>Replace one reviewed slot only, preserving exact node identity, edges, scope and unrelated authored fields.</summary>
    internal bool BindVariableDrop(GraphDocument expected,Guid nodeId,Guid variable,VariableDropSlot slot)
    {
        if(!ReferenceEquals(expected,Document)||Find(nodeId) is not {} node||!VariableDropSlots(nodeId,variable).Contains(slot))
            throw new InvalidOperationException(EditorLocalization.Get("GraphVariableDropStale"));
        if(node.NodeTypeId==GraphNodeTypes.CallFunction)
        {
            if(!ReadVariableDropCall(node,out var function,out var inputs,out var outputs)||function is null||slot.Parameter is not Guid parameter)
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableDropStale"));
            if(slot.Field=="inputs")inputs[parameter]=JsonSerializer.SerializeToElement(variable);
            else outputs[parameter]=variable;
            return ConfigureLocalCall(nodeId,function.Id,new ReadyFunctionBindings(inputs,outputs,new Dictionary<Guid,string>()));
        }
        if(ReadId(node,slot.Field)==variable)return false;
        var properties=node.Properties.ToDictionary(p=>p.Key,p=>p.Value);
        if(slot.Field=="operand_variable_id")properties.Remove("value"); // Alternatives are mutually exclusive in the existing schema.
        properties[slot.Field]=JsonSerializer.SerializeToElement(variable);
        var next=Document with{Nodes=Document.Nodes.Select(n=>n.Id==nodeId?n with{Properties=properties}:n).ToArray()};
        CommitVariableBinding(next);
        return true;
    }

    /// <summary>Replace only the right-hand data binding, preserving the execution graph and undo history.</summary>
    internal void ReplaceIntegerOperand(GraphNode expected, int value)
    {
        if (!ReferenceEquals(Find(expected.Id), expected) || !IsInteger(expected.NodeTypeId) ||
            !expected.Properties.ContainsKey("operand_variable_id") || expected.Properties.ContainsKey("value"))
            throw new InvalidOperationException(EditorLocalization.Get("GraphVariableDropStale"));
        var properties = expected.Properties.ToDictionary(pair => pair.Key, pair => pair.Value);
        properties.Remove("operand_variable_id");
        properties["value"] = JsonSerializer.SerializeToElement(value);
        var next = Document with { Nodes = Document.Nodes.Select(n => n.Id == expected.Id ? n with { Properties = properties } : n).ToArray() };
        CommitVariableBinding(next);
    }

    /// <summary>Allow repair of an incomplete draft, but never break a previously valid one.</summary>
    private void CommitVariableBinding(GraphDocument next)
    {
        bool validSource = true;
        try { Compile(); } catch (GraphDiagnosticException) { validSource = false; }
        if (validSource) CompileDocument(next);
        Change(next);
    }

}
