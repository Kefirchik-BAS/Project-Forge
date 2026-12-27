using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>A one-use, explicit approval for one verified assembly, class and saved 2D object.
/// No saved trust, automatic script binding, export, or normal F5 execution is enabled.</summary>
internal sealed class CSharpTrialWindow : Window
{
    private readonly CSharpTrialScene _reviewed;
    private readonly byte[] _assembly;
    private readonly Func<bool> _sourceStillCurrent;
    private readonly ComboBox _types = new() { Name = "TrialTypes", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _objects = new() { Name = "TrialObjects", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _trust = new() { Name = "TrialTrust" };
    private readonly Button _run = new() { Name = "TrialRun", IsEnabled = false };
    private readonly Button _close = new() { Name = "TrialClose" };
    private readonly TextBox _result = new() { Name = "TrialResult", IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 120 };
    private CancellationTokenSource? _cancellation;
    private bool _used;

    private sealed record Target(Guid Id, string Name)
    {
        public override string ToString() => Name + " · " + Id.ToString("D");
    }

    /// <summary>Show the exact artifact hash and immutable scene/graph revisions, and require an unchecked opt-in.</summary>
    internal CSharpTrialWindow(CSharpTrialScene reviewed, CSharpBehaviourCatalog catalogue, byte[] assembly, Func<bool> sourceStillCurrent)
    {
        _reviewed = reviewed; _assembly = assembly; _sourceStillCurrent = sourceStillCurrent;
        Title = T("TrialTitle"); Width = 780; Height = 670; MinWidth = 580; MinHeight = 470;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 8 };
        var detail = new StackPanel { Spacing = 6 };
        detail.Children.Add(new TextBlock { Text = T("TrialScope"), TextWrapping = TextWrapping.Wrap });
        detail.Children.Add(new TextBlock
        {
            Text = EditorLocalization.Format("TrialScene", reviewed.Project.Name, reviewed.Scene.Name, reviewed.Scene.SceneId),
            TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold
        });
        detail.Children.Add(new TextBox { Text = "SHA-256 · " + CSharpBehaviourTrial.Digest(assembly), IsReadOnly = true });
        detail.Children.Add(new TextBlock { Text = T("TrialClass") });
        _types.ItemsSource = catalogue.Names;
        detail.Children.Add(_types);
        detail.Children.Add(new TextBlock { Text = T("TrialObject") });
        _objects.ItemsSource = reviewed.Targets.Select(entity => new Target(entity.Id, entity.Name)).ToArray();
        detail.Children.Add(_objects);
        detail.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#493B24")), CornerRadius = new CornerRadius(5), Padding = new Thickness(8),
            Child = new TextBlock { Text = T("TrialWarning"), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#FFE3B6")) }
        });
        _trust.Content = new TextBlock { Text = T("TrialTrust"), TextWrapping = TextWrapping.Wrap };
        detail.Children.Add(_trust);
        detail.Children.Add(_result);
        _result.MaxHeight = 250;
        grid.Children.Add(new ScrollViewer { Content = detail, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        _result.Text = T("TrialReady");
        _run.Content = T("TrialRun"); _close.Content = T("Cancel");
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { _run, _close } };
        Grid.SetRow(actions, 1); grid.Children.Add(actions);
        Content = grid;
        _types.SelectionChanged += (_, _) => Refresh();
        _objects.SelectionChanged += (_, _) => Refresh();
        _trust.IsCheckedChanged += (_, _) => Refresh();
        _run.Click += async (_, _) => await RunAsync();
        _close.Click += (_, _) => { if (_cancellation is { } cancel) cancel.Cancel(); else Close(); };
        Closing += (_, args) => { if (_cancellation is { } cancel) { args.Cancel = true; cancel.Cancel(); } };
        Refresh();
    }

    private static string T(string key) => EditorLocalization.Get(key);
    private void Refresh() => _run.IsEnabled = !_used && _trust.IsChecked == true && _types.SelectedItem is string && _objects.SelectedItem is Target;

    /// <summary>Revalidate every visible source buffer immediately before starting the reviewed child process.</summary>
    private async Task RunAsync()
    {
        if (_used || _trust.IsChecked != true || _types.SelectedItem is not string type || _objects.SelectedItem is not Target target) return;
        _used = true; Refresh();
        if (!_sourceStillCurrent()) { _result.Text = T("TrialStale"); return; }
        using var cancel = new CancellationTokenSource();
        _cancellation = cancel;
        _types.IsEnabled = _objects.IsEnabled = _trust.IsEnabled = false;
        _close.Content = T("TrialStop");
        _result.Text = T("TrialRunning");
        try
        {
            var request = CSharpBehaviourTrial.CreateRequest(_reviewed, target.Id, type, _assembly);
            var result = await CSharpBehaviourTrial.RunAsync(request, _assembly, cancel.Token);
            _result.Text = Format(result);
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        { _result.Text = T("TrialFailed") + "\n" + error.Message; }
        finally { _cancellation = null; _close.Content = T("TrialClose"); }
    }

    /// <summary>Expose actual lifecycle, fixed-tick count, native object pose and shared graph/C# session values.</summary>
    internal static string Format(CSharpTrialResult result)
    {
        string header = T(result.Status switch
        {
            CSharpTrialStatus.Success => "TrialSuccess", CSharpTrialStatus.Faulted => "TrialFaulted",
            CSharpTrialStatus.Rejected => "TrialRejected", CSharpTrialStatus.Cancelled => "TrialCancelled",
            CSharpTrialStatus.TimedOut => "TrialTimeout", CSharpTrialStatus.StoppedEarly => "TrialStoppedEarly", _ => "TrialFailed"
        });
        var lines = new List<string> { header };
        if (result.Before is { } before && result.After is { } after)
        {
            lines.Add(EditorLocalization.Format("TrialSteps", result.Steps, result.Started ? T("TrialYes") : T("TrialNo")));
            static string Pose(ForgeTransform2D p) => string.Create(CultureInfo.InvariantCulture,
                $"X={p.PositionX:0.###}, Y={p.PositionY:0.###}, ∠={p.RotationDegrees:0.###}°, Scale={p.ScaleX:0.###}×{p.ScaleY:0.###}");
            lines.Add(T("TrialBefore") + " " + Pose(before)); lines.Add(T("TrialAfter") + " " + Pose(after));
            var previous = (result.SessionBefore ?? []).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            var current = (result.SessionAfter ?? []).ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal);
            lines.Add(T("TrialShared"));
            foreach (var key in previous.Keys.Concat(current.Keys).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal))
                lines.Add(key + ": " + previous.GetValueOrDefault(key) + " → " + current.GetValueOrDefault(key));
            if (previous.Count + current.Count == 0) lines.Add("—");
        }
        foreach (var item in result.Diagnostics ?? []) lines.Add(item);
        if (!string.IsNullOrEmpty(result.Error)) lines.Add(result.Error);
        return string.Join("\n", lines);
    }
}
