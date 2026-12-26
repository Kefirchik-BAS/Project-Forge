using System.Diagnostics;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Samples preview cadence, process resources and system resources only for requested diagnostics.</summary>
internal sealed class PreviewMetrics
{
    private HudDocument? _layout;
    private bool _enabled, _processEnabled, _systemEnabled, _gpuEnabled;
    private readonly AsyncGpuResourceSampler _gpuSampler = new();
    private long _start;
    private int _frames;
    private double? _previousCpu;
    private SystemResourceSampler.CpuTime? _previousSystemCpu;
    private int? _fps, _tenths, _cpu, _memory, _systemCpu, _systemMemoryPercent, _systemMemoryUsed, _gpuPercent, _vramUsed;

    /// <summary>Return the most recent complete half-second sample.</summary>
    internal int? Read(HudValueSource source) => source switch
    {
        HudValueSource.Fps => _fps, HudValueSource.FrameTime => _tenths,
        HudValueSource.Cpu => _cpu, HudValueSource.Memory => _memory,
        HudValueSource.SystemCpu => _systemCpu, HudValueSource.SystemMemoryPercent => _systemMemoryPercent,
        HudValueSource.SystemMemoryUsedMiB => _systemMemoryUsed,
        HudValueSource.NvidiaGpu => _gpuPercent, HudValueSource.NvidiaVramUsedMiB => _vramUsed, _ => null
    };

    /// <summary>Ignore pauses and normalize CPU time over all available logical cores.</summary>
    internal void Frame(HudDocument layout, bool paused, bool countFrame = true)
    {
        if (!ReferenceEquals(layout, _layout))
        {
            _layout = layout;
            var bindings = layout.Texts.Concat(layout.Meters).Select(t => t.Binding).OfType<HudBinding>().ToArray();
            _enabled = bindings.Any(b => HudLayout.IsDiagnosticSource(b.Source));
            _processEnabled = bindings.Any(b => b.Source is HudValueSource.Cpu or HudValueSource.Memory);
            _systemEnabled = bindings.Any(b => HudLayout.IsSystemResourceSource(b.Source));
            _gpuEnabled = bindings.Any(b => HudLayout.IsGpuResourceSource(b.Source));
            Reset();
        }
        if (!_enabled || paused) { if (_start != 0) Reset(); return; }
        // Resize, camera panning and debugger refreshes do not represent animation-clock frames.
        if (!countFrame) return;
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
        if (_processEnabled)
        {
            try
            {
                using var process = Process.GetCurrentProcess();
                _memory = (int)Math.Clamp(process.WorkingSet64 / 1048576, 0, int.MaxValue);
                double current = process.TotalProcessorTime.TotalSeconds;
                if (!first && _previousCpu is double previous)
                    _cpu = (int)Math.Clamp(Math.Round((current - previous) * 100 / seconds / Environment.ProcessorCount), 0, 100);
                _previousCpu = current;
            }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException)
            {
                _previousCpu = null;
            }
        }
        if (_systemEnabled)
        {
            var sample = SystemResourceSampler.Read();
            _systemCpu = !first && _previousSystemCpu is { } previous && sample.Cpu is { } current
                ? SystemResourceSampler.CpuPercent(previous, current) : null;
            _previousSystemCpu = sample.Cpu;
            _systemMemoryPercent = sample.Memory?.UsedPercent;
            _systemMemoryUsed = sample.Memory?.UsedMiB;
        }
        if (_gpuEnabled)
        {
            var gpu = _gpuSampler.Poll();
            _gpuPercent = gpu.GpuPercent;
            _vramUsed = gpu.VramUsedMiB;
        }
        _start = now;
        _frames = 0;
    }

    /// <summary>Clear both display and baselines on pause, layout change or native rendering.</summary>
    private void Reset()
    {
        _start = 0; _frames = 0; _previousCpu = null; _previousSystemCpu = null;
        _fps = _tenths = _cpu = _memory = _systemCpu = _systemMemoryPercent = _systemMemoryUsed = _gpuPercent = _vramUsed = null;
        _gpuSampler.Reset();
    }
}
