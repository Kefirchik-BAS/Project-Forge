using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

/// <summary>Editor-only, non-consuming readback of one persistent native 3D constraint.</summary>
internal sealed partial class RuntimePreviewWindow
{
    private readonly StackPanel _joint3DPanel=new(){Name="Physics3DJointPanel",IsVisible=false,Margin=new Thickness(10,2)};
    private readonly CheckBox _joint3DToggle=new(){Name="Physics3DJointToggle"};
    private readonly ComboBox _joint3DChoice=new(){Name="Physics3DJointChoice",MinWidth=180,MaxWidth=390};
    private readonly TextBlock _joint3DResult=new(){Name="Physics3DJointResult",TextWrapping=Avalonia.Media.TextWrapping.Wrap,FontSize=12};
    private bool _joint3DReady,_joint3DUpdating,_joint3DChoicesLoaded;

    /// <summary>Create controls only once and exclude their input from physical keys.</summary>
    private void BuildJointInspector3D(StackPanel footer)
    {
        var row=new WrapPanel();
        foreach(var control in new Control[]{_joint3DToggle,_joint3DChoice})
        {
            control.Margin=new Thickness(3);control.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;row.Children.Add(control);
        }
        _joint3DPanel.Children.Add(row);_joint3DPanel.Children.Add(_joint3DResult);footer.Children.Add(_joint3DPanel);
        _joint3DToggle.IsCheckedChanged+=(_,_)=>RefreshJointInspector3D();
        _joint3DChoice.SelectionChanged+=(_,_)=>RefreshJointInspector3D();
        _joint3DPanel.GotFocus+=(_,_)=>_runtimeService.SetPreviewFocus(false);
        _joint3DPanel.LostFocus+=(_,_)=>_runtimeService.SetPreviewFocus(IsActive);
        _joint3DReady=true;
    }

    /// <summary>Remove controls entirely from an exported game.</summary>
    private void DetachJointInspector3D()
    {
        _joint3DReady=false;ClearJointProbe3D();
        if(_joint3DPanel.Parent is Panel parent)parent.Children.Remove(_joint3DPanel);
    }

    /// <summary>Refresh localized label and current real solver result without advancing time.</summary>
    private void LocalizeJointInspector3D()
    {
        if(!_joint3DReady)return;
        _joint3DToggle.Content=EditorLocalization.Get("Physics3DJointToggle");
        ToolTip.SetTip(_joint3DToggle,EditorLocalization.Get("Physics3DJointHelp"));
        RefreshJointInspector3D();
    }

    /// <summary>Discard previous owner UUIDs and the native sample on scene change.</summary>
    private void ResetJointInspector3D()
    {
        _joint3DUpdating=true;_joint3DChoicesLoaded=false;
        _joint3DToggle.IsChecked=false;_joint3DChoice.ItemsSource=null;
        _joint3DPanel.IsVisible=false;_joint3DResult.Text="";ClearJointProbe3D();
        _joint3DUpdating=false;
    }

    /// <summary>Clear the native overlay whenever the panel is inactive or its sample is unavailable.</summary>
    private void ClearJointProbe3D()
    {
        if(_scene3DPreview is {LiveJointProbe:not null} canvas){canvas.LiveJointProbe=null;canvas.InvalidateVisual();}
    }

    /// <summary>Read only the selected scene-owned joint while F8 is visible; never infer length from transforms.</summary>
    private void RefreshJointInspector3D()
    {
        if(!_joint3DReady||_joint3DUpdating)return;
        _joint3DPanel.IsVisible=!_gameMode&&PhysicsVisible&&_nativeHost?.IsVisible!=true&&_renderedScene3D.Any(p=>p.Joint.HasValue);
        _joint3DChoice.IsEnabled=_joint3DPanel.IsVisible&&_joint3DToggle.IsChecked==true;
        if(!_joint3DChoice.IsEnabled){_joint3DResult.Text="";ClearJointProbe3D();return;}
        if(!_joint3DChoicesLoaded)
        {
            _joint3DUpdating=true;_joint3DChoicesLoaded=true;
            _joint3DChoice.ItemsSource=_renderedScene3D.Where(p=>p.Joint.HasValue).OrderBy(p=>p.Name,StringComparer.OrdinalIgnoreCase).ThenBy(p=>p.Id)
                .Select(p=>new ComboBoxItem{Tag=p.Id,Content=p.Name+" ↔ "+_renderedScene3D.First(t=>t.Id==p.Joint!.Value.Target).Name+" · "+p.Id.ToString("N")[..8]}).ToArray();
            _joint3DChoice.SelectedIndex=0;_joint3DUpdating=false;
        }
        if((_joint3DChoice.SelectedItem as ComboBoxItem)?.Tag is not Guid owner||
            _renderedScene3D.FirstOrDefault(p=>p.Id==owner) is not {Joint:{ } authored} item)
        {_joint3DResult.Text=EditorLocalization.Get("Physics3DJointMissing");ClearJointProbe3D();return;}
        var target=_renderedScene3D.FirstOrDefault(p=>p.Id==authored.Target);
        if(!item.Enabled||!target.Enabled)
        {_joint3DResult.Text=EditorLocalization.Get("Physics3DJointDisabled");ClearJointProbe3D();return;}
        if(!_runtimeService.TryReadAuthoredJoint3D(owner,out var state))
        {_joint3DResult.Text=EditorLocalization.Get("Physics3DJointMissing");ClearJointProbe3D();return;}
        _joint3DResult.Text=EditorLocalization.Format("Physics3DJointResult",
            EditorLocalization.Get(state.Hertz==0?"Scene3DJointRigid":"Scene3DJointSpringLabel"),state.CurrentLength,state.RestLength,
            state.CurrentLength-state.RestLength,state.Hertz,state.DampingRatio);
        if(_scene3DPreview is { } preview&&preview.LiveJointProbe!=state)
        {preview.LiveJointProbe=state;preview.InvalidateVisual();}
    }

    /// <summary>Keep joint inspector navigation from becoming game movement or graph input.</summary>
    private bool IsJointInput3D(KeyEventArgs e)=>_joint3DPanel.IsVisible&&e.Source is Visual source&&
        (source==_joint3DPanel||_joint3DPanel.IsVisualAncestorOf(source));
}
