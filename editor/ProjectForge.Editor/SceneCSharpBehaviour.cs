using System.Globalization;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Authoring-only reference to a class in project-local C# sources. It never grants execution trust.</summary>
internal readonly record struct SceneCSharpBehaviour(string ClassName)
{
    internal const string TypeId = "forge.csharp_behaviour2d";
    internal const int MaximumBindings = 128;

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
        if (component.SchemaVersion != 1 || component.Data.Count != 1 || !component.Data.TryGetValue("class_name", out var value))
            throw new InvalidDataException("Invalid C# behaviour component.");
        string? name = value switch
        {
            string s => s,
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            _ => null
        };
        if (!IsValidName(name)) throw new InvalidDataException("Invalid C# behaviour class name.");
        return new(name!);
    }

    /// <summary>One component per object; copies preserve the authored class, never an approval or executable.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity, SceneCSharpBehaviour? binding)
    {
        var components = entity.Components.Where(c => c.TypeId != TypeId).ToList();
        if (binding is { } value)
        {
            if (!IsValidName(value.ClassName)) throw new InvalidDataException("Invalid C# behaviour class name.");
            components.Add(new ForgeSceneComponent { TypeId = TypeId, SchemaVersion = 1, Data = new() { ["class_name"] = value.ClassName } });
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
