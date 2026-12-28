using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private enum LogicDebuggerSection { Overview, Events, Values, Breakpoints, Session, Exchange }
    private LogicDebuggerSection _logicDebuggerSection;
    private readonly Dictionary<LogicDebuggerSection, StackPanel> _logicDebuggerSections = new();
    private readonly Dictionary<LogicDebuggerSection, ToggleButton> _logicDebuggerTabs = new();
    private readonly TextBlock _logicNodeValueHelp = new()
    {
        Name = "GraphNodeValueHelp", Margin = new Thickness(10, 4), TextWrapping = TextWrapping.Wrap,
        Foreground = Brushes.White, IsVisible = false
    };
    private string? _logicDebuggerOverviewLabel;
    private readonly Button _logicDebuggerExpand = new() { Name = "GraphDebuggerExpand", Margin = new Thickness(2), Padding = new Thickness(9, 3) };
    private bool _logicDebuggerExpanded;
    private const double DefaultLogicDebuggerHeight = 258;


    /// <summary>Keep the section selector and event history visible even when a long trace scrolls.</summary>
    private void BuildLogicDebuggerNavigation()
    {
        var navigation = new WrapPanel { Name = "GraphDebuggerNavigation", Margin = new Thickness(6, 2) };
        foreach (var section in Enum.GetValues<LogicDebuggerSection>())
        {
            var button = new ToggleButton
            {
                Name = "GraphDebuggerTab" + section, IsChecked = section == LogicDebuggerSection.Overview,
                Margin = new Thickness(2), Padding = new Thickness(9, 3)
            };
            button.Click += (_, _) =>
            {
                if (_gameMode || !_logicDebugPanel.IsVisible) return;
                SelectLogicDebuggerSection(section);
                RefreshLogicDebugger(force: true);
            };
            _logicDebuggerTabs.Add(section, button);
            navigation.Children.Add(button);
        }
        navigation.Children.Add(_logicDebuggerExpand);
        _logicDebuggerExpand.Click += (_, _) =>
        {
            if (_gameMode || !_logicDebugPanel.IsVisible) return;
            _logicDebuggerExpanded = !_logicDebuggerExpanded;
            UpdateLogicDebuggerHeight();
        };
        SizeChanged += (_, _) => UpdateLogicDebuggerHeight();
        navigation.GotFocus += (_, _) => _runtimeService.SetPreviewFocus(false);
        navigation.LostFocus += (_, _) => _runtimeService.SetPreviewFocus(IsActive);
        _logicDebugPanel.Children.Add(navigation);
        RefreshLogicDebuggerNavigation();
    }

    /// <summary>Make a larger inspection area on demand without touching the event, world or debugger section.</summary>
    private void UpdateLogicDebuggerHeight()
    {
        // Even a small window leaves room for the scene and ordinary preview controls.
        double windowHeight = Bounds.Height > 0 ? Bounds.Height : 640;
        double height = _logicDebuggerExpanded ? Math.Clamp(windowHeight * .55, 150, 520) :
            Math.Clamp(windowHeight * .45, 120, DefaultLogicDebuggerHeight);
        _logicDebugPanel.MaxHeight = height;
        _logicDebugPanel.Height = _logicDebuggerExpanded ? height : double.NaN;
        _logicDebuggerExpand.Content = EditorLocalization.Get(_logicDebuggerExpanded ? "GraphDebuggerCompact" : "GraphDebuggerExpand");
        ToolTip.SetTip(_logicDebuggerExpand, EditorLocalization.Get("GraphDebuggerExpandHelp"));
    }

    /// <summary>Keep all existing monitors attached to the same runtime and avoid resetting filters or recorders.</summary>
    private StackPanel AddLogicDebuggerSection(StackPanel content, LogicDebuggerSection section)
    {
        var panel = new StackPanel { Name = "GraphDebuggerSection" + section };
        _logicDebuggerSections.Add(section, panel);
        content.Children.Add(panel);
        return panel;
    }

    /// <summary>Switch observation views only; never change the selected history event, capture or world state.</summary>
    private void SelectLogicDebuggerSection(LogicDebuggerSection section)
    {
        if (_gameMode) return;
        bool changed = _logicDebuggerSection != section;
        _logicDebuggerSection = section;
        foreach (var (key, panel) in _logicDebuggerSections)
            panel.IsVisible = section == LogicDebuggerSection.Overview || key == section;
        foreach (var (key, tab) in _logicDebuggerTabs)
            tab.IsChecked = key == section;
        _logicNodeValueHelp.IsVisible = section == LogicDebuggerSection.Values && !_logicNodeValuePanel.IsVisible;
        if (changed)
        {
            UpdateLayout();
            _logicDebugScroll.Offset = new Vector(0, 0);
        }
    }

    /// <summary>Localize the persistent selector on first display or language change, not each recorded event.</summary>
    private void RefreshLogicDebuggerNavigation()
    {
        string label = EditorLocalization.Get("GraphDebuggerTabOverview");
        if (_logicDebuggerOverviewLabel == label) return;
        _logicDebuggerOverviewLabel = label;
        foreach (var (section, tab) in _logicDebuggerTabs)
        {
            string caption = EditorLocalization.Get("GraphDebuggerTab" + section);
            tab.Content = caption;
            Avalonia.Automation.AutomationProperties.SetName(tab, caption);
        }
        _logicNodeValueHelp.Text = EditorLocalization.Get("GraphNodeValueNone");
        UpdateLogicDebuggerHeight();
    }

    /// <summary>All debugger controls and their popups must consume navigation keys without directing game movement.</summary>
    private bool IsLogicDebuggerInput(KeyEventArgs e) => _logicDebugPanel.IsVisible &&
        (_logicHistoryPicker.IsDropDownOpen || _logicBreakpointPicker.IsDropDownOpen || _logicNodeValuePicker.IsDropDownOpen || _logicSourcePicker.IsDropDownOpen ||
            e.Source is Visual source && (source == _logicDebugPanel || _logicDebugPanel.IsVisualAncestorOf(source)));
}
