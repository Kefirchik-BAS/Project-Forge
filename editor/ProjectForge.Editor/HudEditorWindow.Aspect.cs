using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using Avalonia.Layout;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    private readonly ComboBox _hudAspect = new() { Name = "HudPreviewAspect", Width = 94 };
    private readonly ComboBox _hudSnapStep = new() { Name = "HudStudioSnapStep", Width = 66 };
    private ToggleButton[] _hudAspectButtons = [];
    private readonly StackPanel _hudAspectQuick = new() { Name="HudStudioAspectQuick", Orientation=Orientation.Horizontal, Spacing=3, IsVisible=false };
    private static readonly int[] HudSnapSteps = [1, 4, 8, 10, 16, 32];
    private bool _changingHudSnapStep;
    private int _hudSnapIndex = 3;
    private Grid? _hudAspectHost, _hudAspectViewport;
    private readonly Border _hudAspectOutline = new() { Name = "HudPreviewAspectOutline", IsVisible = false,
        IsHitTestVisible = false, BorderBrush = new SolidColorBrush(Color.Parse("#6B8097")), BorderThickness = new Thickness(1) };
    private static readonly IBrush HudAspectSurround = new SolidColorBrush(Color.Parse("#121721"));
    private static readonly IBrush HudAspectInterior = new SolidColorBrush(Color.Parse("#141B26"));
    private int _hudAspectIndex;
    private bool _changingHudAspect;
    private static readonly double[] HudAspectRatios = [0, 16d / 9, 4d / 3, 21d / 9, 9d / 16];

    /// <summary>Separate view-only aspect choices beneath the preview from grid controls above. Auto preserves the full preview surface.</summary>
    private Control BuildHudAspectToolbar(CheckBox snap,out Control aspectFooter)
    {
        _hudAspect.ItemsSource = new[] { T("HudAspectAuto"), "16:9", "4:3", "21:9", "9:16" };
        _hudAspect.SelectedIndex = 0;
        ToolTip.SetTip(_hudAspect, T("HudAspectHelp"));
        Avalonia.Automation.AutomationProperties.SetName(_hudAspect, T("HudAspectName"));
        snap.Content = new TextBlock { Text = T("HudStudioSnapShort"), TextWrapping = TextWrapping.Wrap };
        ToolTip.SetTip(snap, T("HudSnapHelp"));
        Avalonia.Automation.AutomationProperties.SetName(snap, T("HudSnap"));
        _hudSnapStep.ItemsSource = HudSnapSteps.Select(value => value + " px").ToArray();
        _hudSnapStep.SelectedIndex = _hudSnapIndex;
        ToolTip.SetTip(_hudSnapStep, T("HudStudioSnapStepHelp"));
        Avalonia.Automation.AutomationProperties.SetName(_hudSnapStep, T("HudStudioSnapStep"));
        _hudSnapStep.SelectionChanged += (_, _) =>
        {
            if (_changingHudSnapStep) return;
            if (_manipulation.GestureActive || _hudSnapStep.SelectedIndex < 0 || _hudSnapStep.SelectedIndex >= HudSnapSteps.Length)
            {
                _changingHudSnapStep = true;
                try { _hudSnapStep.SelectedIndex = _hudSnapIndex; }
                finally { _changingHudSnapStep = false; }
                return;
            }
            _hudSnapIndex = _hudSnapStep.SelectedIndex;
            _manipulation.SnapStep = HudSnapSteps[_hudSnapIndex];
        };
        // All formats are one click away on a roomy canvas; narrow panels retain the native selector.
        // Both surfaces change the same view-only index, including navigation from the geometry audit.
        var labels = new[] { T("HudAspectAuto"), "16:9", "4:3", "21:9", "9:16" };
        _hudAspectButtons=labels.Select((label,index)=>
        {
            var button=new ToggleButton {Name="HudStudioAspect"+index,Tag=index,Content=label,
                FontSize=11,MinWidth=37,Padding=new Thickness(5,3),HorizontalContentAlignment=HorizontalAlignment.Center};
            button.Classes.Add("studio-mode");
            ToolTip.SetTip(button,T("HudAspectName")+" · "+label+"\n"+T("HudAspectHelp"));
            Avalonia.Automation.AutomationProperties.SetName(button,T("HudAspectName")+" · "+label);
            button.Click+=(_,_)=>{
                if(!_manipulation.GestureActive)_hudAspect.SelectedIndex=index;
                SyncHudAspectButtons();
            };
            _hudAspectQuick.Children.Add(button);
            return button;
        }).ToArray();
        SyncHudAspectButtons();
        var aspectHost=new Grid { HorizontalAlignment=HorizontalAlignment.Center, Children={_hudAspect,_hudAspectQuick} };
        var formats = new Grid { Name="HudStudioAspectToolbar", Children={aspectHost}, MinHeight=28 };
        aspectFooter=formats;
        var tools = new Grid { Name="HudStudioSnapToolbar", ColumnDefinitions = new("*,Auto"), ColumnSpacing = 4,
            Children = { snap, _hudSnapStep } };
        Grid.SetColumn(_hudSnapStep, 1);
        // Measure the full footer, not the centered group, so narrow mode never feeds back into the available width.
        formats.SizeChanged+=(_,_)=>{
            bool quick=formats.Bounds.Width>=382;
            _hudAspectQuick.IsVisible=quick;
            _hudAspect.IsVisible=!quick;
        };
        _hudAspect.SelectionChanged += (_, _) =>
        {
            if (_changingHudAspect) return;
            if (_manipulation.GestureActive || _hudAspect.SelectedIndex < 0 || _hudAspect.SelectedIndex >= HudAspectRatios.Length)
            {
                _changingHudAspect = true;
                try { _hudAspect.SelectedIndex = _hudAspectIndex; }
                finally { _changingHudAspect = false; }
                SyncHudAspectButtons();
                return;
            }
            _hudAspectIndex = _hudAspect.SelectedIndex;
            SyncHudAspectButtons();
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

    /// <summary>Synchronize direct choices with the native selector, including gesture rejection and audit navigation.</summary>
    private void SyncHudAspectButtons()
    {
        for(int i=0;i<_hudAspectButtons.Length;i++)
        {
            _hudAspectButtons[i].IsChecked=i==_hudAspectIndex;
            _hudAspectButtons[i].IsEnabled=!_manipulation.GestureActive;
        }
    }

    private void RefreshHudAspectAvailability()
    {
        _hudAspect.IsEnabled = _hudSnapStep.IsEnabled = !_manipulation.GestureActive;
        SyncHudAspectButtons();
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
