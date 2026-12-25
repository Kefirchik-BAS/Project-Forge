using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly StackPanel _spherePanel=new(){IsVisible=false,Margin=new Thickness(10,2)};
    private readonly CheckBox _sphereToggle=new(){Name="Physics3DSphereToggle"};
    private readonly TextBlock _sphereCenterLabel=new(),_sphereRadiusLabel=new();
    private readonly TextBox _sphereCenter=new(){Name="Physics3DSphereCenter",Text="0 0,8 0",MaxLength=64,Width=125};
    private readonly TextBox _sphereRadius=new(){Name="Physics3DSphereRadius",Text="1,8",MaxLength=16,Width=65};
    private readonly ComboBox _sphereFilter=new(){Name="Physics3DSphereFilter",MinWidth=110};
    private readonly TextBlock _sphereResult=new(){Name="Physics3DSphereResult",TextWrapping=TextWrapping.Wrap,FontSize=12};
    private bool _sphereReady;

    /// <summary>Create an optional editor-only live overlap inspector beneath the segment controls.</summary>
    private void BuildSphereInspector(StackPanel footer)
    {
        var row=new WrapPanel();
        foreach(var control in new Control[]{_sphereToggle,_sphereCenterLabel,_sphereCenter,_sphereRadiusLabel,_sphereRadius,_sphereFilter})
        {
            control.Margin=new Thickness(3);
            control.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;
            row.Children.Add(control);
        }
        _spherePanel.Children.Add(row);_spherePanel.Children.Add(_sphereResult);footer.Children.Add(_spherePanel);
        _sphereToggle.IsCheckedChanged+=(_,_)=>RefreshSphereInspector();
        _sphereCenter.TextChanged+=(_,_)=>RefreshSphereInspector();
        _sphereRadius.TextChanged+=(_,_)=>RefreshSphereInspector();
        _sphereFilter.SelectionChanged+=(_,_)=>RefreshSphereInspector();
        _spherePanel.GotFocus+=(_,_)=>_runtimeService.SetPreviewFocus(false);
        _spherePanel.LostFocus+=(_,_)=>_runtimeService.SetPreviewFocus(IsActive);
        _sphereReady=true;
    }

    /// <summary>Remove diagnostic controls from standalone gameplay entirely.</summary>
    private void DetachSphereInspector()
    {
        _sphereReady=false;
        if(_spherePanel.Parent is Panel parent)parent.Children.Remove(_spherePanel);
    }

    /// <summary>Keep entered coordinates and selected filter when the UI language changes.</summary>
    private void LocalizeSphereInspector()
    {
        if(!_sphereReady)return;
        _sphereToggle.Content=EditorLocalization.Get("Physics3DSphereToggle");
        _sphereCenterLabel.Text=EditorLocalization.Get("Physics3DSphereCenter");
        _sphereRadiusLabel.Text=EditorLocalization.Get("Physics3DSphereRadius");
        int selected=Math.Max(0,_sphereFilter.SelectedIndex);
        _sphereFilter.ItemsSource=new[]{EditorLocalization.Get("Physics3DSegmentAll"),EditorLocalization.Get("Physics3DSegmentStatic"),EditorLocalization.Get("Physics3DSegmentDynamic")};
        _sphereFilter.SelectedIndex=selected;
        RefreshSphereInspector();
    }

    /// <summary>Discard the transient query result on scene replacement.</summary>
    private void ResetSphereInspector()
    {
        _sphereToggle.IsChecked=false;_spherePanel.IsVisible=false;_sphereResult.Text="";
        if(_scene3DPreview is not null)_scene3DPreview.SphereProbe=null;
    }

    /// <summary>Accept only a bounded finite world radius, without grouping or exponent notation.</summary>
    internal static bool TryReadSphereRadius(string? text,out float radius)
    {
        radius=0;
        return text is {Length:>0 and <=16} &&
            float.TryParse(text.Replace(',','.'),NumberStyles.AllowLeadingSign|NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture,out radius)&&radius is >=.025f and <=100f;
    }

    /// <summary>Read actual Jolt colliders and display a bounded list and wire sphere without advancing the simulation.</summary>
    private void RefreshSphereInspector()
    {
        if(!_sphereReady)return;
        _spherePanel.IsVisible=SegmentPanelAvailable;
        var previous=_scene3DPreview?.SphereProbe;
        if(_scene3DPreview is not null)_scene3DPreview.SphereProbe=null;
        if(!_spherePanel.IsVisible||_sphereToggle.IsChecked!=true)
        {
            _sphereResult.Text="";
            if(previous.HasValue)_scene3DPreview?.InvalidateVisual();
            return;
        }
        if(!TryReadSegmentPoint(_sphereCenter.Text,out var center)||!TryReadSphereRadius(_sphereRadius.Text,out float radius)||
            _sphereFilter.SelectedIndex is <0 or >2)
            _sphereResult.Text=EditorLocalization.Get("Physics3DSphereInvalid");
        else
        {
            var mask=_sphereFilter.SelectedIndex switch{1=>Raycast3DMask.Static,2=>Raycast3DMask.Dynamic,_=>Raycast3DMask.All};
            if(!_runtimeService.TryQueryScene3DSphere(new SphereOverlap3DQuery(center,radius,mask),out var hits))
                _sphereResult.Text=EditorLocalization.Get("Physics3DSphereUnavailable");
            else
            {
                var ids=hits.Select(h=>h.Value).ToArray();
                _scene3DPreview!.SphereProbe=new(center,radius,ids);
                string names=string.Join(" · ",ids.Take(5).Select(id=>
                {
                    string name=_renderedScene3D.FirstOrDefault(p=>p.Id==id).Name??id.ToString("D");
                    return name.Length>32?name[..32]+"…":name;
                }));
                if(ids.Length>5)names+=" …";
                _sphereResult.Text=ids.Length==0?EditorLocalization.Get("Physics3DSphereEmpty"):
                    EditorLocalization.Format("Physics3DSphereHits",ids.Length,names);
            }
        }
        _scene3DPreview?.InvalidateVisual();
    }

    /// <summary>Keep typing and filter navigation out of physical game input.</summary>
    private bool IsSphereInput(KeyEventArgs e)=>_spherePanel.IsVisible&&e.Source is Visual source&&
        (source==_spherePanel||_spherePanel.IsVisualAncestorOf(source));
}

/// <summary>Transient sphere geometry and live collider identities for the software viewport.</summary>
internal readonly record struct Scene3DSphereProbe(Vector3 Center,float Radius,Guid[] Hits);
