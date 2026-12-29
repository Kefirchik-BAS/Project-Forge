using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Explicit saved-source selection, read-only row review and merged HUD preview; only acceptance returns a draft.</summary>
internal sealed class HudReuseWindow : Window
{
    private readonly HudReuseContext _context;
    private readonly HudDocument _draft;
    private readonly ComboBox _scenes = new() { Name = "HudReuseScenes" };
    private readonly Button _load = new() { Name = "HudReuseLoad", Content = T("HudReuseLoad") };
    private readonly Button _apply = new() { Name = "HudReuseApply", Content = T("HudReuseAppend"), IsEnabled = false };
    private readonly Button _all = new() { Name = "HudReuseAll", Content = T("HudReuseAll"), IsEnabled = false };
    private readonly TextBlock _status = new() { Name = "HudReuseStatus", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
    private readonly TextBlock _revision = new() { Name = "HudReuseRevision", TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly StackPanel _rows = new() { Spacing = 3 };
    private readonly HudPreviewCanvas _preview;
    private HudReuseSource? _source;
    private readonly List<CheckBox> _checks = [];
    private bool _busy, _updating;

    internal HudReuseWindow(HudReuseContext context, HudReuseScene[] scenes, HudDocument draft,
        Func<string, Avalonia.Media.Imaging.Bitmap?>? readImage, Func<HudBinding,int?>? readValue)
    {
        _context = context; _draft = draft;
        Title = T("HudReuseTitle"); Width = 900; Height = 670; MinWidth = 640; MinHeight = 450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _scenes.ItemsSource = scenes;
        _scenes.HorizontalAlignment = HorizontalAlignment.Stretch;
        var selector = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 6, Children = { _scenes, _load } };
        Grid.SetColumn(_load, 1);
        _preview = new HudPreviewCanvas { ReadImage = readImage, ReadValue = readValue };
        _preview.SetDocument(draft);
        var body = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 10 };
        body.Children.Add(new ScrollViewer { Content = _rows, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        var previewPanel = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 5, Children = {
            new TextBlock { Text = T("HudReusePreview"), TextWrapping = TextWrapping.Wrap }
        }};
        var frame = new Border { Background = new SolidColorBrush(Color.Parse("#161F30")), ClipToBounds = true, Child = _preview };
        Grid.SetRow(frame, 1); previewPanel.Children.Add(frame); Grid.SetColumn(previewPanel, 1); body.Children.Add(previewPanel);
        var cancel = new Button { Name = "HudReuseCancel", Content = T("Cancel"), IsCancel = true };
        var footer = new StackPanel { Spacing = 5, Children = { _status,
            new WrapPanel { Children = { _all, cancel, _apply } } } };
        var grid = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,Auto,Auto,*,Auto"), RowSpacing = 8 };
        grid.Children.Add(new TextBlock { Text = T("HudReuseHelp"), TextWrapping = TextWrapping.Wrap });
        Grid.SetRow(selector, 1); grid.Children.Add(selector); Grid.SetRow(_revision, 2); grid.Children.Add(_revision);
        Grid.SetRow(body, 3); grid.Children.Add(body); Grid.SetRow(footer, 4); grid.Children.Add(footer); Content = grid;
        _scenes.SelectionChanged += (_, _) => { Reset(); Update(); };
        _load.Click += async (_, _) => await LoadAsync();
        _apply.Click += async (_, _) => await AppendAsync();
        cancel.Click += (_, _) => Close();
        _all.Click += (_, _) =>
        {
            if (_busy) return;
            _updating = true;
            foreach (var check in _checks.Where(check => check.IsEnabled)) check.IsChecked = true;
            _updating = false; Update();
        };
        Update();
    }

    private static string T(string key) => EditorLocalization.Get(key);
    private void Reset()
    {
        _source = null; _checks.Clear(); _rows.Children.Clear(); _revision.Text = "";
    }
    private HashSet<Guid> Selection() => _checks.Where(check => check.IsChecked == true && check.Tag is Guid)
        .Select(check => (Guid)check.Tag!).ToHashSet();

    /// <summary>Update the proposed layout only. No draft or asset mutation occurs as boxes are marked.</summary>
    private void Update()
    {
        _scenes.IsEnabled = !_busy; _load.IsEnabled = !_busy && _scenes.SelectedItem is HudReuseScene;
        _rows.IsEnabled = !_busy; _all.IsEnabled = !_busy && _checks.Any(check => check.IsEnabled);
        _apply.IsEnabled = false;
        if (_busy) return;
        var selected = Selection();
        try
        {
            var proposed = _source is null || selected.Count == 0 ? _draft : HudReusePlan.Append(_draft, _source.Document, selected);
            _preview.SetDocument(proposed);
            _status.Text = _scenes.ItemCount == 0 ? T("HudReuseNoScenes") : _source is null ? T("HudReuseSelectScene") :
                selected.Count == 0 ? T("HudReuseChoose") : EditorLocalization.Format("HudReuseCount", selected.Count);
            _apply.IsEnabled = selected.Count > 0 && _source is not null;
        }
        catch (InvalidDataException error) { _preview.SetDocument(_draft); _status.Text = error.Message; }
    }

    private static string BindingLabel(HudText item) => item.Binding switch
    {
        null => T("HudStatic"),
        { Source: HudValueSource.SessionInt } binding => T("HudSessionBinding") + " · " + binding.SessionKey,
        { Source: HudValueSource.GraphInt } => T("HudVariableBinding"),
        { Source: HudValueSource.Health } => T("HudHealthBinding"),
        { Source: HudValueSource.Collected } => T("HudCollectedBinding"),
        { Source: HudValueSource.Goal } => T("HudGoalBinding"),
        { Source: HudValueSource.PlayerSpeedPercent } => T("HudPlayerSpeedBinding"),
        { Source: HudValueSource.PlayerMoving } => T("HudPlayerMovingBinding"),
        _ => item.Binding!.Source.ToString()
    };

    private async Task LoadAsync()
    {
        if (_busy || _scenes.SelectedItem is not HudReuseScene scene || !_context.Current()) return;
        Reset(); _busy = true; Update(); _status.Text = T("HudReuseLoading");
        string? failure = null;
        try
        {
            var source = await _context.Service.ReadHudReuseSourceAsync(_context.Project, scene);
            if (!IsVisible || !_context.Current() || !Equals(_scenes.SelectedItem, scene)) return;
            _source = source; _revision.Text = $"{scene.Name} · {scene.Id:D}\n{scene.File} · SHA256 {source.Revision}";
            foreach (var item in HudReusePlan.Elements(source.Document))
            {
                string? reason = HudReusePlan.Exclusion(item);
                if (reason is null && item is HudImage image && ProjectSpritePath.Resolve(
                    Path.GetDirectoryName(_context.Project.ProjectFilePath)!, image.AssetPath) is null)
                    reason = "HudImageMissing";
                string type = T(item is HudImage ? "HudAddImage" : item is HudMeter ? "HudAddMeter" :
                    item is HudButton ? "HudAddButton" : "HudAdd");
                string label = $"{type} · {item.Text}\n{BindingLabel(item)}" +
                    (item is HudImage picture ? "\n" + picture.AssetPath : "") +
                    (reason is null ? "" : "\n" + T(reason));
                var check = new CheckBox { Name = "HudReuseRow" + item.Id.ToString("N"), Tag = item.Id,
                    Content = new TextBlock { Text = label, TextWrapping = TextWrapping.Wrap }, IsEnabled = reason is null };
                ToolTip.SetTip(check, item.Id.ToString("D"));
                check.IsCheckedChanged += (_, _) => { if (!_updating) Update(); };
                _checks.Add(check); _rows.Children.Add(check);
            }
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        { failure = T("HudReuseChanged"); }
        finally { _busy = false; if (IsVisible) { Update(); if (failure is not null) _status.Text = failure; } }
    }

    /// <summary>Re-read the exact saved source and validate every selected image before returning one append-only draft.</summary>
    private async Task AppendAsync()
    {
        if (_busy || !_apply.IsEnabled || _source is not { } reviewed || !_context.Current()) return;
        var selected = Selection(); _busy = true; Update(); _status.Text = T("HudReuseLoading");
        string? failure = null;
        try
        {
            var latest = await _context.Service.ReadHudReuseSourceAsync(_context.Project, reviewed.Scene);
            if (latest.Revision != reviewed.Revision) throw new InvalidDataException(T("HudReuseChanged"));
            var proposed = HudReusePlan.Append(_draft, latest.Document, selected);
            var chosen = HudReusePlan.Elements(latest.Document).Where(item => selected.Contains(item.Id)).ToArray();
            await Task.Run(() => ProjectService.ValidateHudReuseImages(_context, proposed, chosen));
            var final = await _context.Service.ReadHudReuseSourceAsync(_context.Project, reviewed.Scene);
            if (final.Revision != reviewed.Revision || !_context.Current() || !ReferenceEquals(_source, reviewed) || !Selection().SetEquals(selected))
                throw new InvalidDataException(T("HudReuseChanged"));
            if (IsVisible) Close(proposed);
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException)
        { failure = error.Message; }
        finally { _busy = false; if (IsVisible) { Update(); if (failure is not null) _status.Text = failure; } }
    }
}
