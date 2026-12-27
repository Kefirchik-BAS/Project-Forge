using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Snapshot of a paused F5 world, with bounded lists, explicit differences and optional field transfer.</summary>
internal sealed class RuntimePoseComparisonWindow : Window
{
    internal const int ListLimit=512;
    private readonly RuntimePoseRow[] _rows;
    private readonly bool _allowTransfer;
    private readonly Button _transfer=new(){Name="RuntimePoseTransfer",IsEnabled=false};
    private readonly Button _clear=new(){Name="RuntimePoseClearMarks",IsEnabled=false};
    private readonly CheckBox _onlyMarked=new(){Name="RuntimePoseOnlyMarked"};
    private readonly TextBlock _markedCount=new(){Name="RuntimePoseMarkedCount",TextWrapping=TextWrapping.Wrap};
    private readonly Dictionary<Guid,RuntimePoseFields> _marked=[];
    private bool _updatingFields;
    private readonly CheckBox[] _fields=Enumerable.Range(0,5).Select(i=>new CheckBox{Name="RuntimePoseTake"+i}).ToArray();
    private readonly TextBox _search=new(){Name="RuntimePoseSearch",MaxLength=120};
    private readonly CheckBox _onlyChanged=new(){Name="RuntimePoseOnlyChanged",IsChecked=true};
    private readonly ListBox _list=new(){Name="RuntimePoseRows"};
    private readonly TextBlock _count=new(){Name="RuntimePoseCount",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _status=new(){Name="RuntimePoseStatus",Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap};
    private readonly Grid _detail=new(){ColumnDefinitions=new("*,*,*,*,Auto")};
    private sealed record Choice(RuntimePoseRow Row)
    {
        public override string ToString()=>Row.Source.Name+" · "+Row.Source.Id.ToString("N")[..8]+" · "+
            EditorLocalization.Get("RuntimePose"+Row.Status);
    }
    private static string T(string key)=>EditorLocalization.Get(key);

    internal RuntimePoseComparisonWindow(string scene,IReadOnlyList<RuntimePoseRow> rows,bool allowTransfer=false,Guid? preferredId=null)
    {
        _allowTransfer=allowTransfer;
        _rows=rows.OrderBy(r=>r.Status==RuntimePoseStatus.Changed?0:r.Status==RuntimePoseStatus.OutOfBounds?1:2)
            .ThenBy(r=>r.Source.Name,StringComparer.OrdinalIgnoreCase).ThenBy(r=>r.Source.Id).ToArray();
        Title=T("RuntimePoseTitle")+" · "+scene;
        Width=850;Height=520;MinWidth=650;MinHeight=400;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        _search.PlaceholderText=T("RuntimePoseSearch");_onlyChanged.Content=T("RuntimePoseOnlyChanged");
        _onlyMarked.Content=T("RuntimePoseOnlyMarked");_onlyMarked.IsVisible=allowTransfer;
        _markedCount.IsVisible=allowTransfer;
        var filters=new StackPanel{Orientation=Orientation.Horizontal,Spacing=16,Children={_onlyChanged,_onlyMarked}};
        var top=new StackPanel{Spacing=5,Children={new TextBlock{Text=T(allowTransfer?"RuntimePoseTransferIntro":"RuntimePoseHint"),TextWrapping=TextWrapping.Wrap},_search,filters,_count,_markedCount}};
        grid.Children.Add(top);
        var body=new Grid{ColumnDefinitions=new("300,*"),ColumnSpacing=12};
        body.Children.Add(_list);
        var details=new StackPanel{Spacing=8,Children={_status,_detail}};
        Grid.SetColumn(details,1);body.Children.Add(details);
        Grid.SetRow(body,1);grid.Children.Add(body);
        var close=new Button{Name="RuntimePoseClose",Content=T("RuntimePoseClose")};
        close.Click+=(_,_)=>Close();
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8};
        _transfer.Content=T("RuntimePoseTransfer");_transfer.IsVisible=allowTransfer;
        ToolTip.SetTip(_transfer,T("RuntimePoseTransferHint"));
        _transfer.Click+=(_,_)=>Transfer();
        foreach(var field in _fields)field.IsCheckedChanged+=(_,_)=>CaptureMarks();
        _clear.Content=T("RuntimePoseClearMarks");_clear.IsVisible=allowTransfer;
        _clear.Click+=(_,_)=>{_marked.Clear();_onlyMarked.IsChecked=false;Refresh();};
        actions.Children.Add(_clear);actions.Children.Add(_transfer);actions.Children.Add(close);Grid.SetRow(actions,2);grid.Children.Add(actions);
        Content=grid;
        _search.TextChanged+=(_,_)=>Refresh();
        _onlyChanged.IsCheckedChanged+=(_,_)=>Refresh();
        _onlyMarked.IsCheckedChanged+=(_,_)=>Refresh();
        _list.SelectionChanged+=(_,_)=>Detail();
        if(preferredId is Guid id&&_rows.Any(r=>r.Source.Id==id))
        {
            _onlyChanged.IsChecked=false;_search.Text=id.ToString("D");
        }
        Refresh();
    }

    /// <summary>Search names and UUIDs in the immutable snapshot, limiting rendered rows without discarding searchable data.</summary>
    private void Refresh()
    {
        Guid? previous=(_list.SelectedItem as Choice)?.Row.Source.Id;
        string search=_search.Text?.Trim()??"";
        var filtered=_rows.Where(r=>(_onlyMarked.IsChecked!=true||_marked.ContainsKey(r.Source.Id))&&
            (_onlyChanged.IsChecked!=true||r.Status is RuntimePoseStatus.Changed or RuntimePoseStatus.OutOfBounds)&&
            (search.Length==0||r.Source.Name.Contains(search,StringComparison.OrdinalIgnoreCase)||r.Source.Id.ToString("D").Contains(search,StringComparison.OrdinalIgnoreCase))).ToArray();
        var choices=filtered.Take(ListLimit).Select(r=>new Choice(r)).ToArray();
        _list.ItemsSource=choices;
        _list.SelectedItem=choices.FirstOrDefault(c=>c.Row.Source.Id==previous)??choices.FirstOrDefault();
        _count.Text=EditorLocalization.Format("RuntimePoseCount",_rows.Count(r=>r.Status==RuntimePoseStatus.Changed),_rows.Length,choices.Length,filtered.Length);
        Detail();
    }

    /// <summary>Display full precision captured Float32 pose values and deltas, never a made-up value for missing entities.</summary>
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
            Text(0,0,T("RuntimePoseField"));Text(0,1,T("RuntimePoseAuthored"));Text(0,2,T("RuntimePoseLive"));Text(0,3,T("RuntimePoseDelta"));
            if(_allowTransfer)Text(0,4,T("RuntimePoseTake"));
            string[] labels=["RuntimePosePositionX","RuntimePosePositionY","RuntimePoseRotation","RuntimePoseScaleX","RuntimePoseScaleY"];
            var fields=Enum.GetValues<InspectorTransformRules.Field>();
            for(int i=0;i<fields.Length;i++)
            {
                _detail.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
                double before=InspectorTransformRules.Read(row.Source.Pose,fields[i]);
                double? live=row.Live is {} value?InspectorTransformRules.Read(value,fields[i]):null;
                Text(i+1,0,T(labels[i]));Text(i+1,1,Format(before));Text(i+1,2,Format(live));
                Text(i+1,3,Format(live.HasValue&&RuntimePoseComparison.SameNative(before,live.Value)?0:live-before));
                if(_allowTransfer)
                {
                    var field=_fields[i];
                    field.IsEnabled=row.Status==RuntimePoseStatus.Changed&&live.HasValue&&!RuntimePoseComparison.SameNative(before,live.Value)&&
                        (_marked.ContainsKey(row.Source.Id)||_marked.Count<RuntimePoseTransferPlan.BatchLimit);
                    field.IsChecked=field.IsEnabled&&(_marked.GetValueOrDefault(row.Source.Id)&RuntimePoseTransferPlan.Bit(fields[i]))!=0;
                    ToolTip.SetTip(field,T(labels[i]));Grid.SetRow(field,i+1);Grid.SetColumn(field,4);_detail.Children.Add(field);
                }
            }
        }
        finally{_updatingFields=false;RefreshTransfer();}
    }

    /// <summary>Retain explicit field selections by UUID across list, search and filter navigation.</summary>
    private void CaptureMarks()
    {
        if(_updatingFields||!_allowTransfer||_list.SelectedItem is not Choice{Row.Status:RuntimePoseStatus.Changed} choice)return;
        RuntimePoseFields mask=RuntimePoseFields.None;
        for(int i=0;i<_fields.Length;i++)if(_fields[i].IsEnabled&&_fields[i].IsChecked==true)
            mask|=RuntimePoseTransferPlan.Bit((InspectorTransformRules.Field)i);
        if(mask==RuntimePoseFields.None)_marked.Remove(choice.Row.Source.Id);
        else if(_marked.ContainsKey(choice.Row.Source.Id)||_marked.Count<RuntimePoseTransferPlan.BatchLimit)
            _marked[choice.Row.Source.Id]=mask;
        if(mask==RuntimePoseFields.None&&_onlyMarked.IsChecked==true)Refresh();
        else RefreshTransfer();
    }

    /// <summary>Show the entire batch count, including marks hidden by the current search.</summary>
    private void RefreshTransfer()
    {
        _transfer.IsEnabled=_allowTransfer&&_marked.Count>0;
        _clear.IsEnabled=_transfer.IsEnabled;
        _transfer.Content=EditorLocalization.Format("RuntimePoseTransferBatch",_marked.Count);
        int fields=_marked.Values.Sum(mask=>Enum.GetValues<InspectorTransformRules.Field>().Count(f=>(mask&RuntimePoseTransferPlan.Bit(f))!=0));
        _markedCount.Text=EditorLocalization.Format("RuntimePoseMarkedCount",_marked.Count,fields,RuntimePoseTransferPlan.BatchLimit);
    }

    /// <summary>Return only the checked UUID/field pairs from the immutable snapshot; the owner validates the complete batch.</summary>
    private void Transfer()
    {
        if(!_transfer.IsEnabled)return;
        var batch=_rows.Where(r=>r.Status==RuntimePoseStatus.Changed&&r.Live.HasValue&&_marked.ContainsKey(r.Source.Id))
            .Select(r=>new RuntimePoseTransfer(r.Source.Id,r.Source.Pose,r.Live!.Value,_marked[r.Source.Id])).ToArray();
        if(batch.Length==_marked.Count&&batch.Length>0)Close(batch);
    }

    /// <summary>Show finite numbers only; preserve enough digits to distinguish float precision.</summary>
    private static string Format(double? value)=>value is double number&&double.IsFinite(number)?number.ToString("G9",CultureInfo.InvariantCulture):"—";

    /// <summary>Add one passive grid cell with predictable spacing and no editing behavior.</summary>
    private void Text(int row,int column,string text)
    {
        var label=new TextBlock{Text=text,Margin=new Thickness(3),TextWrapping=TextWrapping.Wrap};
        Grid.SetRow(label,row);Grid.SetColumn(label,column);_detail.Children.Add(label);
    }
}
