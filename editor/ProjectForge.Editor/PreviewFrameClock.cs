using Avalonia.Controls;

namespace ProjectForge.Editor;

/// <summary>Drive presentation at the window's animation cadence. Simulation keeps its fixed timestep.</summary>
internal sealed class PreviewFrameClock(Window window)
{
    internal event EventHandler? Tick;
    private bool _running;
    private bool _pending;

    /// <summary>Resume without scheduling a second callback during rapid pause/resume.</summary>
    internal void Start()
    {
        _running = true;
        Schedule();
    }

    /// <summary>Leave an outstanding callback harmless after the world is disposed.</summary>
    internal void Stop() => _running = false;

    /// <summary>Keep at most one frame request queued for this window.</summary>
    private void Schedule()
    {
        if (!_running || _pending) return;
        _pending = true;
        window.RequestAnimationFrame(Frame);
    }

    /// <summary>Allow scene changes to stop the old loop during a tick.</summary>
    private void Frame(TimeSpan timestamp)
    {
        _pending = false;
        if (!_running) return;
        Tick?.Invoke(this, EventArgs.Empty);
        Schedule();
    }
}
