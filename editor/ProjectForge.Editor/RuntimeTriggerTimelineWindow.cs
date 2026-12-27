using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Bounded read-only history of the editor's observed 2D trigger transitions.</summary>
internal sealed class RuntimeTriggerTimelineWindow : Window
{
    internal const int Capacity = 128;
    private sealed record Entry(long Sequence, long FirstTick, long LastTick, Guid Id, string Name, bool Entered);
    private readonly Queue<Entry> _entries = new();
    private readonly IReadOnlyDictionary<Guid, string> _names;
    private long _sequence, _evicted, _dropped;
    private readonly TextBox _search = new() { Name = "TriggerTimelineSearch", MaxLength = 128 };
    private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { Name = "TriggerTimelineCount", TextWrapping = TextWrapping.Wrap };
    private readonly ListBox _rows = new() { Name = "TriggerTimelineRows" };
    private readonly TextBlock _details = new() { Name = "TriggerTimelineDetail", TextWrapping = TextWrapping.Wrap };
    private readonly Button _clear = new() { Name = "TriggerTimelineClear" };
    private sealed record Choice(Entry Event, string Label) { public override string ToString() => Label; }

    internal RuntimeTriggerTimelineWindow(IReadOnlyDictionary<Guid, string> names)
    {
        _names = names;
        Width = 780; Height = 470; MinWidth = 480; MinHeight = 300;
        if (OperatingSystem.IsWindows()) FontFamily = new("Segoe UI");
        _search.TextChanged += (_, _) => Refresh();
        _clear.Click += (_, _) => { _entries.Clear(); _evicted = _dropped = 0; Refresh(); };
        _rows.SelectionChanged += (_, _) => _details.Text = _rows.SelectedItem is Choice choice ? choice.Label : "";
        var top = new StackPanel { Spacing = 6, Children = { _hint, _search, _status, _clear, _details } };
        var grid = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 8, Margin = new Thickness(12) };
        grid.Children.Add(top); Grid.SetRow(_rows, 1); grid.Children.Add(_rows);
        Content = grid; ApplyLanguage();
    }

    /// <summary>Retain the latest transitions in original order; separate drain loss from local eviction.</summary>
    internal void Record(PreviewTriggerEvent[] events, int dropped, long endTick, uint steps)
    {
        long firstTick = steps == 0 ? endTick : Math.Max(0, endTick - steps + 1);
        _dropped += Math.Max(0, dropped);
        foreach (var e in events)
        {
            if (_entries.Count == Capacity) { _entries.Dequeue(); _evicted++; }
            string name = _names.GetValueOrDefault(e.Other, e.Other.ToString("D"));
            _entries.Enqueue(new(++_sequence, firstTick, endTick, e.Other, new(name.Take(160).Select(ch => char.IsControl(ch) ? ' ' : ch).ToArray()), e.Entered));
        }
        Refresh();
    }

    /// <summary>Rebuild localized filtered rows, preserving selected event identity while retained.</summary>
    internal void ApplyLanguage()
    {
        Title = EditorLocalization.Get("TriggerTimelineTitle");
        _hint.Text = EditorLocalization.Get("TriggerTimelineHint");
        _search.PlaceholderText = EditorLocalization.Get("TriggerTimelineSearch");
        _clear.Content = EditorLocalization.Get("TriggerTimelineClear");
        Refresh();
    }

    private void Refresh()
    {
        long? selected = (_rows.SelectedItem as Choice)?.Event.Sequence;
        string search = (_search.Text ?? "").Trim();
        var choices = _entries.Reverse().Select(e => new Choice(e, EditorLocalization.Format("TriggerTimelineRow",
            e.Sequence, e.FirstTick, e.LastTick, EditorLocalization.Format(e.Entered ? "TriggerEnter" : "TriggerExit", e.Name), e.Id)))
            .Where(choice => choice.Label.Contains(search, StringComparison.OrdinalIgnoreCase)).ToArray();
        _rows.ItemsSource = choices;
        _rows.SelectedItem = choices.FirstOrDefault(c => c.Event.Sequence == selected);
        _details.Text = (_rows.SelectedItem as Choice)?.Label ?? "";
        _status.Text = EditorLocalization.Format("TriggerTimelineCount", choices.Length, _entries.Count, _evicted, _dropped);
    }
}
