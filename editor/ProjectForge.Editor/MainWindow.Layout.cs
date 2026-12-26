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
            Left = LeftGrip.IsVisible ? cols[0].Width.Value : _layout.Left,
            Right = RightGrip.IsVisible ? cols[4].Width.Value : _layout.Right,
            Bottom = OutputGrip.IsVisible ? EditorLayoutGrid.RowDefinitions[2].Height.Value : _layout.Bottom,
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
        ArrangePanels();
        RefreshGridMenu();
        RenderSceneGrid();
        SavePanels();
    }

    /// <summary>Reserves room for the scene even at the minimum supported window size.</summary>
    private void ConfigurePanels(bool open, bool reset = false)
    {
        if (!open) SavePanels();
        var sizes = reset ? new PanelSizes() : LoadPanels();
        if (open && !reset)
        {
            _gridStep = sizes.Step is 4 or 8 or 16 or 32 or 64 ? sizes.Step : 16;
            _snapAlways = sizes.Snap;
            _showGrid = sizes.Visible;
            RefreshGridMenu();
        }
        _layout = sizes;
        _layoutOpen = open;
        _focusScene = false;
        ArrangePanels();
        RefreshWorkspaceProfileMenu();
    }

    /// <summary>Collapse the pane and splitter together so the scene receives all free space.</summary>
    private void ArrangePanels()
    {
        var cols = EditorLayoutGrid.ColumnDefinitions;
        var rows = EditorLayoutGrid.RowDefinitions;
        bool show = _layoutOpen && !_focusScene;
        bool left = show && _layout.Hierarchy, right = show && _layout.Inspector, bottom = show && _layout.Output;
        ProjectHierarchyPanel.IsVisible = LeftGrip.IsVisible = left;
        InspectorScrollViewer.IsVisible = RightGrip.IsVisible = right;
        OutputPanelBorder.IsVisible = OutputGrip.IsVisible = bottom;
        cols[0].MinWidth = left ? 220 : 0;
        cols[4].MinWidth = right ? 255 : 0;
        rows[2].MinHeight = bottom ? 85 : 0;
        cols[0].MaxWidth = 350;
        cols[4].MaxWidth = 380;
        rows[2].MaxHeight = 310;
        cols[1].Width = new GridLength(left ? 6 : 0);
        cols[3].Width = new GridLength(right ? 6 : 0);
        rows[1].Height = new GridLength(bottom ? 6 : 0);
        cols[0].Width = new GridLength(left ? Math.Clamp(_layout.Left, 220, 350) : 0);
        cols[4].Width = new GridLength(right ? Math.Clamp(_layout.Right, 255, 380) : 0);
        rows[2].Height = new GridLength(bottom ? Math.Clamp(_layout.Bottom, 85, 310) : 0);
    }

    /// <summary>Restores the default workspace proportions from Settings.</summary>
    private void OnResetPanels(object? sender, RoutedEventArgs args) => ConfigurePanels(true, true);
}
