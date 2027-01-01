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
    private readonly ComboBox _sort=new(){Name="BodyProfileSort",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly CheckBox _favoriteOnly=new(){Name="BodyProfileFavoritesOnly",Content=EditorLocalization.Get("DockFavorites")};
    private readonly Button _favorite=new(){Name="BodyProfileFavorite",IsEnabled=false};
    private readonly ReadyMediaBookmarks _bookmarks=ReadyMediaBookmarks.Body;
    private readonly IReadOnlyList<string>? _current;
    private readonly TextBlock _count=new(){Name="BodyProfileCount",Opacity=.8};
    private readonly TextBlock _selected=new(){Name="BodyProfileSelected",FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
    private readonly Button _choose=new(){Name="BodyProfileChoose",Content=EditorLocalization.Get("BodyProfileChoose"),IsEnabled=false};

    internal BodyMotionPresetWindow(string objectName,IReadOnlyList<string>? current=null)
    {
        _current=current;
        Name="BodyProfileWindow";Title=T("BodyProfileTitle");Width=850;Height=585;MinWidth=620;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search.PlaceholderText=T("PrototypeGallerySearch");
        _filter.ItemsSource=new[]{T("BodyProfileFilterAll"),T("BodyProfileFilterGravity"),T("BodyProfileFilterNoGravity"),
            T("BodyProfileFilterPlatform"),T("BodyProfileFilterLocked"),T("BodyProfileFilterLift"),
            T("BodyProfileFilterBouncy"),T("BodyProfileFilterLowFriction")};_filter.SelectedIndex=0;
        _sort.ItemsSource=new[]{T("PresetShelfSortOriginal"),T("PresetShelfSortTitle"),T("BodyProfileSortDensity"),
            T("BodyProfileSortBounce")};_sort.SelectedIndex=0;
        _list.ItemTemplate=new FuncDataTemplate<BodyMotionPresets.Entry>((entry,_)=>entry is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(4),Children={
                new TextBlock{Text=(_bookmarks.Contains(entry.Id)?"★ ":"")+entry,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=entry.Description,Opacity=.68,FontSize=11,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=EditorLocalization.Format("BodyProfileRowValues",entry.Density,entry.Friction,entry.Bounce),Opacity=.75,FontSize=11,TextWrapping=TextWrapping.Wrap}}});
        _choose.Classes.Add("primary");
        var cancel=new Button{Name="BodyProfileCancel",Content=T("Cancel"),IsCancel=true};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_choose}};
        var filters=new StackPanel{Spacing=5,Children={_search,_filter,_sort,_favoriteOnly,_favorite}};
        Content=StudioAssetCatalog.Build(this,Title,new TextBlock{Text=EditorLocalization.Format("BodyProfileHelp",objectName),TextWrapping=TextWrapping.Wrap},
            _search,filters,_list,_count,_selected,StudioAssetCatalog.Surface(_detail),actions,"StudioBodyPreset");
        _list.SelectionChanged+=(_,_)=>Refresh();
        _search.TextChanged+=(_,_)=>RefreshList();
        _filter.SelectionChanged+=(_,_)=>RefreshList();
        _sort.SelectionChanged+=(_,_)=>RefreshList();
        _favoriteOnly.IsCheckedChanged+=(_,_)=>RefreshList();
        _favorite.Click+=(_,_)=>{if(_list.SelectedItem is BodyMotionPresets.Entry selected&&CurrentRows().Contains(selected))
            {_bookmarks.Toggle(selected.Id);RefreshList();}};
        _choose.Click+=(_,_)=>{if(_list.SelectedItem is BodyMotionPresets.Entry selected&&CurrentRows().Contains(selected))Close(selected);else RefreshList();};
        cancel.Click+=(_,_)=>Close(null);
        Opened+=(_,_)=>_search.Focus();
        RefreshList();
    }

    /// <summary>Filter by exact behavior flags and localized searchable descriptions without editing any preset.</summary>
    private BodyMotionPresets.Entry[] CurrentRows()
    {
        var terms=(_search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var rows=BodyMotionPresets.All.Where(p=>_filter.SelectedIndex switch
            {1=>p.Gravity!=0,2=>p.Gravity==0,3=>p.Platformer,4=>p.FixedRotation,5=>p.Gravity<0,6=>p.Bounce>=0.5,7=>p.Friction<=0.15,_=>true})
            .Where(p=>_favoriteOnly.IsChecked!=true||_bookmarks.Contains(p.Id))
            .Where(p=>terms.All(term=>p.Id.Contains(term,StringComparison.OrdinalIgnoreCase)||p.ToString().Contains(term,StringComparison.OrdinalIgnoreCase)||
                p.Description.Contains(term,StringComparison.OrdinalIgnoreCase)));
        return (_sort.SelectedIndex switch{1=>rows.OrderBy(p=>p.ToString(),StringComparer.CurrentCultureIgnoreCase),
            2=>rows.OrderBy(p=>p.Density),3=>rows.OrderByDescending(p=>p.Bounce),_=>rows}).ToArray();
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
        var selected=_list.SelectedItem as BodyMotionPresets.Entry;
        _favorite.IsEnabled=selected is not null;
        _favorite.Content=T(selected is not null&&_bookmarks.Contains(selected.Id)?"DockUnstar":"DockStar");
        if(selected is not {} p){_selected.Text=T("PrototypeGalleryNoResults");_detail.Text="";return;}
        _selected.Text=p.ToString();
        int index=0;
        string Compare(string key,string target)
        {
            string? before=_current is not null&&index<_current.Count?_current[index]:null;index++;
            return T(key)+": "+(before is null?target:(string.IsNullOrWhiteSpace(before)?"—":before)+" → "+target);
        }
        string Field(string key,double value)=>Compare(key,value.ToString("G",CultureInfo.CurrentCulture));
        string Flag(string key,bool value)=>Compare(key,T(value?"BodyProfileYes":"BodyProfileNo"));
        _detail.Text=string.Join("\n",new[]{p.Description,_current is null?"":T("BodyProfileCompare"),Field("BodyDensity",p.Density),Field("BodyFriction",p.Friction),
            Field("BodyBounce",p.Bounce),Field("BodyGravity",p.Gravity),Field("BodyLinearDamping",p.LinearDamping),
            Field("BodyAngularDamping",p.AngularDamping),Flag("BodyLock",p.FixedRotation),Flag("BodyPlatform",p.Platformer),
            Field("JumpSpeedLabel",p.JumpSpeed),Field("BodyInitialVelocityX",0),Field("BodyInitialVelocityY",0),
            Field("BodyInitialAngularVelocity",0)});
    }
}
