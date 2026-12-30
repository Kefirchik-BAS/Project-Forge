using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private enum LeftRailMode { All, Hierarchy, Project, Assets }
    private sealed record LeftRailState(Vector Offset, Vector HierarchyOffset, bool[] Expanded);

    private LeftRailMode _leftRailMode;
    private readonly LeftRailState?[] _leftRailStates = new LeftRailState?[4];
    private bool _changingLeftRail;
    private int _leftRailRequest;
    private const double DefaultHierarchyHeight = 176;

    private Expander[] LeftRailSections() => [LeftHierarchySection, LeftProjectSection, LeftScenesSection,
        LeftSpritesSection, LeftPrefabsSection, LeftFilesSection, LeftSettingsSection];

    /// <summary>Attach after XAML so the initial selected index never runs against incomplete controls.</summary>
    private void InitializeLeftRail()
    {
        LeftRailModeCombo.SelectionChanged += (_, _) =>
        {
            if (_changingLeftRail || LeftRailModeCombo.SelectedIndex is < 0 or > 3) return;
            if (!SetLeftRailMode((LeftRailMode)LeftRailModeCombo.SelectedIndex)) SyncLeftRailSelector();
        };
        HierarchyFocusToolsToggle.IsCheckedChanged += (_, _) => UpdateHierarchyFocusTools();
        ForgeLeftScroll.LayoutUpdated += (_, _) => UpdateFocusedHierarchyHeight();
    }

    /// <summary>Temporary panel views never interrupt an active gesture or change a saved workspace profile.</summary>
    private bool CanSwitchLeftRail() => CanUseResources() && !_isPanning && _hierarchyDrag is null &&
        _dockPointer is null && _brushStroke is null && _eraseOperation is null;

    private void SyncLeftRailSelector()
    {
        _changingLeftRail = true;
        try { LeftRailModeCombo.SelectedIndex = (int)_leftRailMode; }
        finally { _changingLeftRail = false; }
    }

    /// <summary>Capture and restore the active view's scroll and expansion settings independently.</summary>
    private bool SetLeftRailMode(LeftRailMode mode)
    {
        if (!CanSwitchLeftRail()) return false;
        if (mode == _leftRailMode) { SyncLeftRailSelector(); return true; }
        var sections = LeftRailSections();
        _leftRailStates[(int)_leftRailMode] = new(ForgeLeftScroll.Offset,
            HierarchyListScroll()?.Offset ?? default, sections.Select(section => section.IsExpanded).ToArray());
        _leftRailMode = mode;
        ApplyLeftRailVisibility();
        var state = _leftRailStates[(int)mode];
        for (int i = 0; i < sections.Length; i++)
            if (mode == LeftRailMode.All || SectionBelongs(i, mode))
                sections[i].IsExpanded = state?.Expanded[i] ?? true;
        SyncLeftRailSelector();
        int request = ++_leftRailRequest;
        void RestoreOffset()
        {
            if (request != _leftRailRequest || _leftRailMode != mode || !_layoutOpen) return;
            ForgeLeftScroll.Offset = state?.Offset ?? default;
            if ((mode is LeftRailMode.All or LeftRailMode.Hierarchy) && HierarchyListScroll() is { } listScroll)
            {
                if (state is not null) listScroll.Offset = state.HierarchyOffset;
                else if (SceneHierarchyList.SelectedItem is ForgeSceneEntity selected) SceneHierarchyList.ScrollIntoView(selected);
            }
        }
        Dispatcher.UIThread.Post(RestoreOffset, DispatcherPriority.Loaded);
        return true;
    }

    /// <summary>Group the existing logical sections without reparenting or recreating a list or its selected items.</summary>
    private static bool SectionBelongs(int index, LeftRailMode mode) => mode switch
    {
        LeftRailMode.All => true,
        LeftRailMode.Hierarchy => index == 0,
        LeftRailMode.Project => index is 1 or 2 or 5 or 6,
        LeftRailMode.Assets => index is 3 or 4,
        _ => false
    };

    /// <summary>Get the real list scroll surface after its template has been realized.</summary>
    private ScrollViewer? HierarchyListScroll() =>
        SceneHierarchyList.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();

    /// <summary>After an authored refresh, reveal a selected row only if outside the list's own viewport.
    /// Automatic ListBox selection scroll also bubbles through the enclosing rail while it is being
    /// rearranged (e.g. hiding the empty-scene shortcut), needlessly moving the hierarchy header.
    /// Explicit finder/layer reveal commands and native keyboard/focus scrolling remain unchanged.</summary>
    private void QueueHierarchySelectionReveal()
    {
        if (SceneHierarchyList.SelectedItem is not ForgeSceneEntity selected) return;
        var source = SceneHierarchyList.ItemsSource;
        Dispatcher.UIThread.Post(() =>
        {
            if (!_layoutOpen || !ReferenceEquals(source, SceneHierarchyList.ItemsSource) ||
                SceneHierarchyList.SelectedItem is not ForgeSceneEntity current || current.Id != selected.Id ||
                !SceneHierarchyList.IsEffectivelyVisible || HierarchyListScroll() is not { } scroll ||
                scroll.Viewport.Height <= 0) return;
            var presenter = scroll.GetVisualDescendants().OfType<ScrollContentPresenter>().FirstOrDefault();
            if (presenter is null || presenter.Bounds.Height <= 0) return;
            if (SceneHierarchyList.ContainerFromItem(current) is { } row && row.Bounds.Height > 0 &&
                row.TranslatePoint(default, presenter) is Point top &&
                IsHierarchyRowWithinViewport(top.Y, row.Bounds.Height, presenter.Bounds.Height))
                return;
            // A virtualized or clipped row still needs the ordinary ListBox scroll mechanism.
            SceneHierarchyList.ScrollIntoView(current);
        }, DispatcherPriority.Background);
    }

    private static bool IsHierarchyRowWithinViewport(double top, double height, double viewport) =>
        height <= viewport ? top >= -1 && top + height <= viewport + 1 :
        top <= 0 && top + height >= viewport;

    private void ApplyLeftRailVisibility()
    {
        var sections = LeftRailSections();
        for (int i = 0; i < sections.Length; i++) sections[i].IsVisible = SectionBelongs(i, _leftRailMode);
        LeftSettingsBorder.IsVisible = SectionBelongs(6, _leftRailMode);
        bool all = _leftRailMode == LeftRailMode.All;
        LeftRailDivider1.IsVisible = LeftRailDivider3.IsVisible = all;
        LeftRailDivider2.IsVisible = LeftRailDivider5.IsVisible = all || _leftRailMode == LeftRailMode.Project;
        LeftRailDivider4.IsVisible = all || _leftRailMode == LeftRailMode.Assets;
        UpdateHierarchyFocusTools();
        if (_leftRailMode != LeftRailMode.Hierarchy) SceneHierarchyList.Height = DefaultHierarchyHeight;
    }

    /// <summary>In full-list mode keep search, add/delete, tree mode and branch collapse visible; secondary tools remain one click away.</summary>
    private void UpdateHierarchyFocusTools()
    {
        // Both views expose the same commands without reserving rows for inactive tools.
        HierarchyFocusToolsToggle.IsVisible = _leftRailMode is LeftRailMode.All or LeftRailMode.Hierarchy;
        bool tools = HierarchyFocusToolsToggle.IsChecked == true;
        LeftRailSectionCommands.IsVisible = _leftRailMode != LeftRailMode.Hierarchy || tools;
        HierarchyOptionalTop.IsVisible = HierarchyOptionalMiddle.IsVisible = HierarchyOptionalBottom.IsVisible = tools;
    }

    /// <summary>Fill the measured rail viewport with the actual hierarchy list, leaving its own native scrolling in place.
    /// On a short window the outer scroll remains available; layout changes converge at a stable integer height.</summary>
    private void UpdateFocusedHierarchyHeight()
    {
        if (_leftRailMode != LeftRailMode.Hierarchy || !_layoutOpen || !ProjectHierarchyPanel.IsEffectivelyVisible ||
            !LeftHierarchySection.IsExpanded || ForgeLeftScroll.Viewport.Height <= 0 ||
            SceneHierarchyList.TranslatePoint(new Point(0, 0), LeftRailContent) is not Point origin) return;
        double height = Math.Clamp(Math.Floor(ForgeLeftScroll.Viewport.Height - origin.Y - 8), DefaultHierarchyHeight, 1600);
        if (Math.Abs(SceneHierarchyList.Height - height) >= 1) SceneHierarchyList.Height = height;
    }

    /// <summary>Open the clean Studio hierarchy; the full rail remains a selectable independent view.</summary>
    private void ResetLeftRail(bool studio = false)
    {
        ++_leftRailRequest;
        if (_leftRailMode != LeftRailMode.All && _leftRailStates[(int)LeftRailMode.All] is { } state)
        {
            var sections = LeftRailSections();
            for (int i = 0; i < sections.Length; i++) sections[i].IsExpanded = state.Expanded[i];
        }
        _leftRailMode = studio ? LeftRailMode.Hierarchy : LeftRailMode.All;
        if (studio) LeftHierarchySection.IsExpanded = true;
        Array.Clear(_leftRailStates);
        HierarchyFocusToolsToggle.IsChecked = false;
        ApplyLeftRailVisibility(); SyncLeftRailSelector();
        ForgeLeftScroll.Offset = default;
    }
}
