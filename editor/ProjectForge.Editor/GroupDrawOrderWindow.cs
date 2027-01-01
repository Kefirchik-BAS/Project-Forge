using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Two exact authored stacks before and after the reviewed layer operation; no scene or material edit occurs here.</summary>
internal sealed class GroupDrawOrderWindow:Window
{
    private readonly ForgeSceneManifest _scene;
    private readonly ForgeSceneEntity[] _selected;
    private readonly IReadOnlySet<Guid> _locked,_hidden;
    private readonly ComboBox _mode=new(){Name="GroupDrawOrderMode"};
    private readonly TextBox _value=new(){Name="GroupDrawOrderValue",Text="0",MaxLength=8};
    private readonly TextBox _search=new(){Name="GroupDrawOrderSearch",MaxLength=128};
    private readonly ComboBox _filter=new(){Name="GroupDrawOrderFilter"};
    private readonly ListBox _before=new(){Name="GroupDrawOrderBefore"};
    private readonly ListBox _after=new(){Name="GroupDrawOrderAfter"};
    private readonly TextBlock _count=new(){Name="GroupDrawOrderShown",FontSize=11};
    private readonly TextBlock _details=new(){Name="GroupDrawOrderDetails",TextWrapping=TextWrapping.Wrap,FontSize=11};
    private readonly TextBlock _status=new(){Name="GroupDrawOrderStatus",TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="GroupDrawOrderApply",IsEnabled=false};
    private GroupDrawOrderReview? _review;
    private bool _syncing,_filling;

    private static string T(string key)=>EditorLocalization.Get(key);
    private static string N(double value)=>value.ToString("G15",CultureInfo.InvariantCulture);

    internal GroupDrawOrderWindow(ForgeSceneManifest scene,ForgeSceneEntity[] selected,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden)
    {
        _scene=scene;_selected=selected;_locked=locked;_hidden=hidden;
        Name="GroupDrawOrderWindow";Title=T("GroupDrawOrderTitle");Width=1050;Height=690;MinWidth=720;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("285,6,*"),RowSpacing=8,ColumnSpacing=6};
        bool depth=SceneDepthSort.Read(scene);
        var intro=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=T("GroupDrawOrderHelp"),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Name="GroupDrawOrderDepth",Text=T(depth?"GroupDrawOrderDepthOn":"GroupDrawOrderDepthOff"),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap}}});
        Grid.SetColumnSpan(intro,3);root.Children.Add(intro);
        _mode.ItemsSource=new[]{T("GroupDrawOrderAssign"),T("GroupDrawOrderShift"),T("GroupDrawOrderBehind"),T("GroupDrawOrderFront")};
        _mode.SelectedIndex=0;_mode.HorizontalAlignment=HorizontalAlignment.Stretch;
        var presets=new WrapPanel{Orientation=Orientation.Horizontal};
        void Preset(string key,int layer)
        {
            var button=new Button{Name=key,Content=T(key),Margin=new Thickness(2)};
            button.Click+=(_,_)=>{_filling=true;try{_mode.SelectedIndex=0;_value.Text=layer.ToString(CultureInfo.InvariantCulture);}
                finally{_filling=false;}Refresh();};presets.Children.Add(button);
        }
        Preset("GroupDrawOrderPresetBackground",-100);Preset("GroupDrawOrderPresetFar",-10);Preset("GroupDrawOrderPresetNormal",0);
        Preset("GroupDrawOrderPresetForeground",10);Preset("GroupDrawOrderPresetTop",100);
        var fields=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=T("GroupDrawOrderPresets"),FontWeight=FontWeight.SemiBold},presets,
            new TextBlock{Text=T("GroupDrawOrderModeLabel"),FontWeight=FontWeight.SemiBold},_mode,
            new TextBlock{Text=T("GroupDrawOrderValueLabel")},_value,
            new TextBlock{Text=T("GroupDrawOrderValueHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11},
            new TextBlock{Text=T("GroupDrawOrderBlockHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11}}};
        var left=StudioDialog.Section(T("GroupDrawOrderSettings"),new ScrollViewer{Content=fields,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        Grid.SetRow(left,1);root.Children.Add(left);StudioDialog.Divider(root,1,1,"GroupDrawOrderDivider");

        _search.PlaceholderText=T("GroupDrawOrderSearch");_filter.ItemsSource=new[]{T("GroupColliderAll"),T("GroupDrawOrderSelected"),
            T("GroupDrawOrderChanged"),T("GroupDrawOrderHidden")};_filter.SelectedIndex=0;
        var filterRow=new Grid{ColumnDefinitions=new("1.2*,*"),ColumnSpacing=5,Children={_search}};
        Grid.SetColumn(_filter,1);filterRow.Children.Add(_filter);
        _before.ItemTemplate=new FuncDataTemplate<GroupDrawOrderRow>((row,_)=>row is null?null:Card(row,false));
        _after.ItemTemplate=new FuncDataTemplate<GroupDrawOrderRow>((row,_)=>row is null?null:Card(row,true));
        var order=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=7,Children={StudioDialog.Section(T("GroupDrawOrderBeforeTitle"),_before)}};
        var proposed=StudioDialog.Section(T("GroupDrawOrderAfterTitle"),_after);Grid.SetColumn(proposed,1);order.Children.Add(proposed);
        var review=new Grid{RowDefinitions=new("Auto,*,Auto,Auto"),RowSpacing=6,Children={filterRow}};
        Grid.SetRow(order,1);review.Children.Add(order);Grid.SetRow(_count,2);review.Children.Add(_count);
        var details=StudioAssetCatalog.Surface(_details);Grid.SetRow(details,3);review.Children.Add(details);
        Grid.SetRow(review,1);Grid.SetColumn(review,2);root.Children.Add(review);

        _apply.Content=T("GroupDrawOrderApply");_apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupDrawOrderCancel",Content=T("Cancel"),IsCancel=true};
        var footer=new StackPanel{Spacing=6,Children={_status,new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_apply}}}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);root.Children.Add(footer);Content=root;
        _mode.SelectionChanged+=(_,_)=>Refresh();_value.TextChanged+=(_,_)=>Refresh();
        _search.TextChanged+=(_,_)=>Filter();_filter.SelectionChanged+=(_,_)=>Filter();
        _before.SelectionChanged+=(_,_)=>Select(_before,_after);_after.SelectionChanged+=(_,_)=>Select(_after,_before);
        cancel.Click+=(_,_)=>Close(null);
        _apply.Click+=(_,_)=>{if(_review is {CanApply:true} review&&Request()==review.Request)Close(review);else Refresh();};
        Refresh();
    }

    /// <summary>Inactive numeric fields do not affect relative front/back requests.</summary>
    private GroupDrawOrderRequest? Request()
    {
        if(_mode.SelectedIndex is <0 or >3)return null;
        var mode=(GroupDrawOrderMode)_mode.SelectedIndex;int value=0;
        if((mode is GroupDrawOrderMode.Assign or GroupDrawOrderMode.Shift)&&
            !int.TryParse(_value.Text?.Trim(),NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out value))return null;
        var request=new GroupDrawOrderRequest(mode,value);return request.IsValid?request:null;
    }

    /// <summary>Recompute only when actual tool inputs change; search and display filters do not rerun ordering.</summary>
    private void Refresh()
    {
        if(_filling)return;
        _value.IsEnabled=_mode.SelectedIndex is 0 or 1;
        var request=Request();
        if(_review is {} previous&&previous.Request==request)return;
        try
        {
            _review=request is {} value?GroupDrawOrderPlan.Review(_scene,_selected,value,_locked,_hidden):null;
            _apply.IsEnabled=_review?.CanApply==true;
            _status.Text=_review is {} review?EditorLocalization.Format("GroupDrawOrderSummary",review.Changes.Count,
                review.Rows.Count(r=>!r.Selected&&r.RankChanged),review.Rows.Count(r=>r.Blocked is not null))+
                (review.Error is {} problem?"\n"+T(problem):""):T("GroupDrawOrderInvalid");
        }
        catch(InvalidDataException error){_review=null;_apply.IsEnabled=false;_status.Text=error.Message;}
        Filter();
    }

    private static string Rank(int? visible)=>visible is {} rank?rank.ToString(CultureInfo.InvariantCulture):"—";

    /// <summary>Show complete painter rank and visible rank separately, including hidden/disabled authoring entries.</summary>
    private static Control Card(GroupDrawOrderRow row,bool after)
    {
        int rank=after?row.AfterRank:row.BeforeRank,layer=after?row.AfterLayer:row.BeforeLayer;
        string visible=Rank(after?row.AfterVisibleRank:row.BeforeVisibleRank);
        string state=(row.Selected?"★ ":"")+(row.Hidden?T("GroupDrawOrderHidden")+" · ":"")+
            (!row.Enabled?T("GroupDrawOrderDisabled")+" · ":"");
        return new Border{Padding=new Thickness(5),Margin=new Thickness(2),CornerRadius=new CornerRadius(4),
            Background=Brush.Parse(row.Selected?"#302B25":"#222935"),
            BorderBrush=Brush.Parse(row.Blocked is not null?"#FF9F88":row.LayerChanged?"#80D6AB":row.Selected?"#FFC275":"#303947"),
            BorderThickness=new Thickness(1),Child=new StackPanel{Spacing=3,Children={
                new TextBlock{Text=rank.ToString(CultureInfo.InvariantCulture)+" · "+row.Name,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold},
                new TextBlock{Text=row.Id.ToString("D"),FontSize=10,TextWrapping=TextWrapping.Wrap,Opacity=.8},
                new TextBlock{Text=state+EditorLocalization.Format("GroupDrawOrderCard",layer,visible,N(row.Depth),row.AuthoredIndex),
                    TextWrapping=TextWrapping.Wrap,FontSize=11},
                new TextBlock{Text=row.Blocked is {} problem?T(problem):"",IsVisible=row.Blocked is not null,Foreground=Brushes.Salmon,
                    FontSize=11,TextWrapping=TextWrapping.Wrap}}}};
    }

    /// <summary>Selection and search affect only these two exact lists, never the full reviewed ranks or edit scope.</summary>
    private void Filter()
    {
        if(_syncing)return;
        string q=_search.Text?.Trim()??"";var previous=(_before.SelectedItem as GroupDrawOrderRow)?.Id??(_after.SelectedItem as GroupDrawOrderRow)?.Id;
        var all=_review?.Rows??[];
        var rows=all.Where(r=>_filter.SelectedIndex switch{1=>r.Selected,2=>r.LayerChanged||r.RankChanged,3=>r.Hidden,_=>true})
            .Where(r=>(r.Name+" "+r.Id.ToString("D")+" "+r.Material?.ToString("D")+" "+r.BeforeLayer+" "+r.AfterLayer)
                .Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
        _syncing=true;
        try
        {
            _before.ItemsSource=rows.OrderBy(r=>r.BeforeRank).ToArray();_after.ItemsSource=rows.OrderBy(r=>r.AfterRank).ToArray();
            var selected=rows.FirstOrDefault(r=>r.Id==previous)??rows.FirstOrDefault(r=>r.Selected)??rows.FirstOrDefault();
            _before.SelectedItem=_after.SelectedItem=selected;
            Details(selected);
        }
        finally{_syncing=false;}
        _count.Text=EditorLocalization.Format("GroupColliderShown",rows.Length,all.Length);
    }

    private void Select(ListBox source,ListBox other)
    {
        if(_syncing)return;
        _syncing=true;
        try
        {
            var row=source.SelectedItem as GroupDrawOrderRow;
            other.SelectedItem=row;
            if(row is not null)other.ScrollIntoView(row);
            Details(row);
        }
        finally{_syncing=false;}
    }

    private void Details(GroupDrawOrderRow? row)
    {
        _details.Text=row is null?"":EditorLocalization.Format("GroupDrawOrderDetails",row.Name,row.Id.ToString("D"),
            row.BeforeRank,row.AfterRank,Rank(row.BeforeVisibleRank),Rank(row.AfterVisibleRank),row.BeforeLayer,row.AfterLayer,
            N(row.Depth),row.SortOffset,row.Material?.ToString("D")??"—");
    }
}
