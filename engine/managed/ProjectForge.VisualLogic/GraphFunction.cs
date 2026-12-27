using System.Text.Json;

namespace ProjectForge.VisualLogic;

/// <summary>Supported Int32 local function parameter, initialized for every call.</summary>
public sealed record GraphFunctionParameter(Guid Id,string Name,int DefaultValue=0);

/// <summary>Supported v1 local function declaration with bounded Int32 inputs and outputs.</summary>
public sealed record GraphFunction(Guid Id, string Name, Guid EntryNodeId, string? Description = null)
{
    public const int MaxFunctions = 16;
    public const int MaxParameters = 8;
    public GraphFunctionParameter[] Inputs { get; init; } = Array.Empty<GraphFunctionParameter>();
    public GraphFunctionParameter[] Outputs { get; init; } = Array.Empty<GraphFunctionParameter>();

    /// <summary>Validate the supported subset without normalizing or losing raw source JSON on failure.</summary>
    public static bool TryRead(in JsonElement source, out GraphFunction? function)
    {
        function = null;
        if (source.ValueKind != JsonValueKind.Object) return false;
        var properties = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in source.EnumerateObject())
            if (property.Name is not ("id" or "name" or "input_parameters" or "output_parameters" or "entry_node_id" or "description") ||
                !properties.TryAdd(property.Name, property.Value)) return false;
        if (!properties.TryGetValue("id", out var idElement) || idElement.ValueKind != JsonValueKind.String ||
            !idElement.TryGetGuid(out var id) || id == Guid.Empty ||
            !properties.TryGetValue("entry_node_id", out var entryElement) || entryElement.ValueKind != JsonValueKind.String ||
            !entryElement.TryGetGuid(out var entry) || entry == Guid.Empty ||
            !properties.TryGetValue("name", out var nameElement) || nameElement.ValueKind != JsonValueKind.String ||
            nameElement.GetString() is not { Length: >= 1 and <= 80 } name || string.IsNullOrWhiteSpace(name) ||
            !properties.TryGetValue("input_parameters", out var input) || !TryReadParameters(input,out var inputs) ||
            !properties.TryGetValue("output_parameters", out var output) || !TryReadParameters(output,out var outputs) ||
            inputs.Concat(outputs).Select(p=>p.Id).Distinct().Count()!=inputs.Length+outputs.Length ||
            inputs.Concat(outputs).Select(p=>p.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count()!=inputs.Length+outputs.Length)
            return false;
        string? description = null;
        if (properties.TryGetValue("description", out var detail))
        {
            if (detail.ValueKind != JsonValueKind.String || detail.GetString() is not { Length: <= 512 } value) return false;
            description = value;
        }
        function = new(id, name, entry, description) { Inputs=inputs,Outputs=outputs };
        return true;
    }

    /// <summary>Read strict bounded parameter declarations, accepting only Int32 defaults and unique source fields.</summary>
    private static bool TryReadParameters(JsonElement source,out GraphFunctionParameter[] result)
    {
        result=Array.Empty<GraphFunctionParameter>();
        if(source.ValueKind!=JsonValueKind.Array||source.GetArrayLength()>MaxParameters)return false;
        if(source.GetArrayLength()==0)return true;
        var parameters=new List<GraphFunctionParameter>();
        foreach(var item in source.EnumerateArray())
        {
            if(item.ValueKind!=JsonValueKind.Object)return false;
            var fields=new Dictionary<string,JsonElement>(StringComparer.Ordinal);
            foreach(var field in item.EnumerateObject())
                if(field.Name is not ("id" or "name" or "data_type" or "default_value")||!fields.TryAdd(field.Name,field.Value))return false;
            if(!fields.TryGetValue("id",out var id)||id.ValueKind!=JsonValueKind.String||!id.TryGetGuid(out var key)||key==Guid.Empty||
               !fields.TryGetValue("name",out var name)||name.ValueKind!=JsonValueKind.String||
               name.GetString() is not {Length:>=1 and <=80} label||string.IsNullOrWhiteSpace(label)||
               !fields.TryGetValue("data_type",out var type)||type.ValueKind!=JsonValueKind.String||type.GetString()!="Int32")return false;
            int value=0;
            if(fields.TryGetValue("default_value",out var def)&&(def.ValueKind!=JsonValueKind.Number||!def.TryGetInt32(out value)))return false;
            parameters.Add(new(key,label,value));
        }
        result=parameters.ToArray();return true;
    }

    /// <summary>Return the existing v1 JSON declaration shape with typed parameter arrays.</summary>
    public JsonElement Write()
    {
        static object ParameterFields(GraphFunctionParameter p)=>new {id=p.Id,name=p.Name,data_type="Int32",default_value=p.DefaultValue};
        var fields = new Dictionary<string, object>
        {
            ["id"] = Id, ["name"] = Name, ["entry_node_id"] = EntryNodeId,
            ["input_parameters"] = Inputs.Select(ParameterFields).ToArray(), ["output_parameters"] = Outputs.Select(ParameterFields).ToArray()
        };
        if (Description is not null) fields["description"] = Description;
        return JsonSerializer.SerializeToElement(fields);
    }
}
