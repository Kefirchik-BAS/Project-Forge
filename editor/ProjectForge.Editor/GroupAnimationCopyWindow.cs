using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Explicitly select the source object and clip, review exact new names and all target blockers.</summary>
internal sealed class GroupAnimationCopyWindow : Window
{
    private sealed record SourceChoice(Guid Id, string Label, SceneAnimationLibrary Library)
    { internal NamedSpriteClip[] Clips=>Library.Clips; public override string ToString() => Label; }
    private sealed record ClipChoice(NamedSpriteClip Clip)
    { public override string ToString() => Clip.Name + " [" + Clip.Id.ToString("D") + "]"; }

    private readonly string? _directory;
    private readonly SourceChoice[] _choices;
    private readonly TextBox _search=new(){Name="GroupAnimationSourceSearch",MaxLength=128};
    private readonly ComboBox _previewClip=new(){Name="GroupAnimationPreviewClip",HorizontalAlignment=HorizontalAlignment.Stretch,IsEnabled=false};
    private readonly Button _previewButton=new(){Name="GroupAnimationPreview",Content=T("AnimationPreview"),IsEnabled=false};
    private readonly TextBlock _sourceCount=new(){Name="GroupAnimationSourceCount",Opacity=.8,FontSize=11};
    private readonly Func<GroupAnimationCopyRequest, CancellationToken, Task<GroupAnimationCopyReview>> _inspect;
    private readonly ComboBox _source = new() { Name = "GroupAnimationSource" };
    private readonly ComboBox _clip = new() { Name = "GroupAnimationClip" };
    private readonly CheckBox _whole = new() { Name = "GroupAnimationWhole", Content = T("GroupAnimationWhole") };
    private readonly Button _reviewButton = new() { Name = "GroupAnimationReview" };
    private readonly Button _apply = new() { Name = "GroupAnimationApply", IsEnabled = false };
    private readonly SelectableTextBlock _report = new() { Name = "GroupAnimationReport", TextWrapping = TextWrapping.Wrap };
    private readonly CancellationTokenSource _stop = new();
    private GroupAnimationCopyReview? _review;
    private Guid? _lastSource;
    private bool _busy, _closed,_filtering;
    private static string T(string key) => EditorLocalization.Get(key);

    internal GroupAnimationCopyWindow(ForgeSceneEntity[] selected,
        Func<GroupAnimationCopyRequest, CancellationToken, Task<GroupAnimationCopyReview>> inspect,string? directory=null)
    {
        _inspect=inspect;_directory=directory;
        Title=T("GroupAnimationTitle");Width=910;Height=630;MinWidth=650;MinHeight=440;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("295,6,*"),RowSpacing=8,ColumnSpacing=5};
        var header=StudioAssetCatalog.Surface(new TextBlock{Text=T("GroupAnimationHelp"),TextWrapping=TextWrapping.Wrap});
        Grid.SetColumnSpan(header,3);root.Children.Add(header);
        _search.PlaceholderText=T("GroupAnimationSourceSearch");
        _source.HorizontalAlignment=_clip.HorizontalAlignment=HorizontalAlignment.Stretch;
        _choices=selected.Select(e=>(Entity:e,Library:SceneAnimationLibrary.Read(e))).Where(item=>item.Library is not null)
            .Select(item=>new SourceChoice(item.Entity.Id,item.Entity.Name+" ["+item.Entity.Id.ToString("D")+"]",item.Library!)).ToArray();
        var field=new StackPanel{Spacing=7,Children={
            new TextBlock{Text=T("GroupAnimationSourceLabel")},_search,_sourceCount,_source,_whole,
            new TextBlock{Text=T("GroupAnimationClipLabel")},_clip}};
        var sourceSection=StudioDialog.Section(T("GroupAnimationSourceLabel"),field);Grid.SetRow(sourceSection,1);root.Children.Add(sourceSection);
        StudioDialog.Divider(root,1,1,"StudioGroupAnimationCopyDivider");
        var right=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=5};
        _previewClip.ItemTemplate=new FuncDataTemplate<ClipChoice>((row,_)=>new TextBlock{Text=row?.Clip.Name??"",TextWrapping=TextWrapping.Wrap});
        var previewRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=5,Children={_previewClip}};
        Grid.SetColumn(_previewButton,1);previewRow.Children.Add(_previewButton);
        right.Children.Add(StudioDialog.Section(T("AnimationPreview"),previewRow));
        var scroll=new ScrollViewer{Content=_report,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        var report=StudioDialog.Section(T("AnimationReusePreview"),scroll);Grid.SetRow(report,1);right.Children.Add(report);
        Grid.SetRow(right,1);Grid.SetColumn(right,2);root.Children.Add(right);
        _reviewButton.Content=T("GroupAnimationReview");_apply.Content=T("GroupAnimationApply");_apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupAnimationCancel",Content=T("Cancel"),IsCancel=true};
        var footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_reviewButton,_apply}};
        foreach(var button in footer.Children.OfType<Button>())button.Margin=new Thickness(4,0,0,0);
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);root.Children.Add(footer);Content=root;
        _source.SelectionChanged+=(_,_)=>{if(!_filtering)UpdateSource();};
        _search.TextChanged+=(_,_)=>FilterSources();
        _previewClip.SelectionChanged+=(_,_)=>UpdatePreview();
        _previewButton.Click+=async(_,_)=>{
            if(_directory is not null&&_review is {} review&&Request()==review.Request&&_previewClip.SelectedItem is ClipChoice choice)
                await new AnimationPreviewWindow(_directory,choice.Clip.Clip).ShowDialog(this);
        };
        _clip.SelectionChanged += (_, _) => Invalidate();
        _whole.IsCheckedChanged += (_,_) => Invalidate();
        _reviewButton.Click += async (_, _) => await ReviewAsync();
        _apply.Click += (_, _) =>
        {
            if (!_busy && _review is { CanApply: true } review && Request() == review.Request) Close(review);
        };
        cancel.Click += (_, _) => Close();
        Closed += (_, _) => { _closed = true; _stop.Cancel(); };
        FilterSources();
    }

    /// <summary>Keep the exact selected source if still visible, without re-reading animation data on every key.</summary>
    private bool SourceMatches(SourceChoice source)=>source.Label.Contains(_search.Text?.Trim()??"",StringComparison.OrdinalIgnoreCase);
    /// <summary>Refresh the visible source picker and the exact clip choices.</summary>
    private void FilterSources()
    {
        var previous=(_source.SelectedItem as SourceChoice)?.Id;var rows=_choices.Where(SourceMatches).ToArray();
        _filtering=true;
        try{_source.ItemsSource=rows;_source.SelectedItem=rows.FirstOrDefault(row=>row.Id==previous)??rows.FirstOrDefault();}
        finally{_filtering=false;}
        _sourceCount.Text=EditorLocalization.Format("AnimationReuseShown",rows.Length,_choices.Length);
        UpdateSource();
    }

    /// <summary>Preview is always read-only and available only for the exact completed review.</summary>
    private void UpdatePreview()=>_previewButton.IsEnabled=_directory is not null&&_review is {} review&&Request()==review.Request&&_previewClip.SelectedItem is ClipChoice;

    /// <summary>Only a changed source replaces clip choices; delayed notifications never reset a valid review.</summary>
    private void UpdateSource()
    {
        var source = _source.SelectedItem as SourceChoice;
        if (_lastSource != source?.Id)
        {
            _lastSource = source?.Id;
            _clip.ItemsSource = source?.Clips.Select(c => new ClipChoice(c)).ToArray() ?? [];
            _clip.SelectedIndex = _clip.ItemCount == 0 ? -1 : 0;
        }
        Invalidate();
    }

    /// <summary>Read the current exact source and clip at both review and confirmation.</summary>
    private GroupAnimationCopyRequest? Request()
    {
        if(_source.SelectedItem is not SourceChoice source||!SourceMatches(source))return null;
        if(_whole.IsChecked==true)return new(source.Id,Guid.Empty,true);
        return _clip.SelectedItem is ClipChoice choice&&source.Clips.Any(c=>ReferenceEquals(c,choice.Clip))
            ?new(source.Id,choice.Clip.Id):null;
    }

    private void Invalidate()
    {
        var request = Request();
        _clip.IsEnabled=!_busy&&_whole.IsChecked!=true;
        _reviewButton.IsEnabled = !_busy && request.HasValue;
        if (_review is { } review && request == review.Request)
        { _apply.IsEnabled = !_busy && review.CanApply; UpdatePreview(); return; }
        _review = null; _apply.IsEnabled = false;_previewClip.ItemsSource=Array.Empty<ClipChoice>();_previewClip.IsEnabled=_previewButton.IsEnabled=false;
        if (!_busy) _report.Text = T("GroupAnimationReviewFirst");
    }

    /// <summary>Show source clip and exact target rows after checking actual frame bytes.</summary>
    private async Task ReviewAsync()
    {
        if (_busy || Request() is not { } request || _source.SelectedItem is not SourceChoice source) return;
        var choice=_clip.SelectedItem as ClipChoice;
        _busy = true; _review = null; Invalidate();
        _search.IsEnabled=_source.IsEnabled = _clip.IsEnabled = _whole.IsEnabled = false; _report.Text = T("ResourceLoading");
        try
        {
            var review = await _inspect(request, _stop.Token);
            if (_closed || Request() != request) return;
            _review = review;
            _previewClip.ItemsSource=request.WholeLibrary?source.Clips.Select(c=>new ClipChoice(c)).ToArray():new[]{new ClipChoice(choice!.Clip)};
            _previewClip.IsEnabled=_directory is not null;_previewClip.SelectedIndex=0;UpdatePreview();
            if(request.WholeLibrary)
            {
                var library=source.Library;
                var summary=EditorLocalization.Format("GroupAnimationWholeSummary",review.Rows.Count(row=>row.Blocked is null),
                    review.Rows.Count(row=>row.Blocked is not null),library.Clips.Length,library.Clips.Sum(c=>c.Clip.Frames.Length));
                var clips=library.Clips.Select(clip=>clip.Name+(clip.Id==library.DefaultId?" ★":"")+
                    (clip.Id==library.MovingId?" ▶":"")+
                    (clip.NextId is Guid next?" → "+library.Find(next)!.Name:"")+
                    " · "+EditorLocalization.Format("AnimationReuseClipSummary",clip.Clip.Frames.Length,clip.Clip.FramesPerSecond,
                        clip.Clip.Markers?.Count(m=>m is not null)??0));
                var rows=review.Rows.Select(row=>row.Name+" · "+row.Id.ToString("D")+"\n"+
                    (row.Blocked is { } blocked?T(blocked):EditorLocalization.Format("GroupAnimationWholeTarget",library.Clips.Length,row.ClipName!)));
                _report.Text=summary+"\n"+string.Join("\n",clips)+"\n\n"+string.Join("\n\n",rows);
            }
            else
            {
                var clip=choice!.Clip;
                var summary = EditorLocalization.Format("GroupAnimationSummary", review.Rows.Count(row => row.Blocked is null),
                    review.Rows.Count(row => row.Blocked is not null), clip.Clip.Frames.Length, clip.Clip.FramesPerSecond,
                    clip.Clip.Markers?.Count(m => m is not null) ?? 0);
                var rows = review.Rows.Select(row => row.Name + " · " + row.Id.ToString("D") + "\n" +
                    (row.Blocked is { } blocked ? T(blocked) : row.ClipName + " · " +
                        T(row.ExistingCount == 0 ? "GroupAnimationNewDefault" : "GroupAnimationAppend")));
                _report.Text = summary + "\n" + choice + "\n\n" + string.Join("\n\n", rows);
            }
            _report.Text+="\n\n"+T("GroupAnimationFrameSources")+"\n"+
                string.Join("\n",review.Frames.Select(frame=>frame.Path+$" · {frame.Size.Width}×{frame.Size.Height}"));
        }
        catch (Exception error) { if (!_closed) _report.Text = error.Message; }
        finally
        {
            _busy = false;
            if (!_closed)
            {
                _search.IsEnabled=_source.IsEnabled = _whole.IsEnabled = true;
                _clip.IsEnabled=_whole.IsChecked!=true;
                _reviewButton.IsEnabled = Request().HasValue;
                _apply.IsEnabled = _review is { CanApply: true } reviewed && Request() == reviewed.Request;
            }
        }
    }
}
