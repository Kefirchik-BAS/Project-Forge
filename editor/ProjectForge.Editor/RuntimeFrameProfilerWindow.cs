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
    private readonly ListBox _rows = new() { Name = "ProfilerRows" };
    private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _clear = new() { Name = "ProfilerClear" };
    private static string T(string key) => EditorLocalization.Get(key);
    internal RuntimeFrameProfilerWindow(Action clear)
    {
        Width = 700; Height = 440; MinWidth = 440; MinHeight = 280;
        if (OperatingSystem.IsWindows()) FontFamily = new("Segoe UI");
        _clear.Click += (_, _) => clear();
        var header = new StackPanel { Spacing = 6, Children = { _hint, _status, _latest, _clear } };
        var grid = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 8, Margin = new Thickness(12) };
        grid.Children.Add(header); Grid.SetRow(_rows, 1); grid.Children.Add(_rows);
        Content = grid; ApplyLanguage();
    }

    /// <summary>Localize the visible controls without starting or restarting measurement.</summary>
    internal void ApplyLanguage()
    { Title = T("FrameProfilerTitle"); _hint.Text = T("FrameProfilerHint"); _clear.Content = T("FrameProfilerClear"); }

    internal void SetState(string key) => _status.Text = T(key);

    /// <summary>Display only complete samples, newest first; called at most twice a second during ordinary playback.</summary>
    internal void Refresh(IReadOnlyList<PreviewFrameProfileSample> samples)
    {
        string Format(PreviewFrameProfileSample s) => EditorLocalization.Format("FrameProfilerRow", s.Sequence,
            s.Fps.ToString("0.0", CultureInfo.CurrentCulture), s.FrameMs.ToString("0.0", CultureInfo.CurrentCulture),
            s.WorstMs.ToString("0.0", CultureInfo.CurrentCulture), s.UpdateMs.ToString("0.0", CultureInfo.CurrentCulture),
            s.ViewMs.ToString("0.0", CultureInfo.CurrentCulture));
        _latest.Text = samples.Count == 0 ? T("FrameProfilerEmpty") : Format(samples[0]);
        _rows.ItemsSource = samples.Select(Format).ToArray();
    }
}
