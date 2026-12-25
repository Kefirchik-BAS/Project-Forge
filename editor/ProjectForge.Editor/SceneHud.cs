using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Versioned scene-local HUD data. Older scenes have an empty canvas.</summary>
internal static class SceneHud
{
    private const string Key = "forge.ui.hud";
    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8
    };

    /// <summary>Reads independent data from authored or reloaded settings; rejects unknown versions rather than rewriting them.</summary>
    internal static HudDocument Read(ForgeSceneManifest? scene)
    {
        if (scene?.Settings is not { } settings || !settings.TryGetValue(Key, out var raw)) return HudDocument.Empty;
        if (raw is not JsonElement element || element.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException("Invalid scene HUD document.");
        try
        {
            var document = element.Deserialize<HudDocument>(Options) ?? throw new InvalidDataException("Invalid scene HUD document.");
            HudLayout.Validate(document);
            return document;
        }
        catch (JsonException error) { throw new InvalidDataException("Invalid scene HUD document.", error); }
    }

    /// <summary>Creates a new setting snapshot without changing other scene settings.</summary>
    internal static ForgeSceneManifest Write(ForgeSceneManifest scene, HudDocument document)
    {
        HudLayout.Validate(document);
        var settings = new Dictionary<string, object?>(scene.Settings ?? new());
        if (document.Texts.Length == 0 && document.Buttons.Length == 0) settings.Remove(Key);
        else settings[Key] = JsonSerializer.SerializeToElement(document, Options);
        return scene with { Settings = settings };
    }
}
