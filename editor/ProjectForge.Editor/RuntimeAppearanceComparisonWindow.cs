using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Read-only comparison of one paused F5 snapshot of effective visual settings, including hidden objects.</summary>
internal sealed class RuntimeAppearanceComparisonWindow : Window
{
    private readonly RuntimeAppearanceRow[] _rows;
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

    internal RuntimeAppearanceComparisonWindow(string scene,IReadOnlyList<RuntimeAppearanceRow> rows,Guid? preferredId=null)
    {
        _rows=rows.OrderBy(r=>r.Status==RuntimePoseStatus.Changed?0:r.Status==RuntimePoseStatus.OutOfBounds?1:2)
            .ThenBy(r=>r.Source.Name,StringComparer.OrdinalIgnoreCase).ThenBy(r=>r.Source.Id).ToArray();
        Title=T("RuntimeAppearanceTitle")+" · "+scene;
        Width=850;Height=570;MinWidth=650;MinHeight=400;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        _search.PlaceholderText=T("RuntimePoseSearch");_onlyChanged.Content=T("RuntimePoseOnlyChanged");
        grid.Children.Add(new StackPanel{Spacing=5,Children={new TextBlock{Text=T("RuntimeAppearanceHint"),TextWrapping=TextWrapping.Wrap},_search,_onlyChanged,_count}});
        var body=new Grid{ColumnDefinitions=new("280,*"),ColumnSpacing=12};
        body.Children.Add(_list);
        var details=new ScrollViewer{Content=new StackPanel{Spacing=8,Children={_status,_detail}}};
        Grid.SetColumn(details,1);body.Children.Add(details);Grid.SetRow(body,1);grid.Children.Add(body);
        var close=new Button{Name="RuntimeAppearanceClose",Content=T("RuntimePoseClose"),HorizontalAlignment=HorizontalAlignment.Right};
        close.Click+=(_,_)=>Close();Grid.SetRow(close,2);grid.Children.Add(close);Content=grid;
        _search.TextChanged+=(_,_)=>Refresh();
        _onlyChanged.IsCheckedChanged+=(_,_)=>Refresh();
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
        var filtered=_rows.Where(r=>(_onlyChanged.IsChecked!=true||r.Status is RuntimePoseStatus.Changed or RuntimePoseStatus.OutOfBounds)&&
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
        _detail.Children.Clear();_detail.RowDefinitions.Clear();
        if(_list.SelectedItem is not Choice choice){_status.Text=T("RuntimePoseEmpty");return;}
        var row=choice.Row;_status.Text=row.Source.Name+" · "+T("RuntimePose"+row.Status);
        _detail.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        Text(0,0,T("RuntimePoseField"));Text(0,1,T("RuntimePoseAuthored"));Text(0,2,T("RuntimePoseLive"));
        string[] labels=["RuntimeAppearanceVisible","RuntimeAppearanceOpacity","RuntimeAppearanceTint","RuntimeAppearanceMirrorX",
            "RuntimeAppearanceMirrorY","RuntimeAppearanceBlend","RuntimeAppearanceParallaxX","RuntimeAppearanceParallaxY",
            "RuntimeAppearanceLayer","RuntimeAppearanceDepth","RuntimeAppearanceMaterial"];
        var before=Values(row.Source.Value);var live=row.Live is {} value?Values(value):null;
        for(int i=0;i<labels.Length;i++)
        {
            _detail.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Text(i+1,0,T(labels[i]));Text(i+1,1,i==0&&!row.Source.Enabled?T("RuntimePoseDisabled"):before[i]);
            Text(i+1,2,live?[i]??"—",live is not null&&live[i]!=before[i]);
        }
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
