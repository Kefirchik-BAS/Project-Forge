using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Comparison of one paused F5 snapshot of effective visual settings, including hidden objects.</summary>
internal sealed class RuntimeAppearanceComparisonWindow : Window
{
    private readonly RuntimeAppearanceRow[] _rows;
    private readonly bool _allowTransfer;
    private readonly Button _transfer=new(){Name="RuntimeAppearanceTransfer",IsEnabled=false};
    private readonly Button _clear=new(){Name="RuntimeAppearanceClearMarks",IsEnabled=false};
    private readonly CheckBox _onlyMarked=new(){Name="RuntimeAppearanceOnlyMarked"};
    private readonly TextBlock _markedCount=new(){Name="RuntimeAppearanceMarkedCount",TextWrapping=TextWrapping.Wrap};
    private readonly Dictionary<Guid,RuntimeAppearanceFields> _marked=[];
    private readonly CheckBox[] _fields=Enumerable.Range(0,4).Select(i=>new CheckBox{Name="RuntimeAppearanceTake"+i}).ToArray();
    private bool _updatingFields;
    private readonly TextBox _search=new(){Name="RuntimeAppearanceSearch",MaxLength=120};
    private readonly CheckBox _onlyChanged=new(){Name="RuntimeAppearanceOnlyChanged",IsChecked=true};
    private readonly ListBox _list=new(){Name="RuntimeAppearanceRows"};
    private readonly TextBlock _count=new(){Name="RuntimeAppearanceCount",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _status=new(){Name="RuntimeAppearanceStatus",Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap};
    private readonly Grid _detail=new(){Name="RuntimeAppearanceDetail",ColumnDefinitions=new("*,*,*"),ColumnSpacing=12,RowSpacing=4};
    private sealed record Choice(RuntimeAppearanceRow Row)
    {
        public override string ToString()=>Row.Source.Name+" · "+Row.Source.Id.ToString("N")[..8]+" · "+
            T("RuntimePose"+Row.Status);
    }
    private static string T(string key)=>EditorLocalization.Get(key);

    internal RuntimeAppearanceComparisonWindow(string scene,IReadOnlyList<RuntimeAppearanceRow> rows,Guid? preferredId=null,bool allowTransfer=false)
    {
        _allowTransfer=allowTransfer;
        if(allowTransfer)_detail.ColumnDefinitions=new("*,*,*,Auto");
        _rows=rows.OrderBy(r=>r.Status==RuntimePoseStatus.Changed?0:r.Status==RuntimePoseStatus.OutOfBounds?1:2)
            .ThenBy(r=>r.Source.Name,StringComparer.OrdinalIgnoreCase).ThenBy(r=>r.Source.Id).ToArray();
        Title=T("RuntimeAppearanceTitle")+" · "+scene;
        Width=850;Height=570;MinWidth=650;MinHeight=400;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        _search.PlaceholderText=T("RuntimePoseSearch");_onlyChanged.Content=T("RuntimePoseOnlyChanged");
        _onlyMarked.Content=T("RuntimePoseOnlyMarked");_onlyMarked.IsVisible=allowTransfer;_markedCount.IsVisible=allowTransfer;
        var filters=new StackPanel{Orientation=Orientation.Horizontal,Spacing=16,Children={_onlyChanged,_onlyMarked}};
        grid.Children.Add(new StackPanel{Spacing=5,Children={new TextBlock{Text=T(allowTransfer?"RuntimeAppearanceTransferIntro":"RuntimeAppearanceHint"),TextWrapping=TextWrapping.Wrap},_search,filters,_count,_markedCount}});
        var body=new Grid{ColumnDefinitions=new("280,*"),ColumnSpacing=12};
        body.Children.Add(_list);
        var details=new ScrollViewer{Content=new StackPanel{Spacing=8,Children={_status,_detail}}};
        Grid.SetColumn(details,1);body.Children.Add(details);Grid.SetRow(body,1);grid.Children.Add(body);
        var close=new Button{Name="RuntimeAppearanceClose",Content=T("RuntimePoseClose"),HorizontalAlignment=HorizontalAlignment.Right};
        close.Click+=(_,_)=>Close();
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8};
        _transfer.IsVisible=allowTransfer;_clear.IsVisible=allowTransfer;_clear.Content=T("RuntimePoseClearMarks");
        _transfer.Click+=(_,_)=>Transfer();_clear.Click+=(_,_)=>{_marked.Clear();_onlyMarked.IsChecked=false;Refresh();};
        foreach(var field in _fields)field.IsCheckedChanged+=(_,_)=>CaptureMarks();
        actions.Children.Add(_clear);actions.Children.Add(_transfer);actions.Children.Add(close);
        Grid.SetRow(actions,2);grid.Children.Add(actions);Content=grid;
        _search.TextChanged+=(_,_)=>Refresh();
        _onlyChanged.IsCheckedChanged+=(_,_)=>Refresh();
        _onlyMarked.IsCheckedChanged+=(_,_)=>Refresh();
        _list.SelectionChanged+=(_,_)=>Detail();
        if(preferredId is Guid id&&_rows.Any(r=>r.Source.Id==id))
        { _onlyChanged.IsChecked=false;_search.Text=id.ToString("D"); }
        Refresh();
    }

    /// <summary>Search all captured rows but render at most 512, preserving the selected stable UUID.</summary>
    private void Refresh()
    {
        Guid? previous=(_list.SelectedItem as Choice)?.Row.Source.Id;
        string search=_search.Text?.Trim()??"";
        var filtered=_rows.Where(r=>(_onlyMarked.IsChecked!=true||_marked.ContainsKey(r.Source.Id))&&
            (_onlyChanged.IsChecked!=true||r.Status is RuntimePoseStatus.Changed or RuntimePoseStatus.OutOfBounds)&&
            (search.Length==0||r.Source.Name.Contains(search,StringComparison.OrdinalIgnoreCase)||r.Source.Id.ToString("D").Contains(search,StringComparison.OrdinalIgnoreCase))).ToArray();
        var choices=filtered.Take(RuntimePoseComparisonWindow.ListLimit).Select(r=>new Choice(r)).ToArray();
        _list.ItemsSource=choices;
        _list.SelectedItem=choices.FirstOrDefault(c=>c.Row.Source.Id==previous)??choices.FirstOrDefault();
        _count.Text=EditorLocalization.Format("RuntimePoseCount",_rows.Count(r=>r.Status==RuntimePoseStatus.Changed),_rows.Length,choices.Length,filtered.Length);
        Detail();
    }

    /// <summary>Show source and live values side by side; changed live values are highlighted, absent values are dashes.</summary>
    private void Detail()
    {
        _updatingFields=true;
        try
        {
            _detail.Children.Clear();_detail.RowDefinitions.Clear();
            foreach(var field in _fields){field.IsEnabled=false;field.IsChecked=false;}
            if(_list.SelectedItem is not Choice choice){_status.Text=T("RuntimePoseEmpty");return;}
            var row=choice.Row;_status.Text=row.Source.Name+" · "+T("RuntimePose"+row.Status);
            _detail.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Text(0,0,T("RuntimePoseField"));Text(0,1,T("RuntimePoseAuthored"));Text(0,2,T("RuntimePoseLive"));
            if(_allowTransfer)Text(0,3,T("RuntimePoseTake"));
            string[] labels=["RuntimeAppearanceVisible","RuntimeAppearanceOpacity","RuntimeAppearanceTint","RuntimeAppearanceMirrorX",
                "RuntimeAppearanceMirrorY","RuntimeAppearanceBlend","RuntimeAppearanceParallaxX","RuntimeAppearanceParallaxY",
                "RuntimeAppearanceLayer","RuntimeAppearanceDepth","RuntimeAppearanceMaterial"];
            var before=Values(row.Source.Value);var live=row.Live is {} value?Values(value):null;
            var available=row.Status==RuntimePoseStatus.Changed&&row.Live is {} appearance?
                RuntimeAppearanceTransferPlan.Available(row.Source.Value,appearance):RuntimeAppearanceFields.None;
            for(int i=0;i<labels.Length;i++)
            {
                _detail.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                Text(i+1,0,T(labels[i]));Text(i+1,1,i==0&&!row.Source.Enabled?T("RuntimePoseDisabled"):before[i]);
                Text(i+1,2,live?[i]??"—",live is not null&&live[i]!=before[i]);
                if(!_allowTransfer||i is <1 or >4)continue;
                var field=_fields[i-1];var bit=RuntimeAppearanceTransferPlan.Fields[i-1];
                field.IsEnabled=(available&bit)!=0&&(_marked.ContainsKey(row.Source.Id)||_marked.Count<RuntimeAppearanceTransferPlan.BatchLimit);
                field.IsChecked=field.IsEnabled&&(_marked.GetValueOrDefault(row.Source.Id)&bit)!=0;
                ToolTip.SetTip(field,row.Source.Value.HasMaterial&&i<=2?T("RuntimeAppearanceMaterialProtected"):T(labels[i]));
                Grid.SetRow(field,i+1);Grid.SetColumn(field,3);_detail.Children.Add(field);
            }
        }
        finally{_updatingFields=false;RefreshTransfer();}
    }

    /// <summary>Accumulate independent marked appearance fields by UUID across search/navigation, up to 64 objects.</summary>
    private void CaptureMarks()
    {
        if(_updatingFields||!_allowTransfer||_list.SelectedItem is not Choice{Row.Status:RuntimePoseStatus.Changed} choice)return;
        RuntimeAppearanceFields mask=RuntimeAppearanceFields.None;
        for(int i=0;i<_fields.Length;i++)
            if(_fields[i].IsEnabled&&_fields[i].IsChecked==true)mask|=RuntimeAppearanceTransferPlan.Fields[i];
        if(mask==RuntimeAppearanceFields.None)_marked.Remove(choice.Row.Source.Id);
        else if(_marked.ContainsKey(choice.Row.Source.Id)||_marked.Count<RuntimeAppearanceTransferPlan.BatchLimit)_marked[choice.Row.Source.Id]=mask;
        if(mask==RuntimeAppearanceFields.None&&_onlyMarked.IsChecked==true)Refresh();else RefreshTransfer();
    }

    /// <summary>Show all marked object/field counts independent of the current list filter.</summary>
    private void RefreshTransfer()
    {
        _transfer.IsEnabled=_allowTransfer&&_marked.Count>0;_clear.IsEnabled=_transfer.IsEnabled;
        _transfer.Content=EditorLocalization.Format("RuntimePoseTransferBatch",_marked.Count);
        _markedCount.Text=EditorLocalization.Format("RuntimePoseMarkedCount",_marked.Count,
            _marked.Values.Sum(mask=>RuntimeAppearanceTransferPlan.Fields.Count(field=>(mask&field)!=0)),RuntimeAppearanceTransferPlan.BatchLimit);
    }

    /// <summary>Return only the user's explicit marks from this immutable comparison; validation is performed by the scene owner.</summary>
    private void Transfer()
    {
        if(!_transfer.IsEnabled)return;
        var batch=_rows.Where(r=>r.Status==RuntimePoseStatus.Changed&&r.Live.HasValue&&_marked.ContainsKey(r.Source.Id))
            .Select(r=>new RuntimeAppearanceTransfer(r.Source.Id,r.Source.Value,r.Live!.Value,_marked[r.Source.Id])).ToArray();
        if(batch.Length==_marked.Count&&batch.Length>0)Close(batch);
    }

    /// <summary>Exact localized presentation values; a linked material is not edited by this diagnostic.</summary>
    private static string[] Values(RuntimeAppearanceValue value)
    {
        var p=value.Presentation;
        string Bool(bool b)=>T(b?"RuntimeAppearanceYes":"RuntimeAppearanceNo");
        string Number(int n)=>n.ToString(CultureInfo.InvariantCulture);
        return [Bool(value.Visible),Number(p.OpacityPercent)+"%", "#"+p.TintRgb.ToString("X6",CultureInfo.InvariantCulture),
            Bool(p.MirrorX),Bool(p.MirrorY),T(p.IsAdditive?"RuntimeAppearanceAdd":"RuntimeAppearanceNormal"),
            Number(p.ParallaxXPercent)+"%",Number(p.ParallaxYPercent)+"%",Number(p.RenderLayer),Number(p.SortOffsetY),Bool(value.HasMaterial)];
    }

    /// <summary>One wrapped cell; highlighting marks a difference without altering the source.</summary>
    private void Text(int row,int column,string text,bool changed=false)
    {
        var cell=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontWeight=changed?FontWeight.Bold:FontWeight.Normal};
        if(changed)cell.Foreground=Brushes.Gold;
        Grid.SetRow(cell,row);Grid.SetColumn(cell,column);_detail.Children.Add(cell);
    }
}
