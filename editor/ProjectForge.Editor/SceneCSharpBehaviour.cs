using System.Globalization;
using System.Collections.Frozen;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Authoring-only reference to a class in project-local C# sources. It never grants execution trust.</summary>
internal readonly record struct SceneCSharpBehaviour(string ClassName, FrozenDictionary<string, int>? Parameters = null, bool GraphBridge = false)
{
    internal const string TypeId = "forge.csharp_behaviour2d";
    internal const int MaximumBindings = 128;
    internal const int MaximumParameters = 16;

    /// <summary>Stable, case-sensitive identifiers, independent of global session variables.</summary>
    internal static bool IsValidParameterName(string? name) => name is { Length: > 0 and <= 48 } &&
        (char.IsAsciiLetter(name[0]) || name[0] == '_') &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    internal string ParameterSummary => Parameters is null ? "" : string.Join(", ",
        Parameters.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => p.Key + "=" + p.Value.ToString(CultureInfo.InvariantCulture)));

    /// <summary>Compare authored values, not the identity of a newly read dictionary.</summary>
    internal static bool Equivalent(SceneCSharpBehaviour? a, SceneCSharpBehaviour? b) =>
        a?.ClassName == b?.ClassName && a?.ParameterSummary == b?.ParameterSummary && a?.GraphBridge == b?.GraphBridge;

    /// <summary>Parse the bounded inspector draft without executing code or altering the scene.</summary>
    internal static bool TryParseParameters(string? text, out FrozenDictionary<string, int>? parameters)
    {
        parameters = null;
        if (text is null || text.Length > 1200) return false;
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string line in text.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var fields = line.Split('=', StringSplitOptions.TrimEntries);
            if (fields.Length != 2 || !IsValidParameterName(fields[0]) ||
                !int.TryParse(fields[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int value) ||
                result.Count >= MaximumParameters || !result.TryAdd(fields[0], value)) return false;
        }
        if (result.Count > 0) parameters = result.ToFrozenDictionary(StringComparer.Ordinal);
        return true;
    }

    /// <summary>Exact, top-level C# metadata name, not a path, assembly name or expression.</summary>
    internal static bool IsValidName(string? name)
    {
        if (name is not { Length: > 0 and <= 256 }) return false;
        foreach (var part in name.Split('.'))
        {
            if (part.Length == 0 || !Start(part[0]) || part.Skip(1).Any(c => !Rest(c))) return false;
        }
        return true;
        static bool Start(char c) => c == '_' || char.IsLetter(c);
        static bool Rest(char c) => Start(c) || char.IsDigit(c) ||
            char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark or UnicodeCategory.ConnectorPunctuation;
    }

    /// <summary>Reject extra fields, malformed class names and unsupported versions; no file resolution.</summary>
    internal static SceneCSharpBehaviour? Read(ForgeSceneEntity entity)
    {
        var component = entity.Components.FirstOrDefault(c => c.TypeId == TypeId);
        if (component is null) return null;
        if (component.SchemaVersion is < 1 or > 3 || !component.Data.TryGetValue("class_name", out var value) ||
            component.Data.Keys.Any(key => key is not ("class_name" or "parameters" or "graph_int_bridge")) ||
            (component.SchemaVersion == 1 && component.Data.Count != 1) ||
            (component.SchemaVersion == 2 && (component.Data.Count != 2 || !component.Data.ContainsKey("parameters"))))
            throw new InvalidDataException("Invalid C# behaviour component.");
        string? name = value switch
        {
            string s => s,
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            _ => null
        };
        if (!IsValidName(name)) throw new InvalidDataException("Invalid C# behaviour class name.");
        if (component.SchemaVersion == 1) return new(name!);
        bool bridge = component.SchemaVersion == 3;
        if (bridge != component.Data.ContainsKey("graph_int_bridge") ||
            (bridge && component.Data["graph_int_bridge"] is not (true or JsonElement { ValueKind: JsonValueKind.True })))
            throw new InvalidDataException("Invalid C# graph bridge.");
        if (!component.Data.TryGetValue("parameters", out var raw)) return new(name!, null, bridge);
        if (raw is not JsonElement { ValueKind: JsonValueKind.Object } json)
            throw new InvalidDataException("Invalid C# behaviour parameters.");
        var parameters = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var item in json.EnumerateObject())
        {
            if (parameters.Count >= MaximumParameters || !IsValidParameterName(item.Name) ||
                item.Value.ValueKind != JsonValueKind.Number || !item.Value.TryGetInt32(out int number) ||
                !parameters.TryAdd(item.Name, number)) throw new InvalidDataException("Invalid C# behaviour parameter.");
        }
        if (parameters.Count == 0) throw new InvalidDataException("Empty C# behaviour parameters.");
        return new(name!, parameters.ToFrozenDictionary(StringComparer.Ordinal), bridge);
    }

    /// <summary>One component per object; copies preserve the authored class, never an approval or executable.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity, SceneCSharpBehaviour? binding)
    {
        var components = entity.Components.Where(c => c.TypeId != TypeId).ToList();
        if (binding is { } value)
        {
            if (!IsValidName(value.ClassName)) throw new InvalidDataException("Invalid C# behaviour class name.");
            var data = new Dictionary<string, object?> { ["class_name"] = value.ClassName };
            if (value.Parameters is { Count: > 0 } parameters)
            {
                if (parameters.Count > MaximumParameters || parameters.Keys.Any(key => !IsValidParameterName(key)))
                    throw new InvalidDataException("Invalid C# behaviour parameters.");
                data["parameters"] = JsonSerializer.SerializeToElement(parameters.OrderBy(p => p.Key, StringComparer.Ordinal)
                    .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal));
            }
            if (value.GraphBridge) data["graph_int_bridge"] = true;
            components.Add(new ForgeSceneComponent { TypeId = TypeId, SchemaVersion = value.GraphBridge ? 3 : data.Count, Data = data });
        }
        return entity with { Components = components.ToArray() };
    }

    /// <summary>Only ordinary enabled 2D objects; reject ownership conflicts before any code is loaded.</summary>
    internal static bool Eligible(ForgeSceneManifest scene, ForgeSceneEntity entity) =>
        ScenePrimitives3D.Read(scene).Length == 0 && entity.Enabled && ScenePlayer.Read(scene).Id != entity.Id &&
        SceneBox2D.Read(entity) is null && SceneDecorBehaviour.Read(entity) is null;

    internal static bool HasBindings(IEnumerable<ForgeSceneManifest> scenes) =>
        scenes.Any(scene => scene.Entities.Any(entity => Read(entity).HasValue));
}
