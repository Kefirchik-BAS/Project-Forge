using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Layout;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    private readonly ComboBox _hudAspect = new() { Name = "HudPreviewAspect", Width = 108 };
    private Grid? _hudAspectHost, _hudAspectViewport;
    private readonly Border _hudAspectOutline = new() { Name = "HudPreviewAspectOutline", IsVisible = false,
        IsHitTestVisible = false, BorderBrush = new SolidColorBrush(Color.Parse("#6B8097")), BorderThickness = new Thickness(1) };
    private static readonly IBrush HudAspectSurround = new SolidColorBrush(Color.Parse("#121721"));
    private static readonly IBrush HudAspectInterior = new SolidColorBrush(Color.Parse("#202635"));
    private int _hudAspectIndex;
    private bool _changingHudAspect;
    private static readonly double[] HudAspectRatios = [0, 16d / 9, 4d / 3, 21d / 9, 9d / 16];

    /// <summary>One view-only selector alongside the normal grid snap. Auto preserves the full existing preview surface.</summary>
    private Control BuildHudAspectToolbar(CheckBox snap)
    {
        _hudAspect.ItemsSource = new[] { T("HudAspectAuto"), "16:9", "4:3", "21:9", "9:16" };
        _hudAspect.SelectedIndex = 0;
        ToolTip.SetTip(_hudAspect, T("HudAspectHelp"));
        Avalonia.Automation.AutomationProperties.SetName(_hudAspect, T("HudAspectName"));
        // Preserve the full snap caption even at the HUD editor's minimum width.
        snap.Content = new TextBlock { Text = T("HudSnap"), TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        ToolTip.SetTip(snap, T("HudSnapHelp"));
        var tools = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 4, Children = { snap, _hudAspect } };
        Grid.SetColumn(_hudAspect, 1);
        _hudAspect.SelectionChanged += (_, _) =>
        {
            if (_changingHudAspect) return;
            if (_manipulation.GestureActive || _hudAspect.SelectedIndex < 0 || _hudAspect.SelectedIndex >= HudAspectRatios.Length)
            {
                _changingHudAspect = true;
                try { _hudAspect.SelectedIndex = _hudAspectIndex; }
                finally { _changingHudAspect = false; }
                return;
            }
            _hudAspectIndex = _hudAspect.SelectedIndex;
            FitHudAspect();
        };
        return tools;
    }

    /// <summary>Both real HUD controls and their authoring handles occupy the same centered, clipped viewport.</summary>
    private void ConfigureHudAspect(Grid host, Grid viewport)
    {
        _hudAspectHost = host; _hudAspectViewport = viewport;
        // A passive overlay, not a Border wrapping the viewport: the one-pixel outline never
        // changes arrangement, real HUD dimensions or the manipulation layer's input coordinates.
        viewport.Children.Add(_hudAspectOutline);
        host.SizeChanged += (_, _) => FitHudAspect();
        FitHudAspect();
    }

    private void RefreshHudAspectAvailability()
    {
        _hudAspect.IsEnabled = !_manipulation.GestureActive;
        if (_hudAspect.IsEnabled) FitHudAspect();
    }

    /// <summary>Fit a ratio to the measured host without changing the authored reference canvas or any HUD element.</summary>
    private void FitHudAspect()
    {
        if (_hudAspectHost is not { } host || _hudAspectViewport is not { } viewport || _manipulation.GestureActive) return;
        var ratio = HudAspectRatios[_hudAspectIndex];
        _hudAspectOutline.IsVisible = ratio != 0;
        host.Background = ratio == 0 ? null : HudAspectSurround;
        viewport.Background = ratio == 0 ? null : HudAspectInterior;
        if (ratio == 0)
        {
            viewport.Width = viewport.Height = double.NaN;
            viewport.HorizontalAlignment = HorizontalAlignment.Stretch;
            viewport.VerticalAlignment = VerticalAlignment.Stretch;
            return;
        }
        double width = host.Bounds.Width, height = host.Bounds.Height;
        if (width <= 0 || height <= 0 || !double.IsFinite(width) || !double.IsFinite(height)) return;
        width = Math.Min(width, height * ratio); height = width / ratio;
        viewport.HorizontalAlignment = HorizontalAlignment.Center;
        viewport.VerticalAlignment = VerticalAlignment.Center;
        // Real Avalonia layout (not a scaled screenshot): HudLayout uses these actual bounds.
        viewport.Width = width; viewport.Height = height;
    }
}
