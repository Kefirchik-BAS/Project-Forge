using Avalonia;
using Avalonia.Controls;
using ProjectForge.ManagedRuntime;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _triggerTimelineButton = new() { Name = "TriggerTimeline", IsVisible = false, Margin = new Thickness(3), Padding = new Thickness(10, 5) };
    private RuntimeTriggerTimelineWindow? _triggerTimeline;
    private IReadOnlyDictionary<Guid, string>? _triggerNames;

    /// <summary>Enable event inspection only for an authored editor-preview world.</summary>
    private void EnableTriggerTimeline(ForgeSceneManifest scene)
    {
        _triggerNames = scene.Entities.ToDictionary(e => e.Id, e => e.Name);
        _triggerTimelineButton.IsVisible = true;
    }

    /// <summary>Recording exists only while the independently owned window is open.</summary>
    private void OpenTriggerTimeline()
    {
        if (_gameMode || !_triggerTimelineButton.IsVisible || _triggerNames is null) return;
        if (_triggerTimeline is { } existing) { existing.Activate(); return; }
        // The F10 observer owns the diagnostic drain. Flush any already-pending errors before
        // opening the timeline so past callbacks are not presented as newly observed events.
        RefreshScriptDebugger(force: true);
        var window = new RuntimeTriggerTimelineWindow(_triggerNames);
        _triggerTimeline = window;
        _runtimeService.SetGraphTimelineEnabled(true);
        window.Closed += (_, _) =>
        {
            if (!ReferenceEquals(_triggerTimeline, window)) return;
            _runtimeService.SetGraphTimelineEnabled(false);
            _triggerTimeline = null;
        };
        window.Show(this);
    }

    /// <summary>Observe the editor's existing event drain, without consuming or changing gameplay events.</summary>
    internal void RecordTriggerTimeline(PreviewTriggerEvent[] events, int dropped, long endTick, uint steps)
    {
        if (_gameMode || _triggerTimeline is not { } window) return;
        var (graphs, graphDropped) = _runtimeService.DrainGraphTimeline();
        if (events.Length != 0 || dropped != 0 || graphs.Length != 0 || graphDropped != 0)
            window.Record(events, dropped, endTick, steps, graphs, graphDropped, refreshImmediately: _paused || _runtimeService.GameEnded);
    }

    /// <summary>Share the existing F10 diagnostic observation, not a second drain or a reconstructed error history.</summary>
    private void RecordScriptTimeline(BehaviourDiagnostic[] diagnostics)
    {
        if (!_gameMode && _triggerTimeline is { } window && diagnostics.Length != 0)
            window.RecordScripts(diagnostics, _runtimeService.CompletedFixedTicks,
                refreshImmediately: _paused || _runtimeService.GameEnded);
    }

    /// <summary>Discard recorded events when the preview World closes.</summary>
    private void CloseTriggerTimeline() { _triggerTimeline?.Close(); _runtimeService.SetGraphTimelineEnabled(false); _triggerTimeline = null; _triggerNames = null; }
}
