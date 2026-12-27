using System.Text.Json;

namespace ProjectForge.VisualLogic;

/// <summary>Supported v1 local function declaration. Parameters are reserved for a later typed-function slice.</summary>
public sealed record GraphFunction(Guid Id, string Name, Guid EntryNodeId, string? Description = null)
{
    public const int MaxFunctions = 16;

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
            !properties.TryGetValue("input_parameters", out var input) || input.ValueKind != JsonValueKind.Array || input.GetArrayLength() != 0 ||
            !properties.TryGetValue("output_parameters", out var output) || output.ValueKind != JsonValueKind.Array || output.GetArrayLength() != 0)
            return false;
        string? description = null;
        if (properties.TryGetValue("description", out var detail))
        {
            if (detail.ValueKind != JsonValueKind.String || detail.GetString() is not { Length: <= 512 } value) return false;
            description = value;
        }
        function = new(id, name, entry, description);
        return true;
    }

    /// <summary>Return the existing v1 JSON declaration shape with empty parameter arrays.</summary>
    public JsonElement Write()
    {
        var fields = new Dictionary<string, object>
        {
            ["id"] = Id, ["name"] = Name, ["entry_node_id"] = EntryNodeId,
            ["input_parameters"] = Array.Empty<object>(), ["output_parameters"] = Array.Empty<object>()
        };
        if (Description is not null) fields["description"] = Description;
        return JsonSerializer.SerializeToElement(fields);
    }
}
