using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Threading;
using ProjectForge.ManagedRuntime;

namespace ProjectForge.Editor;

/// <summary>Bounded read-only history of observed trigger transitions, completed graph dispatches and C# callback faults.</summary>
internal sealed class RuntimeTriggerTimelineWindow : Window
{
    internal const int Capacity = 128;
    private sealed record Entry(long Sequence, long FirstTick, long LastTick, Guid Id, string Name, bool Entered, PreviewGraphTimelineEvent? Graph = null, ScriptEvent? Script = null);
    private sealed record ScriptEvent(Guid Binding, Guid Correlation, string Assembly, string Type, string Callback, string Message);
    private readonly Queue<Entry> _entries = new();
    private readonly IReadOnlyDictionary<Guid, string> _names;
    private long _sequence, _evicted, _dropped;
    private bool _dirty;
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly ComboBox _kind = new() { Name = "TriggerTimelineKind", MinWidth = 160 };
    private readonly TextBox _search = new() { Name = "TriggerTimelineSearch", MaxLength = 128 };
    private readonly TextBlock _hint = new() { TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _status = new() { Name = "TriggerTimelineCount", TextWrapping = TextWrapping.Wrap };
    private readonly ListBox _rows = new() { Name = "TriggerTimelineRows" };
    private readonly TextBlock _details = new() { Name = "TriggerTimelineDetail", TextWrapping = TextWrapping.Wrap };
    private readonly Button _clear = new() { Name = "TriggerTimelineClear" };
    private sealed record Choice(Entry Event, string Label, string Detail) { public override string ToString() => Label; }

    internal RuntimeTriggerTimelineWindow(IReadOnlyDictionary<Guid, string> names)
    {
        _names = names;
        Width = 780; Height = 470; MinWidth = 480; MinHeight = 300;
        if (OperatingSystem.IsWindows()) FontFamily = new("Segoe UI");
        _search.TextChanged += (_, _) => Refresh();
        _kind.SelectionChanged += (_, _) => Refresh();
        _clear.Click += (_, _) => { _entries.Clear(); _evicted = _dropped = 0; Refresh(); };
        _rows.SelectionChanged += (_, _) => _details.Text = _rows.SelectedItem is Choice choice ? choice.Detail : "";
        var filters = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 6 };
        filters.Children.Add(_kind); Grid.SetColumn(_search, 1); filters.Children.Add(_search);
        var top = new StackPanel { Spacing = 6, Children = { _hint, filters, _status, _clear, _details } };
        var grid = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 8, Margin = new Thickness(12) };
        grid.Children.Add(top); Grid.SetRow(_rows, 1); grid.Children.Add(_rows);
        Content = grid; ApplyLanguage();
        _refreshTimer.Tick += (_, _) => { if (_dirty) Refresh(); };
        Opened += (_, _) => _refreshTimer.Start();
        Closed += (_, _) => _refreshTimer.Stop();
    }

    /// <summary>Retain the latest transitions in original order; separate drain loss from local eviction.</summary>
    internal void Record(PreviewTriggerEvent[] events, int dropped, long endTick, uint steps, PreviewGraphTimelineEvent[]? graphs = null, int graphDropped = 0, bool refreshImmediately = true)
    {
        long firstTick = steps == 0 ? endTick : Math.Max(0, endTick - steps + 1);
        _dropped += (long)Math.Max(0, dropped) + Math.Max(0, graphDropped);
        foreach (var e in events)
        {
            string name = _names.GetValueOrDefault(e.Other, e.Other.ToString("D"));
            Append(new(++_sequence, firstTick, endTick, e.Other, Safe(name), e.Entered));
        }
        // Streams have independent timing granularity. Preserve source order within each batch,
        // never imply an exact cross-stream ordering from overlapping tick spans.
        foreach (var graph in graphs ?? [])
            Append(new(++_sequence, graph.CompletedTick, graph.CompletedTick, graph.Entity ?? Guid.Empty, "", false, graph));
        // Timers can dispatch each tick; avoid rebuilding all 128 rows on every real-time frame.
        if (refreshImmediately) Refresh(); else _dirty = true;
    }

    /// <summary>Observe only the diagnostics received by F10. The full stack remains in that debugger.</summary>
    internal void RecordScripts(BehaviourDiagnostic[] diagnostics, long completedTick, bool refreshImmediately = true)
    {
        foreach (var diagnostic in diagnostics)
        {
            var script = new ScriptEvent(diagnostic.BindingId, diagnostic.CorrelationId, Safe(diagnostic.Assembly),
                Safe(diagnostic.Type), Safe(diagnostic.Callback), Safe(diagnostic.Message, 400));
            string name = Safe(_names.GetValueOrDefault(diagnostic.Entity.Value, diagnostic.Entity.Value.ToString("D")));
            Append(new(++_sequence, completedTick, completedTick, diagnostic.Entity.Value, name, false, Script: script));
        }
        if (refreshImmediately) Refresh(); else _dirty = true;
    }

    private void Append(Entry item)
    {
        if (_entries.Count == Capacity) { _entries.Dequeue(); _evicted++; }
        _entries.Enqueue(item);
    }

    private static string Safe(string label, int limit = 160) => new(label.Take(limit).Select(ch => char.IsControl(ch) ||
        char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format ? ' ' : ch).ToArray());

    /// <summary>Rebuild localized filtered rows, preserving selected event identity while retained.</summary>
    internal void ApplyLanguage()
    {
        Title = EditorLocalization.Get("TriggerTimelineTitle");
        _hint.Text = EditorLocalization.Get("TriggerTimelineHint");
        _search.PlaceholderText = EditorLocalization.Get("TriggerTimelineSearch");
        _clear.Content = EditorLocalization.Get("TriggerTimelineClear");
        int kind = Math.Max(0, _kind.SelectedIndex);
        _kind.ItemsSource = new[] { EditorLocalization.Get("TriggerTimelineAll"), EditorLocalization.Get("TriggerTimelineTriggers"), EditorLocalization.Get("TriggerTimelineGraphs"), EditorLocalization.Get("TriggerTimelineScripts") };
        _kind.SelectedIndex = kind;
        Refresh();
    }

    private void Refresh()
    {
        _dirty = false;
        long? selected = (_rows.SelectedItem as Choice)?.Event.Sequence;
        string search = (_search.Text ?? "").Trim();
        var choices = _entries.Reverse().Where(e => _kind.SelectedIndex switch
            { 1 => e.Graph is null && e.Script is null, 2 => e.Graph is not null, 3 => e.Script is not null, _ => true }).Select(CreateChoice)
            .Where(choice => choice.Detail.Contains(search, StringComparison.OrdinalIgnoreCase)).ToArray();
        _rows.ItemsSource = choices;
        _rows.SelectedItem = choices.FirstOrDefault(c => c.Event.Sequence == selected);
        _details.Text = (_rows.SelectedItem as Choice)?.Detail ?? "";
        _status.Text = EditorLocalization.Format("TriggerTimelineCount", choices.Length, _entries.Count, _evicted, _dropped);
    }
    /// <summary>Render the recorded identifiers, not the current live graph state.</summary>
    private Choice CreateChoice(Entry e)
    {
        if (e.Script is { } script)
        {
            string scriptRow = EditorLocalization.Format("TriggerTimelineScriptRow", e.Sequence, e.LastTick, script.Type, script.Callback);
            string details = string.Join(Environment.NewLine, scriptRow, $"{e.Name} · {e.Id:D}",
                EditorLocalization.Format("TriggerTimelineScriptBinding", script.Binding),
                EditorLocalization.Format("TriggerTimelineScriptAssembly", script.Assembly),
                script.Message, EditorLocalization.Format("TriggerTimelineScriptCorrelation", script.Correlation));
            return new(e, scriptRow, details);
        }
        if (e.Graph is not { } graph)
        {
            string label = EditorLocalization.Format("TriggerTimelineRow",
                e.Sequence, e.FirstTick, e.LastTick, EditorLocalization.Format(e.Entered ? "TriggerEnter" : "TriggerExit", e.Name), e.Id);
            return new(e, label, label);
        }
        string name = graph.FaultCode is null ? EditorLocalization.Get(graph.EventType) : EditorLocalization.Get("GraphHistoryFault");
        string row = EditorLocalization.Format("TriggerTimelineGraphRow", e.Sequence, graph.CompletedTick, name, graph.Revision);
        var detail = new System.Text.StringBuilder(row);
        if (graph.Entity is Guid entity) detail.AppendLine().Append(Safe(_names.GetValueOrDefault(entity, entity.ToString("D")))).Append(" · ").Append(entity.ToString("D"));
        if (graph.Other is Guid other) detail.AppendLine().Append(Safe(_names.GetValueOrDefault(other, other.ToString("D")))).Append(" · ").Append(other.ToString("D"));
        if (graph.Key is not null) detail.AppendLine().Append(graph.EventType=="GraphSessionIntChanged"?graph.Key:GraphEditorWindow.KeyLabel(graph.Key));
        if (graph.Clip is Guid clip) detail.AppendLine().Append(EditorLocalization.Get("GraphAnimationClip")).Append(": ").Append(clip.ToString("D"));
        if (graph.Marker is Guid marker) detail.AppendLine().Append(EditorLocalization.Get("GraphAnimationMarker")).Append(": ").Append(marker.ToString("D"));
        if (graph.FaultCode is not null) detail.AppendLine().Append(Safe(graph.FaultCode));
        else detail.AppendLine().Append(EditorLocalization.Format("TriggerTimelineGraphCount", graph.NodeCount));
        if (graph.Node is Guid node) detail.AppendLine().Append(EditorLocalization.Get(graph.FaultCode is null ? "TriggerTimelineLastNode" : "TriggerTimelineFaultNode")).Append(": ").Append(node.ToString("D"));
        return new(e, row, detail.ToString());
    }

}
