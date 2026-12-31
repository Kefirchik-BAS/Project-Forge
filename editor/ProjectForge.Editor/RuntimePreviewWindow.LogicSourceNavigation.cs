using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly WrapPanel _logicSourceControls = new() { Margin = new Thickness(6, 0), IsVisible = false };
    private readonly ComboBox _logicSourcePicker = new() { Name = "GraphSourceNode", Width = 340, Margin = new Thickness(4) };
    private readonly Button _logicSourceOpen = new() { Name = "GraphSourceOpen", Margin = new Thickness(4) };
    private readonly TextBlock _logicSourceStatus = new() { Name = "GraphSourceStatus", Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 4), IsVisible = false };
    private Func<Guid, Task<bool>>? _openLogicNode;
    private string? _logicSourceOtherScene;
    // Capture the same event that populated the source picker, including a pinned historical event.
    internal LogicDebugSnapshot? DisplayedGraphEvent { get; private set; }
    private GraphTraceNode[]? _logicSourceNodes, _displayedLogicSourceNodes;
    private string? _logicSourceLanguage;
    private bool _logicSourceBusy;
    private sealed record SourceChoice(Guid Id, string Caption)
    {
        public override string ToString() => Caption;
    }

    /// <summary>Allow editor-owned preview navigation, clearly labeling any separate scene switch.</summary>
    internal void EnableLogicSourceNavigation(Func<Guid, Task<bool>> open, string? otherScene = null)
    {
        if (_gameMode) return;
        _openLogicNode = open;
        _logicSourceOtherScene = otherScene;
        _logicSourceControls.IsVisible = true;
        RefreshLogicDebugger(force: true);
    }

    /// <summary>Choose a UUID from the exact selected trace and explicitly stop F5 before opening its saved graph.</summary>
    private void BuildLogicSourceNavigation(StackPanel events)
    {
        _logicSourceControls.Children.Add(_logicSourcePicker);
        _logicSourceControls.Children.Add(_logicSourceOpen);
        events.Children.Add(_logicSourceControls);
        events.Children.Add(_logicSourceStatus);
        _logicSourcePicker.SelectionChanged += (_, _) => RefreshLogicSourceButton();
        _logicSourcePicker.DropDownClosed += (_, _) => RefreshLogicDebugger(force: true);
        _logicSourceControls.GotFocus += (_, _) => _runtimeService.SetPreviewFocus(false);
        _logicSourceControls.LostFocus += (_, _) => _runtimeService.SetPreviewFocus(IsActive);
        BindLogicSourceAction(_logicSourceOpen, _logicSourceStatus, SelectedTraceSource);
    }

    /// <summary>Only a selected UUID present in the displayed event can navigate from the trace.</summary>
    private Guid? SelectedTraceSource() => _logicSourcePicker.SelectedItem is SourceChoice choice &&
        _logicSourceNodes?.Any(node => node.Id == choice.Id) == true ? choice.Id : null;

    /// <summary>All debugger sections share one explicit stop-and-open operation and stale-source guard.</summary>
    private void BindLogicSourceAction(Button button, TextBlock status, Func<Guid?> selection)
    {
        button.Click += async (_, _) =>
        {
            if (_gameMode || !_logicDebugPanel.IsVisible || !button.IsEffectivelyVisible || _logicSourceBusy ||
                _openLogicNode is not { } open || selection() is not Guid node) return;
            _logicSourceBusy = true;
            status.IsVisible = false;
            RefreshLogicSourceButton();
            try
            {
                if (!await open(node))
                {
                    status.Text = EditorLocalization.Get("GraphSourceStale");
                    status.IsVisible = true;
                }
            }
            finally
            {
                _logicSourceBusy = false;
                RefreshLogicSourceButton();
            }
        };
    }

    /// <summary>Use the exact action label, including the destination scene when F5 has changed levels.</summary>
    private void RefreshSourceAction(Button button, Guid? selected)
    {
        button.IsVisible = !_gameMode && _openLogicNode is not null;
        button.Content = EditorLocalization.Get(_logicSourceOtherScene is null ? "GraphSourceOpen" : "GraphSourceOpenScene");
        ToolTip.SetTip(button, _logicSourceOtherScene is null ? EditorLocalization.Get("GraphSourceHelp") :
            EditorLocalization.Format("GraphSourceSceneHelp", _logicSourceOtherScene));
        button.IsEnabled = button.IsVisible && !_logicSourceBusy && selected.HasValue;
    }

    /// <summary>Retain the selected UUID only while it is actually part of the current or historical trace.</summary>
    private void RefreshLogicSourceNavigation(LogicDebugSnapshot? snapshot)
    {
        if (_openLogicNode is null || _gameMode) return;
        _logicSourcePicker.PlaceholderText = EditorLocalization.Get("GraphSourceSelect");
        var nodes = snapshot?.Trace ?? [];
        // Never rebuild a live dropdown under the pointer. The click guard uses the
        // latest trace so a node that disappeared while the list was open cannot be opened.
        DisplayedGraphEvent = snapshot;
        _logicSourceNodes = nodes;
        string language = EditorLocalization.Get("GraphSourceSelect");
        if (!_logicSourcePicker.IsDropDownOpen && (_displayedLogicSourceNodes is null ||
            !nodes.SequenceEqual(_displayedLogicSourceNodes) || _logicSourceLanguage != language))
        {
            _displayedLogicSourceNodes = nodes;
            _logicSourceLanguage = language;
            Guid? previous = (_logicSourcePicker.SelectedItem as SourceChoice)?.Id;
            var choices = nodes.DistinctBy(node => node.Id)
                .Select(node => new SourceChoice(node.Id, GraphEditorWindow.NodeLabel(node.Type) + " · " + node.Id.ToString("D"))).ToArray();
            _logicSourcePicker.ItemsSource = choices;
            _logicSourcePicker.SelectedItem = choices.FirstOrDefault(choice => choice.Id == previous);
            _logicSourcePicker.IsEnabled = choices.Length != 0;
        }
        RefreshLogicSourceButton();
    }

    /// <summary>Expose only a reviewed, currently traceable node and no action in the exported game.</summary>
    private void RefreshLogicSourceButton()
    {
        RefreshSourceAction(_logicSourceOpen, SelectedTraceSource());
        RefreshSourceAction(_logicNodeValueSourceOpen, SelectedValueSource());
        RefreshSourceAction(_logicBreakpointSourceOpen, SelectedBreakpointSource());
    }
}
