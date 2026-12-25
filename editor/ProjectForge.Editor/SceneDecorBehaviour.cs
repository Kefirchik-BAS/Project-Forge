using System.Text.Json;
using ProjectForge.GameSdk;
using ProjectForge.ManagedRuntime;

namespace ProjectForge.Editor;

/// <summary>Versioned allowlist of built-in decoration behaviours; no paths or external code.</summary>
internal readonly record struct SceneDecorBehaviour(string Mode, double Rate, double Amplitude)
{
    internal const string TypeId = "forge.decor_behaviour2d";
    internal bool IsValid => Mode switch
    {
        "rotate" => double.IsFinite(Rate) && Math.Abs(Rate) <= 720 && Amplitude == 0,
        "bob" => double.IsFinite(Rate) && Rate is >= .1 and <= 5 && double.IsFinite(Amplitude) && Amplitude is >= 1 and <= 500,
        _ => false
    };

    /// <summary>Validates authored or deserialized data before a known behaviour is instantiated.</summary>
    internal static SceneDecorBehaviour? Read(ForgeSceneEntity entity)
    {
        var component = entity.Components.FirstOrDefault(c => c.TypeId == TypeId);
        if (component is null) return null;
        if (component.SchemaVersion != 1 || component.Data.Count != 3 ||
            !component.Data.TryGetValue("mode", out var raw) ||
            !component.Data.TryGetValue("rate", out var rate) ||
            !component.Data.TryGetValue("amplitude", out var amplitude))
            throw new InvalidDataException("Invalid decoration behaviour fields.");
        string? mode = raw switch
        {
            string value => value,
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            _ => null
        };
        var settings = new SceneDecorBehaviour(mode ?? "", Number(rate), Number(amplitude));
        if (!settings.IsValid) throw new InvalidDataException("Invalid decoration behaviour settings.");
        return settings;
    }

    /// <summary>Reads strictly numeric fields from authored data or JSON, never strings.</summary>
    private static double Number(object? raw) => raw switch
    {
        double value => value,
        float value => value,
        int value => value,
        long value => value,
        JsonElement { ValueKind: JsonValueKind.Number } element when element.TryGetDouble(out var value) => value,
        _ => double.NaN
    };

    /// <summary>Copies the component list, preserving undo snapshots and other components.</summary>
    internal ForgeSceneEntity Write(ForgeSceneEntity entity)
    {
        if (!IsValid) throw new ArgumentException("Invalid decoration behaviour.");
        var component = new ForgeSceneComponent { TypeId = TypeId, SchemaVersion = 1,
            Data = new() { ["mode"] = Mode, ["rate"] = Rate, ["amplitude"] = Amplitude } };
        return entity with { Components = entity.Components.Where(c => c.TypeId != TypeId).Append(component).ToArray() };
    }

    /// <summary>Removes the authored behaviour without changing transform or other data.</summary>
    internal static ForgeSceneEntity Remove(ForgeSceneEntity entity) =>
        entity with { Components = entity.Components.Where(c => c.TypeId != TypeId).ToArray() };

    /// <summary>Creates only an explicitly allowed engine-provided behaviour.</summary>
    internal GameBehaviour Create() => Mode switch
    {
        "rotate" when IsValid => new RotateDecoration(Rate),
        "bob" when IsValid => new BobDecoration(Rate, Amplitude),
        _ => throw new InvalidOperationException("Unsupported decoration behaviour.")
    };
}
