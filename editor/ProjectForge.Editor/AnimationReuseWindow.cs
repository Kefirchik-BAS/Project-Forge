using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Choose a saved scene and exact object, then explicitly review and import its whole animation library.</summary>
internal sealed class AnimationReuseWindow : Window
{
    private readonly AnimationReuseScene[] _allScenes;
    private readonly TextBox _sceneSearch=new(){Name="AnimationReuseSceneSearch",MaxLength=128};
    private readonly TextBox _objectSearch=new(){Name="AnimationReuseObjectSearch",MaxLength=128};
    private readonly TextBlock _sceneCount=new(){Name="AnimationReuseSceneCount",FontSize=11,Opacity=.8};
    private readonly TextBlock _objectCount=new(){Name="AnimationReuseObjectCount",FontSize=11,Opacity=.8};
    private readonly ListBox _scenes = new() { Name = "AnimationReuseScenes" };
    private readonly ListBox _objects = new() { Name = "AnimationReuseObjects" };
    private readonly string? _directory;
    private readonly ComboBox _clipChoice=new(){Name="StudioAnimationReuseClip",HorizontalAlignment=HorizontalAlignment.Stretch,IsEnabled=false};
    private readonly Button _preview=new(){Name="StudioAnimationReusePreview",Content=T("AnimationPreview"),IsEnabled=false};
    private readonly ListBox _details = new() { Name = "AnimationReuseDetails" };
    private readonly TextBlock _status = new() { Name = "AnimationReuseStatus", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
    private readonly Button _reviewButton = new() { Name = "AnimationReuseReview", Content = T("AnimationReuseReview"), IsEnabled = false };
    private readonly Button _apply = new() { Name = "AnimationReuseApply", Content = T("AnimationReuseApply"), IsEnabled = false };
    private readonly Func<AnimationReuseScene, Task<AnimationReuseSources>> _list;
    private readonly Func<AnimationReuseSources, AnimationReuseSource, CancellationToken, Task<AnimationReuseReview>> _inspect;
    private AnimationReuseScene? _requestedScene;
    private AnimationReuseSources? _listed;
    private AnimationReuseReview? _approved;
    private CancellationTokenSource? _inspection;
    private AnimationReuseSources? _reviewingList;
    private AnimationReuseSource? _reviewingSource;
    private int _loadVersion;
    private bool _closed,_filteringScenes,_filteringSources;
    private static string T(string key) => EditorLocalization.Get(key);

    internal AnimationReuseWindow(AnimationReuseScene[] scenes, ForgeSceneEntity target,
        Func<AnimationReuseScene, Task<AnimationReuseSources>> list,
        Func<AnimationReuseSources, AnimationReuseSource, CancellationToken, Task<AnimationReuseReview>> inspect,string? directory=null)
    {
        _list = list; _inspect = inspect;_directory=directory;_allScenes=scenes;
        _sceneSearch.PlaceholderText=T("AnimationReuseSceneSearch");_objectSearch.PlaceholderText=T("AnimationReuseObjectSearch");
        Title = T("AnimationReuseTitle"); Width = 1000; Height = 680; MinWidth = 680; MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var body = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8 };
        var intro = new StackPanel { Spacing = 5 };
        intro.Children.Add(new TextBlock { Text = T("AnimationReuseHelp"), TextWrapping = TextWrapping.Wrap });
        intro.Children.Add(new SelectableTextBlock { Text = EditorLocalization.Format("AnimationReuseTarget", target.Name, target.Id.ToString("D")),
            TextWrapping = TextWrapping.Wrap });
        intro.Children.Add(_status);body.Children.Add(StudioAssetCatalog.Surface(intro));
        var columns = new Grid { ColumnDefinitions = new("306,6,*"), ColumnSpacing = 5 };
        columns.ColumnDefinitions[0].MinWidth=220;columns.ColumnDefinitions[2].MinWidth=250;
        var selectors = new Grid { RowDefinitions = new("*,*"), RowSpacing = 6 };
        _scenes.ItemTemplate = new FuncDataTemplate<AnimationReuseScene>((row, _) => Row(row?.ToString() ?? ""));
        var sceneRows=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=5,Children={_sceneSearch}};
        Grid.SetRow(_scenes,1);sceneRows.Children.Add(_scenes);Grid.SetRow(_sceneCount,2);sceneRows.Children.Add(_sceneCount);
        var sceneSection=StudioDialog.Section(T("AnimationReuseSceneLabel"),sceneRows);selectors.Children.Add(sceneSection);
        _objects.ItemTemplate = new FuncDataTemplate<AnimationReuseSource>((row, _) => Row(row?.ToString() ?? ""));
        var objectRows=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=5,Children={_objectSearch}};
        Grid.SetRow(_objects,1);objectRows.Children.Add(_objects);Grid.SetRow(_objectCount,2);objectRows.Children.Add(_objectCount);
        var objectSection=StudioDialog.Section(T("AnimationReuseObjectLabel"),objectRows);Grid.SetRow(objectSection,1);selectors.Children.Add(objectSection);
        columns.Children.Add(selectors);
        StudioDialog.Divider(columns,1,0,"StudioAnimationReuseDivider");
        var detail = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 5 };
        _clipChoice.ItemTemplate=new FuncDataTemplate<NamedSpriteClip>((clip,_)=>Row(clip?.Name??""));
        var chooser=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6,Children={_clipChoice}};
        Grid.SetColumn(_preview,1);chooser.Children.Add(_preview);
        detail.Children.Add(StudioDialog.Section(T("AnimationPreview"),chooser));
        Grid.SetRow(_details, 1); detail.Children.Add(_details);
        _details.ItemTemplate = new FuncDataTemplate<string>((row, _) => Row(row ?? ""));
        var section=StudioDialog.Section(T("AnimationReusePreview"),detail);section.Name="StudioAnimationReuseDetails";
        Grid.SetColumn(section, 2); columns.Children.Add(section);
        Grid.SetRow(columns, 1); body.Children.Add(columns);
        var cancel = new Button { Content = T("Cancel"), Name = "AnimationReuseCancel", IsCancel = true };
        cancel.Click += (_, _) => Close();
        _apply.Classes.Add("primary");
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, _reviewButton, _apply } };
        Grid.SetRow(buttons, 2); body.Children.Add(buttons); Content = body;
        _clipChoice.SelectionChanged+=(_,_)=>_preview.IsEnabled=_directory is not null&&_approved is {} reviewed&&
            ExactSelection(reviewed)&&_clipChoice.SelectedItem is NamedSpriteClip clip&&reviewed.Library.Find(clip.Id) is not null;
        _preview.Click+=async(_,_)=>{
            if(_directory is not null&&_approved is {} reviewed&&ExactSelection(reviewed)&&
                _clipChoice.SelectedItem is NamedSpriteClip picked&&reviewed.Library.Find(picked.Id) is {} clip)
                await new AnimationPreviewWindow(_directory,clip.Clip).ShowDialog(this);
        };
        _scenes.SelectionChanged += async (_, _) => {if(!_filteringScenes)await LoadSceneAsync();};
        _objects.SelectionChanged += (_, _) => {if(!_filteringSources)RefreshSource();};
        _sceneSearch.TextChanged+=async(_,_)=>await FilterScenesAsync();
        _objectSearch.TextChanged+=(_,_)=>FilterSources();
        _reviewButton.Click += async (_, _) => await ReviewAsync();
        _apply.Click += (_, _) =>
        {
            if (_approved is { } reviewed && ExactSelection(reviewed)) Close(reviewed);
            else RefreshSource();
        };
        Closed += (_, _) => { _closed = true; _inspection?.Cancel(); };
        _status.Text = scenes.Length == 0 ? T("AnimationReuseEmptyScenes") : T("AnimationReuseChooseScene");
        _=FilterScenesAsync();FilterSources();
    }

    /// <summary>Search exact scene and object identities, not merely names. Search never implicitly selects a new source.</summary>
    private bool SceneMatches(AnimationReuseScene scene)=>scene.ToString().Contains(_sceneSearch.Text?.Trim()??"",StringComparison.OrdinalIgnoreCase);
    /// <summary>Check the raw object search against the exact displayed identity.</summary>
    private bool SourceMatches(AnimationReuseSource source)=>source.ToString().Contains(_objectSearch.Text?.Trim()??"",StringComparison.OrdinalIgnoreCase);
    /// <summary>Retain an eligible scene and avoid reloading when the exact selection is unchanged.</summary>
    private async Task FilterScenesAsync()
    {
        var selected=_scenes.SelectedItem as AnimationReuseScene;
        var rows=_allScenes.Where(SceneMatches).ToArray();
        _filteringScenes=true;
        try{_scenes.ItemsSource=rows;_scenes.SelectedItem=rows.FirstOrDefault(row=>row==selected);}
        finally{_filteringScenes=false;}
        _sceneCount.Text=EditorLocalization.Format("AnimationReuseShown",rows.Length,_allScenes.Length);
        await LoadSceneAsync();
    }
    /// <summary>Filter the already loaded scene snapshot and retain only an explicitly chosen matching object.</summary>
    private void FilterSources()
    {
        var selected=_objects.SelectedItem as AnimationReuseSource;
        var all=_listed?.Sources??[];var rows=all.Where(SourceMatches).ToArray();
        _filteringSources=true;
        try{_objects.ItemsSource=rows;_objects.SelectedItem=rows.FirstOrDefault(row=>row==selected);}
        finally{_filteringSources=false;}
        _objectCount.Text=EditorLocalization.Format("AnimationReuseShown",rows.Length,all.Length);
        RefreshSource();
    }

    /// <summary>Wrap names and exact identities in the narrow side column rather than hiding them by truncation.</summary>
    private static TextBlock Row(string label) => new() { Text = label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(2) };

    /// <summary>Read only the chosen saved scene; ignore delayed results after a different choice or close.</summary>
    private async Task LoadSceneAsync()
    {
        var scene = _scenes.SelectedItem as AnimationReuseScene;
        if (scene == _requestedScene) return;
        int version = ++_loadVersion;
        _requestedScene = scene; _listed = null; InvalidateReview();
        FilterSources();
        _status.Text = T("AnimationReuseChooseScene");
        if (scene is null) return;
        _status.Text = T("ResourceLoading");
        try
        {
            var listed = await _list(scene);
            if (_closed || _loadVersion != version || _requestedScene != scene) return;
            _listed = listed; FilterSources();
            _status.Text = listed.Sources.Length == 0 ? T("AnimationReuseEmptyObjects") : T("AnimationReuseChooseObject");
            RefreshSource();
        }
        catch (Exception error)
        {
            if (!_closed && _loadVersion == version && _requestedScene == scene) _status.Text = T("AnimationReuseError") + " " + error.Message;
        }
    }

    /// <summary>Only the exact selected scene revision and object can authorize the reviewed result.</summary>
    private bool ExactSelection(AnimationReuseReview reviewed) => _listed is { } listed &&
        _scenes.SelectedItem is AnimationReuseScene scene && scene == listed.Scene && scene == reviewed.Scene && SceneMatches(scene) &&
        listed.Revision == reviewed.Revision && _objects.SelectedItem is AnimationReuseSource source && source == reviewed.Source && SourceMatches(source);

    /// <summary>Clear old approval and cancel outstanding image validation; do not alter any source or target.</summary>
    private void InvalidateReview()
    {
        _inspection?.Cancel(); _inspection = null; _reviewingList = null; _reviewingSource = null;
        _approved = null; _apply.IsEnabled = false; _reviewButton.IsEnabled = false;
        _details.ItemsSource = Array.Empty<string>();
        _clipChoice.ItemsSource=Array.Empty<NamedSpriteClip>();_clipChoice.IsEnabled=_preview.IsEnabled=false;
    }

    private void RefreshSource()
    {
        if (_approved is { } reviewed && ExactSelection(reviewed)) return;
        // A delayed SelectionChanged event for the same exact selection must not cancel its review.
        if (_inspection is not null && _reviewingList is { } pending && ReferenceEquals(pending, _listed) &&
            _scenes.SelectedItem is AnimationReuseScene current && current == pending.Scene &&
            _objects.SelectedItem is AnimationReuseSource selected && selected == _reviewingSource) return;
        InvalidateReview();
        _reviewButton.IsEnabled = _listed is { } listed && _scenes.SelectedItem is AnimationReuseScene scene &&
            scene == listed.Scene && SceneMatches(scene) && _objects.SelectedItem is AnimationReuseSource source && listed.Sources.Contains(source) && SourceMatches(source);
        if (_reviewButton.IsEnabled) _status.Text = T("AnimationReuseNeedReview");
    }

    /// <summary>Publish complete clip metadata and verified asset paths; never authorize partially checked input.</summary>
    private async Task ReviewAsync()
    {
        if (_listed is not { } listed || _scenes.SelectedItem is not AnimationReuseScene scene || scene != listed.Scene || !SceneMatches(scene) ||
            _objects.SelectedItem is not AnimationReuseSource source || !listed.Sources.Contains(source) || !SourceMatches(source)) return;
        InvalidateReview();
        var token = new CancellationTokenSource(); _inspection = token;
        _reviewingList = listed; _reviewingSource = source; _status.Text = T("ResourceLoading");
        try
        {
            var review = await _inspect(listed, source, token.Token);
            if (_closed || !ReferenceEquals(_inspection, token) || !ExactSelection(review)) return;
            _approved = review;
            var library = review.Library;
            var details = new List<string>();
            foreach (var clip in library.Clips)
            {
                var animation = clip.Clip;
                string[] options = [animation.Loop ? T("AnimationLoop") : T("AnimationReuseOnce"),
                    animation.MotionOnly ? T("AnimationMotionOnly") : "", animation.PingPong ? T("AnimationPingPong") : "",
                    animation.Reverse ? T("AnimationReverse") : ""];
                details.Add(clip.Name + (clip.Id == library.DefaultId ? " ★" : "") + (clip.Id == library.MovingId ? " ▶" : "") +
                    " · " + EditorLocalization.Format("AnimationReuseClipSummary", animation.Frames.Length, animation.FramesPerSecond,
                        animation.Markers?.Count(marker => marker is not null) ?? 0) + " · " +
                    string.Join(", ", options.Where(option => option.Length != 0)) +
                    (clip.NextId is Guid next ? " → " + library.Find(next)!.Name : ""));
                foreach (var (frame, i) in animation.VisualFrames.Select((frame, i) => (frame, i)))
                    details.Add($"   {i + 1}. {frame.Path}" +
                        (frame.Region is { } crop ? $" [{crop.X},{crop.Y} {crop.Width}×{crop.Height}]" : "") +
                        $" ×{animation.HoldAt(i)}" + (animation.MarkerAt(i) is { } marker ? $" ◆ {marker.Name}" : ""));
            }
            details.Add(T("AnimationReuseAssets"));
            details.AddRange(review.Assets.Select(asset => $"✓ {asset.Path} · {asset.Size.Width}×{asset.Size.Height}"));
            _details.ItemsSource = details;
            _clipChoice.ItemsSource=library.Clips;_clipChoice.IsEnabled=true;_clipChoice.SelectedItem=library.Default;
            _status.Text = EditorLocalization.Format("AnimationReuseReviewed", library.Clips.Length,
                library.Clips.Sum(clip => clip.Clip.Frames.Length), review.Assets.Length);
            _apply.IsEnabled = true; _reviewButton.IsEnabled = true;
        }
        catch (OperationCanceledException) { }
        catch (Exception error)
        {
            if (!_closed && ReferenceEquals(_inspection, token))
            { _status.Text = T("AnimationReuseError") + " " + error.Message; _reviewButton.IsEnabled = true; }
        }
        finally
        {
            if (ReferenceEquals(_inspection, token)) { _inspection = null; _reviewingList = null; _reviewingSource = null; }
            token.Dispose();
        }
    }
}
