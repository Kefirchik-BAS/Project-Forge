using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Review exact existing/missing colliders and local box dimensions before committing one group edit.</summary>
internal sealed class GroupColliderWindow : Window
{
    private readonly Func<GroupColliderRequest, CancellationToken, Task<GroupColliderReview>> _inspect;
    private readonly CancellationTokenSource _stop = new();
    private readonly ComboBox _mode = new() { Name = "GroupColliderMode", SelectedIndex = 0 };
    private readonly TextBox _width = new() { Name = "GroupColliderWidth", Text = "64", MaxLength = 16 };
    private readonly TextBox _height = new() { Name = "GroupColliderHeight", Text = "36", MaxLength = 16 };
    private readonly ComboBox _layer = new() { Name = "GroupColliderLayer", SelectedIndex = 0 };
    private readonly Button _reviewButton = new() { Name = "GroupColliderReview" };
    private readonly Button _apply = new() { Name = "GroupColliderApply", IsEnabled = false };
    private readonly SelectableTextBlock _report = new() { Name = "GroupColliderReport", TextWrapping = TextWrapping.Wrap };
    private GroupColliderReview? _review;
    private bool _busy, _closed;
    private static string T(string key) => EditorLocalization.Get(key);

    internal GroupColliderWindow(int count, Func<GroupColliderRequest, CancellationToken, Task<GroupColliderReview>> inspect)
    {
        _inspect = inspect;
        Title = T("GroupColliderTitle"); Width = 690; Height = 535; MinWidth = 540; MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,Auto,*,Auto"), RowSpacing = 10 };
        var intro = new StackPanel { Spacing = 6, Children = {
            new TextBlock { Text = EditorLocalization.Format("GroupColliderCount", count), FontWeight = FontWeight.SemiBold },
            new TextBlock { Text = T("GroupColliderHelp"), TextWrapping = TextWrapping.Wrap } } };
        root.Children.Add(intro);
        _mode.ItemsSource = new[] { T("GroupColliderFit"), T("GroupColliderFixed") };
        _mode.SelectedIndex = 0;
        _layer.ItemsSource = Enumerable.Range(1, 8).Select(i => i.ToString(CultureInfo.InvariantCulture)).ToArray();
        _layer.SelectedIndex = 0;
        var fields = new Grid { ColumnDefinitions = new("1.8*,*,*,*"), ColumnSpacing = 8 };
        string[] labels = ["GroupColliderModeLabel", "GroupColliderWidthLabel", "GroupColliderHeightLabel", "ColliderLayer"];
        Control[] controls = [_mode, _width, _height, _layer];
        for (int i = 0; i < controls.Length; i++)
        {
            var field = new StackPanel { Spacing = 4, Children = { new TextBlock { Text = T(labels[i]), TextWrapping = TextWrapping.Wrap }, controls[i] } };
            Grid.SetColumn(field, i); fields.Children.Add(field);
        }
        Grid.SetRow(fields, 1); root.Children.Add(fields);
        var scroll = new ScrollViewer { Content = _report, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
        Grid.SetRow(scroll, 2); root.Children.Add(scroll);
        _reviewButton.Content = T("GroupColliderReview"); _apply.Content = T("GroupColliderApply");
        var cancel = new Button { Name = "GroupColliderCancel", Content = T("Cancel"), IsCancel = true };
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, _reviewButton, _apply } };
        Grid.SetRow(footer, 3); root.Children.Add(footer); Content = root;
        _mode.SelectionChanged += (_, _) => Invalidate();
        _width.TextChanged += (_, _) => Invalidate(); _height.TextChanged += (_, _) => Invalidate();
        _layer.SelectionChanged += (_, _) => Invalidate();
        _reviewButton.Click += async (_, _) => await ReviewAsync();
        _apply.Click += (_, _) =>
        {
            if (!_busy && _review is { CanApply: true } reviewed && Request() == reviewed.Request) Close(reviewed);
        };
        cancel.Click += (_, _) => Close();
        Closed += (_, _) => { _closed = true; _stop.Cancel(); };
        Invalidate();
    }

    /// <summary>Read raw input at confirmation; fixed local dimensions accept either decimal separator.</summary>
    private GroupColliderRequest? Request()
    {
        if (_mode.SelectedIndex is < 0 or > 1 || _layer.SelectedIndex is < 0 or > 7) return null;
        if (_mode.SelectedIndex == 0) return new(true, 0, 0, _layer.SelectedIndex + 1);
        static bool Number(string? text, out double value) => double.TryParse(text?.Trim().Replace(',', '.'),
            NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
        if (!Number(_width.Text, out double w) || !Number(_height.Text, out double h)) return null;
        var request = new GroupColliderRequest(false, w, h, _layer.SelectedIndex + 1);
        return request.IsValid ? request : null;
    }

    private void Invalidate()
    {
        var current = Request();
        _width.IsEnabled = _height.IsEnabled = !_busy && _mode.SelectedIndex == 1;
        _reviewButton.IsEnabled = !_busy && current.HasValue;
        // Avalonia can deliver TextChanged/SelectionChanged after a completed review. The visible
        // parsed values, not notification timing, determine whether the review is still current.
        if (_review is { } reviewed && current == reviewed.Request)
        {
            _apply.IsEnabled = !_busy && reviewed.CanApply;
            return;
        }
        _review = null; _apply.IsEnabled = false;
        _report.Text = current.HasValue ? T("GroupColliderReviewFirst") : T("GroupColliderInvalid");
    }

    private async Task ReviewAsync()
    {
        if (_busy || Request() is not { } request) return;
        _busy = true; _review = null; Invalidate();
        _mode.IsEnabled = _layer.IsEnabled = false; _report.Text = T("ResourceLoading");
        try
        {
            var review = await _inspect(request, _stop.Token);
            if (_closed || Request() != request) return;
            _review = review;
            var rows = review.Rows.Select(row => row.Name + " · " + row.Id.ToString("D") + "\n" +
                (row.Blocked is { } reason ? T(reason) : row.Existing ? T("GroupColliderExisting") :
                    row.Box is { } shape ? EditorLocalization.Format("GroupColliderDimensions", shape.Width, shape.Height, shape.Layer) :
                    T("GroupColliderInvalid")) +
                (row.Asset is { } path ? " · " + path : "") +
                (row.Region is { } crop ? $" [{crop.X},{crop.Y} {crop.Width}×{crop.Height}]" : ""));
            _report.Text = EditorLocalization.Format("GroupColliderReviewCounts", review.Rows.Count(row => row.Box.HasValue),
                review.Rows.Count(row => row.Existing), review.Rows.Count(row => row.Blocked is not null)) + "\n\n" + string.Join("\n\n", rows);
        }
        catch (Exception error) { if (!_closed) _report.Text = error.Message; }
        finally
        {
            _busy = false;
            if (!_closed)
            {
                _mode.IsEnabled = _layer.IsEnabled = true;
                _width.IsEnabled = _height.IsEnabled = _mode.SelectedIndex == 1;
                _reviewButton.IsEnabled = Request().HasValue; _apply.IsEnabled = _review?.CanApply == true;
            }
        }
    }
}
