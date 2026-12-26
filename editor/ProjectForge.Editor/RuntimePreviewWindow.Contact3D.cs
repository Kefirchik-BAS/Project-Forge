using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly StackPanel _contactPanel=new(){Name="Physics3DContactPanel",IsVisible=false,Margin=new Thickness(10,2)};
    private readonly CheckBox _contactToggle=new(){Name="Physics3DContactToggle"};
    private readonly ComboBox _contactBody=new(){Name="Physics3DContactBody",MinWidth=180,MaxWidth=340};
    private readonly TextBlock _contactResult=new(){Name="Physics3DContactResult",TextWrapping=TextWrapping.Wrap,FontSize=12};
    private (Guid Id,string Name)[] _contactChoices=[];
    private bool _contactReady,_contactUpdating;

    /// <summary>Build a read-only last-solve contact inspector for the editor software preview.</summary>
    private void BuildContactInspector(StackPanel footer)
    {
        var row=new WrapPanel();
        foreach(var control in new Control[]{_contactToggle,_contactBody})
        {
            control.Margin=new Thickness(3);
            control.VerticalAlignment=Avalonia.Layout.VerticalAlignment.Center;
            row.Children.Add(control);
        }
        _contactPanel.Children.Add(row);_contactPanel.Children.Add(_contactResult);footer.Children.Add(_contactPanel);
        _contactToggle.IsCheckedChanged+=(_,_)=>RefreshContactInspector();
        _contactBody.SelectionChanged+=(_,_)=>{if(!_contactUpdating)RefreshContactInspector();};
        _contactPanel.GotFocus+=(_,_)=>_runtimeService.SetPreviewFocus(false);
        _contactPanel.LostFocus+=(_,_)=>_runtimeService.SetPreviewFocus(IsActive);
        _contactReady=true;
    }

    /// <summary>Remove editor diagnostics from the standalone game controls entirely.</summary>
    private void DetachContactInspector()
    {
        _contactReady=false;
        if(_contactPanel.Parent is Panel parent)parent.Children.Remove(_contactPanel);
    }

    /// <summary>Localize the inspector and explicitly describe the sleeping/last-step semantics.</summary>
    private void LocalizeContactInspector()
    {
        if(!_contactReady)return;
        _contactToggle.Content=EditorLocalization.Get("Physics3DContactToggle");
        ToolTip.SetTip(_contactToggle,EditorLocalization.Get("Physics3DContactHelp"));
        ToolTip.SetTip(_contactBody,EditorLocalization.Get("Physics3DContactHelp"));
        RefreshContactInspector();
    }

    /// <summary>Drop all previous-scene identities and probe geometry.</summary>
    private void ResetContactInspector()
    {
        _contactUpdating=true;
        _contactToggle.IsChecked=false;_contactChoices=[];_contactBody.ItemsSource=null;
        _contactPanel.IsVisible=false;_contactResult.Text="";
        if(_scene3DPreview is not null)_scene3DPreview.ContactProbe=null;
        _contactUpdating=false;
    }

    /// <summary>Keep the selected UUID stable between steps; query only one enabled physical body.</summary>
    private void RefreshContactInspector()
    {
        if(!_contactReady||_contactUpdating)return;
        _contactPanel.IsVisible=SegmentPanelAvailable;
        var previous=_scene3DPreview?.ContactProbe;
        if(_scene3DPreview is not null)_scene3DPreview.ContactProbe=null;
        if(!_contactPanel.IsVisible||_contactToggle.IsChecked!=true)
        {
            _contactBody.IsEnabled=false;_contactResult.Text="";
            if(previous.HasValue)_scene3DPreview?.InvalidateVisual();
            return;
        }
        _contactBody.IsEnabled=true;
        var choices=_renderedScene3D.Where(p=>p.Enabled&&p.Body.HasValue)
            .Select(p=>(p.Id,p.Name)).OrderBy(p=>p.Name,StringComparer.OrdinalIgnoreCase).ThenBy(p=>p.Id).ToArray();
        if(!_contactChoices.SequenceEqual(choices))
        {
            var selected=(_contactBody.SelectedItem as ComboBoxItem)?.Tag as Guid?;
            _contactUpdating=true;_contactChoices=choices;
            var rows=choices.Select(p=>new ComboBoxItem{Tag=p.Id,Content=p.Name+" · "+p.Id.ToString("N")[..8]}).ToArray();
            _contactBody.ItemsSource=rows;_contactBody.SelectedItem=rows.FirstOrDefault(row=>Equals(row.Tag,selected))??rows.FirstOrDefault();
            _contactUpdating=false;
        }
        if((_contactBody.SelectedItem as ComboBoxItem)?.Tag is not Guid id||
            !_runtimeService.TryQueryScene3DLastStepContacts(new Scene3DObjectId(id),out var hits))
            _contactResult.Text=EditorLocalization.Get("Physics3DContactUnavailable");
        else
        {
            var ids=hits.Select(h=>h.Value).ToArray();
            _scene3DPreview!.ContactProbe=new(id,ids);
            string names=string.Join(" · ",ids.Take(5).Select(other=>
            {
                string name=_renderedScene3D.FirstOrDefault(p=>p.Id==other).Name??other.ToString("D");
                return name.Length>32?name[..32]+"…":name;
            }));
            if(ids.Length>5)names+=" …";
            _contactResult.Text=ids.Length==0?EditorLocalization.Get("Physics3DContactEmpty"):
                EditorLocalization.Format("Physics3DContactHits",ids.Length,names);
        }
        _scene3DPreview?.InvalidateVisual();
    }

    /// <summary>Keep the diagnostic controls' keyboard navigation out of game input.</summary>
    private bool IsContactInput(KeyEventArgs e)=>_contactPanel.IsVisible&&e.Source is Visual source&&
        (source==_contactPanel||_contactPanel.IsVisualAncestorOf(source));
}

/// <summary>Transient selected collider and its last-solve counterpart identities.</summary>
internal readonly record struct Scene3DContactProbe(Guid Source,Guid[] Hits);
