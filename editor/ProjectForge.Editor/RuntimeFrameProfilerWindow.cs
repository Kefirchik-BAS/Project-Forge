using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Read-only independent F5 CPU frame profiler, without HUD bindings, files, timers or native GPU claims.</summary>
internal sealed class RuntimeFrameProfilerWindow : Window
{
    private readonly TextBlock _status = new() { Name = "ProfilerStatus", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _latest = new() { Name = "ProfilerLatest", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold };
    private readonly TextBlock _detail = new() { Name = "ProfilerDetail", TextWrapping = TextWrapping.Wrap };
    private IReadOnlyList<PreviewFrameProfileSample> _samples = Array.Empty<PreviewFrameProfileSample>();
    private long? _pinnedSequence;
    private bool _refreshing;
    private readonly ListBox _rows = new() { Name = "ProfilerRows" };
    private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _clear = new() { Name = "ProfilerClear" };
    private readonly Button _latestButton;
    private static string T(string key) => EditorLocalization.Get(key);
    internal RuntimeFrameProfilerWindow(Action clear)
    {
        Width = 760; Height = 500; MinWidth = 480; MinHeight = 340;
        if (OperatingSystem.IsWindows()) FontFamily = new("Segoe UI");
        _clear.Click += (_, _) => clear();
        _rows.SelectionChanged += (_, _) =>
        {
            if (_refreshing) return;
            _pinnedSequence = _rows.SelectedIndex >= 0 && _rows.SelectedIndex < _samples.Count
                ? _samples[_rows.SelectedIndex].Sequence : null;
            RefreshDetail();
        };
        var latestButton = new Button { Name = "ProfilerFollowLatest", Content = T("FrameProfilerFollowLatest") };
        latestButton.Click += (_, _) => { _pinnedSequence = null; _rows.SelectedIndex = -1; RefreshDetail(); };
        _latestButton = latestButton;
        var actions = new WrapPanel { Children = { _clear, latestButton } };
        var header = new StackPanel { Spacing = 6, Children = { _hint, _status, _latest, _detail, actions } };
        var grid = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 8, Margin = new Thickness(12) };
        grid.Children.Add(header); Grid.SetRow(_rows, 1); grid.Children.Add(_rows);
        Content = grid; ApplyLanguage();
    }

    /// <summary>Localize the visible controls without starting or restarting measurement.</summary>
    internal void ApplyLanguage()
    { Title = T("FrameProfilerTitle"); _hint.Text = T("FrameProfilerHint"); _clear.Content = T("FrameProfilerClear"); _latestButton.Content = T("FrameProfilerFollowLatest"); RefreshDetail(); }

    internal void SetState(string key) => _status.Text = T(key);

    /// <summary>Display only complete samples, newest first; called at most twice a second during ordinary playback.</summary>
    internal void Refresh(IReadOnlyList<PreviewFrameProfileSample> samples)
    {
        string Format(PreviewFrameProfileSample s) => EditorLocalization.Format("FrameProfilerRow", s.Sequence,
            s.Fps.ToString("0.0", CultureInfo.CurrentCulture), s.FrameMs.ToString("0.0", CultureInfo.CurrentCulture),
            s.WorstMs.ToString("0.0", CultureInfo.CurrentCulture), s.UpdateMs.ToString("0.0", CultureInfo.CurrentCulture),
            s.ViewMs.ToString("0.0", CultureInfo.CurrentCulture));
        _latest.Text = samples.Count == 0 ? T("FrameProfilerEmpty") : Format(samples[0]);
        _samples = samples;
        _refreshing = true;
        try
        {
            _rows.ItemsSource = samples.Select(Format).ToArray();
            int index = -1;
            if (_pinnedSequence is long sequence)
                for (int i = 0; i < samples.Count; i++)
                    if (samples[i].Sequence == sequence) { index = i; break; }
            if (index < 0) _pinnedSequence = null;
            _rows.SelectedIndex = index;
        }
        finally { _refreshing = false; }
        RefreshDetail();
    }

    /// <summary>Inspect a selected historical interval by sequence; otherwise follow the newest completed sample.</summary>
    private void RefreshDetail()
    {
        if (_samples.Count == 0) { _detail.Text = T("FrameProfilerStagesEmpty"); return; }
        var sample = _pinnedSequence is long sequence
            ? _samples.FirstOrDefault(s => s.Sequence == sequence) : _samples[0];
        if (sample.Sequence == 0 || sample.Stages is not {} stages)
        {
            _detail.Text = EditorLocalization.Format("FrameProfilerStagesUnavailable", sample.Sequence);
            return;
        }
        string N(double value) => value.ToString("0.00", CultureInfo.CurrentCulture);
        _detail.Text = EditorLocalization.Format("FrameProfilerStages", sample.Sequence, sample.StageFrames, sample.Frames,
            N(stages.SetupMs), N(stages.SceneMs), N(stages.EffectsMs), N(stages.LightingPhysicsMs), N(stages.VisualCommitMs));
    }
}
