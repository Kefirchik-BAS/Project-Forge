using System.Diagnostics;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Samples preview updates and the host process only for diagnostic layouts.</summary>
internal sealed class PreviewMetrics
{
    private HudDocument? _layout;
    private bool _enabled;
    private long _start;
    private int _frames;
    private double? _previousCpu;
    private int? _fps, _tenths, _cpu, _memory;

    /// <summary>Return the most recent complete half-second sample.</summary>
    internal int? Read(HudValueSource source) => source switch
    {
        HudValueSource.Fps => _fps, HudValueSource.FrameTime => _tenths,
        HudValueSource.Cpu => _cpu, HudValueSource.Memory => _memory, _ => null
    };

    /// <summary>Ignore pauses and normalize CPU time over all available logical cores.</summary>
    internal void Frame(HudDocument layout, bool paused)
    {
        if (!ReferenceEquals(layout, _layout))
        {
            _layout = layout;
            _enabled = layout.Texts.Concat(layout.Meters).Any(t => t.Binding?.Source is
                HudValueSource.Fps or HudValueSource.FrameTime or HudValueSource.Cpu or HudValueSource.Memory);
            _start = 0;
        }
        if (!_enabled || paused) { _start = 0; return; }
        long now = Stopwatch.GetTimestamp();
        bool first = _start == 0;
        double seconds = Stopwatch.GetElapsedTime(_start, now).TotalSeconds;
        if (!first)
        {
            _frames++;
            if (seconds < .5) return;
        }
        _fps = first ? null : (int)Math.Round(_frames / seconds);
        _tenths = first ? null : (int)Math.Round(seconds * 10000 / _frames);
        _memory = _cpu = null;
        try
        {
            using var process = Process.GetCurrentProcess();
            _memory = (int)(process.WorkingSet64 / 1048576);
            double current = process.TotalProcessorTime.TotalSeconds;
            if (!first && _previousCpu is double previous)
                _cpu = (int)Math.Clamp(Math.Round((current - previous) * 100 / seconds / Environment.ProcessorCount), 0, 100);
            _previousCpu = current;
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
        {
            _previousCpu = null;
        }
        _start = now;
        _frames = 0;
    }
}
