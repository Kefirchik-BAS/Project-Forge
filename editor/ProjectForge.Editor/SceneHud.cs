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

    /// <summary>Only an exact immutable JSON setting can identify a current read-only label projection.</summary>
    internal static bool TryGetLabelRevision(ForgeSceneManifest scene, out JsonElement revision)
    {
        if (scene.Settings is { } settings && settings.TryGetValue(Key, out var raw) &&
            raw is JsonElement { ValueKind: JsonValueKind.Object } element)
        {
            revision = element;
            return true;
        }
        revision = default;
        return false;
    }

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

    /// <summary>Enumerates screen elements in layer order for stable graph references.</summary>
    internal static HudText[] Elements(ForgeSceneManifest scene)
    {
        var hud = Read(scene);
        return hud.Texts.Concat(hud.Images).Concat(hud.Meters).Concat(hud.Buttons).ToArray();
    }

    /// <summary>Rejects missing or redirected HUD assets before launch, export or template copy.</summary>
    internal static void ValidateImageReferences(string projectDirectory, ForgeSceneManifest scene)
    {
        foreach (var image in Read(scene).Images)
        {
            var path=ProjectSpritePath.Resolve(projectDirectory,image.AssetPath);
            if(path is null)throw new InvalidDataException(EditorLocalization.Get("HudImageMissing")+": "+image.AssetPath);
            if(image.NineSlice is {} margins)
            {
                bool valid=false;
                try
                {
                    if(new FileInfo(path).Length is >0 and <=64L*1024*1024)
                    {
                        using var codec=SkiaSharp.SKCodec.Create(path);
                        valid=codec is not null&&codec.Info.Width<=8192&&codec.Info.Height<=8192&&
                            (long)codec.Info.Width*codec.Info.Height<=64_000_000&&margins.Fits(codec.Info.Width,codec.Info.Height);
                    }
                }
                catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException){}
                if(!valid)throw new InvalidDataException(EditorLocalization.Get("HudNineSliceInvalid")+": "+image.AssetPath);
            }
        }
    }

    /// <summary>Validates graph-local binding UUIDs against an actual authored graph, not display names.</summary>
    internal static void ValidateBindings(ForgeSceneManifest scene, ProjectForge.VisualLogic.GraphDocument? graph)
    {
        var variableIds = graph?.Variables?.Where(v => v is not null && v.DataType == "Int32").Select(v => v.Id).ToHashSet() ?? [];
        var hud = Read(scene);
        if (hud.Texts.Concat(hud.Meters).Any(t => t.Binding is { Source: HudValueSource.GraphInt, VariableId: Guid id } && !variableIds.Contains(id)))
            throw new InvalidDataException(EditorLocalization.Get("HudBindingMissing"));
    }

    /// <summary>Compare complete authored HUD values, including state-label arrays, rather than record array identity.</summary>
    internal static bool Equivalent(HudDocument left,HudDocument right)=>
        JsonSerializer.SerializeToUtf8Bytes(left,Options).AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(right,Options));

    /// <summary>Creates a new setting snapshot without changing other scene settings.</summary>
    internal static ForgeSceneManifest Write(ForgeSceneManifest scene, HudDocument document)
    {
        HudLayout.Validate(document);
        var settings = new Dictionary<string, object?>(scene.Settings ?? new());
        if (document.Texts.Length == 0 && document.Buttons.Length == 0 && document.Meters.Length == 0 && document.Images.Length == 0) settings.Remove(Key);
        else settings[Key] = JsonSerializer.SerializeToElement(document, Options);
        return scene with { Settings = settings };
    }
}
