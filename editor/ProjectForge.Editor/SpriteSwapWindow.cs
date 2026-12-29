using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Explicit destination selection and review for one undoable in-memory scene edit.</summary>
internal sealed class SpriteSwapWindow : Window
{
    private readonly ProjectResourceEntry[] _targets;
    private readonly Func<ProjectResourceEntry, bool, Task<SpriteSwapReview>> _inspect;
    private readonly CheckBox _includeAnimation = new() { Name = "SpriteSwapIncludeAnimation" };
    private readonly ListBox _list = new() { Name = "SpriteSwapTargets" };
    private readonly TextBox _search = new() { Name = "SpriteSwapSearch", MaxLength = 200 };
    private readonly Button _check = new() { Name = "SpriteSwapInspect", IsEnabled = false };
    private readonly Button _apply = new() { Name = "SpriteSwapApply", IsEnabled = false };
    private readonly Button _cancel = new() { Name = "SpriteSwapCancel", IsCancel = true };
    private readonly Image _preview = new() { Height = 110, Stretch = Stretch.Uniform };
    private readonly SelectableTextBlock _summary = new() { Name = "SpriteSwapReport", TextWrapping = TextWrapping.Wrap };
    private SpriteSwapReview? _review;
    private Bitmap? _bitmap;
    private bool _busy, _closed;
    private static string T(string key) => EditorLocalization.Get(key);

    internal SpriteSwapWindow(ProjectResourceEntry source, IImage? sourcePreview, ProjectResourceEntry[] targets,
        Func<ProjectResourceEntry, bool, Task<SpriteSwapReview>> inspect)
    {
        _targets = targets; _inspect = inspect;
        Title = T("SpriteSwapTitle"); Width = 780; Height = 615; MinWidth = 570; MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 10 };
        var intro = new StackPanel { Spacing = 5 };
        intro.Children.Add(new SelectableTextBlock { Text = T("SpriteSwapSource") + " " + source.RelativePath,
            TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
        intro.Children.Add(new TextBlock { Text = T("SpriteSwapHelp"), TextWrapping = TextWrapping.Wrap });
        _includeAnimation.Content=T("SpriteSwapIncludeAnimation");
        ToolTip.SetTip(_includeAnimation,T("SpriteSwapAnimationHelp"));
        intro.Children.Add(_includeAnimation);
        root.Children.Add(intro);
        var body = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 12 };
        var left = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 6 };
        _search.PlaceholderText = T("SpriteSwapSearchHint");
        left.Children.Add(_search);
        _list.ItemTemplate = new FuncDataTemplate<ProjectResourceEntry>((entry, _) =>
            new TextBlock { Text = entry?.RelativePath ?? "", TextTrimming = TextTrimming.CharacterEllipsis });
        Grid.SetRow(_list, 1); left.Children.Add(_list);
        _check.Content = T("SpriteSwapInspect"); Grid.SetRow(_check, 2); left.Children.Add(_check);
        body.Children.Add(left);
        var details = new StackPanel { Spacing = 6 };
        var images = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 6 };
        images.Children.Add(new Image { Source = sourcePreview, Height = 110, Stretch = Stretch.Uniform });
        Grid.SetColumn(_preview, 1); images.Children.Add(_preview); details.Children.Add(images);
        details.Children.Add(_summary);
        var right = new ScrollViewer { Content = details };
        Grid.SetColumn(right, 1); body.Children.Add(right); Grid.SetRow(body, 1); root.Children.Add(body);
        _apply.Content = T("SpriteSwapApply"); _cancel.Content = T("Cancel");
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { _cancel, _apply } };
        Grid.SetRow(footer, 2); root.Children.Add(footer); Content = root;
        _search.TextChanged += (_, _) => Filter();
        _list.SelectionChanged += (_, _) => { if (_review?.Target != _list.SelectedItem as ProjectResourceEntry) Invalidate(); };
        _includeAnimation.IsCheckedChanged += (_, _) =>
        {
            if(_review?.IncludeAnimation!=(_includeAnimation.IsChecked==true))Invalidate();
        };
        _check.Click += async (_, _) => await InspectAsync();
        _apply.Click += (_, _) =>
        {
            if (!_busy && _review is { CanApply: true } review && Equals(review.Target, _list.SelectedItem) &&
                review.IncludeAnimation==(_includeAnimation.IsChecked==true)) Close(review);
        };
        _cancel.Click += (_, _) => Close();
        Closing += (_, args) => { if (_busy) args.Cancel = true; };
        Closed += (_, _) => { _closed = true; _preview.Source = null; _bitmap?.Dispose(); };
        Opened += (_, _) => _search.Focus();
        Filter(); Invalidate();
    }

    /// <summary>Filter the bounded resource inventory without decoding unrelated assets.</summary>
    private void Filter()
    {
        var before = _list.SelectedItem;
        _list.ItemsSource = ProjectResourceCatalog.Filter(_targets, ProjectResourceKind.Sprite, _search.Text);
        _list.SelectedItem = _list.Items.OfType<ProjectResourceEntry>().FirstOrDefault(entry => Equals(entry, before));
        if (!Equals(_review?.Target, _list.SelectedItem)) Invalidate();
    }

    /// <summary>Changing the destination invalidates confirmation and releases its preview bitmap.</summary>
    private void Invalidate()
    {
        _review = null; _preview.Source = null; _bitmap?.Dispose(); _bitmap = null;
        _apply.IsEnabled = false; _check.IsEnabled = !_busy && _list.SelectedItem is ProjectResourceEntry;
        _summary.Text = T("SpriteSwapReviewFirst");
    }

    /// <summary>Decode only the selected destination and build a review tied to the exact selected entry.</summary>
    private async Task InspectAsync()
    {
        if (_busy || _list.SelectedItem is not ProjectResourceEntry selected) return;
        Invalidate();
        bool includeAnimation=_includeAnimation.IsChecked==true;
        _busy = true; _search.IsEnabled = _list.IsEnabled = _check.IsEnabled = _cancel.IsEnabled = _includeAnimation.IsEnabled = false;
        _summary.Text = T("ResourceLoading");
        try
        {
            var review = await _inspect(selected,includeAnimation);
            if (_closed || !Equals(selected, _list.SelectedItem)||includeAnimation!=(_includeAnimation.IsChecked==true)) return;
            using var stream = new MemoryStream(review.Bytes, writable: false);
            _bitmap = new Bitmap(stream); _preview.Source = _bitmap; _review = review;
            string[] rows = review.Rows.Take(120).Select(row =>
                (row.Eligible ? "✓ " : "• ") + row.Name + " · " + row.Id.ToString("D") +
                (review.IncludeAnimation?(row.ClipId is Guid clipId && row.FrameIndex is int index?
                    " · "+EditorLocalization.Format("SpriteSwapFrame",row.ClipName??"",clipId,index+1):
                    " · "+T("SpriteSwapBase")):"") +
                (row.Region is { } region ? $" [{region.X},{region.Y} {region.Width}×{region.Height}]" : "") +
                (row.Exclusion is { } reason ? " · " + T(reason) : "")).ToArray();
            _summary.Text = selected.RelativePath + $" · {review.Size.Width}×{review.Size.Height}\n" +
                (review.IncludeAnimation?EditorLocalization.Format("SpriteSwapReferenceCounts",review.Rows.Count(row=>row.Eligible&&row.ClipId is null),
                    review.Rows.Count(row=>row.Eligible&&row.ClipId.HasValue),review.Rows.Where(row=>row.Eligible).Select(row=>row.Id).Distinct().Count(),
                    review.Rows.Count(row=>!row.Eligible)):
                    EditorLocalization.Format("SpriteSwapCounts",review.Rows.Count(row=>row.Eligible),review.Rows.Count(row=>!row.Eligible))) + "\n" +
                (review.Rows.Any(row => row.Exclusion == "SpriteSwapRegionBlocked") ? T("SpriteSwapRegionBlocked") + "\n" : "") +
                string.Join("\n", rows) + (review.Rows.Length > rows.Length ? "\n" + EditorLocalization.Format(review.IncludeAnimation?"SpriteSwapMoreReferences":"SpriteSwapMore", review.Rows.Length - rows.Length) : "");
        }
        catch (InvalidDataException error) { _summary.Text=error.Message; }
        catch (Exception) { _summary.Text = T("SpriteSwapUnavailable"); }
        finally
        {
            _busy = false;
            if (!_closed)
            {
                _search.IsEnabled = _list.IsEnabled = _cancel.IsEnabled = _includeAnimation.IsEnabled = true;
                _check.IsEnabled = _list.SelectedItem is ProjectResourceEntry;
                _apply.IsEnabled = _review?.CanApply == true;
            }
        }
    }
}
