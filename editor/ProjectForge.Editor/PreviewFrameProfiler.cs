using System.Diagnostics;

namespace ProjectForge.Editor;

/// <summary>Non-overlapping CPU preparation phases of one complete software-view frame, in milliseconds.</summary>
internal readonly record struct PreviewViewStages(double SetupMs, double SceneMs, double EffectsMs, double LightingPhysicsMs, double VisualCommitMs)
{
    internal double TotalMs => SetupMs + SceneMs + EffectsMs + LightingPhysicsMs + VisualCommitMs;
    internal bool IsValid => double.IsFinite(TotalMs) && SetupMs >= 0 && SceneMs >= 0 && EffectsMs >= 0 && LightingPhysicsMs >= 0 && VisualCommitMs >= 0;

    /// <summary>Accumulate corresponding stages without arrays or allocations.</summary>
    internal PreviewViewStages Add(PreviewViewStages other) => new(SetupMs + other.SetupMs, SceneMs + other.SceneMs,
        EffectsMs + other.EffectsMs, LightingPhysicsMs + other.LightingPhysicsMs, VisualCommitMs + other.VisualCommitMs);

    /// <summary>Average only over frames with all measured stages.</summary>
    internal PreviewViewStages Average(int frames) => new(SetupMs / frames, SceneMs / frames,
        EffectsMs / frames, LightingPhysicsMs / frames, VisualCommitMs / frames);
}

/// <summary>One completed software-preview sampling interval; times describe CPU-side work, not GPU or display latency.</summary>
internal readonly record struct PreviewFrameProfileSample(long Sequence, int Frames, double SpanMs, double WorstMs, double UpdateMs, double ViewMs, int StageFrames = 0, PreviewViewStages? Stages = null)
{
    internal double Fps => Frames * 1000 / SpanMs;
    internal double FrameMs => SpanMs / Frames;
}

/// <summary>Records up to 120 complete half-second samples only while the independent profiler is open.</summary>
internal sealed class PreviewFrameProfiler
{
    internal const int Capacity = 120;
    private readonly Queue<PreviewFrameProfileSample> _samples = new(Capacity);
    private long _sequence, _previous;
    private int _frames, _stageFrames;
    private PreviewViewStages _stages;
    private double _pending, _span, _worst, _update, _view;
    internal IReadOnlyList<PreviewFrameProfileSample> Snapshot() => _samples.Reverse().ToArray();

    /// <summary>Begin one actual frame, ignoring auxiliary rendering; a pause discards incomplete timing, not history.</summary>
    internal void Frame(bool suspended, bool countFrame, long timestamp)
    {
        if (suspended) { Suspend(); return; }
        if (!countFrame) return;
        if (timestamp == 0) timestamp = Stopwatch.GetTimestamp();
        _pending = _previous > 0 && timestamp > _previous ? Stopwatch.GetElapsedTime(_previous, timestamp).TotalMilliseconds : 0;
        _previous = timestamp;
    }

    /// <summary>Complete one actual frame at most once; invalid timings break the interval rather than bias the average.</summary>
    internal bool Complete(double updateMs, double viewMs, PreviewViewStages? stages = null)
    {
        double interval = _pending;
        _pending = 0;
        if (interval <= 0) return false;
        if (!double.IsFinite(updateMs) || !double.IsFinite(viewMs) || updateMs < 0 || viewMs < 0)
        { Suspend(); return false; }
        _span += interval;
        _worst = Math.Max(_worst, interval);
        _update += updateMs;
        _view += viewMs;
        _frames++;
        // Incomplete or invalid detail must not be interpreted as a zero-cost stage.
        if (stages is { IsValid: true } value && (_stages.Add(value)).IsValid)
        {
            _stages = _stages.Add(value);
            _stageFrames++;
        }
        if (_span < 500) return false;
        if (_samples.Count == Capacity) _samples.Dequeue();
        _samples.Enqueue(new(++_sequence, _frames, _span, _worst, _update / _frames, _view / _frames, _stageFrames, _stageFrames == 0 ? null : _stages.Average(_stageFrames)));
        ResetInterval();
        return true;
    }

    /// <summary>Break the cadence across pause, native rendering, or a discontinuity.</summary>
    internal void Suspend() { _previous = 0; _pending = 0; ResetInterval(); }

    /// <summary>Explicitly clear samples and start a fresh measurement interval.</summary>
    internal void Clear() { _samples.Clear(); _sequence = 0; Suspend(); }

    private void ResetInterval() { _frames = _stageFrames = 0; _stages = default; _span = _worst = _update = _view = 0; }
}
