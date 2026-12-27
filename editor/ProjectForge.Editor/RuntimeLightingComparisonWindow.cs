using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>One paused 2D lighting snapshot: compare ambient and up to sixteen UUID-matched sources; explicitly mark fields for a single authoring edit.</summary>
internal sealed class RuntimeLightingComparisonWindow : Window
{
    private readonly RuntimeLightingBaseline _baseline;
    private readonly RuntimeLightingSnapshot _live;
    private readonly RuntimeLightRow[] _rows;
    private readonly bool _allowTransfer;
    private readonly ListBox _list=new(){Name="RuntimeLightingRows"};
    private readonly CheckBox _onlyChanged=new(){Name="RuntimeLightingOnlyChanged",IsChecked=true};
    private readonly TextBox _search=new(){Name="RuntimeLightingSearch",MaxLength=120};
    private readonly TextBlock _count=new(){Name="RuntimeLightingCount",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _status=new(){Name="RuntimeLightingStatus",Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap};
    private readonly Grid _detail=new(){Name="RuntimeLightingDetail",ColumnDefinitions=new("*,*,*,Auto"),ColumnSpacing=12,RowSpacing=5};
    private readonly CheckBox[] _fields=Enumerable.Range(0,5).Select(i=>new CheckBox{Name="RuntimeLightingTake"+i}).ToArray();
    private readonly CheckBox _ambient=new(){Name="RuntimeLightingTakeAmbient"};
    private readonly CheckBox _onlyMarked=new(){Name="RuntimeLightingOnlyMarked"};
    private readonly Button _transfer=new(){Name="RuntimeLightingTransfer",IsEnabled=false};
    private readonly Button _clear=new(){Name="RuntimeLightingClear",IsEnabled=false};
    private readonly Dictionary<Guid,RuntimeLightFields> _marked=[];
    private bool _markAmbient,_updating;
    private sealed record Choice(RuntimeLightRow? Row)
    {
        internal Guid Id=>Row?.Source.Id??Guid.Empty;
        public override string ToString()=>Row is {} row?row.Source.Name+" · "+row.Source.Id.ToString("N")[..8]+" · "+
            T("RuntimePose"+row.Status):T("RuntimeLightingAmbient");
    }
    private static string T(string key)=>EditorLocalization.Get(key);
    internal RuntimeLightingComparisonWindow(string scene,RuntimeLightingBaseline baseline,RuntimeLightingSnapshot live,bool allowTransfer=false,Guid? preferred=null)
    {
        _baseline=baseline;_live=live;_allowTransfer=allowTransfer;
        _rows=RuntimeLightingComparison.Compare(baseline,live).OrderBy(r=>r.Status==RuntimePoseStatus.Changed?0:1)
            .ThenBy(r=>r.Source.Name,StringComparer.OrdinalIgnoreCase).ThenBy(r=>r.Source.Id).ToArray();
        if(!allowTransfer)_detail.ColumnDefinitions=new("*,*,*");
        Title=T("RuntimeLightingTitle")+" · "+scene;Width=850;Height=520;MinWidth=650;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        _search.PlaceholderText=T("RuntimePoseSearch");_onlyChanged.Content=T("RuntimePoseOnlyChanged");
        _onlyMarked.Content=T("RuntimePoseOnlyMarked");_onlyMarked.IsVisible=allowTransfer;
        var filters=new StackPanel{Orientation=Orientation.Horizontal,Spacing=16,Children={_onlyChanged,_onlyMarked}};
        var top=new StackPanel{Spacing=5,Children={new TextBlock{Text=T(allowTransfer?"RuntimeLightingTransferIntro":"RuntimeLightingHint"),TextWrapping=TextWrapping.Wrap},_search,filters,_count}};
        layout.Children.Add(top);
        var body=new Grid{ColumnDefinitions=new("280,*"),ColumnSpacing=12};body.Children.Add(_list);
        var details=new ScrollViewer{Content=new StackPanel{Spacing=8,Children={_status,_detail}}};
        Grid.SetColumn(details,1);body.Children.Add(details);Grid.SetRow(body,1);layout.Children.Add(body);
        var close=new Button{Name="RuntimeLightingClose",Content=T("RuntimePoseClose")};close.Click+=(_,_)=>Close();
        _clear.IsVisible=allowTransfer;_transfer.IsVisible=allowTransfer;_clear.Content=T("RuntimePoseClearMarks");
        _clear.Click+=(_,_)=>{_marked.Clear();_markAmbient=false;_onlyMarked.IsChecked=false;Refresh();};
        _transfer.Click+=(_,_)=>Transfer();_ambient.IsCheckedChanged+=(_,_)=>CaptureMarks();
        foreach(var field in _fields)field.IsCheckedChanged+=(_,_)=>CaptureMarks();
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={_clear,_transfer,close}};
        Grid.SetRow(buttons,2);layout.Children.Add(buttons);Content=layout;
        _search.TextChanged+=(_,_)=>Refresh();_onlyChanged.IsCheckedChanged+=(_,_)=>Refresh();
        _onlyMarked.IsCheckedChanged+=(_,_)=>Refresh();_list.SelectionChanged+=(_,_)=>Detail();
        if(preferred is Guid id&&_rows.Any(r=>r.Source.Id==id)){_onlyChanged.IsChecked=false;_search.Text=id.ToString("D");}
        Refresh();
    }

    /// <summary>Keep marked light UUIDs across search and support the separate ambient row without inventing a UUID for it.</summary>
    private void Refresh()
    {
        Guid? previous=(_list.SelectedItem as Choice)?.Id;
        string search=_search.Text?.Trim()??"";
        var choices=new List<Choice>();
        if((_onlyMarked.IsChecked!=true||_markAmbient)&&(_onlyChanged.IsChecked!=true||_baseline.Ambient!=_live.Ambient)&&
            (search.Length==0||T("RuntimeLightingAmbient").Contains(search,StringComparison.OrdinalIgnoreCase)))choices.Add(new(null));
        choices.AddRange(_rows.Where(r=>(_onlyMarked.IsChecked!=true||_marked.ContainsKey(r.Source.Id))&&
            (_onlyChanged.IsChecked!=true||r.Status is RuntimePoseStatus.Changed or RuntimePoseStatus.OutOfBounds)&&
            (search.Length==0||r.Source.Name.Contains(search,StringComparison.OrdinalIgnoreCase)||r.Source.Id.ToString("D").Contains(search,StringComparison.OrdinalIgnoreCase)))
            .Select(r=>new Choice(r)));
        _list.ItemsSource=choices;_list.SelectedItem=choices.FirstOrDefault(c=>c.Id==previous)??choices.FirstOrDefault();
        Detail();
    }

    /// <summary>Show source/live values exactly, highlighting changes and leaving unavailable values empty rather than guessing.</summary>
    private void Detail()
    {
        _updating=true;
        try
        {
            _detail.Children.Clear();_detail.RowDefinitions.Clear();
            _ambient.IsEnabled=false;_ambient.IsChecked=false;
            foreach(var field in _fields){field.IsEnabled=false;field.IsChecked=false;}
            if(_list.SelectedItem is not Choice choice){_status.Text=T("RuntimePoseEmpty");return;}
            _detail.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Text(0,0,T("RuntimePoseField"));Text(0,1,T("RuntimePoseAuthored"));Text(0,2,T("RuntimePoseLive"));
            if(_allowTransfer)Text(0,3,T("RuntimePoseTake"));
            if(choice.Row is not {} row)
            {
                _status.Text=T("RuntimeLightingAmbient");Row(1,T("RuntimeLightingAmbient"),_baseline.Ambient+"%",_live.Ambient+"%");
                if(_allowTransfer)
                {
                    _ambient.IsEnabled=_baseline.Ambient!=_live.Ambient&&_live.Ambient is >=0 and <=100;
                    _ambient.IsChecked=_ambient.IsEnabled&&_markAmbient;AddCheck(_ambient,1);
                }
                return;
            }
            _status.Text=row.Source.Name+" · "+T("RuntimePose"+row.Status);
            Row(1,T("RuntimeAppearanceVisible"),T(row.Source.Enabled?"RuntimeAppearanceYes":"RuntimePoseDisabled"),
                row.Live is {} value?T(value.Visible?"RuntimeAppearanceYes":"RuntimeAppearanceNo"):null);
            string[] labels=["RuntimeLightingRadius","RuntimeLightingIntensity","RuntimeAppearanceTint","RuntimeLightingTint","RuntimeLightingCone"];
            var available=row.Live is {} l?RuntimeLightingComparison.Available(row.Source.Settings,l.Settings):RuntimeLightFields.None;
            for(int i=0;i<RuntimeLightingComparison.Fields.Length;i++)
            {
                var field=RuntimeLightingComparison.Fields[i];
                Row(i+2,T(labels[i]),Format(row.Source.Settings,field),row.Live is {} current?Format(current.Settings,field):null);
                if(!_allowTransfer)continue;
                var check=_fields[i];check.IsEnabled=(available&field)!=0;check.IsChecked=check.IsEnabled&&(_marked.GetValueOrDefault(row.Source.Id)&field)!=0;
                ToolTip.SetTip(check,T(labels[i]));AddCheck(check,i+2);
            }
        }
        finally{_updating=false;RefreshTransfer();}
    }

    /// <summary>Capture only explicit checkmarks, independent of filters or other selected rows.</summary>
    private void CaptureMarks()
    {
        if(_updating||!_allowTransfer||_list.SelectedItem is not Choice choice)return;
        if(choice.Row is null)_markAmbient=_ambient.IsEnabled&&_ambient.IsChecked==true;
        else
        {
            RuntimeLightFields fields=RuntimeLightFields.None;
            for(int i=0;i<_fields.Length;i++)if(_fields[i].IsEnabled&&_fields[i].IsChecked==true)fields|=RuntimeLightingComparison.Fields[i];
            if(fields==RuntimeLightFields.None)_marked.Remove(choice.Id);else _marked[choice.Id]=fields;
        }
        if(_onlyMarked.IsChecked==true&&!_markAmbient&&_marked.Count==0)_onlyMarked.IsChecked=false;
        if(_onlyMarked.IsChecked==true)Refresh();else RefreshTransfer();
    }

    /// <summary>Report visible/total changed and marks across the entire snapshot.</summary>
    private void RefreshTransfer()
    {
        int count=_marked.Count+(_markAmbient?1:0);
        int changed=_rows.Count(r=>r.Status==RuntimePoseStatus.Changed)+(_baseline.Ambient!=_live.Ambient?1:0);
        _count.Text=EditorLocalization.Format("RuntimePoseCount",changed,_rows.Length+1,_list.Items.Count,_rows.Length+1)+
            (_allowTransfer?" · "+EditorLocalization.Format("RuntimeLightingMarked",count):"");
        _transfer.IsEnabled=_allowTransfer&&count>0;_clear.IsEnabled=_transfer.IsEnabled;
        _transfer.Content=EditorLocalization.Format("RuntimePoseTransferBatch",count);
    }

    /// <summary>Return the user's explicit marks, never touching the simulation here.</summary>
    private void Transfer()
    {
        if(!_transfer.IsEnabled)return;
        var lights=_rows.Where(r=>r.Live.HasValue&&_marked.ContainsKey(r.Source.Id))
            .Select(r=>new RuntimeLightTransfer(r.Source.Id,r.Source.Settings,r.Live!.Value,_marked[r.Source.Id])).ToArray();
        if(lights.Length==_marked.Count)Close(new RuntimeLightingTransfer(_markAmbient?new(_baseline.Ambient,_live.Ambient):null,lights));
    }

    /// <summary>Use exact integer units or six-digit RGB; no rounded source data.</summary>
    private static string Format(PointLight2D value,RuntimeLightFields field)
    {
        int n=RuntimeLightingComparison.Read(value,field);
        return field==RuntimeLightFields.Rgb?"#"+n.ToString("X6",CultureInfo.InvariantCulture):
            n.ToString(CultureInfo.InvariantCulture)+(field is RuntimeLightFields.Intensity or RuntimeLightFields.Tint?"%":field==RuntimeLightFields.Cone?"°":"");
    }

    /// <summary>Add one pair of values and mark visual differences.</summary>
    private void Row(int row,string label,string source,string? live)
    {
        _detail.RowDefinitions.Add(new RowDefinition(GridLength.Auto));Text(row,0,label);Text(row,1,source);Text(row,2,live??"—",live is not null&&live!=source);
    }
    private void AddCheck(CheckBox check,int row){Grid.SetRow(check,row);Grid.SetColumn(check,3);_detail.Children.Add(check);}
    private void Text(int row,int column,string text,bool changed=false)
    {
        var cell=new TextBlock{Text=text,TextWrapping=TextWrapping.Wrap,FontWeight=changed?FontWeight.Bold:FontWeight.Normal};
        if(changed)cell.Foreground=Brushes.Gold;
        Grid.SetRow(cell,row);Grid.SetColumn(cell,column);_detail.Children.Add(cell);
    }
}
