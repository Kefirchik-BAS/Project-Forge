using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _profilerButton = new() { Name = "RuntimeFrameProfiler", IsVisible = false, Margin = new Thickness(3), Padding = new Thickness(10, 5) };
    private RuntimeFrameProfilerWindow? _profilerWindow;
    private PreviewFrameProfiler? _profiler;
    private string? _profilerState;

    /// <summary>Enable the independent profiler in normal editor F5, not standalone gameplay or dedicated renderer diagnostics.</summary>
    private void EnableFrameProfiler() => _profilerButton.IsVisible = true;

    private void OpenFrameProfiler()
    {
        if (_gameMode || !_profilerButton.IsVisible) return;
        if (_profilerWindow is { } existing) { existing.Activate(); return; }
        var profiler = new PreviewFrameProfiler();
        var window = new RuntimeFrameProfilerWindow(() => { profiler.Clear(); _profilerWindow?.Refresh(profiler.Snapshot()); });
        _profiler = profiler; _profilerWindow = window;
        window.Closed += (_, _) => { if (ReferenceEquals(_profilerWindow, window)) { _profilerWindow = null; _profiler = null; _profilerState = null; } };
        UpdateFrameProfiler(false, 0);
        window.Refresh(profiler.Snapshot());
        window.Show(this);
    }

    /// <summary>Never sample hidden profiler windows or paused/game-end/native diagnostics frames.</summary>
    private void UpdateFrameProfiler(bool countFrame, long timestamp)
    {
        if (_profiler is not {} profiler || _profilerWindow is not {} window) return;
        string state = IsNativeRendererVisible ? "FrameProfilerNative" : _paused || _runtimeService.GameEnded ? "FrameProfilerPaused" : "FrameProfilerRunning";
        if (_profilerState != state) { _profilerState = state; window.SetState(state); }
        profiler.Frame(state != "FrameProfilerRunning", countFrame, timestamp);
    }

    /// <summary>Close the owned profiler before disposing the preview; no retained history or callbacks.</summary>
    private void CloseFrameProfiler() { _profilerWindow?.Close(); _profilerWindow = null; _profiler = null; _profilerState = null; }
}
