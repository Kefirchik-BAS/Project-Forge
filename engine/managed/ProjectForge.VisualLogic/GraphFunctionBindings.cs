using System.Text.Json;

namespace ProjectForge.VisualLogic;

internal readonly record struct FunctionInput(int ParameterSlot,int SourceSlot,int Literal);
internal readonly record struct FunctionOutput(int ParameterSlot,int DestinationSlot,int DefaultValue);
internal sealed record FunctionCallBindings(GraphFunction Declaration, FunctionInput[] Inputs,FunctionOutput[] Outputs);

/// <summary>Validate call-site argument and result maps. Omitted input values use declaration defaults;
/// omitted result destinations discard the result. Variables are stable graph or caller-local parameter IDs.</summary>
internal static class GraphFunctionBindings
{
    internal static bool TryCompile(GraphNode node,GraphFunction function,IReadOnlyDictionary<Guid,int> slots,
        out FunctionCallBindings? result)
    {
        result=null;
        if(node.Properties.Keys.Any(k=>k is not ("function_id" or "inputs" or "outputs")))return false;
        bool Map(string key,GraphFunctionParameter[] parameters,out Dictionary<Guid,JsonElement> mapped)
        {
            mapped=new();
            if(!node.Properties.TryGetValue(key,out var map))return true;
            if(map.ValueKind!=JsonValueKind.Object)return false;
            foreach(var field in map.EnumerateObject())
                if(!Guid.TryParseExact(field.Name,"D",out var id)||!parameters.Any(p=>p.Id==id)||!mapped.TryAdd(id,field.Value))return false;
            return true;
        }
        if(!Map("inputs",function.Inputs,out var inputs)||!Map("outputs",function.Outputs,out var outputs))return false;
        var inputBindings=new List<FunctionInput>();
        var outputBindings=new List<FunctionOutput>();
        var destinations=new HashSet<int>();
        foreach(var parameter in function.Inputs)
        {
            int source=-1,value=parameter.DefaultValue;
            if(inputs.TryGetValue(parameter.Id,out var binding))
            {
                if(binding.ValueKind==JsonValueKind.Number)
                { if(!binding.TryGetInt32(out value))return false; }
                else if(binding.ValueKind!=JsonValueKind.String||!binding.TryGetGuid(out var id)||!slots.TryGetValue(id,out source))return false;
            }
            inputBindings.Add(new(slots[parameter.Id],source,value));
        }
        foreach(var parameter in function.Outputs)
        {
            int destination=-1;
            if(outputs.TryGetValue(parameter.Id,out var binding)&&
                (binding.ValueKind!=JsonValueKind.String||!binding.TryGetGuid(out var id)||
                !slots.TryGetValue(id,out destination)||!destinations.Add(destination)))return false;
            outputBindings.Add(new(slots[parameter.Id],destination,parameter.DefaultValue));
        }
        result=new(function,inputBindings.ToArray(),outputBindings.ToArray());return true;
    }
}
