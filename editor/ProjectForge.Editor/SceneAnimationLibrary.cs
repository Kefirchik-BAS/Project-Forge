using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>One stable, entity-scoped clip identity and editable display name.</summary>
internal sealed record NamedSpriteClip(Guid Id, string Name, SceneSpriteAnimation Clip, Guid? NextId = null);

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
        if (component.SchemaVersion is not (4 or 5 or 6 or 7 or 8 or 9))
            return new(LegacyId, [new(LegacyId, "Default", SceneSpriteAnimation.ReadLegacy(component))]);
        bool marked=component.SchemaVersion==9;
        bool transitions=component.SchemaVersion>=8;
        bool timed=component.SchemaVersion>=7;
        bool regional=component.SchemaVersion>=6;
        bool hasMoving=component.SchemaVersion==5||(regional&&component.Data.ContainsKey("moving_clip_id"));
        if (component.Data.Count != (hasMoving ? 3 : 2) || !component.Data.TryGetValue("default_clip_id", out var rawId) ||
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
        if (hasMoving)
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
        var library = new SceneAnimationLibrary(defaultId, array.EnumerateArray().Select(node=>ReadClip(node,regional,timed,transitions,marked)).ToArray(), movingId);
        library.Validate();
        return library;
    }

    /// <summary>Read exact nested clip properties from untrusted JSON without invoking scripts or loading resources.</summary>
    private static NamedSpriteClip ReadClip(JsonElement node,bool regional,bool timed,bool transitions,bool marked)
    {
        string[] fields = ["id", "name", "frames", "fps", "loop", "motion_only", "ping_pong", "reverse"];
        if(regional) fields=fields.Append("regions").ToArray();
        if(timed) fields=fields.Append("holds").ToArray();
        if(transitions) fields=fields.Append("next_clip_id").ToArray();
        if(marked) fields=fields.Append("markers").ToArray();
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
        TileSourceRect?[]? regions=null;
        if(regional)
        {
            var entries=node.GetProperty("regions");
            if(entries.ValueKind!=JsonValueKind.Array||entries.GetArrayLength()!=frames.GetArrayLength())
                throw new InvalidDataException("Animation frame regions must match frame count.");
            regions=entries.EnumerateArray().Select(ReadRegion).ToArray();
        }
        int[]? holds=null;
        if(timed)
        {
            var entries=node.GetProperty("holds");
            if(entries.ValueKind!=JsonValueKind.Array||entries.GetArrayLength()!=frames.GetArrayLength()||
                entries.EnumerateArray().Any(h=>h.ValueKind!=JsonValueKind.Number||!h.TryGetInt32(out int v)||v is < 1 or > SceneSpriteAnimation.MaxHold))
                throw new InvalidDataException("Animation holds must match frame count and be integers 1–60.");
            holds=SceneSpriteAnimation.NormalizeHolds(entries.EnumerateArray().Select(h=>h.GetInt32()).ToArray());
        }
        Guid? nextId=null;
        if(transitions)
        {
            var next=node.GetProperty("next_clip_id");
            if(next.ValueKind!=JsonValueKind.Null)
            {
                if(next.ValueKind!=JsonValueKind.String||!next.TryGetGuid(out var target)||target==Guid.Empty)
                    throw new InvalidDataException("Invalid animation completion target.");
                nextId=target;
            }
        }
        AnimationFrameMarker?[]? markers=null;
        if(marked)
        {
            var entries=node.GetProperty("markers");
            if(entries.ValueKind!=JsonValueKind.Array||entries.GetArrayLength()!=frames.GetArrayLength())
                throw new InvalidDataException("Animation markers must match frame count.");
            markers=SceneSpriteAnimation.NormalizeMarkers(entries.EnumerateArray().Select(ReadMarker).ToArray());
        }
        return new(id, name, new(frames.EnumerateArray().Select(frame => frame.GetString()!).ToArray(), rate,
            Flag("loop"), Flag("motion_only"), Flag("ping_pong"), Flag("reverse"),regions,holds,markers),nextId);
    }

    /// <summary>Marker payload is exactly null or a bounded stable identity and name.</summary>
    private static AnimationFrameMarker? ReadMarker(JsonElement node)
    {
        if(node.ValueKind==JsonValueKind.Null) return null;
        if(node.ValueKind!=JsonValueKind.Object||node.EnumerateObject().Count()!=2||
            !node.TryGetProperty("id",out var id)||id.ValueKind!=JsonValueKind.String||!id.TryGetGuid(out var uuid)||uuid==Guid.Empty||
            !node.TryGetProperty("name",out var name)||name.ValueKind!=JsonValueKind.String||!AnimationFrameMarker.ValidName(name.GetString()))
            throw new InvalidDataException("Invalid animation frame marker.");
        return new(uuid,name.GetString()!);
    }

    /// <summary>Read exact pixel rectangle fields or null for a whole frame.</summary>
    private static TileSourceRect? ReadRegion(JsonElement node)
    {
        if(node.ValueKind==JsonValueKind.Null) return null;
        string[] fields=["X","Y","Width","Height"];
        if(node.ValueKind!=JsonValueKind.Object||node.EnumerateObject().Count()!=fields.Length||
            node.EnumerateObject().Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=fields.Length||
            fields.Any(field=>!node.TryGetProperty(field,out var value)||value.ValueKind!=JsonValueKind.Number||!value.TryGetInt32(out _)))
            throw new InvalidDataException("Invalid animation frame region.");
        var region=new TileSourceRect(node.GetProperty("X").GetInt32(),node.GetProperty("Y").GetInt32(),
            node.GetProperty("Width").GetInt32(),node.GetProperty("Height").GetInt32());
        if(!region.IsValid) throw new InvalidDataException("Invalid animation frame region bounds.");
        return region;
    }

    /// <summary>Bounds clip count, total frame references, names and unique stable clip identities.</summary>
    internal void Validate()
    {
        if (Clips.Length is < 1 or > MaxClips || Clips.Sum(clip => clip.Clip.Frames.Length) > MaxTotalFrames ||
            DefaultId == Guid.Empty || !Clips.Any(clip => clip.Id == DefaultId) ||
            (MovingId is Guid moving && (moving == DefaultId || !Clips.Any(clip => clip.Id == moving))) ||
            Clips.Any(clip => clip.Id == Guid.Empty || !ValidName(clip.Name) ||
                (clip.NextId is Guid next && (next == clip.Id || !Clips.Any(target => target.Id == next)))) ||
            Clips.Select(clip => clip.Id).Distinct().Count() != Clips.Length ||
            Clips.Select(clip => clip.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() != Clips.Length)
            throw new InvalidDataException("Invalid animation clip catalog.");
        foreach (var clip in Clips) clip.Clip.Validate();
        var markers=Clips.SelectMany(clip=>clip.Clip.Markers??[]).OfType<AnimationFrameMarker>().Select(m=>m.Id).ToArray();
        if(markers.Distinct().Count()!=markers.Length) throw new InvalidDataException("Animation marker identities must be unique within an entity library.");
    }

    /// <summary>Display names are bounded, trimmed and contain no control characters.</summary>
    internal static bool ValidName(string name) => name.Length is > 0 and <= MaxName && name == name.Trim() && !name.Any(char.IsControl);

    /// <summary>Replace one clip while preserving its UUID and every other immutable snapshot.</summary>
    internal SceneAnimationLibrary Replace(Guid id, SceneSpriteAnimation clip) =>
        this with { Clips = Clips.Select(item => item.Id == id ? item with { Clip = clip } : item).ToArray() };

    /// <summary>Use v9 for frame markers, v8 for completion links, v7 for timing, v6 for regions, v4/v5 for uniform whole images.</summary>
    internal ForgeSceneEntity Write(ForgeSceneEntity entity)
    {
        Validate();
        bool marked=Clips.Any(c=>c.Clip.HasMarkers);
        bool transitions=marked||Clips.Any(c=>c.NextId.HasValue);
        bool timed=transitions||Clips.Any(c=>c.Clip.HasCustomHolds);
        bool regional=timed||Clips.Any(c=>c.Clip.HasRegions);
        var component = new ForgeSceneComponent
        {
            TypeId = SceneSpriteAnimation.TypeId,
            SchemaVersion = marked?9:transitions?8:timed?7:regional?6:MovingId.HasValue ? 5 : 4,
            Data = new()
            {
                ["default_clip_id"] = DefaultId,
                ["clips"] = JsonSerializer.SerializeToElement(Clips.Select(item =>
                {
                    var fields=new Dictionary<string,object?>{
                        ["id"]=item.Id,["name"]=item.Name,["frames"]=item.Clip.Frames,["fps"]=item.Clip.FramesPerSecond,
                        ["loop"]=item.Clip.Loop,["motion_only"]=item.Clip.MotionOnly,["ping_pong"]=item.Clip.PingPong,["reverse"]=item.Clip.Reverse};
                    if(regional) fields["regions"]=item.Clip.Regions??new TileSourceRect?[item.Clip.Frames.Length];
                    if(timed) fields["holds"]=item.Clip.HoldValues();
                    if(transitions) fields["next_clip_id"]=item.NextId;
                    if(marked) fields["markers"]=item.Clip.MarkerValues().Select(m=>m is null?null:new{ id=m.Id, name=m.Name }).ToArray();
                    return fields;
                }).ToArray())
            }
        };
        if (MovingId is Guid moving) component.Data["moving_clip_id"] = moving;
        return entity with { Components = entity.Components.Where(item => item.TypeId != SceneSpriteAnimation.TypeId).Append(component).ToArray() };
    }

    /// <summary>All clip references for export, templates, validation and resource audits.</summary>
    internal static string[] AllFrames(ForgeSceneEntity entity) =>
        Read(entity)?.Clips.SelectMany(item => item.Clip.Frames).ToArray() ?? [];

    /// <summary>Exact frame references for crop validation, masks and UI; path-only callers remain compatible.</summary>
    internal static SpriteFrameReference[] AllVisualFrames(ForgeSceneEntity entity)=>AllVisualFrames(Read(entity));

    /// <summary>Project the same exact frames from a library already strictly read by the caller.</summary>
    internal static SpriteFrameReference[] AllVisualFrames(SceneAnimationLibrary? library)=>
        library?.Clips.SelectMany(item=>item.Clip.VisualFrames).ToArray()??[];
}
