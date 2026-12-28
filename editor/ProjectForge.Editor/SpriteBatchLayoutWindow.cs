using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Multi-resource basket, explicit world grid and exact read-only review before creation.</summary>
internal sealed class SpriteBatchLayoutWindow : Window
{
    private readonly ProjectResourceEntry[] _all;
    private readonly List<ProjectResourceEntry> _chosen = [];
    private readonly Func<SpriteBatchRequest, CancellationToken, Task<SpriteBatchReview>> _inspect;
    private readonly CancellationTokenSource _stop = new();
    private readonly ListBox _available = new() { Name = "BatchSpriteAvailable", SelectionMode = SelectionMode.Multiple };
    private readonly ListBox _basket = new() { Name = "BatchSpriteBasket", SelectionMode = SelectionMode.Multiple };
    private readonly TextBox _search = new() { Name = "BatchSpriteSearch", MaxLength = 200 };
    private readonly TextBox _columns = new() { Name = "BatchSpriteColumns", Text = "4", MaxLength = 2 };
    private readonly TextBox _gap = new() { Name = "BatchSpriteGap", Text = "16", MaxLength = 3 };
    private readonly TextBox _x = new() { Name = "BatchSpriteX", MaxLength = 20 };
    private readonly TextBox _y = new() { Name = "BatchSpriteY", MaxLength = 20 };
    private readonly Button _add = new() { Name = "BatchSpriteAdd" }, _remove = new() { Name = "BatchSpriteRemove" };
    private readonly Button _reviewButton = new() { Name = "BatchSpriteReview" }, _apply = new() { Name = "BatchSpriteApply", IsEnabled = false };
    private readonly SelectableTextBlock _report = new() { Name = "BatchSpriteReport", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _count = new() { Name = "BatchSpriteCount", TextWrapping = TextWrapping.Wrap };
    private readonly Canvas _scheme = new() { Name = "BatchSpriteScheme", Width = 270, Height = 126, Background = new SolidColorBrush(Color.Parse("#252A35")), IsVisible = false };
    private SpriteBatchReview? _review;
    private bool _busy, _closed;
    private static string T(string key) => EditorLocalization.Get(key);

    internal SpriteBatchLayoutWindow(ProjectResourceEntry source, ProjectResourceEntry[] entries, double x, double y,
        Func<SpriteBatchRequest, CancellationToken, Task<SpriteBatchReview>> inspect)
    {
        _all = entries; _inspect = inspect;
        if (entries.FirstOrDefault(e => e.RelativePath == source.RelativePath) is { } initial) _chosen.Add(initial);
        _x.Text = x.ToString("0.##", CultureInfo.InvariantCulture); _y.Text = y.ToString("0.##", CultureInfo.InvariantCulture);
        Title = T("BatchSpriteTitle"); Width = 860; Height = 650; MinWidth = 680; MinHeight = 500;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,1.1*,Auto,*,Auto"), RowSpacing = 8 };
        root.Children.Add(new TextBlock { Text = T("BatchSpriteHelp"), TextWrapping = TextWrapping.Wrap });
        var baskets = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 10 };
        var left = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 4 };
        var right = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 4 };
        _search.PlaceholderText = T("ResourceSearch");
        foreach (var list in new[] { _available, _basket })
            list.ItemTemplate = new FuncDataTemplate<ProjectResourceEntry>((entry, _) => new TextBlock
                { Text = entry?.RelativePath ?? "", TextTrimming = TextTrimming.CharacterEllipsis });
        _add.Content = T("BatchSpriteAdd"); _remove.Content = T("BatchSpriteRemove");
        left.Children.Add(_search); Grid.SetRow(_available, 1); left.Children.Add(_available); Grid.SetRow(_add, 2); left.Children.Add(_add);
        right.Children.Add(_count); Grid.SetRow(_basket, 1); right.Children.Add(_basket); Grid.SetRow(_remove, 2); right.Children.Add(_remove);
        baskets.Children.Add(left); Grid.SetColumn(right, 1); baskets.Children.Add(right); Grid.SetRow(baskets, 1); root.Children.Add(baskets);
        var fields = new Grid { ColumnDefinitions = new("*,*,*,*"), ColumnSpacing = 8 };
        var boxes = new[] { _columns, _gap, _x, _y };
        string[] labels = ["BatchSpriteColumns", "BatchSpriteGap", "BatchSpriteX", "BatchSpriteY"];
        for (int i = 0; i < boxes.Length; i++)
        {
            var field = new StackPanel { Spacing = 3, Children = { new TextBlock { Text = T(labels[i]), TextWrapping = TextWrapping.Wrap }, boxes[i] } };
            Grid.SetColumn(field, i); fields.Children.Add(field);
            boxes[i].TextChanged += (_, _) => Invalidate();
        }
        Grid.SetRow(fields, 2); root.Children.Add(fields);
        var details = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 8 };
        details.Children.Add(_scheme);
        var scroll = new ScrollViewer { Content = _report, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Grid.SetColumn(scroll, 1); details.Children.Add(scroll); Grid.SetRow(details, 3); root.Children.Add(details);
        _reviewButton.Content = T("BatchSpriteReview"); _apply.Content = T("BatchSpriteCreate");
        var cancel = new Button { Name = "BatchSpriteCancel", Content = T("Cancel"), IsCancel = true };
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, _reviewButton, _apply } };
        Grid.SetRow(footer, 4); root.Children.Add(footer); Content = root;
        _search.TextChanged += (_, _) => Filter();
        _add.Click += (_, _) =>
        {
            var requested = _available.SelectedItems!.OfType<ProjectResourceEntry>().Select(e => e.RelativePath).ToHashSet(StringComparer.Ordinal);
            var adding = _available.Items.OfType<ProjectResourceEntry>().Where(e => requested.Contains(e.RelativePath) &&
                !_chosen.Any(c => c.RelativePath == e.RelativePath)).ToArray();
            if (_chosen.Count + adding.Length > SpriteBatchLayout.Limit)
            { _report.Text = EditorLocalization.Format("BatchSpriteLimit", SpriteBatchLayout.Limit); return; }
            _chosen.AddRange(adding); RefreshBasket();
        };
        _remove.Click += (_, _) =>
        {
            var remove = _basket.SelectedItems!.OfType<ProjectResourceEntry>().Select(e => e.RelativePath).ToHashSet(StringComparer.Ordinal);
            _chosen.RemoveAll(e => remove.Contains(e.RelativePath)); RefreshBasket();
        };
        _reviewButton.Click += async (_, _) => await ReviewAsync();
        _apply.Click += (_, _) =>
        {
            if (!_busy && _review is { } reviewed && Request() is { } current && reviewed.Request.Same(current)) Close(reviewed);
        };
        cancel.Click += (_, _) => Close();
        Closed += (_, _) => { _closed = true; _stop.Cancel(); };
        Filter(); RefreshBasket();
    }

    /// <summary>Basket preserves exact paths even when the resource search changes.</summary>
    private void Filter() => _available.ItemsSource = ProjectResourceCatalog.Filter(_all, ProjectResourceKind.Sprite, _search.Text);
    private void RefreshBasket()
    {
        _basket.ItemsSource = _chosen.ToArray();
        _count.Text = EditorLocalization.Format("BatchSpriteCount", _chosen.Count, SpriteBatchLayout.Limit);
        Invalidate();
    }

    /// <summary>Read raw current controls before review or confirmation, not a stale value-change event.</summary>
    private SpriteBatchRequest? Request()
    {
        static bool Number(string? text, out double value) => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
            double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value);
        if (!int.TryParse(_columns.Text, out int columns) || !int.TryParse(_gap.Text, out int gap) ||
            !Number(_x.Text, out double x) || !Number(_y.Text, out double y)) return null;
        var request = new SpriteBatchRequest(_chosen.ToArray(), columns, gap, x, y);
        return SpriteBatchLayout.Valid(request) ? request : null;
    }

    private void Invalidate()
    {
        _review = null; _apply.IsEnabled = false; _scheme.IsVisible = false; _scheme.Children.Clear();
        _reviewButton.IsEnabled = !_busy && Request() is not null;
        _report.Text = Request() is null ? T("BatchSpriteInvalid") : T("BatchSpriteReviewFirst");
    }

    /// <summary>Decode only chosen assets and render a size-proportional schematic plus every exact row.</summary>
    private async Task ReviewAsync()
    {
        if (_busy || Request() is not { } request) return;
        _busy = true; Invalidate();
        _add.IsEnabled = _remove.IsEnabled = _search.IsEnabled = _available.IsEnabled = _basket.IsEnabled =
            _columns.IsEnabled = _gap.IsEnabled = _x.IsEnabled = _y.IsEnabled = false;
        _report.Text = T("ResourceLoading");
        try
        {
            var review = await _inspect(request, _stop.Token);
            if (_closed || Request() is not { } current || !review.Request.Same(current)) return;
            _review = review;
            double left = review.Rows.Min(r => r.Transform.PositionX - r.Marker.Width / 2);
            double top = review.Rows.Min(r => r.Transform.PositionY - r.Marker.Height / 2);
            double width = review.Rows.Max(r => r.Transform.PositionX + r.Marker.Width / 2) - left;
            double height = review.Rows.Max(r => r.Transform.PositionY + r.Marker.Height / 2) - top;
            double scale = Math.Min((_scheme.Width - 12) / width, (_scheme.Height - 12) / height);
            for (int i = 0; i < review.Rows.Length; i++)
            {
                var row = review.Rows[i];
                var marker = new Border { Width = Math.Max(1, row.Marker.Width * scale), Height = Math.Max(1, row.Marker.Height * scale),
                    Background = new SolidColorBrush(Color.Parse("#586C91")), BorderBrush = Brushes.LightSkyBlue, BorderThickness = new Thickness(1),
                    Child = new TextBlock { Text = (i + 1).ToString(), FontSize = 10, HorizontalAlignment = HorizontalAlignment.Center,
                        VerticalAlignment = VerticalAlignment.Center } };
                Canvas.SetLeft(marker, 6 + (row.Transform.PositionX - row.Marker.Width / 2 - left) * scale);
                Canvas.SetTop(marker, 6 + (row.Transform.PositionY - row.Marker.Height / 2 - top) * scale);
                _scheme.Children.Add(marker);
            }
            _scheme.IsVisible = true;
            _report.Text = string.Join("\n\n", review.Rows.Select((r, i) => $"{i + 1}. {r.Name} · {r.Asset.Entry.RelativePath}\n" +
                $"{r.Asset.Size.Width}×{r.Asset.Size.Height} · X={r.Transform.PositionX:0.##}, Y={r.Transform.PositionY:0.##}"));
        }
        catch (Exception error) { if (!_closed) _report.Text = error.Message; }
        finally
        {
            _busy = false;
            if (!_closed)
            {
                _add.IsEnabled = _remove.IsEnabled = _search.IsEnabled = _available.IsEnabled = _basket.IsEnabled =
                    _columns.IsEnabled = _gap.IsEnabled = _x.IsEnabled = _y.IsEnabled = true;
                _reviewButton.IsEnabled = Request() is not null;
                _apply.IsEnabled = _review is not null;
            }
        }
    }
}
