using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Read-only snapshot of a paused F5 world, with bounded lists and explicit authored/live differences.</summary>
internal sealed class RuntimePoseComparisonWindow : Window
{
    internal const int ListLimit=512;
    private readonly RuntimePoseRow[] _rows;
    private readonly TextBox _search=new(){Name="RuntimePoseSearch",MaxLength=120};
    private readonly CheckBox _onlyChanged=new(){Name="RuntimePoseOnlyChanged",IsChecked=true};
    private readonly ListBox _list=new(){Name="RuntimePoseRows"};
    private readonly TextBlock _count=new(){Name="RuntimePoseCount",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _status=new(){Name="RuntimePoseStatus",Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap};
    private readonly Grid _detail=new(){ColumnDefinitions=new("*,*,*,*")};
    private sealed record Choice(RuntimePoseRow Row)
    {
        public override string ToString()=>Row.Source.Name+" · "+Row.Source.Id.ToString("N")[..8]+" · "+
            EditorLocalization.Get("RuntimePose"+Row.Status);
    }
    private static string T(string key)=>EditorLocalization.Get(key);

    internal RuntimePoseComparisonWindow(string scene,IReadOnlyList<RuntimePoseRow> rows)
    {
        _rows=rows.OrderBy(r=>r.Status==RuntimePoseStatus.Changed?0:r.Status==RuntimePoseStatus.OutOfBounds?1:2)
            .ThenBy(r=>r.Source.Name,StringComparer.OrdinalIgnoreCase).ThenBy(r=>r.Source.Id).ToArray();
        Title=T("RuntimePoseTitle")+" · "+scene;
        Width=850;Height=520;MinWidth=650;MinHeight=400;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        _search.PlaceholderText=T("RuntimePoseSearch");_onlyChanged.Content=T("RuntimePoseOnlyChanged");
        var top=new StackPanel{Spacing=5,Children={new TextBlock{Text=T("RuntimePoseHint"),TextWrapping=TextWrapping.Wrap},_search,_onlyChanged,_count}};
        grid.Children.Add(top);
        var body=new Grid{ColumnDefinitions=new("300,*"),ColumnSpacing=12};
        body.Children.Add(_list);
        var details=new StackPanel{Spacing=8,Children={_status,_detail}};
        Grid.SetColumn(details,1);body.Children.Add(details);
        Grid.SetRow(body,1);grid.Children.Add(body);
        var close=new Button{Name="RuntimePoseClose",Content=T("RuntimePoseClose"),HorizontalAlignment=HorizontalAlignment.Right};
        close.Click+=(_,_)=>Close();Grid.SetRow(close,2);grid.Children.Add(close);
        Content=grid;
        _search.TextChanged+=(_,_)=>Refresh();
        _onlyChanged.IsCheckedChanged+=(_,_)=>Refresh();
        _list.SelectionChanged+=(_,_)=>Detail();
        Refresh();
    }

    /// <summary>Search names and UUIDs in the immutable snapshot, limiting rendered rows without discarding searchable data.</summary>
    private void Refresh()
    {
        Guid? previous=(_list.SelectedItem as Choice)?.Row.Source.Id;
        string search=_search.Text?.Trim()??"";
        var filtered=_rows.Where(r=>(_onlyChanged.IsChecked!=true||r.Status is RuntimePoseStatus.Changed or RuntimePoseStatus.OutOfBounds)&&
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
        _detail.Children.Clear();_detail.RowDefinitions.Clear();
        if(_list.SelectedItem is not Choice choice){_status.Text=T("RuntimePoseEmpty");return;}
        var row=choice.Row;_status.Text=row.Source.Name+" · "+T("RuntimePose"+row.Status);
        _detail.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Text(0,0,T("RuntimePoseField"));Text(0,1,T("RuntimePoseAuthored"));Text(0,2,T("RuntimePoseLive"));Text(0,3,T("RuntimePoseDelta"));
        string[] labels=["HudX","HudY","RuntimePoseRotation","RuntimePoseScaleX","RuntimePoseScaleY"];
        var fields=Enum.GetValues<InspectorTransformRules.Field>();
        for(int i=0;i<fields.Length;i++)
        {
            _detail.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            double before=InspectorTransformRules.Read(row.Source.Pose,fields[i]);
            double? live=row.Live is {} value?InspectorTransformRules.Read(value,fields[i]):null;
            Text(i+1,0,T(labels[i]));Text(i+1,1,Format(before));Text(i+1,2,Format(live));
            Text(i+1,3,Format(live.HasValue&&RuntimePoseComparison.SameNative(before,live.Value)?0:live-before));
        }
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
