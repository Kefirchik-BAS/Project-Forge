using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Preview the precise old and new mask grids; only an explicit selection returns a detached draft.</summary>
internal sealed class ReadyMaskShelfWindow : Window
{
    private readonly char[] _original;
    private readonly MaskSurface _before;
    private readonly MaskSurface _after;
    private readonly ListBox _list=new(){Name="ReadyMaskList"};
    private readonly TextBox _search=new(){Name="ReadyMaskSearch",MaxLength=128};
    private readonly ComboBox _mode=new(){Name="ReadyMaskMerge"};
    private readonly TextBlock _count=new(){Opacity=.8};
    private readonly TextBlock _selected=new(){TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
    private readonly TextBlock _summary=new(){Name="ReadyMaskSummary",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _warning=new(){Name="ReadyMaskWarning",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
    private readonly Button _use=new(){Name="ReadyMaskUse",IsDefault=true,IsEnabled=false};
    private static string T(string key)=>EditorLocalization.Get(key);

    internal ReadyMaskShelfWindow(char[] source,double ratio)
    {
        _original=(char[])source.Clone();
        int n=(int)Math.Sqrt(source.Length);
        // Keep the preview at exactly the collider's aspect ratio (bounded only for practical display).
        if(!double.IsFinite(ratio)||ratio<=0)ratio=1;
        double width=Math.Max(1,270*Math.Min(1,ratio)),height=Math.Max(1,270*Math.Min(1,1/ratio));
        _before=new MaskSurface(_original,true){Name="ReadyMaskBefore",Width=width,Height=height};
        _after=new MaskSurface((char[])_original.Clone(),true){Name="ReadyMaskAfter",Width=width,Height=height};
        Title=T("ReadyMaskTitle");Name="ReadyMaskShelfWindow";Width=930;Height=690;MinWidth=650;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search.PlaceholderText=T("PrototypeGallerySearch");
        _mode.ItemsSource=new[]{T("ReadyMaskReplace"),T("ReadyMaskUnion"),T("ReadyMaskSubtract")};_mode.SelectedIndex=0;
        _list.ItemTemplate=new FuncDataTemplate<ReadyMaskPresets.Entry>((p,_)=>p is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(4),Children={
                new TextBlock{Text=p.ToString(),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=p.Description,FontSize=11,Opacity=.75,TextWrapping=TextWrapping.Wrap}}});
        _use.Content=T("ReadyMaskUse");_use.Classes.Add("primary");
        var cancel=new Button{Name="ReadyMaskCancel",Content=T("Cancel"),IsCancel=true};
        Control View(string key,MaskSurface surface)=>new StackPanel{Spacing=4,Children={
            new TextBlock{Text=T(key),FontWeight=FontWeight.SemiBold},
            new Viewbox{Stretch=Stretch.Uniform,Child=new Border{Child=surface,Background=Brush.Parse("#171B27"),
                BorderBrush=Brush.Parse("#566173"),BorderThickness=new Thickness(1)}}}};
        var views=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=6};
        views.Children.Add(View("ReadyMaskBefore",_before));var after=View("ReadyMaskAfter",_after);
        Grid.SetColumn(after,1);views.Children.Add(after);
        var right=new StackPanel{Spacing=8,Children={
            StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
                new TextBlock{Text=T("ReadyMaskPreviewHelp"),TextWrapping=TextWrapping.Wrap},views,_summary,_warning}})}};
        var filters=new StackPanel{Spacing=5,Children={_search,new TextBlock{Text=T("ReadyMaskMode"),FontSize=11},_mode}};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_use}};
        Content=StudioAssetCatalog.Build(this,Title,new TextBlock{Text=EditorLocalization.Format("ReadyMaskDialogHelp",n),TextWrapping=TextWrapping.Wrap},
            _search,filters,_list,_count,_selected,right,actions,"StudioReadyMask");
        _list.SelectionChanged+=(_,_)=>Render();_search.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Refresh();};
        _mode.SelectionChanged+=(_,_)=>Render();
        _use.Click+=(_,_)=>{if(Result() is {} result&&!result.SequenceEqual(_original))Close(new string(result));else Refresh();};
        cancel.Click+=(_,_)=>Close(null);Opened+=(_,_)=>_search.Focus();Refresh();
    }

    /// <summary>Match stable IDs, localized names and descriptions; all matching tokens are required.</summary>
    private ReadyMaskPresets.Entry[] Rows()
    {
        var words=(_search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        return ReadyMaskPresets.All.Where(p=>words.All(word=>p.Id.Contains(word,StringComparison.OrdinalIgnoreCase)||
            p.ToString().Contains(word,StringComparison.OrdinalIgnoreCase)||p.Description.Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
    }
    private char[]? Result()=>_list.SelectedItem is ReadyMaskPresets.Entry p&&Rows().Contains(p)&&
        _mode.SelectedIndex is >=0 and <=2?ReadyMaskPresets.Compose(_original,p.Kind,(ReadyMaskPresets.Merge)_mode.SelectedIndex):null;
    private void Refresh()
    {
        var old=(_list.SelectedItem as ReadyMaskPresets.Entry)?.Id;
        var rows=Rows();_list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(p=>p.Id==old)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("ReadyMaskCount",rows.Length,ReadyMaskPresets.All.Count);Render();
    }

    /// <summary>Show actual occupancy, additions/removals and no-op/empty status at the unchanged resolution.</summary>
    private void Render()
    {
        var p=_list.SelectedItem as ReadyMaskPresets.Entry;
        _selected.Text=p?.ToString()??T("PrototypeGalleryNoResults");_warning.Text="";_summary.Text="";
        var result=Result();_use.IsEnabled=result is not null&&!result.SequenceEqual(_original);
        _after.Cells=result??(char[])_original.Clone();_after.InvalidateVisual();
        if(result is null)return;
        int previous=0,next=0,added=0,removed=0;
        for(int i=0;i<result.Length;i++)
        {
            if(_original[i]=='1')previous++;
            if(result[i]=='1')next++;
            if(_original[i]==result[i])continue;
            if(result[i]=='1')added++;else removed++;
        }
        _summary.Text=EditorLocalization.Format("ReadyMaskSummary",previous,next,result.Length,added,removed);
        if(added+removed==0)_warning.Text=T("ReadyMaskNoChange");
        else if(next==0)_warning.Text=T("ReadyMaskEmpty");
    }
}
