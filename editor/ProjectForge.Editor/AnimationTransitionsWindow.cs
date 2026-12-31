using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Readable directed completion board with a detached multi-clip editing draft and one scene-level Apply.</summary>
internal sealed class AnimationTransitionsWindow : Window
{
    internal sealed record Result(SceneAnimationLibrary Library, Guid Selected);
    private sealed record Choice(Guid? Id,string Label)
    {
        public override string ToString()=>Label;
    }

    private readonly AnimationTransitionDraft _draft;
    private readonly bool _editable;
    private readonly string? _directory;
    private readonly TextBox _search=new(){Name="StudioAnimationBoardSearch",MaxLength=120};
    private readonly Button _preview=ButtonFor("StudioAnimationBoardPreview","AnimationPreview");
    private Guid _selected;
    private readonly StackPanel _rows=new() { Spacing=6 };
    private readonly TextBlock _summary=new() { TextWrapping=TextWrapping.Wrap, Foreground=Brushes.LightGray };
    private readonly TextBlock _selection=new() { FontWeight=FontWeight.Bold,TextWrapping=TextWrapping.Wrap };
    private readonly ComboBox _target=new() { Name="AnimationBoardTarget",HorizontalAlignment=HorizontalAlignment.Stretch };
    private readonly Button _link=ButtonFor("AnimationBoardLink","AnimationApplyFinish");
    private readonly Button _initial=ButtonFor("AnimationBoardInitial","AnimationDefaultClip");
    private readonly Button _moving=ButtonFor("AnimationBoardMoving","AnimationSetMoving");
    private readonly Button _undo=ButtonFor("AnimationBoardUndo","AnimationTimelineUndo");
    private readonly Button _redo=ButtonFor("AnimationBoardRedo","AnimationTimelineRedo");
    private readonly Button _apply=ButtonFor("AnimationBoardApply","GraphApply");
    private readonly TextBlock _cycle=new() { Name="AnimationBoardCycles",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold };

    private static string T(string key)=>EditorLocalization.Get(key);
    private static Button ButtonFor(string name,string key)=>new(){Name=name,Content=T(key)};

    internal AnimationTransitionsWindow(string entityName,SceneAnimationLibrary library,Guid selected,bool editable,string? directory=null)
    {
        _draft=new(library); _editable=editable; _directory=directory;
        _selected=library.Find(selected)?.Id??library.DefaultId;
        Title=T("AnimationBoardTitle")+" · "+entityName; Width=1000; Height=680; MinWidth=720; MinHeight=460;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid { Margin=new Thickness(12),RowDefinitions=new RowDefinitions("Auto,*,Auto"),
            ColumnDefinitions=new("*,6,294"),RowSpacing=8,ColumnSpacing=5 };
        root.ColumnDefinitions[0].MinWidth=340;root.ColumnDefinitions[2].MinWidth=230;
        var intro=new StackPanel { Spacing=5 };
        intro.Children.Add(new TextBlock { Text=T("AnimationBoardHelp"),TextWrapping=TextWrapping.Wrap });
        if(!editable) intro.Children.Add(new TextBlock { Text=T("AnimationBoardReadOnly"),Foreground=Brushes.Gold });
        intro.Children.Add(_summary); intro.Children.Add(_cycle);
        var hint=StudioAssetCatalog.Surface(intro);Grid.SetColumnSpan(hint,3);root.Children.Add(hint);
        _search.PlaceholderText=T("ResourceSearch");
        ToolTip.SetTip(_search,T("ResourceSearch")+" · Ctrl+F");
        var board=new ScrollViewer { Content=_rows,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        var boardBody=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=6,Children={_search}};
        Grid.SetRow(board,1);boardBody.Children.Add(board);
        var boardSection=StudioDialog.Section(T("AnimationBoardTitle"),boardBody);boardSection.Name="StudioAnimationBoardRoutes";
        Grid.SetRow(boardSection,1);root.Children.Add(boardSection);
        var divider=StudioDialog.Divider(root,1,1,"StudioAnimationBoardDivider");
        var details=new StackPanel{Spacing=8,Children={_selection,_preview,_target,_link,_initial,_moving}};
        var inspector=new ScrollViewer{Name="StudioAnimationBoardInspector",Content=StudioDialog.Section(T("AnimationFinishTarget"),details),
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        Grid.SetRow(inspector,1);Grid.SetColumn(inspector,2);root.Children.Add(inspector);
        var focus=StudioPaneFocus.Create(this,root,divider,inspector,"StudioAnimationBoardFocus");
        var cancel=ButtonFor("AnimationBoardCancel","Cancel"); cancel.IsCancel=true;_apply.Classes.Add("primary");
        var controls=new WrapPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
            Children={focus,_undo,_redo,cancel,_apply} };
        foreach(var child in controls.Children) child.Margin=new Thickness(6,0,0,0);
        Grid.SetRow(controls,2);Grid.SetColumnSpan(controls,3);root.Children.Add(controls);
        Content=root;
        _search.TextChanged+=(_,_)=>Refresh(preservePending:true);
        KeyDown+=(_,e)=>{if(!e.Handled&&e.Key==Avalonia.Input.Key.F&&e.KeyModifiers==Avalonia.Input.KeyModifiers.Control)
            {_search.Focus();_search.SelectAll();e.Handled=true;}};
        _search.KeyDown+=(_,e)=>{if(e.Key==Avalonia.Input.Key.Escape&&!string.IsNullOrEmpty(_search.Text)){_search.Text="";e.Handled=true;}};
        _preview.Click+=async(_,_)=>{
            if(_directory is not null&&_draft.Library.Find(_selected) is {} clip)
                await new AnimationPreviewWindow(_directory,clip.Clip).ShowDialog(this);
        };
        _target.SelectionChanged+=(_,_)=>UpdateButtons();
        _link.Click+=(_,_)=>{if(_editable&&_target.SelectedItem is Choice choice&&_draft.SetNext(_selected,choice.Id)) Refresh();};
        _initial.Click+=(_,_)=>{if(_editable&&_draft.SetDefault(_selected)) Refresh();};
        _moving.Click+=(_,_)=>{if(_editable&&_draft.SetMoving(_draft.Library.MovingId==_selected?null:_selected)) Refresh();};
        _undo.Click+=(_,_)=>{if(_editable){_draft.Move(false);Refresh();}};
        _redo.Click+=(_,_)=>{if(_editable){_draft.Move(true);Refresh();}};
        cancel.Click+=(_,_)=>Close(null);
        _apply.Click+=(_,_)=>{if(_editable&&_draft.Changed)Close(new Result(_draft.Library,_selected));};
        Refresh();
    }

    /// <summary>Localize legacy display only; every authored UUID and name remains untouched.</summary>
    private static string Label(NamedSpriteClip clip)=>clip.Id==SceneAnimationLibrary.LegacyId&&clip.Name=="Default"
        ?T("AnimationDefaultName"):clip.Name;

    /// <summary>Rebuild the bounded card list and routing details from the private draft.</summary>
    private void Refresh(bool preservePending=false)
    {
        var pendingTarget=preservePending?_target.SelectedItem as Choice:null;
        var library=_draft.Library;
        var cycles=_draft.CompletionCycles();
        int active=library.Clips.Count(clip=>!clip.Clip.Loop&&clip.NextId.HasValue);
        int dormant=library.Clips.Count(clip=>clip.Clip.Loop&&clip.NextId.HasValue);
        _summary.Text=EditorLocalization.Format("AnimationBoardSummary",library.Clips.Length,active,dormant);
        _cycle.Text=cycles.Count>0?EditorLocalization.Format("AnimationBoardCycle",cycles.Count):"";
        _cycle.IsVisible=cycles.Count>0;
        _rows.Children.Clear();
        for(int i=0;i<library.Clips.Length;i++)
        {
            var clip=library.Clips[i]; var next=library.Find(clip.NextId);
            string query=_search.Text?.Trim()??"";
            if(query.Length>0&&!Label(clip).Contains(query,StringComparison.OrdinalIgnoreCase)&&
                !clip.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase)&&
                (next is null||!Label(next).Contains(query,StringComparison.OrdinalIgnoreCase)))continue;
            var row=new Grid { ColumnDefinitions=new ColumnDefinitions("*,58,*"),ColumnSpacing=6 };
            var sourceText=new StackPanel { Spacing=3 };
            var sourceLabel=new TextBlock { Name="AnimationBoardSourceLabel"+i,
                Text=Label(clip)+(clip.Id==library.DefaultId?" ★":"")+(clip.Id==library.MovingId?" ▶":"")+(cycles.Contains(clip.Id)?" ↻":""),
                FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap };
            if(cycles.Contains(clip.Id)) sourceLabel.Foreground=Brushes.Gold;
            sourceText.Children.Add(sourceLabel);
            int markerCount=clip.Clip.Markers?.Count(marker=>marker is not null)??0;
            sourceText.Children.Add(new TextBlock { Text=EditorLocalization.Format("AnimationBoardClipInfo",
                new SpriteAnimationCursor(clip.Clip).DurationSeconds,clip.Clip.Frames.Length,markerCount,
                T(clip.Clip.Loop?"AnimationBoardLoop":"AnimationBoardOnce")),FontSize=12,TextWrapping=TextWrapping.Wrap });
            var source=new Button { Name="AnimationBoardSource"+i,Content=sourceText,HorizontalAlignment=HorizontalAlignment.Stretch,
                HorizontalContentAlignment=HorizontalAlignment.Left,Padding=new Thickness(9),
                Background=clip.Id==_selected?new SolidColorBrush(Color.Parse("#443528")):new SolidColorBrush(Color.Parse("#1D2330")) };
            source.BorderBrush=clip.Id==_selected?Brush.Parse("#FFC070"):Brush.Parse("#303947");
            ToolTip.SetTip(source,clip.Id.ToString("D"));
            Guid sourceId=clip.Id; source.Click+=(_,_)=>{_selected=sourceId;Refresh();};
            row.Children.Add(source);
            var arrow=new TextBlock { Name="AnimationBoardArrow"+i, Text=next is null?"—":clip.Clip.Loop?"⇢":"→",
                Foreground=next is null?Brushes.Gray:clip.Clip.Loop?Brushes.Gold:Brushes.Turquoise,
                FontSize=25,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center };
            Grid.SetColumn(arrow,1); row.Children.Add(arrow);
            var destination=new StackPanel { Spacing=3 };
            destination.Children.Add(new TextBlock {Text=next is null?T("AnimationNoTransition"):Label(next),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap});
            destination.Children.Add(new TextBlock {Text=T(next is null?"AnimationBoardNone":clip.Clip.Loop?"AnimationBoardDormant":"AnimationBoardActive"),
                FontSize=12,Foreground=clip.Clip.Loop&&next is not null?Brushes.Gold:Brushes.LightGray,TextWrapping=TextWrapping.Wrap});
            var target=new Button { Name="AnimationBoardDestination"+i, Content=destination,IsEnabled=next is not null,
                Padding=new Thickness(9), HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Left };
            if(next is not null){Guid nextId=next.Id;ToolTip.SetTip(target,nextId.ToString("D"));target.Click+=(_,_)=>{_selected=nextId;Refresh();};}
            Grid.SetColumn(target,2); row.Children.Add(target);
            _rows.Children.Add(row);
        }
        if(_rows.Children.Count==0)_rows.Children.Add(new TextBlock{Text=T("StudioAnimationNoMatches"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(9)});
        var selected=library.Find(_selected)!;
        _selection.Text=Label(selected)+" · "+selected.Id.ToString("D");
        _preview.IsEnabled=_directory is not null;
        var choices=new[]{new Choice(null,T("AnimationNoTransition"))}.Concat(library.Clips.Where(clip=>clip.Id!=_selected)
            .Select(clip=>new Choice(clip.Id,Label(clip)))).ToArray();
        _target.ItemsSource=choices;
        _target.SelectedIndex=Array.FindIndex(choices,item=>item.Id==(pendingTarget is null?selected.NextId:pendingTarget.Id));
        _moving.Content=T(library.MovingId==_selected?"AnimationClearMoving":"AnimationSetMoving");
        UpdateButtons();
    }

    /// <summary>Never enable mutation in read-only mode or while selection would be a no-op.</summary>
    private void UpdateButtons()
    {
        var library=_draft.Library;
        _target.IsEnabled=_editable&&library.Clips.Length>1;
        _link.IsEnabled=_editable&&_target.SelectedItem is Choice choice&&choice.Id!=library.Find(_selected)?.NextId;
        _initial.IsEnabled=_editable&&library.DefaultId!=_selected;
        _moving.IsEnabled=_editable&&library.DefaultId!=_selected;
        _undo.IsEnabled=_editable&&_draft.CanUndo;
        _redo.IsEnabled=_editable&&_draft.CanRedo;
        _apply.IsEnabled=_editable&&_draft.Changed;
    }
}
