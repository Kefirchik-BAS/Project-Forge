using Avalonia.Controls;
using Avalonia.Interactivity;
using System;
using System.IO;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private sealed record PanelSizes(double Left = 235, double Right = 270, double Bottom = 175, int Step = 16, bool Snap = false, bool Visible = true);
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
                return JsonSerializer.Deserialize<PanelSizes>(File.ReadAllText(LayoutPath)) ?? new();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { }
#endif
        return new();
    }

    /// <summary>Persists only the open workspace, never the collapsed welcome layout.</summary>
    private void SavePanels()
    {
#if !FORGE_EDITOR_TEST
        if (!LeftGrip.IsVisible) return;
        var cols = EditorLayoutGrid.ColumnDefinitions;
        var sizes = new PanelSizes(cols[0].Width.Value, cols[4].Width.Value,
            EditorLayoutGrid.RowDefinitions[2].Height.Value, _gridStep, _snapAlways, _showGrid);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LayoutPath)!);
            File.WriteAllText(LayoutPath, JsonSerializer.Serialize(sizes));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { Log(ex.Message); }
#endif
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
        var cols = EditorLayoutGrid.ColumnDefinitions;
        var rows = EditorLayoutGrid.RowDefinitions;
        LeftGrip.IsVisible = RightGrip.IsVisible = OutputGrip.IsVisible = open;
        cols[0].MinWidth = open ? 220 : 0;
        cols[4].MinWidth = open ? 255 : 0;
        cols[0].MaxWidth = 350;
        cols[4].MaxWidth = 380;
        rows[2].MinHeight = open ? 85 : 0;
        rows[2].MaxHeight = 310;
        cols[1].Width = cols[3].Width = rows[1].Height = new GridLength(open ? 6 : 0);
        cols[0].Width = new GridLength(open ? Math.Clamp(sizes.Left, 220, 350) : 0);
        cols[4].Width = new GridLength(open ? Math.Clamp(sizes.Right, 255, 380) : 0);
        rows[2].Height = new GridLength(open ? Math.Clamp(sizes.Bottom, 85, 310) : 0);
    }

    /// <summary>Restores the default workspace proportions from Settings.</summary>
    private void OnResetPanels(object? sender, RoutedEventArgs args) => ConfigurePanels(true, true);
}
