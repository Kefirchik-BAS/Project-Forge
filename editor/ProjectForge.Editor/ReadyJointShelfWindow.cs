using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Private comparison of serialized draft parameters with ready values. No runtime/scene access.</summary>
internal sealed class ReadyJointShelfWindow:Window
{
    internal sealed record Draft(string Target,string? Ax,string? Ay,string? Bx,string? By,string? Length,bool Spring,string? Hertz,string? Damping,bool Collision);
    private readonly Draft _draft;
    private readonly bool? _locked;
    private readonly double _distance;
    private readonly TextBox _search=new(){Name="ReadyJointSearch",MaxLength=128};
    private readonly ComboBox _kind=new(){Name="ReadyJointKind"};
    private readonly ListBox _list=new(){Name="ReadyJointList"};
    private readonly Button _use=new(){Name="ReadyJointUse",IsDefault=true,IsEnabled=false};
    private readonly TextBlock _count=new(){Opacity=.8};
    private readonly TextBlock _selected=new(){TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
    private readonly TextBlock _before=new(){Name="ReadyJointBefore",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _after=new(){Name="ReadyJointAfter",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _warning=new(){Name="ReadyJointWarning",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
    private static string T(string key)=>EditorLocalization.Get(key);
    private static string N(double value)=>ReadyJointProfiles.Number(value);
    private static string Kind(bool spring)=>T(spring?"ReadyJointSpring":"ReadyJointRigid");

    internal ReadyJointShelfWindow(Draft draft,bool? locked,double anchorDistance)
    {
        _draft=draft;_locked=locked;_distance=anchorDistance;
        Title=T("ReadyJointTitle");Width=850;Height=620;MinWidth=650;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search.PlaceholderText=T("PrototypeGallerySearch");
        _kind.ItemsSource=new[]{T("ReadyJointAll"),T("ReadyJointRigid"),T("ReadyJointSpring")};
        _kind.SelectedIndex=locked is null?0:locked.Value?2:1;
        _kind.IsEnabled=locked is null;
        _list.ItemTemplate=new FuncDataTemplate<ReadyJointProfiles.Entry>((p,_)=>p is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(4),Children={
                new TextBlock{Text=p.ToString(),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=p.Description,FontSize=11,Opacity=.75,TextWrapping=TextWrapping.Wrap}}});
        _use.Content=T("ReadyJointUse");_use.Classes.Add("primary");
        var cancel=new Button{Name="ReadyJointCancel",Content=T("Cancel"),IsCancel=true};
        var filters=new StackPanel{Spacing=5,Children={_search,_kind}};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_use}};
        var details=new StackPanel{Spacing=8,Children={
            StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={new TextBlock{Text=T("ReadyJointBeforeTitle"),FontWeight=FontWeight.SemiBold},_before}}),
            StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={new TextBlock{Text=T("ReadyJointAfterTitle"),FontWeight=FontWeight.SemiBold},_after,_warning}})}};
        Content=StudioAssetCatalog.Build(this,Title,new TextBlock{Text=T("ReadyJointHelp"),TextWrapping=TextWrapping.Wrap},
            _search,filters,_list,_count,_selected,details,actions,"StudioReadyJoint");
        _before.Text=EditorLocalization.Format("ReadyJointAnchorDistance",N(_distance))+"\n"+draft.Target+"\n"+
            EditorLocalization.Format("ReadyJointValues",Kind(draft.Spring),draft.Length??"",draft.Hertz??"",draft.Damping??"");
        _search.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Refresh();};
        _kind.SelectionChanged+=(_,_)=>Refresh();
        _list.SelectionChanged+=(_,_)=>Render();
        _use.Click+=(_,_)=>{if(Selection() is {} p&&p.LengthAt(_distance).HasValue)Close(p);else Refresh();};
        cancel.Click+=(_,_)=>Close(null);Opened+=(_,_)=>_search.Focus();Refresh();
    }

    /// <summary>Limit to the parent kind lock, then search localized names, descriptions and stable IDs.</summary>
    private ReadyJointProfiles.Entry[] Rows()
    {
        var words=(_search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        return ReadyJointProfiles.Compatible(_locked)
            .Where(p=>_kind.SelectedIndex<=0||p.Spring==(_kind.SelectedIndex==2))
            .Where(p=>words.All(word=>p.Id.Contains(word,StringComparison.OrdinalIgnoreCase)||
                p.ToString().Contains(word,StringComparison.OrdinalIgnoreCase)||p.Description.Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
    }
    private ReadyJointProfiles.Entry? Selection()=>_list.SelectedItem is ReadyJointProfiles.Entry p&&Rows().Contains(p)?p:null;
    private void Refresh()
    {
        var old=(_list.SelectedItem as ReadyJointProfiles.Entry)?.Id;
        var rows=Rows();_list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(p=>p.Id==old)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("ReadyJointCount",rows.Length,ReadyJointProfiles.Compatible(_locked).Count());Render();
    }
    /// <summary>Show the exact values that the parent will receive; rigid settings leave dormant text untouched.</summary>
    private void Render()
    {
        var p=Selection();var length=p?.LengthAt(_distance);
        _use.IsEnabled=p is not null&&length.HasValue;
        _selected.Text=p?.ToString()??T("PrototypeGalleryNoResults");_after.Text="";_warning.Text="";
        if(p is null)return;
        if(!length.HasValue){_warning.Text=T("ReadyJointRange");return;}
        _after.Text=EditorLocalization.Format("ReadyJointValues",Kind(p.Spring),N(length.Value),
            p.Hertz is double h?N(h):_draft.Hertz??"",p.Damping is double d?N(d):_draft.Damping??"")+"\n"+
            EditorLocalization.Format("ReadyJointFactor",N(p.LengthFactor))+"\n"+T("ReadyJointPreserved");
    }
}
