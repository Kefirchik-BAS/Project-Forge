using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Choose and preview an original ready clip before any resource or scene changes.</summary>
internal sealed class ReadyAnimationClipWindow : Window
{
    internal sealed record Result(ReadyAnimationCatalog.Entry Entry,string Name,int Fps,bool Loop);
    private sealed record Row(ReadyAnimationCatalog.Entry Entry,string Title,Bitmap Thumbnail);
    private sealed record CategoryRow(ReadyAnimationCatalog.Category? Value,string Title)
    {public override string ToString()=>Title;}
    private sealed record ModeRow(bool? Loop,string Title)
    {public override string ToString()=>Title;}
    private readonly Row[] _rows;
    private readonly HashSet<string> _existing;
    private readonly int _capacity;
    private readonly ComboBox _category=new(){Name="ReadyAnimationCategory",MinWidth=120};
    private readonly ComboBox _mode=new(){Name="ReadyAnimationModeFilter",MinWidth=100};
    private readonly TextBox _search=new(){Name="ReadyAnimationSearch",MaxLength=128};
    private readonly TextBlock _count=new(){Name="ReadyAnimationCount",Opacity=.8};
    private readonly ListBox _list=new(){Name="ReadyAnimationList"};
    private readonly Image _preview=new(){Name="ReadyAnimationPreview",Width=180,Height=180,Stretch=Stretch.Uniform};
    private readonly TextBlock _title=new(){Name="StudioReadyAnimationTitle",FontSize=16,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _frame=new(){Name="ReadyAnimationFrame"};
    private readonly TextBlock _duration=new(){Name="ReadyAnimationDuration",Opacity=.85};
    private readonly TextBlock _status=new(){TextWrapping=TextWrapping.Wrap};
    private readonly TextBox _name=new(){Name="ReadyAnimationName",MaxLength=SceneAnimationLibrary.MaxName};
    private readonly TextBox _fps=new(){Name="ReadyAnimationFps",MaxLength=2,Width=60};
    private readonly CheckBox _loop=new(){Name="ReadyAnimationLoop",Content=T("AnimationLoop")};
    private readonly Button _apply=new(){Name="ReadyAnimationApply",Content=T("ReadyAnimationApply"),IsEnabled=false,IsDefault=true};
    private readonly DispatcherTimer _timer=new();
    private ReadyAnimationCatalog.Entry? _shown;
    private Bitmap[] _frames=[];
    private int _index;
    private bool _refreshing,_closed;
    private static string T(string key)=>EditorLocalization.Get(key);

    internal ReadyAnimationClipWindow(int capacity,IEnumerable<string> existing,string target)
    {
        _capacity=capacity;_existing=existing.ToHashSet(StringComparer.OrdinalIgnoreCase);
        Title=T("ReadyAnimationTitle");Width=840;Height=645;MinWidth=620;MinHeight=485;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var rows=new List<Row>();
        try
        {
            foreach(var entry in ReadyAnimationCatalog.Entries)
            {
                using var png=ReadyAnimationCatalog.EncodeFrame(entry,3);
                using var data=new MemoryStream(png.ToArray());
                rows.Add(new(entry,T(ReadyAnimationCatalog.NameKey(entry)),new Bitmap(data)));
            }
        }
        catch{foreach(var row in rows)row.Thumbnail.Dispose();throw;}
        _rows=rows.ToArray();
        _list.ItemTemplate=new FuncDataTemplate<Row>((row,_)=>{
            if(row is null)return null;
            var card=new Grid{Name="StudioReadyAnimationRow",Tag=row.Entry.Id,ColumnDefinitions=new("50,*"),ColumnSpacing=7,Margin=new Thickness(3)};
            card.Children.Add(new Border{Background=Brush.Parse("#252C3B"),CornerRadius=new CornerRadius(5),Padding=new Thickness(3),
                Child=new Image{Source=row.Thumbnail,Width=44,Height=44,Stretch=Stretch.Uniform}});
            var text=new StackPanel{Spacing=2,VerticalAlignment=VerticalAlignment.Center,Children={
                new TextBlock{Text=row.Title,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap,MaxLines=2,TextTrimming=TextTrimming.CharacterEllipsis},
                new TextBlock{Text=EditorLocalization.Format("ReadyAnimationDetails",ReadyAnimationCatalog.Frames,row.Entry.Fps)
                    +" · "+T(row.Entry.Loop?"ReadyAnimationModeLoop":"ReadyAnimationModeOnce"),FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=T(ReadyAnimationCatalog.CategoryKey(ReadyAnimationCatalog.CategoryOf(row.Entry))),FontSize=11,Opacity=.75}}};
            Grid.SetColumn(text,1);card.Children.Add(text);ToolTip.SetTip(card,row.Title+" · "+row.Entry.Id);return card;
        });
        _search.PlaceholderText=T("ResourceSearch");
        _category.ItemsSource=new[]{new CategoryRow(null,T("PrototypeGalleryAll"))}.Concat(Enum.GetValues<ReadyAnimationCatalog.Category>()
            .Select(c=>new CategoryRow(c,T(ReadyAnimationCatalog.CategoryKey(c))))).ToArray();
        _category.SelectedIndex=0;
        _mode.ItemsSource=new[]{new ModeRow(null,T("ReadyAnimationAllModes")),new ModeRow(true,T("ReadyAnimationModeLoop")),new ModeRow(false,T("ReadyAnimationModeOnce"))};
        _mode.SelectedIndex=0;
        _apply.Classes.Add("primary");
        var filters=new StackPanel{Spacing=6,Children={_search,_category,_mode}};
        var help=new StackPanel{Spacing=4,Children={new TextBlock{Text=target,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=T("ReadyAnimationHelp"),Opacity=.85,TextWrapping=TextWrapping.Wrap}}};
        var replay=new Button{Name="ReadyAnimationReplay",Content=T("ReadyAnimationReplay")};
        replay.Click+=(_,_)=>Restart();
        var preview=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            _preview,new WrapPanel{Children={replay,_frame}}}});
        var controls=StudioAssetCatalog.Surface(new StackPanel{Spacing=7,Children={
            new TextBlock{Text=T("AnimationClipName")},_name,
            new WrapPanel{Children={new TextBlock{Text=T("AnimationRate"),VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,8,0)},_fps,_loop}},
            _duration,_status}});
        var detail=new StackPanel{Spacing=8,Children={preview,controls}};
        var cancel=new Button{Name="ReadyAnimationCancel",Content=T("Cancel"),IsCancel=true};
        var footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_apply}};
        Content=StudioAssetCatalog.Build(this,Title!,help,_search,filters,_list,_count,_title,detail,footer,"StudioReadyAnimation");
        _search.TextChanged+=(_,_)=>Refresh();_category.SelectionChanged+=(_,_)=>Refresh();_mode.SelectionChanged+=(_,_)=>Refresh();
        _list.SelectionChanged+=(_,_)=>{if(!_refreshing)ShowSelection();};
        _name.TextChanged+=(_,_)=>Validate();
        _fps.TextChanged+=(_,_)=>{Validate();UpdateInterval();};
        _loop.IsCheckedChanged+=(_,_)=>Validate();
        _apply.Click+=(_,_)=>{if(Read() is {} result)Close(result);};
        cancel.Click+=(_,_)=>Close();
        _timer.Tick+=(_,_)=>Advance();
        Opened+=(_,_)=>{_search.Focus();Restart();};
        Closed+=(_,_)=>{_closed=true;_timer.Stop();ReleaseFrames();_list.ItemsSource=null;foreach(var row in _rows)row.Thumbnail.Dispose();};
        Refresh();
    }

    /// <summary>Search both localized display names and stable IDs, including the live query at confirmation.</summary>
    private bool Matches(Row row)
    {
        var words=(_search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        var category=(_category.SelectedItem as CategoryRow)?.Value;
        bool? loop=(_mode.SelectedItem as ModeRow)?.Loop;
        return (category is null||ReadyAnimationCatalog.CategoryOf(row.Entry)==category)&&(loop is null||row.Entry.Loop==loop)&&words.All(word=>
            row.Title.Contains(word,StringComparison.OrdinalIgnoreCase)||row.Entry.Id.Contains(word,StringComparison.OrdinalIgnoreCase)||
            T(ReadyAnimationCatalog.CategoryKey(ReadyAnimationCatalog.CategoryOf(row.Entry))).Contains(word,StringComparison.OrdinalIgnoreCase));
    }
    private void Refresh()
    {
        var selected=(_list.SelectedItem as Row)?.Entry;
        var shown=_rows.Where(Matches).ToArray();
        _refreshing=true;_list.ItemsSource=shown;_list.SelectedItem=shown.FirstOrDefault(r=>r.Entry==selected)??shown.FirstOrDefault();_refreshing=false;
        _count.Text=EditorLocalization.Format("StudioReadyAnimationCount",shown.Length,_rows.Length);
        ShowSelection();
    }
    private void ReleaseFrames()
    {
        _timer.Stop();_preview.Source=null;foreach(var frame in _frames)frame.Dispose();_frames=[];
    }

    /// <summary>Only the selected clip owns decoded preview frames. Rebuilding the list keeps its live settings.</summary>
    private void ShowSelection()
    {
        var row=_list.SelectedItem as Row;
        if(row?.Entry==_shown){Validate();return;}
        ReleaseFrames();_shown=row?.Entry;
        _title.Text=row?.Title??T("PrototypeGalleryNoResults");_frame.Text="";
        if(row is null){Validate();return;}
        string stem=row.Title,name=stem;
        for(int i=2;_existing.Contains(name);i++)name=stem+" "+i.ToString(CultureInfo.InvariantCulture);
        _name.Text=name;_fps.Text=row.Entry.Fps.ToString(CultureInfo.InvariantCulture);_loop.IsChecked=row.Entry.Loop;
        var frames=new List<Bitmap>();
        try
        {
            for(int i=0;i<ReadyAnimationCatalog.Frames;i++)
            {
                using var png=ReadyAnimationCatalog.EncodeFrame(row.Entry,i);
                using var data=new MemoryStream(png.ToArray());frames.Add(new Bitmap(data));
            }
            _frames=frames.ToArray();
        }
        catch{foreach(var frame in frames)frame.Dispose();throw;}
        Validate();Restart();
    }

    /// <summary>Only the exact selected entry and valid independently authored settings can be confirmed.</summary>
    private Result? Read()
    {
        if(_capacity<ReadyAnimationCatalog.Frames||_list.SelectedItem is not Row row||row.Entry!=_shown||!Matches(row)||
            !int.TryParse(_fps.Text,out int fps)||fps is <1 or >60)return null;
        string name=(_name.Text??"").Trim();
        return SceneAnimationLibrary.ValidName(name)&&!_existing.Contains(name)?new(row.Entry,name,fps,_loop.IsChecked==true):null;
    }
    private void Validate()
    {
        _apply.IsEnabled=Read() is not null;
        _duration.Text=_shown is not null&&int.TryParse(_fps.Text,out int fps)&&fps is >=1 and <=60
            ?EditorLocalization.Format("ReadyAnimationDuration",(ReadyAnimationCatalog.Frames/(double)fps).ToString("0.##",CultureInfo.CurrentCulture)):"";
        _status.Text=T(_apply.IsEnabled?"ReadyAnimationConfirmHelp":"NewAnimationClipInvalid");
    }
    private void UpdateInterval()
    {
        if(int.TryParse(_fps.Text,out int fps)&&fps is >=1 and <=60)_timer.Interval=TimeSpan.FromSeconds(1.0/fps);
    }
    private void Restart()
    {
        _timer.Stop();if(_closed||_frames.Length==0)return;
        _index=0;ShowFrame();UpdateInterval();if(IsVisible)_timer.Start();
    }
    private void Advance()
    {
        if(_closed||_frames.Length==0){_timer.Stop();return;}
        if(_index+1>=_frames.Length)
        {
            if(_loop.IsChecked!=true){_timer.Stop();return;}
            _index=0;
        }
        else _index++;
        ShowFrame();
    }
    private void ShowFrame()
    {
        _preview.Source=_frames[_index];_frame.Text=EditorLocalization.Format("ReadyAnimationFrame",_index+1,_frames.Length);
    }
}
