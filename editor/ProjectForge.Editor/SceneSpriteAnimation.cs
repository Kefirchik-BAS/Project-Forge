using System.Text;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>A frame references the original texture and optionally a single pixel region.</summary>
internal readonly record struct SpriteFrameReference(string Path,TileSourceRect? Region=null)
{
    internal string Label=>System.IO.Path.GetFileName(Path)+(Region is {} r?$" [{r.X},{r.Y} {r.Width}×{r.Height}]":"");
}

/// <summary>Stable authored marker identity; display names may repeat on different frames.</summary>
internal sealed record AnimationFrameMarker(Guid Id, string Name)
{
    internal const int MaxName = 48;
    internal static bool ValidName(string? name) => name is { Length: > 0 and <= MaxName } &&
        name == name.Trim() && !name.Any(char.IsControl);
}

/// <summary>Versioned, bounded sequence of project-local sprite frames at an integer playback rate.</summary>
internal sealed record SceneSpriteAnimation(string[] Frames, int FramesPerSecond, bool Loop, bool MotionOnly = false, bool PingPong = false, bool Reverse = false, TileSourceRect?[]? Regions=null, int[]? Holds=null, AnimationFrameMarker?[]? Markers=null)
{
    internal const string TypeId = "forge.sprite_animation2d";
    internal const int MaxFrames = 256;
    internal const int DefaultRate = 12;
    internal const int MaxHold = 60;

    /// <summary>Reads both authored CLR values and JSON on disk; rejects malformed or unsupported components.</summary>
    internal static SceneSpriteAnimation? Read(ForgeSceneEntity entity) => SceneAnimationLibrary.Read(entity)?.Default.Clip;

    /// <summary>Read a legacy single-clip payload without recursing through the animation library.</summary>
    internal static SceneSpriteAnimation ReadLegacy(ForgeSceneComponent component)
    {
        if (component.SchemaVersion is not (1 or 2 or 3) || component.Data.Count != (component.SchemaVersion switch { 1 => 3, 2 => 4, _ => 6 }) ||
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
        bool motionOnly = component.SchemaVersion >= 2 && ReadFlag(component, "motion_only");
        bool pingPong = component.SchemaVersion == 3 && ReadFlag(component, "ping_pong");
        bool reverse = component.SchemaVersion == 3 && ReadFlag(component, "reverse");
        var animation = new SceneSpriteAnimation(frames, rate, repeat, motionOnly, pingPong, reverse);
        animation.Validate();
        return animation;
    }

    /// <summary>Reads a required boolean playback option in both in-memory and serialized components.</summary>
    private static bool ReadFlag(ForgeSceneComponent component, string key) =>
        component.Data.TryGetValue(key, out var raw) ? raw switch
        {
            bool value => value,
            JsonElement { ValueKind: JsonValueKind.True } => true,
            JsonElement { ValueKind: JsonValueKind.False } => false,
            _ => throw new InvalidDataException("Invalid 2D animation playback flag.")
        } : throw new InvalidDataException("Missing 2D animation playback flag.");

    /// <summary>Validates the sequence before persistence or runtime allocation.</summary>
    internal void Validate()
    {
        if (Frames.Length is < 1 or > MaxFrames || FramesPerSecond is < 1 or > 60 ||
            Frames.Any(path => !IsFramePath(path)) ||
            (Regions is not null&&(Regions.Length!=Frames.Length||Regions.Any(r=>r is {IsValid:false}))) ||
            (Holds is not null && (Holds.Length != Frames.Length || Holds.Any(h => h is < 1 or > MaxHold))) ||
            (Markers is not null && (Markers.Length != Frames.Length ||
                Markers.OfType<AnimationFrameMarker>().Any(m => m.Id == Guid.Empty || !AnimationFrameMarker.ValidName(m.Name)) ||
                Markers.OfType<AnimationFrameMarker>().Select(m => m.Id).Distinct().Count() != Markers.Count(m => m is not null))))
            throw new InvalidDataException("Invalid 2D animation frames or frame rate.");
    }

    /// <summary>Compare authored values and exact frame identities, independent of array reference or null-region storage.</summary>
    internal bool SameAuthoredClip(SceneSpriteAnimation other) =>
        FramesPerSecond == other.FramesPerSecond && Loop == other.Loop && MotionOnly == other.MotionOnly &&
        PingPong == other.PingPong && Reverse == other.Reverse && VisualFrames.SequenceEqual(other.VisualFrames) && HoldValues().SequenceEqual(other.HoldValues()) && MarkerValues().SequenceEqual(other.MarkerValues());

    /// <summary>Duration in nominal frame intervals at clip FPS; legacy clips have one interval per frame.</summary>
    internal int HoldAt(int index) => Holds?[index] ?? 1;
    internal int[] HoldValues() => Holds?.ToArray() ?? Enumerable.Repeat(1, Frames.Length).ToArray();
    internal bool HasCustomHolds => Holds?.Any(h => h != 1) == true;
    internal static int[]? NormalizeHolds(int[] holds) => holds.Any(h => h != 1) ? holds : null;

    /// <summary>Marker lookup is by authored index; identity follows this frame through reordering.</summary>
    internal AnimationFrameMarker? MarkerAt(int index) => Markers?[index];
    internal AnimationFrameMarker?[] MarkerValues() => Markers?.ToArray() ?? new AnimationFrameMarker?[Frames.Length];
    internal bool HasMarkers => Markers?.Any(marker => marker is not null) == true;
    internal static AnimationFrameMarker?[]? NormalizeMarkers(AnimationFrameMarker?[] markers) => markers.Any(m => m is not null) ? markers : null;

    /// <summary>Access exact frame identity without manufacturing derived filenames.</summary>
    internal SpriteFrameReference FrameAt(int index)=>new(Frames[index],Regions?[index]);
    internal IEnumerable<SpriteFrameReference> VisualFrames=>Enumerable.Range(0,Frames.Length).Select(FrameAt);
    internal bool HasRegions=>Regions?.Any(r=>r.HasValue)==true;
    internal TileSourceRect? InitialRegion=>Regions?[Reverse?Frames.Length-1:0];

    /// <summary>Uses the currently supported direct project-local sprite assets and native UTF-8 path limit.</summary>
    internal static bool IsFramePath(string? path) =>
        path is not null && !path.Contains('\\') && !path.Contains('\0') &&
        path.AsSpan().Count('/') == 2 && Encoding.UTF8.GetByteCount(path) <= 512 &&
        ForgeSceneSprite2D.IsValidAssetPath(path);

    /// <summary>Replaces the animation payload without mutating earlier undo snapshots.</summary>
    internal ForgeSceneEntity Write(ForgeSceneEntity entity)
    {
        Validate();
        if (entity.Components.Any(item => item.TypeId == TypeId && item.SchemaVersion is 4 or 5 or 6 or 7 or 8 or 9))
        {
            var library = SceneAnimationLibrary.Read(entity)!;
            return library.Replace(library.DefaultId, this).Write(entity);
        }
        if(HasRegions || HasCustomHolds || HasMarkers)
            return new SceneAnimationLibrary(SceneAnimationLibrary.LegacyId,
                [new(SceneAnimationLibrary.LegacyId,"Default",this)]).Write(entity);
        var component = new ForgeSceneComponent
        {
            TypeId = TypeId,
            SchemaVersion = PingPong || Reverse ? 3 : MotionOnly ? 2 : 1,
            Data = new() { ["frames"] = Frames.ToArray(), ["fps"] = FramesPerSecond, ["loop"] = Loop }
        };
        if (component.SchemaVersion >= 2) component.Data["motion_only"] = MotionOnly;
        if (component.SchemaVersion == 3)
        {
            component.Data["ping_pong"] = PingPong;
            component.Data["reverse"] = Reverse;
        }
        return entity with { Components = entity.Components.Where(item => item.TypeId != TypeId).Append(component).ToArray() };
    }

    /// <summary>Removes the animation while keeping all other components, including the static sprite.</summary>
    internal static ForgeSceneEntity Remove(ForgeSceneEntity entity) =>
        entity with { Components = entity.Components.Where(item => item.TypeId != TypeId).ToArray() };

    /// <summary>First displayed frame in the selected direction; the editor and runtime agree.</summary>
    internal string Initial => Frames[Reverse ? Frames.Length - 1 : 0];

    /// <summary>Uses the chosen initial frame in the editor; runtime playback has a separate clock.</summary>
    internal static string? EditorSprite(ForgeSceneEntity entity) =>
        Read(entity)?.Initial ?? ForgeSceneSprite2D.ReadAssetPath(entity);
}

/// <summary>Deterministic 60 Hz preview playback using integer phase; no wall-clock or cumulative float error.</summary>
internal sealed class SpriteAnimationCursor
{
    private readonly SceneSpriteAnimation clip;
    private readonly long[]? _sequenceStarts;
    internal bool HasMarkers { get; }

    /// <summary>Only variable-duration clips require a bounded prefix table; legacy clips retain constant-time indexing.</summary>
    internal SpriteAnimationCursor(SceneSpriteAnimation clip)
    {
        this.clip = clip;
        HasMarkers = clip.HasMarkers;
        if (!clip.HasCustomHolds) return;
        _sequenceStarts = new long[SequenceLength + 1];
        for (int i = 0; i < SequenceLength; i++)
            _sequenceStarts[i + 1] = _sequenceStarts[i] + 60L * clip.HoldAt(FrameIndexAt(i));
    }

    /// <summary>Exact phase boundary, also valid for the exclusive end of the sequence.</summary>
    private long StartUnits(int index) => _sequenceStarts?[index] ?? (long)index * 60;
    private long DurationUnits => StartUnits(SequenceLength);
    internal double SequenceStartSeconds => StartUnits(SequenceIndex) / (60.0 * clip.FramesPerSecond);
    internal double DurationSeconds => DurationUnits / (60.0 * clip.FramesPerSecond);
    private long _phase;
    private bool _paused;
    private bool _finished;
    private bool _initialMarkerPending = true;
    /// <summary>True only after the entire one-shot duration has elapsed, including the final hold.</summary>
    internal bool Finished => _finished;
    /// <summary>Per-cursor pause, independent of the preview's global pause.</summary>
    internal bool Paused => _paused;
    /// <summary>Actual elapsed sequence progress including authored holds; only a finished one-shot reaches 100.</summary>
    internal int ProgressPercent => _finished ? 100 : (int)(_phase * 100 / DurationUnits);
    internal int FrameCount => clip.Frames.Length;
    /// <summary>Zero-based playback position, independent of repeated image paths or the authored order.</summary>
    internal int SequenceIndex
    {
        get
        {
            if (_sequenceStarts is null) return (int)(_phase / 60);
            int found = Array.BinarySearch(_sequenceStarts, _phase);
            return found >= 0 ? found : ~found - 1;
        }
    }

    /// <summary>One-shot ping-pong returns to the initial frame; looping does not repeat either endpoint.</summary>
    internal int SequenceLength => clip.PingPong && clip.Frames.Length > 1
        ? 2 * (clip.Frames.Length - 1) + (clip.Loop ? 0 : 1)
        : clip.Frames.Length;

    /// <summary>Map an exact playback position to its authored frame, including reverse and ping-pong.</summary>
    internal int FrameIndexAt(int sequenceIndex)
    {
        if ((uint)sequenceIndex >= (uint)SequenceLength) throw new ArgumentOutOfRangeException(nameof(sequenceIndex));
        int frame = sequenceIndex;
        if (clip.PingPong && frame >= clip.Frames.Length) frame = 2 * (clip.Frames.Length - 1) - frame;
        return clip.Reverse ? clip.Frames.Length - frame - 1 : frame;
    }

    internal int CurrentIndex => FrameIndexAt(SequenceIndex);
    internal SpriteFrameReference CurrentVisual => clip.FrameAt(CurrentIndex);
    internal string Current => CurrentVisual.Path;
    internal TileSourceRect? CurrentRegion => CurrentVisual.Region;

    /// <summary>Seek to the beginning of a playback position without changing pause or playback configuration.</summary>
    internal void SeekSequenceIndex(int sequenceIndex)
    {
        _ = FrameIndexAt(sequenceIndex);
        _phase = StartUnits(sequenceIndex);
        _finished = false;
        _initialMarkerPending = true;
    }

    /// <summary>True after an entire one-shot sequence has elapsed and the final frame is held.</summary>
    internal bool IsComplete => !clip.Loop && _phase >= DurationUnits - 1;

    /// <summary>Freeze this clip independently of the world stepping or motion-only input.</summary>
    internal void Pause() => _paused = true;

    /// <summary>Resume from the same phase, including a finished one-shot.</summary>
    internal void Resume() => _paused = false;

    /// <summary>Reset to the selected initial frame and clear the clip pause.</summary>
    internal void Restart() { _phase = 0; _paused = false; _finished = false; _initialMarkerPending = true; }

    /// <summary>Observe at most two ordered marker visits in one real fixed tick: initial and crossed boundary.</summary>
    internal (AnimationFrameMarker? Initial, AnimationFrameMarker? Entered) AdvanceMarked(bool moving)
    {
        if (_paused || _finished || (clip.MotionOnly && !moving))
        {
            Advance(1, moving);
            return default;
        }
        int previous = SequenceIndex;
        bool first = _initialMarkerPending;
        var initial = first ? clip.MarkerAt(CurrentIndex) : null;
        _initialMarkerPending = false;
        bool wraps = clip.Loop && _phase + clip.FramesPerSecond >= DurationUnits;
        Advance(1, moving);
        // A single-frame clip loops to the same position; one marker per first fixed tick is enough.
        bool entered = SequenceIndex != previous || (wraps && !(first && SequenceLength == 1));
        return (initial, entered ? clip.MarkerAt(CurrentIndex) : null);
    }

    /// <summary>Moves only on actual fixed simulation steps, wrapping or holding the final frame.</summary>
    internal void Advance(uint steps, bool moving = false)
    {
        if (steps == 0 || _paused) return;
        // A stopped controlled object (or an uncontrolled object) displays the selected initial frame.
        if (clip.MotionOnly && !moving)
        {
            _phase = 0;
            _finished = false;
            _initialMarkerPending = true;
            return;
        }
        var next = _phase + (long)steps * clip.FramesPerSecond;
        var length = DurationUnits;
        if (!clip.Loop && next >= length) _finished = true;
        _phase = clip.Loop ? next % length : Math.Min(next, length - 1);
    }
}
