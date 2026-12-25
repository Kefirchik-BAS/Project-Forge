using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>One stable, entity-scoped clip identity and editable display name.</summary>
internal sealed record NamedSpriteClip(Guid Id, string Name, SceneSpriteAnimation Clip);

/// <summary>Versioned animation library. Legacy clips retain a deterministic default identity per entity.</summary>
internal sealed record SceneAnimationLibrary(Guid DefaultId, NamedSpriteClip[] Clips, Guid? MovingId = null)
{
    internal static readonly Guid LegacyId = new("00000000-0000-4000-8000-000000000001");
    internal const int MaxClips = 16, MaxTotalFrames = 1024, MaxName = 48;
    internal NamedSpriteClip Default => Clips.Single(clip => clip.Id == DefaultId);
    internal NamedSpriteClip? Find(Guid? id) => Clips.FirstOrDefault(clip => clip.Id == id);

    /// <summary>Reads all supported versions. Legacy clips remain version 1–3 until a library operation is requested.</summary>
    internal static SceneAnimationLibrary? Read(ForgeSceneEntity entity)
    {
        var component = entity.Components.FirstOrDefault(item => item.TypeId == SceneSpriteAnimation.TypeId);
        if (component is null) return null;
        if (component.SchemaVersion is not (4 or 5))
            return new(LegacyId, [new(LegacyId, "Default", SceneSpriteAnimation.ReadLegacy(component))]);
        if (component.Data.Count != (component.SchemaVersion == 5 ? 3 : 2) || !component.Data.TryGetValue("default_clip_id", out var rawId) ||
            !component.Data.TryGetValue("clips", out var rawClips) ||
            rawClips is not JsonElement { ValueKind: JsonValueKind.Array } array || array.GetArrayLength() is < 1 or > MaxClips)
            throw new InvalidDataException("Invalid animation clip library.");
        Guid defaultId = rawId switch
        {
            Guid value => value,
            JsonElement { ValueKind: JsonValueKind.String } element when element.TryGetGuid(out var value) => value,
            _ => Guid.Empty
        };
        Guid? movingId = null;
        if (component.SchemaVersion == 5)
        {
            if (!component.Data.TryGetValue("moving_clip_id", out var rawMoving))
                throw new InvalidDataException("Missing movement animation clip.");
            movingId = rawMoving switch
            {
                Guid value => value,
                JsonElement { ValueKind: JsonValueKind.String } element when element.TryGetGuid(out var value) => value,
                _ => Guid.Empty
            };
        }
        var library = new SceneAnimationLibrary(defaultId, array.EnumerateArray().Select(ReadClip).ToArray(), movingId);
        library.Validate();
        return library;
    }

    /// <summary>Read exact nested clip properties from untrusted JSON without invoking scripts or loading resources.</summary>
    private static NamedSpriteClip ReadClip(JsonElement node)
    {
        string[] fields = ["id", "name", "frames", "fps", "loop", "motion_only", "ping_pong", "reverse"];
        if (node.ValueKind != JsonValueKind.Object || node.EnumerateObject().Count() != fields.Length ||
            node.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != fields.Length ||
            fields.Any(field => !node.TryGetProperty(field, out _)))
            throw new InvalidDataException("Invalid named animation clip properties.");
        if (node.GetProperty("id").ValueKind != JsonValueKind.String || !node.GetProperty("id").TryGetGuid(out var id) ||
            node.GetProperty("name").ValueKind != JsonValueKind.String || node.GetProperty("name").GetString() is not { } name ||
            node.GetProperty("fps").ValueKind != JsonValueKind.Number || !node.GetProperty("fps").TryGetInt32(out var rate) ||
            node.GetProperty("frames") is not { ValueKind: JsonValueKind.Array } frames ||
            frames.GetArrayLength() is < 1 or > SceneSpriteAnimation.MaxFrames ||
            frames.EnumerateArray().Any(frame => frame.ValueKind != JsonValueKind.String))
            throw new InvalidDataException("Invalid named animation clip values.");
        bool Flag(string key) => node.GetProperty(key).ValueKind switch
        {
            JsonValueKind.True => true, JsonValueKind.False => false,
            _ => throw new InvalidDataException("Invalid named animation clip option.")
        };
        return new(id, name, new(frames.EnumerateArray().Select(frame => frame.GetString()!).ToArray(), rate,
            Flag("loop"), Flag("motion_only"), Flag("ping_pong"), Flag("reverse")));
    }

    /// <summary>Bounds clip count, total frame references, names and unique stable clip identities.</summary>
    internal void Validate()
    {
        if (Clips.Length is < 1 or > MaxClips || Clips.Sum(clip => clip.Clip.Frames.Length) > MaxTotalFrames ||
            DefaultId == Guid.Empty || !Clips.Any(clip => clip.Id == DefaultId) ||
            (MovingId is Guid moving && (moving == DefaultId || !Clips.Any(clip => clip.Id == moving))) ||
            Clips.Any(clip => clip.Id == Guid.Empty || !ValidName(clip.Name)) ||
            Clips.Select(clip => clip.Id).Distinct().Count() != Clips.Length ||
            Clips.Select(clip => clip.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Clips.Length)
            throw new InvalidDataException("Invalid animation clip catalog.");
        foreach (var clip in Clips) clip.Clip.Validate();
    }

    /// <summary>Display names are bounded, trimmed and contain no control characters.</summary>
    internal static bool ValidName(string name) => name.Length is > 0 and <= MaxName && name == name.Trim() && !name.Any(char.IsControl);

    /// <summary>Replace one clip while preserving its UUID and every other immutable snapshot.</summary>
    internal SceneAnimationLibrary Replace(Guid id, SceneSpriteAnimation clip) =>
        this with { Clips = Clips.Select(item => item.Id == id ? item with { Clip = clip } : item).ToArray() };

    /// <summary>Serialize the version-four or version-five library with explicit flags and project-local resource paths.</summary>
    internal ForgeSceneEntity Write(ForgeSceneEntity entity)
    {
        Validate();
        var component = new ForgeSceneComponent
        {
            TypeId = SceneSpriteAnimation.TypeId,
            SchemaVersion = MovingId.HasValue ? 5 : 4,
            Data = new()
            {
                ["default_clip_id"] = DefaultId,
                ["clips"] = JsonSerializer.SerializeToElement(Clips.Select(item => new
                {
                    id = item.Id, name = item.Name, frames = item.Clip.Frames, fps = item.Clip.FramesPerSecond,
                    loop = item.Clip.Loop, motion_only = item.Clip.MotionOnly, ping_pong = item.Clip.PingPong, reverse = item.Clip.Reverse
                }).ToArray())
            }
        };
        if (MovingId is Guid moving) component.Data["moving_clip_id"] = moving;
        return entity with { Components = entity.Components.Where(item => item.TypeId != SceneSpriteAnimation.TypeId).Append(component).ToArray() };
    }

    /// <summary>All clip references for export, templates, validation and resource audits.</summary>
    internal static string[] AllFrames(ForgeSceneEntity entity) =>
        Read(entity)?.Clips.SelectMany(item => item.Clip.Frames).ToArray() ?? [];
}
