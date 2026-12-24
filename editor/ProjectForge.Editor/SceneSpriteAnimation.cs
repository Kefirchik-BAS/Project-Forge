using System.Text;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Versioned, bounded sequence of project-local sprite frames at an integer playback rate.</summary>
internal sealed record SceneSpriteAnimation(string[] Frames, int FramesPerSecond, bool Loop, bool MotionOnly = false)
{
    internal const string TypeId = "forge.sprite_animation2d";
    internal const int MaxFrames = 256;
    internal const int DefaultRate = 12;

    /// <summary>Reads both authored CLR values and JSON on disk; rejects malformed or unsupported components.</summary>
    internal static SceneSpriteAnimation? Read(ForgeSceneEntity entity)
    {
        var component = entity.Components.FirstOrDefault(item => item.TypeId == TypeId);
        if (component is null) return null;
        if (component.SchemaVersion is not (1 or 2) || component.Data.Count != (component.SchemaVersion == 1 ? 3 : 4) ||
            !component.Data.TryGetValue("frames", out var rawFrames) ||
            !component.Data.TryGetValue("fps", out var rawRate) ||
            !component.Data.TryGetValue("loop", out var rawLoop))
            throw new InvalidDataException("Invalid 2D animation component.");
        string[] frames = rawFrames switch
        {
            string[] array when array.Length <= MaxFrames => array.ToArray(),
            JsonElement { ValueKind: JsonValueKind.Array } array when array.GetArrayLength() <= MaxFrames
                && array.EnumerateArray().All(value => value.ValueKind == JsonValueKind.String) =>
                    array.EnumerateArray().Select(value => value.GetString()!).ToArray(),
            _ => []
        };
        var rate = rawRate switch
        {
            int number => number,
            JsonElement { ValueKind: JsonValueKind.Number } number when number.TryGetInt32(out var fps) => fps,
            _ => 0
        };
        bool? loop = rawLoop switch
        {
            bool value => value,
            JsonElement { ValueKind: JsonValueKind.True } => true,
            JsonElement { ValueKind: JsonValueKind.False } => false,
            _ => null
        };
        if (loop is not bool repeat) throw new InvalidDataException("Invalid 2D animation loop setting.");
        bool motionOnly = false;
        if (component.SchemaVersion == 2)
        {
            if (!component.Data.TryGetValue("motion_only", out var rawMotion))
                throw new InvalidDataException("Missing 2D animation playback mode.");
            motionOnly = rawMotion switch
            {
                bool value => value,
                JsonElement { ValueKind: JsonValueKind.True } => true,
                JsonElement { ValueKind: JsonValueKind.False } => false,
                _ => throw new InvalidDataException("Invalid 2D animation playback mode.")
            };
        }
        var animation = new SceneSpriteAnimation(frames, rate, repeat, motionOnly);
        animation.Validate();
        return animation;
    }

    /// <summary>Validates the sequence before persistence or runtime allocation.</summary>
    private void Validate()
    {
        if (Frames.Length is < 1 or > MaxFrames || FramesPerSecond is < 1 or > 60 ||
            Frames.Any(path => !IsFramePath(path)))
            throw new InvalidDataException("Invalid 2D animation frames or frame rate.");
    }

    /// <summary>Uses the currently supported direct project-local sprite assets and native UTF-8 path limit.</summary>
    internal static bool IsFramePath(string? path) =>
        path is not null && !path.Contains('\\') && !path.Contains('\0') &&
        path.Split('/').Length == 3 && Encoding.UTF8.GetByteCount(path) <= 512 &&
        ForgeSceneSprite2D.IsValidAssetPath(path);

    /// <summary>Replaces the animation payload without mutating earlier undo snapshots.</summary>
    internal ForgeSceneEntity Write(ForgeSceneEntity entity)
    {
        Validate();
        var component = new ForgeSceneComponent
        {
            TypeId = TypeId,
            SchemaVersion = MotionOnly ? 2 : 1,
            Data = new() { ["frames"] = Frames.ToArray(), ["fps"] = FramesPerSecond, ["loop"] = Loop }
        };
        if (MotionOnly) component.Data["motion_only"] = true;
        return entity with { Components = entity.Components.Where(item => item.TypeId != TypeId).Append(component).ToArray() };
    }

    /// <summary>Removes the animation while keeping all other components, including the static sprite.</summary>
    internal static ForgeSceneEntity Remove(ForgeSceneEntity entity) =>
        entity with { Components = entity.Components.Where(item => item.TypeId != TypeId).ToArray() };

    /// <summary>Uses frame zero in the editor; runtime playback has a separate clock.</summary>
    internal static string? EditorSprite(ForgeSceneEntity entity) =>
        Read(entity)?.Frames[0] ?? ForgeSceneSprite2D.ReadAssetPath(entity);
}

/// <summary>Deterministic 60 Hz preview playback using integer phase; no wall-clock or cumulative float error.</summary>
internal sealed class SpriteAnimationCursor(SceneSpriteAnimation clip)
{
    private long _phase;
    internal string Current => clip.Frames[(int)(_phase / 60)];

    /// <summary>Moves only on actual fixed simulation steps, wrapping or holding the final frame.</summary>
    internal void Advance(uint steps, bool moving = false)
    {
        if (steps == 0) return;
        // A stopped controlled object (or an uncontrolled object) displays the authored first frame.
        if (clip.MotionOnly && !moving)
        {
            _phase = 0;
            return;
        }
        var next = _phase + (long)steps * clip.FramesPerSecond;
        var length = (long)clip.Frames.Length * 60;
        _phase = clip.Loop ? next % length : Math.Min(next, length - 1);
    }
}
