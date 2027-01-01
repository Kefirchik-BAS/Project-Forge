using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using System.Text;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _logicDebugButton = new() { IsVisible = false, Margin = new Thickness(3), Padding = new Thickness(10, 5) };
    private readonly TextBlock _logicDebugText = new()
    {
        Name = "GraphDebugReport", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(10, 5)
    };
    private readonly Grid _logicDebugPanel = new()
    {
        Name = "GraphDebuggerPane", IsVisible = false, MaxHeight = 258,
        RowDefinitions = new RowDefinitions("Auto,Auto,*"), Background = new SolidColorBrush(Color.Parse("#303B4D"))
    };
    private readonly ScrollViewer _logicDebugScroll = new()
    {
        Name = "GraphDebuggerScroll", VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    private readonly CheckBox _logicFunctionTraceRecord = new() { Name = "GraphFunctionTraceRecord", Margin = new Thickness(4) };
    private readonly CheckBox _logicHistoryRecord = new() { Name = "GraphHistoryRecord", Margin = new Thickness(4) };
    private readonly ComboBox _logicHistoryPicker = new() { Name = "GraphHistoryEvent", Width = 244, Margin = new Thickness(4) };
    private readonly Button _historyOlder = new() { Name="StudioOlderEvent", Content="‹", Margin=new Thickness(2,4) };
    private readonly Button _historyNewer = new() { Name="StudioNewerEvent", Content="›", Margin=new Thickness(2,4) };
    private readonly Button _logicHistoryPin = new() { Name = "GraphHistoryPin", Margin = new Thickness(4) };
    // Retain at most one existing immutable dispatch beyond the bounded rolling history.
    private LogicHistoryEntry? _pinnedLogicHistory;
    private readonly Button _logicHistoryClear = new() { Name = "GraphHistoryClear", Margin = new Thickness(4) };
    private sealed record HistoryChoice(LogicHistoryEntry? Entry, string Label, bool IsBreakpoint = false)
    {
        public override string ToString() => Label;
    }
    private readonly WrapPanel _logicBreakpointControls = new() { Margin = new Thickness(6, 0) };
    private readonly Button _logicBreakpointToggle = new() { Name = "GraphBreakpointToggle", Margin = new Thickness(4) };
    private readonly Button _logicBreakpointClear = new() { Name = "GraphBreakpointClear", Margin = new Thickness(4) };
    private readonly TextBox _logicBreakpointFilter = new() { Name = "GraphBreakpointSearch", Width = 185, MaxLength = 128, Margin = new Thickness(4) };
    private readonly ComboBox _logicBreakpointPicker = new() { Name = "GraphBreakpointNode", Width = 330, Margin = new Thickness(4) };
    private readonly TextBlock _logicBreakpointStatus = new() { Name = "GraphBreakpointStatus", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(10, 4) };
    private readonly Button _logicBreakpointSourceOpen = new() { Name = "GraphBreakpointSourceOpen", IsVisible = false, Margin = new Thickness(4) };
    private readonly TextBlock _logicBreakpointSourceStatus = new() { Name = "GraphBreakpointSourceStatus", IsVisible = false, Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 4) };
    private sealed record BreakpointChoice(Guid? Node, string Label)
    {
        public override string ToString() => Label;
    }
    private string? _breakpointChooseLabel;
    private string? _breakpointFilterText;
    private long _shownBreakpointRevision = -1;
    private ProjectForge.VisualLogic.GraphTraceNode[]? _breakpointCatalog;
    private LogicBreakpointHit? _shownBreakpointHit;
    private bool _selectBreakpointHit;
    private bool _refreshingBreakpoint;
    private bool _refreshingHistory;
    private long _shownLogicRevision = -1, _shownHistoryRevision = -1;

    /// <summary>Adds an optional read-only preview debugger, never visible in exported games.</summary>
    private void BuildLogicDebugger(WrapPanel controls, StackPanel footer)
    {
        controls.Children.Add(_logicDebugButton);
        BuildLogicDebuggerNavigation();
        var historyControls = new WrapPanel { Name = "GraphDebuggerHistoryToolbar", Margin = new Thickness(6, 0) };
        historyControls.Children.Add(_logicHistoryRecord);
        historyControls.Children.Add(_historyOlder);
        historyControls.Children.Add(_logicHistoryPicker);
        historyControls.Children.Add(_historyNewer);
        ToolTip.SetTip(_historyOlder, EditorLocalization.Get("StudioOlderEvent"));
        ToolTip.SetTip(_historyNewer, EditorLocalization.Get("StudioNewerEvent"));
        Avalonia.Automation.AutomationProperties.SetName(_historyOlder,EditorLocalization.Get("StudioOlderEvent"));
        Avalonia.Automation.AutomationProperties.SetName(_historyNewer,EditorLocalization.Get("StudioNewerEvent"));
        _historyOlder.Click+=(_,_)=>BrowseRecordedEvent(false);
        _historyNewer.Click+=(_,_)=>BrowseRecordedEvent(true);
        historyControls.Children.Add(_logicHistoryClear);
        historyControls.Children.Add(_logicHistoryPin);
        Grid.SetRow(historyControls, 1);
        _logicDebugPanel.Children.Add(historyControls);
        historyControls.GotFocus += (_, _) => _runtimeService.SetPreviewFocus(false);
        historyControls.LostFocus += (_, _) => _runtimeService.SetPreviewFocus(IsActive);
        var content = new StackPanel();
        var values = AddLogicDebuggerSection(content, LogicDebuggerSection.Values);
        values.Children.Add(_logicNodeValueRecord);
        BuildLogicNodeValues(values);
        values.Children.Add(_logicNodeValueHelp);
        _logicBreakpointControls.Children.Add(_logicBreakpointFilter);
        _logicBreakpointControls.Children.Add(_logicBreakpointPicker);
        _logicBreakpointControls.Children.Add(_logicBreakpointToggle);
        _logicBreakpointControls.Children.Add(_logicBreakpointClear);
        _logicBreakpointControls.Children.Add(_logicBreakpointSourceOpen);
        _logicBreakpointControls.Children.Add(_logicBreakpointStatus);
        _logicBreakpointControls.Children.Add(_logicBreakpointSourceStatus);
        BindLogicSourceAction(_logicBreakpointSourceOpen, _logicBreakpointSourceStatus, SelectedBreakpointSource);
        AddLogicDebuggerSection(content, LogicDebuggerSection.Breakpoints).Children.Add(_logicBreakpointControls);
        BuildSessionDebugger(AddLogicDebuggerSection(content, LogicDebuggerSection.Session));
        BuildCSharpExchangeDebugger(AddLogicDebuggerSection(content, LogicDebuggerSection.Exchange));
        var events = AddLogicDebuggerSection(content, LogicDebuggerSection.Events);
        events.Children.Add(_logicFunctionTraceRecord);
        BuildLogicSourceNavigation(events);
        BuildLiveSteps(events);
        events.Children.Add(_logicDebugText);
        _logicFunctionTraceRecord.GotFocus += (_, _) => _runtimeService.SetPreviewFocus(false);
        _logicFunctionTraceRecord.LostFocus += (_, _) => _runtimeService.SetPreviewFocus(IsActive);
        Grid.SetRow(_logicDebugScroll, 2);
        _logicDebugScroll.Content = content;
        _logicDebugPanel.Children.Add(_logicDebugScroll);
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
            if (_logicHistoryRecord.IsChecked != true) _pinnedLogicHistory = null;
            _runtimeService.SetLogicHistoryEnabled(_logicHistoryRecord.IsChecked == true);
            RefreshLogicDebugger(force: true);
        };
        _logicFunctionTraceRecord.IsCheckedChanged += (_, _) =>
        {
            if (_refreshingHistory || _gameMode || !_logicDebugPanel.IsVisible) return;
            _runtimeService.SetLogicFunctionTraceEnabled(_logicFunctionTraceRecord.IsChecked == true);
            RefreshLogicDebugger(force: true);
        };
        _logicHistoryPicker.SelectionChanged += (_, _) =>
        {
            if (!_refreshingHistory && !_gameMode && _logicDebugPanel.IsVisible)
                RefreshLogicDebugger(force: true, rebuildChoices: false);
        };
        _logicHistoryPicker.DropDownClosed += (_, _) => RefreshLogicDebugger();
        _logicBreakpointControls.GotFocus += (_, _) => _runtimeService.SetPreviewFocus(false);
        _logicBreakpointControls.LostFocus += (_, _) => _runtimeService.SetPreviewFocus(IsActive);
        _logicBreakpointFilter.TextChanged += (_, _) =>
        {
            if (!_gameMode && _logicDebugPanel.IsVisible) RefreshLogicBreakpointChoices();
        };
        _logicBreakpointPicker.SelectionChanged += (_, _) =>
        {
            if (_refreshingBreakpoint || _gameMode || !_logicDebugPanel.IsVisible) return;
            RefreshLogicBreakpointChoices();
        };
        _logicBreakpointToggle.Click += (_, _) =>
        {
            if (_gameMode || !_logicDebugPanel.IsVisible ||
                _logicBreakpointPicker.SelectedItem is not BreakpointChoice { Node: Guid node }) return;
            _runtimeService.SetLogicBreakpointEnabled(node, !_runtimeService.IsLogicBreakpointEnabled(node));
            RefreshLogicDebugger(force: true);
        };
        _logicBreakpointClear.Click += (_, _) =>
        {
            if (_gameMode || !_logicDebugPanel.IsVisible) return;
            _runtimeService.ClearLogicBreakpoints();
            RefreshLogicDebugger(force: true);
        };
        _logicHistoryPin.Click += (_, _) =>
        {
            if (_gameMode || !_logicDebugPanel.IsVisible || !_runtimeService.LogicHistoryEnabled ||
                _logicHistoryPicker.SelectedItem is not HistoryChoice { IsBreakpoint: false, Entry: { } entry }) return;
            if (ReferenceEquals(_pinnedLogicHistory, entry)) _pinnedLogicHistory = null;
            else if (_runtimeService.InspectLogicHistory().Any(item => ReferenceEquals(item, entry)))
                _pinnedLogicHistory = entry;
            RefreshLogicDebugger(force: true);
        };
        _logicHistoryClear.Click += (_, _) =>
        {
            if (_gameMode || !_logicDebugPanel.IsVisible) return;
            _pinnedLogicHistory = null;
            _runtimeService.ClearLogicHistory();
            RefreshLogicDebugger(force: true);
        };
    }

    /// <summary>Refresh the retained event identities, preserving selection unless its entry expired.</summary>
    private void RefreshLogicHistoryChoices()
    {
        var previous = _logicHistoryPicker.SelectedItem as HistoryChoice;
        var previousEntry = previous?.Entry;
        if (!_runtimeService.LogicHistoryEnabled) _pinnedLogicHistory = null;
        var entries = _runtimeService.InspectLogicHistory();
        var choices = new List<HistoryChoice> { new(null, EditorLocalization.Get("GraphHistoryLive")) };
        if (_runtimeService.LastLogicBreakpointHit is { } hit)
            choices.Add(new(hit.Event, EditorLocalization.Format("GraphBreakpointHit", hit.Event.Tick, hit.Event.Revision), true));
        if (_pinnedLogicHistory is { } pinned)
            choices.Add(new(pinned, EditorLocalization.Format("GraphHistoryPinned", HistoryLabel(pinned))));
        choices.AddRange(entries.Reverse().Where(entry => !ReferenceEquals(entry, _pinnedLogicHistory))
            .Select(entry => new HistoryChoice(entry, HistoryLabel(entry))));
        _refreshingHistory = true;
        try
        {
            _logicHistoryRecord.Content = EditorLocalization.Format("GraphHistoryRecord", EngineRuntimeService.MaxLogicHistory);
            _logicHistoryRecord.IsChecked = _runtimeService.LogicHistoryEnabled;
            _logicHistoryRecord.IsEnabled = _runtimeService.HasLogicGraph;
            _logicFunctionTraceRecord.Content = EditorLocalization.Get("GraphFunctionTraceRecord");
            _logicFunctionTraceRecord.IsChecked = _runtimeService.LogicFunctionTraceEnabled;
            _logicFunctionTraceRecord.IsEnabled = _runtimeService.HasLogicGraph;
            _logicNodeValueRecord.Content = EditorLocalization.Get("GraphNodeValueRecord");
            _logicNodeValueRecord.IsChecked = _runtimeService.LogicNodeValueTraceEnabled;
            _logicNodeValueRecord.IsEnabled = _runtimeService.HasLogicGraph;
            _logicHistoryClear.Content = EditorLocalization.Get("GraphHistoryClear");
            _logicHistoryClear.IsEnabled = entries.Length != 0 || _pinnedLogicHistory is not null;
            _logicHistoryPicker.IsEnabled = choices.Count > 1;
            _logicHistoryPicker.ItemsSource = choices;
            _logicHistoryPicker.SelectedItem = (_selectBreakpointHit || previous?.IsBreakpoint == true
                ? choices.FirstOrDefault(choice => choice.IsBreakpoint)
                : choices.FirstOrDefault(choice => !choice.IsBreakpoint && ReferenceEquals(choice.Entry, previousEntry))) ?? choices[0];
            _selectBreakpointHit = false;
            _shownBreakpointHit = _runtimeService.LastLogicBreakpointHit;
            _shownHistoryRevision = _runtimeService.LogicHistoryRevision;
        }
        finally { _refreshingHistory = false; }
    }

    /// <summary>Editor breakpoint controls, including popup navigation, must not dispatch game keys.</summary>
    private bool IsBreakpointSearchInput(KeyEventArgs e) => _logicDebugPanel.IsVisible &&
        (_logicBreakpointPicker.IsDropDownOpen || e.Source is Visual source &&
            (source == _logicBreakpointControls || _logicBreakpointControls.IsVisualAncestorOf(source)));

    /// <summary>Expose all compiled nodes, not just ones previously seen in a trace.</summary>
    private void RefreshLogicBreakpointChoices()
    {
        var choose = EditorLocalization.Get("GraphBreakpointChoose");
        string filter = (_logicBreakpointFilter.Text ?? "").Trim();
        Guid? selected = (_logicBreakpointPicker.SelectedItem as BreakpointChoice)?.Node;
        _logicBreakpointFilter.PlaceholderText = EditorLocalization.Get("GraphBreakpointSearch");
        if (_breakpointChooseLabel != choose || _breakpointFilterText != filter ||
            _shownBreakpointRevision != _runtimeService.LogicBreakpointRevision || _logicBreakpointPicker.ItemsSource is null)
        {
            _breakpointCatalog ??= _runtimeService.InspectLogicNodes();
            // Armed nodes remain visible and marked, independent of the current search.
            var choices = new[] { new BreakpointChoice(null, choose) }.Concat(
                _breakpointCatalog.Where(node => _runtimeService.IsLogicBreakpointEnabled(node.Id) || filter.Length == 0 ||
                    GraphEditorWindow.NodeLabel(node.Type).Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    node.Type.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                    node.Id.ToString("D").Contains(filter, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(node => _runtimeService.IsLogicBreakpointEnabled(node.Id))
                .Select(node => new BreakpointChoice(node.Id,
                    (_runtimeService.IsLogicBreakpointEnabled(node.Id) ? "✓ " : "") +
                    GraphEditorWindow.NodeLabel(node.Type) + " · " + node.Id.ToString("D")))).ToArray();
            _refreshingBreakpoint = true;
            try
            {
                _logicBreakpointPicker.ItemsSource = choices;
                _logicBreakpointPicker.SelectedItem = choices.FirstOrDefault(c => c.Node == selected) ?? choices[0];
                _breakpointChooseLabel = choose;
                _breakpointFilterText = filter;
                _shownBreakpointRevision = _runtimeService.LogicBreakpointRevision;
            }
            finally { _refreshingBreakpoint = false; }
        }
        bool available = _runtimeService.LogicBreakpointAvailable;
        var choice = _logicBreakpointPicker.SelectedItem as BreakpointChoice;
        bool armed = choice?.Node is Guid id && _runtimeService.IsLogicBreakpointEnabled(id);
        _logicBreakpointPicker.IsEnabled = available || _runtimeService.LogicBreakpointCount != 0;
        _logicBreakpointFilter.IsEnabled = _logicBreakpointPicker.IsEnabled;
        _logicBreakpointToggle.Content = EditorLocalization.Get(armed ? "GraphBreakpointRemove" : "GraphBreakpointAdd");
        _logicBreakpointToggle.IsEnabled = choice?.Node is not null && (armed ||
            (available && _runtimeService.LogicBreakpointCount < EngineRuntimeService.MaxLogicBreakpoints));
        _logicBreakpointClear.Content = EditorLocalization.Get("GraphBreakpointClear");
        _logicBreakpointClear.IsEnabled = _runtimeService.LogicBreakpointCount != 0;
        ToolTip.SetTip(_logicBreakpointPicker, choice?.Label);
        string count = EditorLocalization.Format("GraphBreakpointCount", _runtimeService.LogicBreakpointCount,
            EngineRuntimeService.MaxLogicBreakpoints);
        _logicBreakpointStatus.Text = _runtimeService.LastLogicBreakpointHit is { } hit
            ? count + " · " + EditorLocalization.Format("GraphBreakpointHit", hit.Event.Tick, hit.Event.Revision) : count;
        RefreshLogicSourceButton();
    }

    /// <summary>A compiled authoring UUID can be opened even if execution never reached that breakpoint node.</summary>
    private Guid? SelectedBreakpointSource() => _logicBreakpointPicker.SelectedItem is BreakpointChoice { Node: Guid id } &&
        _breakpointCatalog?.Any(node => node.Id == id) == true ? id : null;

    /// <summary>Reveal the hit without resuming or changing simulation state.</summary>
    internal void ShowLogicBreakpointHit()
    {
        if (_gameMode) return;
        _logicDebugPanel.IsVisible = true;
        SelectLogicDebuggerSection(LogicDebuggerSection.Events);
        _selectBreakpointHit = true;
        _logicHistoryPicker.IsDropDownOpen = false;
        RefreshLogicDebugger(force: true);
    }

    /// <summary>Use the captured dispatch tick and revision, with faults distinct from successful events.</summary>
    // The picker puts pinned events first. Resolve chronological neighbours by revision instead.
    private HistoryChoice? NearbyEvent(bool newer)
    {
        var current=(_logicHistoryPicker.SelectedItem as HistoryChoice)?.Entry;
        if(current is null && newer) return null;
        HistoryChoice? result=null;
        foreach(var choice in _logicHistoryPicker.Items.OfType<HistoryChoice>())
        {
            if(choice.IsBreakpoint || choice.Entry is not { } entry)continue;
            if(current!=null && (newer ? entry.Revision<=current.Revision : entry.Revision>=current.Revision))continue;
            if(result?.Entry is not { } best || (newer ? entry.Revision<best.Revision : entry.Revision>best.Revision))
                result=choice;
        }
        // Moving forward from the newest snapshot returns to live observation.
        return result ?? (newer ? _logicHistoryPicker.Items.OfType<HistoryChoice>().FirstOrDefault(c=>c.Entry is null) : null);
    }

    /// <summary>Inspect another snapshot without advancing or rewinding the running game.</summary>
    private void BrowseRecordedEvent(bool newer)
    {
        if(NearbyEvent(newer) is { } choice) _logicHistoryPicker.SelectedItem=choice;
    }

    private static string HistoryLabel(LogicHistoryEntry entry) => EditorLocalization.Format("GraphHistoryEntry",
        entry.Revision, entry.Tick, entry.Snapshot.Error is not null ? EditorLocalization.Get("GraphHistoryFault")
            : EditorLocalization.Get(entry.Snapshot.EventType));

    /// <summary>Updates only on a changed event/history or explicit selection, never modifying the running graph.</summary>
    private void RefreshLogicDebugger(bool force = false, bool rebuildChoices = true, bool forceSession = false)
    {
        if(_exchangeClosed)return;
        _logicDebugButton.IsVisible = !_gameMode && (_runtimeService.HasLogicGraph || _runtimeService.BehaviourCount != 0 || _runtimeService.SessionState.Count != 0 || _sessionKeyCatalog.Count != 0);
        if (!_logicDebugButton.IsVisible) { _logicDebugPanel.IsVisible = false; return; }
        _logicDebugButton.Content = EditorLocalization.Get(_logicDebugPanel.IsVisible ? "GraphDebugHide" : "GraphDebugShow");
        if (!_logicDebugPanel.IsVisible) return;
        RefreshLogicDebuggerNavigation();
        RefreshCSharpExchangeDebugger(force||forceSession);
        bool historyChanged = _shownHistoryRevision != _runtimeService.LogicHistoryRevision ||
            !ReferenceEquals(_shownBreakpointHit, _runtimeService.LastLogicBreakpointHit);
        if (!force && _shownLogicRevision == _runtimeService.LogicRevision && !historyChanged)
        {
            RefreshSessionDebugger(forceSession);
            return;
        }
        // Don't replace a list under the pointer while a live timer is recording.
        if (rebuildChoices && (force || historyChanged) && !_logicHistoryPicker.IsDropDownOpen)
            RefreshLogicHistoryChoices();
        _shownLogicRevision = _runtimeService.LogicRevision;
        RefreshLogicBreakpointChoices();
        var choice = _logicHistoryPicker.SelectedItem as HistoryChoice;
        _historyOlder.IsEnabled=NearbyEvent(false)!=null;
        _historyNewer.IsEnabled=NearbyEvent(true)!=null;
        var selected = choice?.Entry;
        bool pinned = selected is not null && ReferenceEquals(selected, _pinnedLogicHistory);
        _logicHistoryPin.Content = EditorLocalization.Get(pinned ? "GraphHistoryUnpin" : "GraphHistoryPin");
        _logicHistoryPin.IsEnabled = _runtimeService.LogicHistoryEnabled && selected is not null && choice?.IsBreakpoint == false;
        ToolTip.SetTip(_logicHistoryPin, EditorLocalization.Get("GraphHistoryPinHelp"));
        var snapshot = selected?.Snapshot ?? _runtimeService.InspectLogic();
        RefreshLogicNodeValues(snapshot, selected is not null);
        RefreshLogicSourceNavigation(snapshot);
        UpdateLiveSteps(snapshot);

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
            if (snapshot.Key is not null) text.AppendLine(snapshot.EventType=="GraphSessionIntChanged"?snapshot.Key:GraphEditorWindow.KeyLabel(snapshot.Key));
            if (snapshot.Error is not null) text.AppendLine(snapshot.Error);
            if (!string.IsNullOrEmpty(snapshot.Message)) text.AppendLine(snapshot.Message);
            text.Append(EditorLocalization.Get("GraphVariables")).AppendLine(":");
            foreach (var variable in snapshot.Variables)
                text.Append(variable.Name).Append(" = ").AppendLine(variable.Value.ToString(System.Globalization.CultureInfo.CurrentCulture));
        }
        if (snapshot is not null)
        {
            if (snapshot.FunctionCalls.Length != 0 || _runtimeService.LogicFunctionTraceEnabled)
            {
                text.Append(EditorLocalization.Get("GraphDebugFunctionCalls")).Append(" (").Append(snapshot.FunctionCalls.Length).AppendLine("):");
                foreach (var call in snapshot.FunctionCalls)
                {
                    string indent = new(' ', Math.Clamp(call.Depth - 1, 0, 15) * 2);
                    text.Append(indent).Append(call.Name).Append(" · ").AppendLine(call.CallNodeId.ToString("D"));
                    foreach (var input in call.Inputs)
                        text.Append(indent).Append("  ").Append(EditorLocalization.Get("GraphDebugFunctionInput")).Append(' ')
                            .Append(input.Name).Append(" = ").AppendLine(input.Value.ToString(System.Globalization.CultureInfo.CurrentCulture));
                    foreach (var output in call.Outputs)
                        text.Append(indent).Append("  ").Append(EditorLocalization.Get("GraphDebugFunctionOutput")).Append(' ')
                            .Append(output.Name).Append(" = ").AppendLine(output.Value.ToString(System.Globalization.CultureInfo.CurrentCulture));
                }
                if (snapshot.OmittedFunctionCalls != 0)
                    text.AppendLine(EditorLocalization.Format("GraphDebugFunctionOmitted", snapshot.OmittedFunctionCalls));
            }
            text.Append(EditorLocalization.Get("GraphDebugTrace")).Append(" (").Append(snapshot.Trace.Length).AppendLine("):");
            foreach (var node in snapshot.Trace)
                text.Append(GraphEditorWindow.NodeLabel(node.Type)).Append(" · ").AppendLine(node.Id.ToString("D"));
        }
        _logicDebugText.Text = text.ToString();
        // A history selection needs an immediate detached view; ordinary events do not bypass the live throttle.
        RefreshSessionDebugger(force||forceSession);
    }
}
