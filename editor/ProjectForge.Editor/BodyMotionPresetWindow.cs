using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Review the exact editable body values before replacing only the inspector's motion draft.</summary>
internal sealed class BodyMotionPresetWindow : Window
{
    private readonly TextBlock _detail=new(){Name="BodyProfileDetails",TextWrapping=TextWrapping.Wrap};
    private readonly ListBox _list=new(){Name="BodyProfileList"};
    private readonly TextBox _search=new(){Name="BodyProfileSearch",MaxLength=128};
    private readonly ComboBox _filter=new(){Name="BodyProfileFilter",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly TextBlock _count=new(){Name="BodyProfileCount",Opacity=.8};
    private readonly TextBlock _selected=new(){Name="BodyProfileSelected",FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
    private readonly Button _choose=new(){Name="BodyProfileChoose",Content=EditorLocalization.Get("BodyProfileChoose"),IsEnabled=false};

    internal BodyMotionPresetWindow(string objectName)
    {
        Name="BodyProfileWindow";Title=T("BodyProfileTitle");Width=850;Height=585;MinWidth=620;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search.PlaceholderText=T("PrototypeGallerySearch");
        _filter.ItemsSource=new[]{T("BodyProfileFilterAll"),T("BodyProfileFilterGravity"),T("BodyProfileFilterNoGravity"),
            T("BodyProfileFilterPlatform"),T("BodyProfileFilterLocked")};_filter.SelectedIndex=0;
        _list.ItemTemplate=new FuncDataTemplate<BodyMotionPresets.Entry>((entry,_)=>entry is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(4),Children={
                new TextBlock{Text=entry.ToString(),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=entry.Description,Opacity=.68,FontSize=11,TextWrapping=TextWrapping.Wrap}}});
        _choose.Classes.Add("primary");
        var cancel=new Button{Name="BodyProfileCancel",Content=T("Cancel"),IsCancel=true};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_choose}};
        var filters=new StackPanel{Spacing=5,Children={_search,_filter}};
        Content=StudioAssetCatalog.Build(this,Title,new TextBlock{Text=EditorLocalization.Format("BodyProfileHelp",objectName),TextWrapping=TextWrapping.Wrap},
            _search,filters,_list,_count,_selected,StudioAssetCatalog.Surface(_detail),actions,"StudioBodyPreset");
        _list.SelectionChanged+=(_,_)=>Refresh();
        _search.TextChanged+=(_,_)=>RefreshList();
        _filter.SelectionChanged+=(_,_)=>RefreshList();
        _choose.Click+=(_,_)=>{if(_list.SelectedItem is BodyMotionPresets.Entry selected&&CurrentRows().Contains(selected))Close(selected);else RefreshList();};
        cancel.Click+=(_,_)=>Close(null);
        Opened+=(_,_)=>_search.Focus();
        RefreshList();
    }

    /// <summary>Filter by exact behavior flags and localized searchable descriptions without editing any preset.</summary>
    private BodyMotionPresets.Entry[] CurrentRows()
    {
        string query=_search.Text?.Trim()??"";
        return BodyMotionPresets.All.Where(p=>_filter.SelectedIndex switch
            {1=>p.Gravity!=0,2=>p.Gravity==0,3=>p.Platformer,4=>p.FixedRotation,_=>true})
            .Where(p=>p.Id.Contains(query,StringComparison.OrdinalIgnoreCase)||p.ToString().Contains(query,StringComparison.OrdinalIgnoreCase)||
                p.Description.Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
    }

    /// <summary>Retain the selected exact profile when it still satisfies the filters.</summary>
    private void RefreshList()
    {
        var old=(_list.SelectedItem as BodyMotionPresets.Entry)?.Id;
        var rows=CurrentRows();
        _list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(p=>p.Id==old)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("StudioBodyCount",rows.Length,BodyMotionPresets.All.Count);
        Refresh();
    }

    private static string T(string key)=>EditorLocalization.Get(key);
    /// <summary>Display real values; these are not a simulated movement preview.</summary>
    private void Refresh()
    {
        _choose.IsEnabled=_list.SelectedItem is BodyMotionPresets.Entry;
        if(_list.SelectedItem is not BodyMotionPresets.Entry p){_selected.Text=T("PrototypeGalleryNoResults");_detail.Text="";return;}
        _selected.Text=p.ToString();
        string Field(string key,double value)=>T(key)+": "+value.ToString("G",CultureInfo.CurrentCulture);
        string Flag(string key,bool value)=>T(key)+": "+T(value?"BodyProfileYes":"BodyProfileNo");
        _detail.Text=string.Join("\n",new[]{p.Description,"",Field("BodyDensity",p.Density),Field("BodyFriction",p.Friction),
            Field("BodyBounce",p.Bounce),Field("BodyGravity",p.Gravity),Field("BodyLinearDamping",p.LinearDamping),
            Field("BodyAngularDamping",p.AngularDamping),Flag("BodyLock",p.FixedRotation),Flag("BodyPlatform",p.Platformer),
            Field("JumpSpeedLabel",p.JumpSpeed),Field("BodyInitialVelocityX",0),Field("BodyInitialVelocityY",0),
            Field("BodyInitialAngularVelocity",0)});
    }
}
