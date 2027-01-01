using Avalonia.Controls;
using Avalonia.Interactivity;
using System;
using System.IO;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private PanelSizes _layout = new();
    private bool _focusScene, _layoutOpen;

    /// <summary>Remember the last expanded size of each pane, including hidden ones.</summary>
    private PanelSizes CapturePanels()
    {
        var cols = EditorLayoutGrid.ColumnDefinitions;
        return _layout with {
            // Left/Right in the saved document remain the logical hierarchy/inspector widths.
            Left = ProjectHierarchyPanel.IsVisible ? cols[Grid.GetColumn(ProjectHierarchyPanel)].Width.Value : _layout.Left,
            Right = ForgeInspectorDock.IsVisible ? cols[Grid.GetColumn(ForgeInspectorDock)].Width.Value : _layout.Right,
            Bottom = OutputGrip.IsVisible && !_layout.ResourceTab ? EditorLayoutGrid.RowDefinitions[2].Height.Value : _layout.Bottom,
            ResourceHeight = OutputGrip.IsVisible && _layout.ResourceTab ? EditorLayoutGrid.RowDefinitions[2].Height.Value : _layout.ResourceHeight,
            Step = _gridStep, Snap = _snapAlways, Visible = _showGrid };
    }

    /// <summary>Temporarily maximize the viewport without changing saved preferences.</summary>
    private void OnFocusSceneClick(object? sender, RoutedEventArgs args)
    {
        if (!_layoutOpen) return;
        _layout = CapturePanels();
        _focusScene = !_focusScene;
        ArrangePanels();
    }

#if !FORGE_EDITOR_TEST
    private static readonly string LayoutPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ProjectForge", "layout.json");
#endif

    /// <summary>Restores panel sizes independently of project data and language settings.</summary>
    private static PanelSizes LoadPanels()
    {
#if !FORGE_EDITOR_TEST
        try
        {
            if (File.Exists(LayoutPath))
                return JsonSerializer.Deserialize<PanelSizes>(File.ReadAllText(LayoutPath))?.Normalized() ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
#endif
        return new();
    }

    /// <summary>Persists only the open workspace, never the collapsed welcome layout.</summary>
    private void SavePanels()
    {
#if !FORGE_EDITOR_TEST
        if (!_layoutOpen) return;
        var sizes = CapturePanels();
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LayoutPath)!);
            File.WriteAllText(LayoutPath, JsonSerializer.Serialize(sizes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log(ex.Message); }
#endif
    }

    /// <summary>Apply a local workspace snapshot, exit temporary F11 focus and preserve the scene and history.</summary>
    private void ApplyPanelProfile(PanelSizes sizes)
    {
        if (!_layoutOpen) return;
        sizes = sizes.Normalized();
        if ((_stampMode || _brushMode) && _gridStep != sizes.Step) CancelSpritePlacement();
        _layout = sizes;
        _gridStep = sizes.Step;
        _snapAlways = sizes.Snap;
        _showGrid = sizes.Visible;
        _focusScene = false;
        _bottomPanelCollapsed = false; // explicitly applying a profile restores its requested panes
        ArrangePanels();
        RefreshGridMenu();
        RenderSceneGrid();
        SavePanels();
    }

    /// <summary>Reserves room for the scene even at the minimum supported window size.</summary>
    private void ConfigurePanels(bool open)
    {
        if (!open)
        {
            SavePanels();
            _previousPresetLayout = null;
        }
        var sizes = LoadPanels();
        if (open)
        {
            _gridStep = sizes.Step is 4 or 8 or 16 or 32 or 64 ? sizes.Step : 16;
            _snapAlways = sizes.Snap;
            _showGrid = sizes.Visible;
            RefreshGridMenu();
        }
        _layout = sizes;
        _layoutOpen = open;
        EditorLayoutGrid.SizeChanged -= OnWorkspaceBoundsChanged;
        if (open) EditorLayoutGrid.SizeChanged += OnWorkspaceBoundsChanged;
        _focusScene = false;
        // Start with an unobstructed scene; an explicitly saved resource tab remains open.
        // Named workspace profiles still restore their own requested expanded panes.
        _bottomPanelCollapsed = open && sizes.Output && !sizes.ResourceTab;
        ArrangePanels();
        RefreshWorkspaceProfileMenu();
    }

    /// <summary>Respond to window and monitor changes without rebuilding controls or cancelling a drag.</summary>
    private void OnWorkspaceBoundsChanged(object? sender, SizeChangedEventArgs args) => UpdateDockLimits();

    /// <summary>Keep Width and Height intact so capture, F11 and profile saves retain the expanded sizes.</summary>
    private void UpdateDockLimits()
    {
        var bounds = EditorLayoutGrid.Bounds;
        var limits = _layout.DockLimits(bounds.Width, bounds.Height);
        var columns = EditorLayoutGrid.ColumnDefinitions;
        columns[Grid.GetColumn(ProjectHierarchyPanel)].MaxWidth = limits.Tree;
        columns[Grid.GetColumn(ForgeInspectorDock)].MaxWidth = limits.Inspector;
        EditorLayoutGrid.RowDefinitions[2].MaxHeight = limits.Bottom;
    }

    /// <summary>Collapse the pane and its splitter together; keep the logical widths while moving controls to a new dock.</summary>
    private void ArrangePanels()
    {
        CancelWorkspaceSideDrag();
        var cols = EditorLayoutGrid.ColumnDefinitions;
        var rows = EditorLayoutGrid.RowDefinitions;
        bool show = _layoutOpen && !_focusScene;
        bool hierarchy = show && _layout.Hierarchy, inspector = show && _layout.Inspector, bottom = show && !_bottomPanelCollapsed && (_layout.Output || _layout.ResourceTab);
        bool swapped = _layout.SwapSides, fullOutput = _layout.OutputAcrossWidth;
        int hierarchyColumn = swapped ? 4 : 0, inspectorColumn = swapped ? 0 : 4;
        var hierarchyGrip = swapped ? RightGrip : LeftGrip;
        var inspectorGrip = swapped ? LeftGrip : RightGrip;

        // The hierarchy occupies the full height unless the console spans the entire workspace.
        Grid.SetColumn(ProjectHierarchyPanel, hierarchyColumn);
        Grid.SetColumn(ForgeInspectorDock, inspectorColumn);
        Grid.SetRowSpan(ProjectHierarchyPanel, fullOutput ? 1 : 3);
        Grid.SetRowSpan(hierarchyGrip, fullOutput ? 1 : 3);
        Grid.SetRowSpan(inspectorGrip, 1);
        int outputColumn = fullOutput || swapped ? 0 : 2;
        int outputSpan = fullOutput ? 5 : 3;
        Grid.SetColumn(OutputPanelBorder, outputColumn);
        Grid.SetColumn(OutputGrip, outputColumn);
        Grid.SetColumnSpan(OutputPanelBorder, outputSpan);
        Grid.SetColumnSpan(OutputGrip, outputSpan);

        ProjectHierarchyPanel.IsVisible = hierarchyGrip.IsVisible = hierarchy;
        ForgeInspectorDock.IsVisible = inspectorGrip.IsVisible = inspector;
        HierarchyDockGrip.IsEnabled = InspectorDockGrip.IsEnabled = hierarchy && inspector;
        OutputPanelBorder.IsVisible = OutputGrip.IsVisible = bottom;
        cols[hierarchyColumn].MinWidth = hierarchy ? 220 : 0;
        cols[inspectorColumn].MinWidth = inspector ? 255 : 0;
        rows[2].MinHeight = bottom ? (_layout.ResourceTab ? 195 : 85) : 0;
        UpdateDockLimits();
        cols[swapped ? 3 : 1].Width = new GridLength(hierarchy ? 6 : 0);
        cols[swapped ? 1 : 3].Width = new GridLength(inspector ? 6 : 0);
        rows[1].Height = new GridLength(bottom ? 6 : 0);
        cols[hierarchyColumn].Width = new GridLength(hierarchy ? Math.Clamp(_layout.Left, 220, 350) : 0);
        cols[inspectorColumn].Width = new GridLength(inspector ? Math.Clamp(_layout.Right, 255, 380) : 0);
        rows[2].Height = new GridLength(!bottom ? 0 : _layout.ResourceTab
            ? Math.Clamp(_layout.ResourceHeight, 195, 335) : Math.Clamp(_layout.Bottom, 85, 310));
        UpdateResourceDock(bottom && _layout.ResourceTab);
        RefreshBottomPanelToggle(bottom);
    }

    /// <summary>Swap the two side docks without changing the saved width or visibility of either panel.</summary>
    private void OnSwapPanelsClick(object? sender, RoutedEventArgs args)
    {
        if (!_layoutOpen || _dragEntityId.HasValue || _marquee is not null) return;
        SwapWorkspaceSides(CapturePanels());
    }

    /// <summary>Change only logical side docking; retain transient bottom collapse, active tab and all authored state.</summary>
    private void SwapWorkspaceSides(PanelSizes current)
    {
        if (_focusScene)
        {
            // An explicit menu layout command from F11 retains its established restore behavior.
            ApplyPanelProfile(current with { SwapSides = !current.SwapSides });
            return;
        }
        _layout = current with { SwapSides = !current.SwapSides };
        ArrangePanels();
        RefreshWorkspaceProfileMenu();
        SavePanels();
    }

    /// <summary>Toggle whether the bottom console spans the full width or leaves room for the hierarchy.</summary>
    private void OnToggleOutputDockClick(object? sender, RoutedEventArgs args)
    {
        if (!_layoutOpen || _dragEntityId.HasValue || _marquee is not null) return;
        var current = CapturePanels();
        ApplyPanelProfile(current with { OutputAcrossWidth = !current.OutputAcrossWidth });
    }

    /// <summary>Restores the default workspace proportions and docking from Settings.</summary>
    private void OnResetPanels(object? sender, RoutedEventArgs args)
    {
        if (!_layoutOpen || _dragEntityId.HasValue || _marquee is not null) return;
        var defaults = new PanelSizes();
        var current = CapturePanels();
        ApplyPanelProfile(defaults with { Step = current.Step, Snap = current.Snap, Visible = current.Visible });
    }
}
