using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>A component editor for a class reference only. Choosing a class never executes source or grants future consent.</summary>
internal sealed class CSharpBindingWindow : Window
{
    internal sealed record Selection(string? ClassName);
    private readonly ComboBox _classes = new() { Name = "BoundClassPicker", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _apply = new() { Name = "BoundApply", IsEnabled = false };
    internal CSharpBindingWindow(ForgeSceneManifest scene, ForgeSceneEntity entity, CSharpCheckResult prepared, ForgeSceneEntity[]? group = null)
    {
        Title = EditorLocalization.Get(group is null ? "BoundAssign" : "GroupBindingTitle"); Width = 650; Height = group is null ? 475 : 590; MinWidth = 460; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var current = group is null ? SceneCSharpBehaviour.Read(entity) : null;
        bool eligible = group is null ? SceneCSharpBehaviour.Eligible(scene,entity) :
            group.Length is >= 2 and <= SceneCSharpBehaviour.MaximumBindings && group.All(e =>
                e.PrefabInstance is null && SceneCSharpBehaviour.Read(e) is null && SceneCSharpBehaviour.Eligible(scene,e));
        var candidates = prepared.Status == CSharpCheckStatus.Success && prepared.Behaviours is { Complete: true } catalogue
            ? catalogue.Names.Where(SceneCSharpBehaviour.IsValidName).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() : [];
        var grid = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 10 };
        var detail = new StackPanel { Spacing = 8 };
        if (group is null)
        {
            detail.Children.Add(new TextBlock { Text = EditorLocalization.Format("BoundAssignObject", scene.Name, entity.Name, entity.Id), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
            detail.Children.Add(new TextBlock { Text = EditorLocalization.Get("BoundAssignHelp"), TextWrapping = TextWrapping.Wrap });
            detail.Children.Add(new TextBlock { Text = EditorLocalization.Format("BoundCurrent", current?.ClassName ?? "—"), TextWrapping = TextWrapping.Wrap });
        }
        else
        {
            detail.Children.Add(new TextBlock { Text = EditorLocalization.Format("GroupBindingTargets",group.Length), FontWeight = FontWeight.SemiBold });
            detail.Children.Add(new TextBox { Name="GroupBindingTargets", Text=string.Join("\n",group.Select(e=>e.Name+" · "+e.Id.ToString("D"))),
                AcceptsReturn=true, IsReadOnly=true, MinHeight=70, MaxHeight=155, TextWrapping=TextWrapping.Wrap });
            detail.Children.Add(new TextBlock { Text = EditorLocalization.Get("GroupBindingHelp"), TextWrapping = TextWrapping.Wrap });
        }
        var search = new TextBox { Name = "BoundClassSearch", PlaceholderText = EditorLocalization.Get("BoundClassSearch"), MaxLength = 256,
            IsEnabled = candidates.Length > 0 };
        var count = new TextBlock { Name = "BoundClassCount", TextWrapping = TextWrapping.Wrap };
        var selected = new SelectableTextBlock { Name = "BoundClassDetail", TextWrapping = TextWrapping.Wrap };
        var localUses = scene.Entities.Select(SceneCSharpBehaviour.Read).OfType<SceneCSharpBehaviour>()
            .GroupBy(binding => binding.ClassName, StringComparer.Ordinal).ToDictionary(group => group.Key, group => group.Count(), StringComparer.Ordinal);
        detail.Children.Add(search);
        detail.Children.Add(count);
        _classes.ItemsSource = candidates;
        _classes.SelectedItem = candidates.FirstOrDefault(name => name == current?.ClassName);
        detail.Children.Add(_classes);
        detail.Children.Add(selected);

        // Browsing does not assign a class. A selection that is no longer visible is cleared, never silently replaced.
        void ShowSelection()
        {
            _apply.IsEnabled = eligible && _classes.SelectedItem is string name && name != current?.ClassName;
            selected.Text = _classes.SelectedItem is string choice
                ? choice + "\n" + EditorLocalization.Format("BoundClassLocalUses", localUses.GetValueOrDefault(choice))
                : EditorLocalization.Get("BoundClassChooseExplicitly");
        }
        void Filter()
        {
            var previous = _classes.SelectedItem as string;
            var terms = (search.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var visible = candidates.Where(name => terms.All(term => name.Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
            _classes.ItemsSource = visible;
            _classes.SelectedItem = previous is not null && visible.Contains(previous, StringComparer.Ordinal) ? previous : null;
            count.Text = EditorLocalization.Format("BoundClassCount", visible.Length, candidates.Length);
            ShowSelection();
        }
        if (current?.Parameters is { Count: > 0 })
            detail.Children.Add(new TextBlock { Text = EditorLocalization.Get("BoundParametersReset"), TextWrapping = TextWrapping.Wrap });
        if (candidates.Length == 0)
            detail.Children.Add(new TextBlock { Text = EditorLocalization.Get("BoundNoClasses"), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#FFE3B6")) });
        if (!eligible)
            detail.Children.Add(new TextBlock { Text = EditorLocalization.Get("BoundEligible"), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#FFE3B6")) });
        grid.Children.Add(new ScrollViewer { Content = detail });
        _apply.Content = EditorLocalization.Get("BoundAssignApply");
        _classes.SelectionChanged += (_, _) => ShowSelection();
        search.TextChanged += (_, _) => Filter();
        Filter();
        _apply.Click += (_, _) => { if (_apply.IsEnabled && _classes.SelectedItem is string name) Close(new Selection(name)); };
        var remove = new Button { Name = "BoundRemove", Content = EditorLocalization.Get("BoundRemove"), IsEnabled = current.HasValue, IsVisible = group is null };
        remove.Click += (_, _) => Close(new Selection(null));
        var cancel = new Button { Name = "BoundCancel", Content = EditorLocalization.Get("Cancel") };
        cancel.Click += (_, _) => Close(null);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { remove, _apply, cancel } };
        Grid.SetRow(buttons, 1); grid.Children.Add(buttons); Content = grid;
    }
}

/// <summary>One-use explicit confirmation of the entire current artifact and the exact saved scene catalog before interactive execution.</summary>
internal sealed class CSharpBoundConsentWindow : Window
{
    private readonly CSharpBoundProject _reviewed;
    private readonly CSharpBoundRequest _request;
    private readonly byte[] _artifact;
    private readonly Func<bool> _stillCurrent;
    private readonly CheckBox _trust = new() { Name = "BoundTrust" };
    private readonly Button _run = new() { Name = "BoundRun", IsEnabled = false };
    private readonly Button _close = new() { Name = "BoundClose" };
    private readonly TextBox _result = new() { Name = "BoundResult", IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 70, MaxHeight = 170 };
    private CancellationTokenSource? _cancellation;
    private bool _used;

    internal CSharpBoundConsentWindow(CSharpBoundProject reviewed, CSharpBoundRequest request, byte[] artifact, Func<bool> stillCurrent)
    {
        _reviewed = reviewed; _request = request; _artifact = artifact; _stillCurrent = stillCurrent;
        Title = EditorLocalization.Get("BoundPreviewTitle"); Width = 780; Height = 680; MinWidth = 580; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 8 };
        var detail = new StackPanel { Spacing = 6 };
        detail.Children.Add(new TextBlock { Text = EditorLocalization.Get("BoundPreviewScope"), TextWrapping = TextWrapping.Wrap });
        detail.Children.Add(new TextBlock { Text = EditorLocalization.Format("BoundPreviewIdentity", reviewed.Project.Name, reviewed.Scenes.Single(s => s.SceneId == request.StartScene).Name, reviewed.Bindings.Length), TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold });
        detail.Children.Add(new TextBox { Text = "SHA-256 C# · " + request.SourceDigest + "\nSHA-256 DLL · " + request.AssemblyDigest, AcceptsReturn = true, IsReadOnly = true, TextWrapping = TextWrapping.Wrap });
        detail.Children.Add(new TextBox { Text = string.Join("\n", reviewed.Bindings.Select(b => $"{b.SceneName} · {b.EntityName} · {b.EntityId:D} → {b.ClassName}" + (b.Authored.Parameters is { Count: > 0 } ? " · " + b.Authored.ParameterSummary : "") + (b.Authored.GraphBridge ? " · " + EditorLocalization.Get("BoundGraphBridgeOn") : ""))), IsReadOnly = true, AcceptsReturn = true, MinHeight = 80, MaxHeight = 180, TextWrapping = TextWrapping.Wrap });
        detail.Children.Add(new Border
        {
            Background = new SolidColorBrush(Color.Parse("#493B24")), CornerRadius = new CornerRadius(5), Padding = new Thickness(8),
            Child = new TextBlock { Text = EditorLocalization.Get("BoundWarning"), TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#FFE3B6")) }
        });
        _trust.Content = new TextBlock { Text = EditorLocalization.Get("TrialTrust"), TextWrapping = TextWrapping.Wrap };
        detail.Children.Add(_trust);
        detail.Children.Add(_result);
        grid.Children.Add(new ScrollViewer { Content = detail, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto });
        _result.Text = EditorLocalization.Get("BoundPreviewReady");
        _run.Content = EditorLocalization.Get("BoundRun"); _close.Content = EditorLocalization.Get("Cancel");
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8, Children = { _run, _close } };
        Grid.SetRow(actions, 1); grid.Children.Add(actions); Content = grid;
        _trust.IsCheckedChanged += (_, _) => _run.IsEnabled = !_used && _trust.IsChecked == true;
        _run.Click += async (_, _) => await RunAsync();
        _close.Click += (_, _) => { if (_cancellation is { } cancel) cancel.Cancel(); else Close(); };
        Closing += (_, args) => { if (_cancellation is { } cancel) { args.Cancel = true; cancel.Cancel(); } };
    }

    /// <summary>Repeat the source and editor snapshot check immediately before launching the exact immutable artifact.</summary>
    private async Task RunAsync()
    {
        if (_used || _trust.IsChecked != true) return;
        _used = true; _run.IsEnabled = false; _trust.IsEnabled = false;
        if (!_stillCurrent()) { _result.Text = EditorLocalization.Get("BoundStale"); return; }
        using var cancel = new CancellationTokenSource();
        _cancellation = cancel;
        _close.Content = EditorLocalization.Get("TrialStop");
        _result.Text = EditorLocalization.Get("BoundRunning");
        try
        {
            var result = await CSharpBoundGame.RunAsync(_request, _artifact, cancel.Token);
            _result.Text = EditorLocalization.Get(result.Status switch
            {
                CSharpBoundStatus.Closed => "BoundClosed", CSharpBoundStatus.Cancelled => "TrialCancelled",
                CSharpBoundStatus.Rejected => "BoundStale", _ => "TrialFailed"
            }) + (string.IsNullOrEmpty(result.Error) ? "" : "\n" + result.Error);
        }
        finally { _cancellation = null; _close.Content = EditorLocalization.Get("TrialClose"); }
    }
}
