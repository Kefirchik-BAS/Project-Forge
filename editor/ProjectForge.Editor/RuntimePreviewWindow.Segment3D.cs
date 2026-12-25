using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly StackPanel _segmentPanel=new() {IsVisible=false,Margin=new Thickness(10,2)};
    private readonly CheckBox _segmentToggle=new() {Name="Physics3DSegmentToggle"};
    private readonly TextBlock _segmentStartLabel=new(),_segmentEndLabel=new();
    private readonly TextBox _segmentStart=new() {Name="Physics3DSegmentStart",Text="0 5 0",MaxLength=64,Width=125};
    private readonly TextBox _segmentEnd=new() {Name="Physics3DSegmentEnd",Text="0 -1 0",MaxLength=64,Width=125};
    private readonly ComboBox _segmentFilter=new() {Name="Physics3DSegmentFilter",MinWidth=110};
    private readonly TextBlock _segmentResult=new() {Name="Physics3DSegmentResult",TextWrapping=TextWrapping.Wrap,FontSize=12};
    private bool _segmentReady;

    private bool SegmentPanelAvailable=> !_gameMode && PhysicsVisible && _nativeHost?.IsVisible!=true &&
        _scene3DPreview is not null && _renderedScene3D.Any(p=>p.Enabled && p.Body.HasValue);

    /// <summary>Build an editor-only, non-persistent geometry inspection panel beneath F8 diagnostics.</summary>
    private void BuildSegmentInspector(StackPanel footer)
    {
        var row=new WrapPanel();
        foreach(var control in new Control[]{_segmentToggle,_segmentStartLabel,_segmentStart,_segmentEndLabel,_segmentEnd,_segmentFilter})
        {
            control.Margin=new Thickness(3);
            control.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;
            row.Children.Add(control);
        }
        _segmentPanel.Children.Add(row);
        _segmentPanel.Children.Add(_segmentResult);
        footer.Children.Add(_segmentPanel);
        _segmentFilter.SelectedIndex=0;
        _segmentToggle.IsCheckedChanged+=(_,_)=>RefreshSegmentInspector();
        _segmentStart.TextChanged+=(_,_)=>RefreshSegmentInspector();
        _segmentEnd.TextChanged+=(_,_)=>RefreshSegmentInspector();
        _segmentFilter.SelectionChanged+=(_,_)=>RefreshSegmentInspector();
        // Editing text or changing a filter must not fire physical input or leave held movement keys active.
        _segmentPanel.GotFocus+=(_,_)=>_runtimeService.SetPreviewFocus(false);
        _segmentPanel.LostFocus+=(_,_)=>_runtimeService.SetPreviewFocus(IsActive);
        _segmentReady=true;
    }

    /// <summary>Standalone gameplay has no editor diagnostic controls in its visual or keyboard tree.</summary>
    private void DetachSegmentInspector()
    {
        _segmentReady=false;
        if(_segmentPanel.Parent is Panel parent)parent.Children.Remove(_segmentPanel);
    }

    /// <summary>Keep the current numeric filter while switching language.</summary>
    private void LocalizeSegmentInspector()
    {
        if(!_segmentReady)return;
        _segmentToggle.Content=EditorLocalization.Get("Physics3DSegmentToggle");
        _segmentStartLabel.Text=EditorLocalization.Get("Physics3DSegmentStart");
        _segmentEndLabel.Text=EditorLocalization.Get("Physics3DSegmentEnd");
        int selected=Math.Max(0,_segmentFilter.SelectedIndex);
        _segmentFilter.ItemsSource=new[]{EditorLocalization.Get("Physics3DSegmentAll"),EditorLocalization.Get("Physics3DSegmentStatic"),EditorLocalization.Get("Physics3DSegmentDynamic")};
        _segmentFilter.SelectedIndex=selected;
        RefreshSegmentInspector();
    }

    /// <summary>Clear the query on scene replacement to avoid using stale spatial context.</summary>
    private void ResetSegmentInspector()
    {
        _segmentToggle.IsChecked=false;
        _segmentPanel.IsVisible=false;
        _segmentResult.Text="";
        if(_scene3DPreview is not null)_scene3DPreview.SegmentProbe=null;
    }

    /// <summary>Parse three space-separated metre coordinates with either dot or comma decimals, no grouping.</summary>
    internal static bool TryReadSegmentPoint(string? text,out Vector3 point)
    {
        point=default;
        if(text is null || text.Length>64)return false;
        var parts=text.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        if(parts.Length!=3)return false;
        Span<float> values=stackalloc float[3];
        for(int i=0;i<3;i++)
            if(!float.TryParse(parts[i].Replace(',','.'),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out values[i]) || !float.IsFinite(values[i]) || Math.Abs(values[i])>1000)return false;
        point=new(values[0],values[1],values[2]);
        return true;
    }

    /// <summary>Update the nearest real geometry intersection at the current simulation state, even while paused.</summary>
    private void RefreshSegmentInspector()
    {
        if(!_segmentReady)return;
        _segmentPanel.IsVisible=SegmentPanelAvailable;
        var previous=_scene3DPreview?.SegmentProbe;
        if(_scene3DPreview is not null)_scene3DPreview.SegmentProbe=null;
        if(!_segmentPanel.IsVisible || _segmentToggle.IsChecked!=true)
        {
            _segmentResult.Text="";
            if(previous.HasValue)_scene3DPreview?.InvalidateVisual();
            return;
        }
        else if(!TryReadSegmentPoint(_segmentStart.Text,out var start) || !TryReadSegmentPoint(_segmentEnd.Text,out var end) ||
            Vector3.DistanceSquared(start,end)<1e-8f || _segmentFilter.SelectedIndex is <0 or >2)
        {
            _segmentResult.Text=EditorLocalization.Get("Physics3DSegmentInvalid");
        }
        else if(!_runtimeService.TryQueryScene3DSegment(start,end,_segmentFilter.SelectedIndex switch {1=>1u,2=>2u,_=>3u},null,out var hit))
        {
            _segmentResult.Text=EditorLocalization.Get("Physics3DSegmentUnavailable");
        }
        else
        {
            _scene3DPreview!.SegmentProbe=new(start,end,hit);
            _segmentResult.Text=hit.Entity is Guid id
                ? EditorLocalization.Format("Physics3DSegmentHit",_renderedScene3D.First(p=>p.Id==id).Name,hit.Fraction*100,FormatSegmentPoint(hit.Point),FormatSegmentPoint(hit.Normal))
                : EditorLocalization.Get("Physics3DSegmentMiss");
        }
        _scene3DPreview?.InvalidateVisual();
    }

    /// <summary>Use a compact metre/normal display that matches the active locale.</summary>
    private static string FormatSegmentPoint(Vector3 p)=>$"{p.X:0.00}; {p.Y:0.00}; {p.Z:0.00}";

    /// <summary>Prevent routed physical inputs while the query controls own keyboard focus.</summary>
    private bool IsSegmentInput(KeyEventArgs e)=>_segmentPanel.IsVisible && e.Source is Visual source &&
        (source==_segmentPanel || _segmentPanel.IsVisualAncestorOf(source));
}

/// <summary>Transient geometry result consumed by the software viewport; not part of scene data.</summary>
internal readonly record struct Scene3DSegmentProbe(Vector3 Start,Vector3 End,Scene3DSegmentHit Hit);
