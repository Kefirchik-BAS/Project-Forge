using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using System.Text;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _logicDebugButton = new() { IsVisible = false, Margin = new Thickness(3), Padding = new Thickness(10, 5) };
    private readonly TextBlock _logicDebugText = new()
    {
        Name = "GraphDebugReport", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(10, 5)
    };
    private readonly ScrollViewer _logicDebugPanel = new()
    {
        IsVisible = false, MaxHeight = 235, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    private readonly CheckBox _logicHistoryRecord = new() { Name = "GraphHistoryRecord", Margin = new Thickness(4) };
    private readonly ComboBox _logicHistoryPicker = new() { Name = "GraphHistoryEvent", Width = 285, Margin = new Thickness(4) };
    private readonly Button _logicHistoryClear = new() { Name = "GraphHistoryClear", Margin = new Thickness(4) };
    private sealed record HistoryChoice(LogicHistoryEntry? Entry, string Label, bool IsBreakpoint = false)
    {
        public override string ToString() => Label;
    }
    private readonly ComboBox _logicBreakpointPicker = new() { Name = "GraphBreakpointNode", Width = 330, Margin = new Thickness(4) };
    private readonly TextBlock _logicBreakpointStatus = new() { Name = "GraphBreakpointStatus", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(10, 4) };
    private sealed record BreakpointChoice(Guid? Node, string Label)
    {
        public override string ToString() => Label;
    }
    private string? _breakpointOffLabel;
    private LogicBreakpointHit? _shownBreakpointHit;
    private bool _selectBreakpointHit;
    private bool _refreshingBreakpoint;
    private bool _refreshingHistory;
    private long _shownLogicRevision = -1, _shownHistoryRevision = -1;

    /// <summary>Adds an optional read-only preview debugger, never visible in exported games.</summary>
    private void BuildLogicDebugger(WrapPanel controls, StackPanel footer)
    {
        controls.Children.Add(_logicDebugButton);
        var historyControls = new WrapPanel { Margin = new Thickness(6, 2) };
        historyControls.Children.Add(_logicHistoryRecord);
        historyControls.Children.Add(_logicHistoryPicker);
        historyControls.Children.Add(_logicHistoryClear);
        var content = new StackPanel();
        content.Children.Add(historyControls);
        var breakpointControls = new WrapPanel { Margin = new Thickness(6, 0) };
        breakpointControls.Children.Add(_logicBreakpointPicker);
        breakpointControls.Children.Add(_logicBreakpointStatus);
        content.Children.Add(breakpointControls);
        content.Children.Add(_logicDebugText);
        _logicDebugPanel.Content = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#303B4D")), Child = content
        };
        footer.Children.Add(_logicDebugPanel);
        _logicDebugButton.Click += (_, _) =>
        {
            if (_gameMode) return;
            _logicDebugPanel.IsVisible = !_logicDebugPanel.IsVisible;
            RefreshLogicDebugger(force: true);
        };
        _logicHistoryRecord.IsCheckedChanged += (_, _) =>
        {
            if (_refreshingHistory || _gameMode || !_logicDebugPanel.IsVisible) return;
            _runtimeService.SetLogicHistoryEnabled(_logicHistoryRecord.IsChecked == true);
            RefreshLogicDebugger(force: true);
        };
        _logicHistoryPicker.SelectionChanged += (_, _) =>
        {
            if (!_refreshingHistory && !_gameMode && _logicDebugPanel.IsVisible)
                RefreshLogicDebugger(force: true, rebuildChoices: false);
        };
        _logicHistoryPicker.DropDownClosed += (_, _) => RefreshLogicDebugger();
        _logicBreakpointPicker.SelectionChanged += (_, _) =>
        {
            if (_refreshingBreakpoint || _gameMode || !_logicDebugPanel.IsVisible) return;
            if (_logicBreakpointPicker.SelectedItem is BreakpointChoice choice)
                _runtimeService.SetLogicBreakpoint(choice.Node);
            RefreshLogicDebugger(force: true);
        };
        _logicHistoryClear.Click += (_, _) =>
        {
            if (_gameMode || !_logicDebugPanel.IsVisible) return;
            _runtimeService.ClearLogicHistory();
            RefreshLogicDebugger(force: true);
        };
    }

    /// <summary>Refresh the retained event identities, preserving selection unless its entry expired.</summary>
    private void RefreshLogicHistoryChoices()
    {
        var previous = _logicHistoryPicker.SelectedItem as HistoryChoice;
        var selectedRevision = previous?.Entry?.Revision;
        var entries = _runtimeService.InspectLogicHistory();
        var choices = new List<HistoryChoice> { new(null, EditorLocalization.Get("GraphHistoryLive")) };
        if (_runtimeService.LastLogicBreakpointHit is { } hit)
            choices.Add(new(hit.Event, EditorLocalization.Format("GraphBreakpointHit", hit.Event.Tick, hit.Event.Revision), true));
        choices.AddRange(entries.Reverse().Select(entry => new HistoryChoice(entry, HistoryLabel(entry))));
        _refreshingHistory = true;
        try
        {
            _logicHistoryRecord.Content = EditorLocalization.Format("GraphHistoryRecord", EngineRuntimeService.MaxLogicHistory);
            _logicHistoryRecord.IsChecked = _runtimeService.LogicHistoryEnabled;
            _logicHistoryRecord.IsEnabled = _runtimeService.HasLogicGraph;
            _logicHistoryClear.Content = EditorLocalization.Get("GraphHistoryClear");
            _logicHistoryClear.IsEnabled = entries.Length != 0;
            _logicHistoryPicker.IsEnabled = choices.Count > 1;
            _logicHistoryPicker.ItemsSource = choices;
            _logicHistoryPicker.SelectedItem = (_selectBreakpointHit || previous?.IsBreakpoint == true
                ? choices.FirstOrDefault(choice => choice.IsBreakpoint)
                : choices.FirstOrDefault(choice => !choice.IsBreakpoint && choice.Entry?.Revision == selectedRevision)) ?? choices[0];
            _selectBreakpointHit = false;
            _shownBreakpointHit = _runtimeService.LastLogicBreakpointHit;
            _shownHistoryRevision = _runtimeService.LogicHistoryRevision;
        }
        finally { _refreshingHistory = false; }
    }

    /// <summary>Expose all compiled nodes, not just ones previously seen in a trace.</summary>
    private void RefreshLogicBreakpointChoices()
    {
        var off = EditorLocalization.Get("GraphBreakpointOff");
        if (_breakpointOffLabel != off || _logicBreakpointPicker.ItemsSource is null)
        {
            var choices = new[] { new BreakpointChoice(null, off) }.Concat(
                _runtimeService.InspectLogicNodes().Select(node => new BreakpointChoice(node.Id,
                    GraphEditorWindow.NodeLabel(node.Type) + " · " + node.Id.ToString("D")))).ToArray();
            _refreshingBreakpoint = true;
            try
            {
                _logicBreakpointPicker.ItemsSource = choices;
                _logicBreakpointPicker.SelectedItem = choices.FirstOrDefault(c => c.Node == _runtimeService.LogicBreakpointNode) ?? choices[0];
                _breakpointOffLabel = off;
            }
            finally { _refreshingBreakpoint = false; }
        }
        _logicBreakpointPicker.IsEnabled = _runtimeService.LogicBreakpointAvailable;
        ToolTip.SetTip(_logicBreakpointPicker, (_logicBreakpointPicker.SelectedItem as BreakpointChoice)?.Label);
        _logicBreakpointStatus.Text = _runtimeService.LastLogicBreakpointHit is { } hit
            ? EditorLocalization.Format("GraphBreakpointHit", hit.Event.Tick, hit.Event.Revision)
            : _runtimeService.LogicBreakpointArmed ? EditorLocalization.Get("GraphBreakpointArmed") : "";
    }

    /// <summary>Reveal the hit without resuming or changing simulation state.</summary>
    internal void ShowLogicBreakpointHit()
    {
        if (_gameMode) return;
        _logicDebugPanel.IsVisible = true;
        _selectBreakpointHit = true;
        _logicHistoryPicker.IsDropDownOpen = false;
        RefreshLogicDebugger(force: true);
    }

    /// <summary>Use the captured dispatch tick and revision, with faults distinct from successful events.</summary>
    private static string HistoryLabel(LogicHistoryEntry entry) => EditorLocalization.Format("GraphHistoryEntry",
        entry.Revision, entry.Tick, entry.Snapshot.Error is not null ? EditorLocalization.Get("GraphHistoryFault")
            : EditorLocalization.Get(entry.Snapshot.EventType));

    /// <summary>Updates only on a changed event/history or explicit selection, never modifying the running graph.</summary>
    private void RefreshLogicDebugger(bool force = false, bool rebuildChoices = true)
    {
        _logicDebugButton.IsVisible = !_gameMode && (_runtimeService.HasLogicGraph || _runtimeService.SessionState.Count != 0);
        if (!_logicDebugButton.IsVisible) { _logicDebugPanel.IsVisible = false; return; }
        _logicDebugButton.Content = EditorLocalization.Get(_logicDebugPanel.IsVisible ? "GraphDebugHide" : "GraphDebugShow");
        if (!_logicDebugPanel.IsVisible) return;
        bool historyChanged = _shownHistoryRevision != _runtimeService.LogicHistoryRevision ||
            !ReferenceEquals(_shownBreakpointHit, _runtimeService.LastLogicBreakpointHit);
        if (!force && _shownLogicRevision == _runtimeService.LogicRevision && !historyChanged) return;
        // Don't replace a list under the pointer while a live timer is recording.
        if (rebuildChoices && (force || historyChanged) && !_logicHistoryPicker.IsDropDownOpen)
            RefreshLogicHistoryChoices();
        _shownLogicRevision = _runtimeService.LogicRevision;
        RefreshLogicBreakpointChoices();
        var choice = _logicHistoryPicker.SelectedItem as HistoryChoice;
        var selected = choice?.Entry;
        var snapshot = selected?.Snapshot ?? _runtimeService.InspectLogic();
        var session = selected?.Session ?? _runtimeService.SessionState.Inspect();
        var text = new StringBuilder();
        if (selected is not null)
        {
            text.AppendLine(choice!.Label);
            if (choice.IsBreakpoint && _runtimeService.LastLogicBreakpointHit is { } hit)
                text.AppendLine(hit.Node.ToString("D"));
        }
        if (snapshot is not null)
        {
            text.Append(EditorLocalization.Get(snapshot.Error is null ? "GraphDebugLastEvent" : "GraphHistoryFault")).Append(": ")
                .AppendLine(string.IsNullOrEmpty(snapshot.EventType) ? "—" : EditorLocalization.Get(snapshot.EventType));
            if (snapshot.EntityId is Guid entity) text.AppendLine(entity.ToString("D"));
            if (snapshot.OtherEntityId is Guid other) text.AppendLine(other.ToString("D"));
            if (snapshot.ClipId is Guid clip) text.Append(EditorLocalization.Get("GraphAnimationClip")).Append(": ").AppendLine(clip.ToString("D"));
            if (snapshot.MarkerId is Guid marker) text.Append(EditorLocalization.Get("GraphAnimationMarker")).Append(": ").AppendLine(marker.ToString("D"));
            if (snapshot.Key is not null) text.AppendLine(GraphEditorWindow.KeyLabel(snapshot.Key));
            if (snapshot.Error is not null) text.AppendLine(snapshot.Error);
            if (!string.IsNullOrEmpty(snapshot.Message)) text.AppendLine(snapshot.Message);
            text.Append(EditorLocalization.Get("GraphVariables")).AppendLine(":");
            foreach (var variable in snapshot.Variables)
                text.Append(variable.Name).Append(" = ").AppendLine(variable.Value.ToString(System.Globalization.CultureInfo.CurrentCulture));
        }
        text.Append(EditorLocalization.Get("GraphSessionVariables")).Append(" (").Append(session.Length).AppendLine("):");
        foreach (var pair in session)
            text.Append(pair.Key).Append(" = ").AppendLine(pair.Value.ToString(System.Globalization.CultureInfo.CurrentCulture));
        if (snapshot is not null)
        {
            text.Append(EditorLocalization.Get("GraphDebugTrace")).Append(" (").Append(snapshot.Trace.Length).AppendLine("):");
            foreach (var node in snapshot.Trace)
                text.Append(GraphEditorWindow.NodeLabel(node.Type)).Append(" · ").AppendLine(node.Id.ToString("D"));
        }
        _logicDebugText.Text = text.ToString();
    }
}
