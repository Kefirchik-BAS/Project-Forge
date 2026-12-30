using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    internal enum GraphSidebarSection { Properties, Navigation, Data }
    internal sealed record GraphSidebarState(GraphSidebarSection Section, Vector[] Offsets);

    private GraphSidebarSection _sidebarSection;
    private ScrollViewer[] _sidebarViews = [];
    private ToggleButton[] _sidebarTabs = [];
    private readonly Vector[] _sidebarOffsets = new Vector[3];
    private int _sidebarVersion;
    private Guid? _inspectedNode;
    private int _inspectedCount;

    /// <summary>Keep each section attached to the visual tree; only its own scroll surface is hidden.</summary>
    private Control BuildGraphSidebar(StackPanel navigation, StackPanel data)
    {
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 6 };
        var tabs = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*,*"), ColumnSpacing = 2 };
        string[] labels = ["Properties", "Navigation", "Data"];
        StackPanel[] panels = [_inspector, navigation, data];
        _sidebarTabs = new ToggleButton[3];
        _sidebarViews = new ScrollViewer[3];
        var content = new Grid();
        for (int i = 0; i < labels.Length; i++)
        {
            var section = (GraphSidebarSection)i;
            string key = "GraphSidebar" + labels[i];
            var tab = new ToggleButton { Name = key + "Tab", Content = T(key),
                Padding = new Thickness(4, 7), FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Center };
            tab.Classes.Add("studio-mode");
            ToolTip.SetTip(tab, T(key + "Help"));
            tab.Click += (_, _) => ShowGraphSidebar(section);
            Grid.SetColumn(tab, i); tabs.Children.Add(tab); _sidebarTabs[i] = tab;
            var view = new ScrollViewer { Name = key + "View", Content = panels[i],
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                // Inactive surfaces get one invisible layout to realize their ScrollContentPresenter.
                // Hiding them before the first measure leaves their content outside the visual tree.
                Opacity = i == 0 ? 1 : 0, IsHitTestVisible = i == 0 };
            _sidebarViews[i] = view; content.Children.Add(view);
        }
        _sidebarTabs[0].IsChecked = true;
        root.Children.Add(tabs); Grid.SetRow(content, 1); root.Children.Add(content);
        // After the initial layout, keep inactive presenters attached but remove them from layout,
        // rendering, keyboard focus and accessibility until explicitly selected.
        void RealizeSections(object? sender, EventArgs args)
        {
            root.LayoutUpdated -= RealizeSections;
            for (int i = 0; i < _sidebarViews.Length; i++)
            {
                _sidebarViews[i].IsVisible = i == (int)_sidebarSection;
                _sidebarViews[i].Opacity = 1;
                _sidebarViews[i].IsHitTestVisible = true;
            }
        }
        root.LayoutUpdated += RealizeSections;
        return root;
    }

    /// <summary>Tab switches do not alter the graph or recreate its controls; Ctrl+F explicitly focuses the search.</summary>
    private void ShowGraphSidebar(GraphSidebarSection section, bool focusSearch = false)
    {
        if (_sidebarViews.Length == 0) return;
        int previous = (int)_sidebarSection, next = (int)section;
        if (previous != next)
        {
            _sidebarOffsets[previous] = _sidebarViews[previous].Offset;
            _sidebarSection = section;
            _sidebarViews[previous].IsVisible = false;
            _sidebarViews[next].IsVisible = true;
        }
        for (int i = 0; i < _sidebarTabs.Length; i++)
            _sidebarTabs[i].IsChecked = i == next;
        if(section==GraphSidebarSection.Navigation)RefreshStructureNavigator();
        if (previous == next && !focusSearch) return;
        int version = ++_sidebarVersion;
        Dispatcher.UIThread.Post(() =>
        {
            if (version != _sidebarVersion || !IsVisible || _sidebarSection != section) return;
            if (previous != next) _sidebarViews[next].Offset = _sidebarOffsets[next];
            if (focusSearch)
            {
                _findText.BringIntoView(); _findText.Focus(); _findText.SelectAll();
            }
        }, DispatcherPriority.Loaded);
    }

    /// <summary>Different selections must start at their heading rather than the previous node's lower fields.</summary>
    private void ResetPropertiesScrollForSelection()
    {
        if (_sidebarViews.Length == 0 || (_inspectedNode == _selected && _inspectedCount == _groupNodes.Count)) return;
        _inspectedNode = _selected;
        _inspectedCount = _groupNodes.Count;
        _sidebarOffsets[0] = default;
        _sidebarViews[0].Offset = default;
    }

    /// <summary>Retain the active section and each scroll offset with the graph's ordinary tab snapshot.</summary>
    private GraphSidebarState CaptureGraphSidebar()
    {
        var offsets = (Vector[])_sidebarOffsets.Clone();
        offsets[(int)_sidebarSection] = _sidebarViews[(int)_sidebarSection].Offset;
        return new(_sidebarSection, offsets);
    }

    /// <summary>Restore presentation only after the new graph window has a measured viewport.</summary>
    private void RestoreGraphSidebar(GraphSidebarState? state)
    {
        if (state is null || state.Offsets.Length != _sidebarViews.Length) return;
        ShowGraphSidebar(state.Section);
        Array.Copy(state.Offsets, _sidebarOffsets, state.Offsets.Length);
        int version = _sidebarVersion;
        Dispatcher.UIThread.Post(() =>
        {
            if (version == _sidebarVersion && IsVisible)
                _sidebarViews[(int)_sidebarSection].Offset = _sidebarOffsets[(int)_sidebarSection];
        }, DispatcherPriority.Loaded);
    }
}
