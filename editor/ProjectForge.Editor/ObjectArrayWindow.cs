using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Show an exact, bounded array preview; no scene changes until explicit confirmation.</summary>
internal sealed class ObjectArrayWindow : Window
{
    private readonly ForgeSceneManifest _scene;
    private readonly IReadOnlySet<Guid> _selection;
    private readonly string? _sourceError;
    private ObjectArrayRequest? _reviewedRequest;
    private readonly TextBox _rows = new() { Name = "ObjectArrayRows", Text = "2", MaxLength = 2 };
    private readonly TextBox _columns = new() { Name = "ObjectArrayColumns", Text = "2", MaxLength = 2 };
    private readonly TextBox _dx = new() { Name = "ObjectArrayStepX", Text = "100", MaxLength = 24 };
    private readonly TextBox _dy = new() { Name = "ObjectArrayStepY", Text = "100", MaxLength = 24 };
    private readonly ListBox _preview = new() { Name = "ObjectArrayPreview" };
    private readonly TextBlock _status = new() { Name = "ObjectArrayStatus", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
    private readonly Button _apply = new() { Name = "ObjectArrayApply", IsEnabled = false, Content = T("ObjectArrayApply") };
    private static string T(string key) => EditorLocalization.Get(key);

    internal ObjectArrayWindow(ForgeSceneManifest scene, IReadOnlySet<Guid> selection, string? sourceError)
    {
        _scene = scene; _selection = selection; _sourceError = sourceError;
        Title = T("ObjectArrayTitle"); Width = 720; Height = 535; MinWidth = 500; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var body = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8 };
        var intro = new StackPanel { Spacing = 6 };
        intro.Children.Add(new TextBlock { Text = T("ObjectArrayHelp"), TextWrapping = TextWrapping.Wrap });
        var fields = new Grid { ColumnDefinitions = new("*,*"), RowDefinitions = new("Auto,Auto"), ColumnSpacing = 12, RowSpacing = 4 };
        AddField(_rows, "ObjectArrayRowsLabel", 0, 0); AddField(_columns, "ObjectArrayColumnsLabel", 0, 1);
        AddField(_dx, "ObjectArrayStepXLabel", 1, 0); AddField(_dy, "ObjectArrayStepYLabel", 1, 1);
        void AddField(TextBox input, string key, int row, int column)
        {
            var label = T(key);
            Avalonia.Automation.AutomationProperties.SetName(input, label);
            var pair = new Grid { ColumnDefinitions = new("*,100"), ColumnSpacing = 5 };
            pair.Children.Add(new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
            Grid.SetColumn(input, 1); pair.Children.Add(input);
            Grid.SetRow(pair, row); Grid.SetColumn(pair, column); fields.Children.Add(pair);
        }
        intro.Children.Add(fields); intro.Children.Add(_status); body.Children.Add(intro);
        Grid.SetRow(_preview, 1); body.Children.Add(_preview);
        var cancel = new Button { Name = "ObjectArrayCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { cancel, _apply } };
        Grid.SetRow(buttons, 2); body.Children.Add(buttons); Content = body;
        foreach (var input in new[] { _rows, _columns, _dx, _dy }) input.TextChanged += (_, _) => Refresh();
        _apply.Click += (_, _) =>
        {
            var request = CurrentRequest();
            // Reject a new request until its own preview is published, even if it is independently valid.
            if (request == _reviewedRequest && ObjectArrayPlan.Review(_scene, _selection, request, _sourceError).CanApply)
                Close(request);
            else Refresh();
        };
        Refresh();
    }

    /// <summary>Read raw control values at confirmation, including edits whose TextChanged event is queued.</summary>
    private ObjectArrayRequest CurrentRequest() => new(_rows.Text ?? "", _columns.Text ?? "", _dx.Text ?? "", _dy.Text ?? "");

    /// <summary>Keep exact per-object preview and authorization in sync with all four inputs.</summary>
    private void Refresh()
    {
        var request = CurrentRequest();
        var review = ObjectArrayPlan.Review(_scene, _selection, request, _sourceError);
        _reviewedRequest = review.CanApply ? request : null;
        _preview.ItemsSource = review.Rows;
        _apply.IsEnabled = review.CanApply;
        _status.Text = review.Error is null ? EditorLocalization.Format("ObjectArrayCount", _selection.Count, review.Rows.Length) : T(review.Error);
    }
}
