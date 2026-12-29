using Avalonia;
using Avalonia.Controls;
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
    private bool _busy, _closed;
    private static string T(string key) => EditorLocalization.Get(key);

    internal GroupAnimationCopyWindow(ForgeSceneEntity[] selected,
        Func<GroupAnimationCopyRequest, CancellationToken, Task<GroupAnimationCopyReview>> inspect)
    {
        _inspect = inspect;
        Title = T("GroupAnimationTitle"); Width = 740; Height = 595; MinWidth = 535; MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,Auto,*,Auto"), RowSpacing = 9 };
        root.Children.Add(new TextBlock { Text = T("GroupAnimationHelp"), TextWrapping = TextWrapping.Wrap });
        var field = new StackPanel { Spacing = 5, Children = {
            new TextBlock { Text = T("GroupAnimationSourceLabel") }, _source, _whole,
            new TextBlock { Text = T("GroupAnimationClipLabel") }, _clip } };
        Grid.SetRow(field, 1); root.Children.Add(field);
        _source.HorizontalAlignment = _clip.HorizontalAlignment = HorizontalAlignment.Stretch;
        _source.ItemsSource = selected.Select(e => (Entity: e, Library: SceneAnimationLibrary.Read(e)))
            .Where(item => item.Library is not null)
            .Select(item => new SourceChoice(item.Entity.Id, item.Entity.Name + " [" + item.Entity.Id.ToString("D") + "]",
                item.Library!)).ToArray();
        var scroll = new ScrollViewer { Content = _report, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 2); root.Children.Add(scroll);
        _reviewButton.Content = T("GroupAnimationReview"); _apply.Content = T("GroupAnimationApply");
        var cancel = new Button { Name = "GroupAnimationCancel", Content = T("Cancel"), IsCancel = true };
        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, _reviewButton, _apply } };
        foreach (var button in footer.Children.OfType<Button>()) button.Margin = new Thickness(4, 0, 0, 0);
        Grid.SetRow(footer, 3); root.Children.Add(footer); Content = root;
        _source.SelectionChanged += (_, _) => UpdateSource();
        _clip.SelectionChanged += (_, _) => Invalidate();
        _whole.IsCheckedChanged += (_,_) => Invalidate();
        _reviewButton.Click += async (_, _) => await ReviewAsync();
        _apply.Click += (_, _) =>
        {
            if (!_busy && _review is { CanApply: true } review && Request() == review.Request) Close(review);
        };
        cancel.Click += (_, _) => Close();
        Closed += (_, _) => { _closed = true; _stop.Cancel(); };
        _source.SelectedIndex = 0; UpdateSource();
    }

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
        if(_source.SelectedItem is not SourceChoice source)return null;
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
        { _apply.IsEnabled = !_busy && review.CanApply; return; }
        _review = null; _apply.IsEnabled = false;
        if (!_busy) _report.Text = T("GroupAnimationReviewFirst");
    }

    /// <summary>Show source clip and exact target rows after checking actual frame bytes.</summary>
    private async Task ReviewAsync()
    {
        if (_busy || Request() is not { } request || _source.SelectedItem is not SourceChoice source) return;
        var choice=_clip.SelectedItem as ClipChoice;
        _busy = true; _review = null; Invalidate();
        _source.IsEnabled = _clip.IsEnabled = _whole.IsEnabled = false; _report.Text = T("ResourceLoading");
        try
        {
            var review = await _inspect(request, _stop.Token);
            if (_closed || Request() != request) return;
            _review = review;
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
                _source.IsEnabled = _whole.IsEnabled = true;
                _clip.IsEnabled=_whole.IsChecked!=true;
                _reviewButton.IsEnabled = Request().HasValue;
                _apply.IsEnabled = _review is { CanApply: true } reviewed && Request() == reviewed.Request;
            }
        }
    }
}
