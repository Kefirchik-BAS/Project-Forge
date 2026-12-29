using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _scopeDocument;
    private readonly Dictionary<Guid,GraphFunction> _functionScopes=new();

    /// <summary>Track ownership by structural flow, not canvas position. Shared/unfinished scope has no private parameters.</summary>
    internal GraphFunction? FunctionScope(Guid nodeId)
    {
        if(!ReferenceEquals(_scopeDocument,Document))
        {
            _scopeDocument=Document;_functionScopes.Clear();
            var owners=new Dictionary<Guid,Guid>();
            var ambiguous=new HashSet<Guid>();
            var functions=LocalFunctions();
            var lookup=functions.ToDictionary(f=>f.Id);
            var outgoing=Document.Connections.ToLookup(e=>e.FromNodeId,e=>e.ToNodeId);
            void Walk(Guid start,Guid owner)
            {
                var visited=new HashSet<Guid>();var pending=new Queue<Guid>();pending.Enqueue(start);
                while(pending.TryDequeue(out var id))
                {
                    if(!visited.Add(id))continue;
                    if(!owners.TryAdd(id,owner)&&owners[id]!=owner)ambiguous.Add(id);
                    foreach(var next in outgoing[id])pending.Enqueue(next);
                }
            }
            foreach(var e in Document.Events)Walk(e.EntryNodeId,Guid.Empty);
            foreach(var f in functions)Walk(f.EntryNodeId,f.Id);
            foreach(var pair in owners)
                if(!ambiguous.Contains(pair.Key)&&lookup.TryGetValue(pair.Value,out var f))_functionScopes.Add(pair.Key,f);
        }
        return _functionScopes.GetValueOrDefault(nodeId);
    }

    /// <summary>Return the entire explicit flow of one function only when all reachable live cards have that exact owner.
    /// A shared or missing destination refuses the whole selection instead of silently choosing a partial body.</summary>
    internal Guid[] SelectableFunctionBody(Guid functionId)
    {
        var function = LocalFunctions().FirstOrDefault(candidate => candidate.Id == functionId);
        if (function is null || FunctionScope(function.EntryNodeId)?.Id != functionId) return [];
        var nodes = Document.Nodes.Select(node => node.Id).ToHashSet();
        var outbound = Document.Connections.ToLookup(edge => edge.FromNodeId, edge => edge.ToNodeId);
        HashSet<Guid> members = [];
        Queue<Guid> pending = new();
        pending.Enqueue(function.EntryNodeId);
        while (pending.TryDequeue(out Guid id))
        {
            if (!members.Add(id)) continue;
            if (!nodes.Contains(id) || FunctionScope(id)?.Id != functionId) return [];
            foreach (Guid next in outbound[id]) pending.Enqueue(next);
        }
        // Preserve the graph's authored card order. Calls are cards, not an instruction to traverse another body.
        return Document.Nodes.Where(node => members.Contains(node.Id)).Select(node => node.Id).ToArray();
    }

    /// <summary>Expose only global declarations and the selected node's private function parameters.</summary>
    internal GraphVariable[] VariablesForNode(Guid id)
    {
        var function=FunctionScope(id);
        if(function is null||function.Inputs.Length+function.Outputs.Length==0)return Document.Variables;
        GraphVariable Variable(GraphFunctionParameter p,string label)=>new() {Id=p.Id,Name=label+" · "+p.Name,
            DataType="Int32",DefaultValue=JsonSerializer.SerializeToElement(p.DefaultValue)};
        return Document.Variables.Concat(function.Inputs.Select(p=>Variable(p,EditorLocalization.Get("GraphFunctionInput"))))
            .Concat(function.Outputs.Select(p=>Variable(p,EditorLocalization.Get("GraphFunctionOutput")))).ToArray();
    }

#if FORGE_EDITOR_TEST
    internal bool PreviousVariableNameLookupForSmoke { get; set; }
#endif

    /// <summary>Read only the display name for a card label, without creating private declarations or serializing their defaults.</summary>
    internal string? VariableNameForNode(Guid nodeId, Guid? variableId)
    {
#if FORGE_EDITOR_TEST
        if (PreviousVariableNameLookupForSmoke)
            return VariablesForNode(nodeId).FirstOrDefault(v => v.Id == variableId)?.Name;
#endif
        var function = FunctionScope(nodeId);
        if (variableId is not Guid id) return null;
        foreach (var variable in Document.Variables)
            if (variable.Id == id) return variable.Name;
        if (function is null) return null;
        foreach (var input in function.Inputs)
            if (input.Id == id) return EditorLocalization.Get("GraphFunctionInput") + " · " + input.Name;
        foreach (var output in function.Outputs)
            if (output.Id == id) return EditorLocalization.Get("GraphFunctionOutput") + " · " + output.Name;
        return null;
    }

    /// <summary>Check direct variable fields and anonymous call maps for a stable variable/parameter reference.</summary>
    private static bool UsesVariable(GraphNode node, Guid id) =>
        VariableReferences(node).Any(reference => reference.Id == id);

    /// <summary>Share direct operands and mapped call arguments between navigation and deletion.</summary>
    internal static IEnumerable<(Guid Id, string Role, string Field, string? Parameter)> VariableReferences(GraphNode node)
    {
        if (ReadId(node, "variable_id") is Guid main) yield return (main, "GraphUseMain", "variable_id", null);
        if (ReadId(node, "operand_variable_id") is Guid operand) yield return (operand, "GraphUseOperand", "operand_variable_id", null);
        if (ReadId(node, "secondary_operand_variable_id") is Guid second) yield return (second, "GraphUseSecond", "secondary_operand_variable_id", null);
        if (ReadId(node, "tertiary_operand_variable_id") is Guid third) yield return (third, "GraphUseThird", "tertiary_operand_variable_id", null);
        foreach (var key in new[] { "inputs", "outputs" })
        {
            if (!node.Properties.TryGetValue(key, out var map) || map.ValueKind != JsonValueKind.Object) continue;
            foreach (var property in map.EnumerateObject())
                if (property.Value.ValueKind == JsonValueKind.String && property.Value.TryGetGuid(out var id))
                    yield return (id, key == "inputs" ? "GraphUseInput" : "GraphUseOutput", key, property.Name);
        }
    }

    /// <summary>Add one parameter with an independent default; existing calls automatically use that default or discard output.</summary>
    internal Guid AddFunctionParameter(Guid functionId,bool output,string name,int defaultValue)
    {
        var f=LocalFunctions().Single(f=>f.Id==functionId);
        name=ParameterName(f,name,Guid.Empty);
        var list=output?f.Outputs:f.Inputs;
        if(list.Length>=GraphFunction.MaxParameters)throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionParameterLimit"));
        var parameter=new GraphFunctionParameter(Guid.NewGuid(),name,defaultValue);
        ReplaceFunction(output?f with{Outputs=list.Append(parameter).ToArray()}:f with{Inputs=list.Append(parameter).ToArray()});
        return parameter.Id;
    }

    /// <summary>Rename or change the default without breaking existing call bindings or body references.</summary>
    internal void UpdateFunctionParameter(Guid functionId,Guid parameterId,string name,int defaultValue)
    {
        var f=LocalFunctions().Single(f=>f.Id==functionId);name=ParameterName(f,name,parameterId);
        var old=f.Inputs.Concat(f.Outputs).Single(p=>p.Id==parameterId);
        var updated=old with{Name=name,DefaultValue=defaultValue};
        if(updated==old)return;
        ReplaceFunction(f with{Inputs=f.Inputs.Select(p=>p.Id==parameterId?updated:p).ToArray(),
            Outputs=f.Outputs.Select(p=>p.Id==parameterId?updated:p).ToArray()});
    }

    /// <summary>Reject removing a parameter referenced by a body or an authored call mapping.</summary>
    internal void RemoveFunctionParameter(Guid functionId,Guid parameterId)
    {
        var f=LocalFunctions().Single(f=>f.Id==functionId);
        if(Document.Nodes.Any(n=>UsesVariable(n,parameterId)||
            n.NodeTypeId==GraphNodeTypes.CallFunction&&ReadId(n,"function_id")==functionId&&
            new[]{"inputs","outputs"}.Any(k=>n.Properties.TryGetValue(k,out var m)&&m.ValueKind==JsonValueKind.Object&&
              m.EnumerateObject().Any(p=>Guid.TryParse(p.Name,out var key)&&key==parameterId))))
            throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionParameterUsed"));
        ReplaceFunction(f with{Inputs=f.Inputs.Where(p=>p.Id!=parameterId).ToArray(),Outputs=f.Outputs.Where(p=>p.Id!=parameterId).ToArray()});
    }

    /// <summary>Validate parameter name uniqueness within the declaration.</summary>
    private static string ParameterName(GraphFunction function,string value,Guid except)
    {
        value=value.Trim();
        if(value.Length is <1 or >80||function.Inputs.Concat(function.Outputs).Any(p=>p.Id!=except&&string.Equals(p.Name,value,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionParameterInvalid"));
        return value;
    }

    /// <summary>Replace a single declaration atomically, preserving IDs, order and all other source data.</summary>
    private void ReplaceFunction(GraphFunction updated) => Change(Document with
        {Functions=LocalFunctions().Select(f=>(f.Id==updated.Id?updated:f).Write()).ToArray()});

    /// <summary>Read a parameter binding by UUID without mistaking a variable binding for a literal.</summary>
    internal static JsonElement ReadCallBinding(GraphNode node,string field,Guid parameter)
    {
        if(node.Properties.TryGetValue(field,out var map)&&map.ValueKind==JsonValueKind.Object)
            foreach(var pair in map.EnumerateObject())if(Guid.TryParse(pair.Name,out var id)&&id==parameter)return pair.Value;
        return default;
    }

    /// <summary>Change one literal on a call; preserve the other inputs and output targets, and never unlink a variable.</summary>
    internal void SetCallLiteral(Guid nodeId,Guid parameterId,int value)
    {
        var node=Find(nodeId);
        if(node is null||node.NodeTypeId!=GraphNodeTypes.CallFunction)throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionMissing"));
        var function=LocalFunctions().FirstOrDefault(f=>f.Id==ReadId(node,"function_id"));
        var parameter=function?.Inputs.FirstOrDefault(p=>p.Id==parameterId);
        if(function is null||parameter is null)throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionMissing"));
        var binding=ReadCallBinding(node,"inputs",parameterId);
        if(binding.ValueKind!=JsonValueKind.Undefined&&!(binding.ValueKind==JsonValueKind.Number&&binding.TryGetInt32(out _)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionBindingInvalid"));
        if((binding.ValueKind==JsonValueKind.Undefined?parameter.DefaultValue:binding.GetInt32())==value)return;
        var inputs=node.Properties.TryGetValue("inputs",out var existingInputs)?existingInputs.Deserialize<Dictionary<Guid,JsonElement>>()!:new Dictionary<Guid,JsonElement>();
        var outputs=node.Properties.TryGetValue("outputs",out var existingOutputs)?existingOutputs.Deserialize<Dictionary<Guid,Guid>>()!:new Dictionary<Guid,Guid>();
        inputs[parameterId]=JsonSerializer.SerializeToElement(value);
        SetFunctionCall(nodeId,function.Id,inputs,outputs);
    }

    /// <summary>Author a call's literal/variable input bindings and optional output destinations as one change.</summary>
    internal void SetFunctionCall(Guid nodeId,Guid functionId,IReadOnlyDictionary<Guid,JsonElement> inputs,IReadOnlyDictionary<Guid,Guid> outputs)
    {
        var node=Find(nodeId);
        var function=LocalFunctions().FirstOrDefault(f=>f.Id==functionId);
        if(node?.NodeTypeId!=GraphNodeTypes.CallFunction||function is null)
            throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionMissing"));
        var variables=VariablesForNode(nodeId).Select(v=>v.Id).ToHashSet();
        if(inputs.Any(p=>!function.Inputs.Any(x=>x.Id==p.Key)||
            !(p.Value.ValueKind==JsonValueKind.Number&&p.Value.TryGetInt32(out _)||
              p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var id)&&variables.Contains(id)))||
            outputs.Any(p=>!function.Outputs.Any(x=>x.Id==p.Key)||!variables.Contains(p.Value))||
            outputs.Values.Distinct().Count()!=outputs.Count)
            throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionBindingInvalid"));
        var properties=new Dictionary<string,JsonElement>{{"function_id",JsonSerializer.SerializeToElement(functionId)}};
        if(inputs.Count>0)properties["inputs"]=JsonSerializer.SerializeToElement(inputs);
        if(outputs.Count>0)properties["outputs"]=JsonSerializer.SerializeToElement(outputs);
        Change(Document with{Nodes=Document.Nodes.Select(n=>n.Id==nodeId?n with{Properties=properties}:n).ToArray()});
    }

    /// <summary>Build and validate a separate candidate before recording one undo step.</summary>
    internal Guid RedirectVariable(Guid source, Guid? existing, string newName, HashSet<Guid> selection)
    {
        var original = Document.Variables.Single(v => v.Id == source);
        var variables = Document.Variables.ToList();
        var target = existing ?? Guid.NewGuid();
        if (existing is null)
        {
            newName = newName.Trim();
            if (newName.Length is < 1 or > 80 || variables.Any(v => string.Equals(v.Name, newName, StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            variables.Add(original with { Id = target, Name = newName });
        }
        else if (target == source || !variables.Any(v => v.Id == target && v.DataType == original.DataType))
            throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));

        var nodes = Document.Nodes.ToArray();
        int changed = 0;
        var replacement = JsonSerializer.SerializeToElement(target);
        for (int i = 0; i < nodes.Length; i++)
        {
            var node = nodes[i];
            if (!selection.Contains(node.Id)) continue;
            var refs = VariableReferences(node).Where(r => r.Id == source).ToArray();
            if (refs.Length == 0) continue;
            var properties = node.Properties.ToDictionary(p => p.Key, p => p.Value);
            foreach (var group in refs.GroupBy(r => r.Field))
            {
                if (group.First().Parameter is null) properties[group.Key] = replacement;
                else
                {
                    var map = properties[group.Key].EnumerateObject().ToDictionary(p => p.Name, p => p.Value);
                    foreach (var slot in group) map[slot.Parameter!] = replacement;
                    properties[group.Key] = JsonSerializer.SerializeToElement(map);
                }
            }
            nodes[i] = node with { Properties = properties };
            changed++;
        }
        if (changed == 0 || changed != selection.Count)
            throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
        var next = Document with { Nodes = nodes, Variables = variables.ToArray() };
        CompileDocument(next);
        Change(next);
        return target;
    }
}
