using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

/// <summary>Searches project-local metadata and returns an explicit selection to the editor shell.</summary>
internal sealed class ResourceBrowserWindow : Window
{
    private sealed record Category(ProjectResourceKind? Kind, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly Func<Task<ProjectResourceSnapshot>> _load;
    private readonly Func<ProjectResourceEntry, Bitmap?> _preview;
    private readonly Func<ProjectResourceEntry, bool> _canOpen;
    private readonly Action<ProjectResourceEntry>? _activate;
    private readonly ComboBox _category = new() { Name = "ResourceCategory", Width = 160 };
    private readonly TextBox _search = new() { Name = "ResourceSearch", MaxLength = 200 };
    private readonly ListBox _list = new() { Name = "ResourceResults" };
    private readonly TextBlock _count = new() { Name = "ResourceCount", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _details = new() { Name = "ResourceDetails", TextWrapping = TextWrapping.Wrap };
    private readonly Image _image = new() { Name = "ResourcePreview", Height = 145, Stretch = Stretch.Uniform };
    private readonly Button _open = new() { Name = "ResourceOpen", IsEnabled = false };
    private readonly Button _refresh = new() { Name = "ResourceRefresh", Content = EditorLocalization.Get("RefreshSpriteAssets") };
    private ProjectResourceSnapshot _snapshot = new([], false);
    private Bitmap? _bitmap;
    private ProjectResourceEntry? _previewEntry;
    private bool _busy, _closed, _filtering;

    /// <summary>Localize resource family labels consistently in the list and the category selector.</summary>
    private static string Label(ProjectResourceKind kind) => EditorLocalization.Get("ResourceKind" + kind);

    /// <summary>Build a searchable list with a bounded selected-sprite preview and explicit navigation.</summary>
    internal ResourceBrowserWindow(Func<Task<ProjectResourceSnapshot>> load, Func<ProjectResourceEntry, Bitmap?> preview,
        Func<ProjectResourceEntry, bool> canOpen, Action<ProjectResourceEntry>? activate = null)
    {
        _load = load; _preview = preview; _canOpen = canOpen; _activate = activate;
        string T(string key) => EditorLocalization.Get(key);
        Title = T(activate is null ? "ResourceBrowser" : "ResourceBrowserFloating"); Width = 760; Height = 520; MinWidth = 540; MinHeight = 365;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,Auto,*,Auto"), RowSpacing = 9 };
        var filters = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 8 };
        _category.ItemsSource = new[] { new Category(null, T("ResourceKindAll")) }.Concat(
            Enum.GetValues<ProjectResourceKind>().Select(kind => new Category(kind, Label(kind)))).ToArray();
        _category.SelectedIndex = 0;
        _search.PlaceholderText = T("ResourceSearch");
        Avalonia.Automation.AutomationProperties.SetName(_category, T("ResourceCategory"));
        Avalonia.Automation.AutomationProperties.SetName(_search, T("ResourceSearch"));
        filters.Children.Add(_category);
        Grid.SetColumn(_search, 1); filters.Children.Add(_search);
        Grid.SetColumn(_refresh, 2); filters.Children.Add(_refresh);
        root.Children.Add(filters); Grid.SetRow(_count, 1); root.Children.Add(_count);
        var body = new Grid { ColumnDefinitions = new("*,245"), ColumnSpacing = 12 };
        _list.ItemTemplate = new FuncDataTemplate<ProjectResourceEntry>((entry, _) => new StackPanel
        {
            Spacing = 2,
            Children =
            {
                new TextBlock { Text = entry is null ? "" : Label(entry.Kind) + " · " + entry.Name, TextTrimming = TextTrimming.CharacterEllipsis },
                new TextBlock { Text = entry?.RelativePath, FontSize = 11, Opacity = 0.72, TextTrimming = TextTrimming.CharacterEllipsis }
            }
        });
        body.Children.Add(_list);
        var detail = new StackPanel { Spacing = 8, Children = { _image, _details } };
        var detailScroll = new ScrollViewer { Content = detail };
        Grid.SetColumn(detailScroll, 1); body.Children.Add(detailScroll);
        Grid.SetRow(body, 2); root.Children.Add(body);
        var close = new Button { Content = T("WorkspaceProfileClose"), IsCancel = true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { _open, close } };
        Grid.SetRow(actions, 3); root.Children.Add(actions); Content = root;

        _category.SelectionChanged += (_, _) => ApplyFilter();
        _search.TextChanged += (_, _) => ApplyFilter();
        _list.SelectionChanged += (_, _) => { if (!_filtering) ShowSelection(); };
        _refresh.Click += async (_, _) => await RefreshAsync();
        _open.Click += (_, _) => Accept();
        close.Click += (_, _) => Close();
        _list.DoubleTapped += (_, e) =>
        {
            if (e.Source is Control control && control.GetSelfAndVisualAncestors().OfType<ListBoxItem>().Any()) Accept();
        };
        _list.KeyDown += (_, e) => { if (e.Key == Key.Enter) { Accept(); e.Handled = true; } };
        _search.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter) { Accept(); e.Handled = true; return; }
            if (e.Key is not (Key.Up or Key.Down) || _list.ItemCount == 0) return;
            _list.SelectedIndex = _list.SelectedIndex < 0
                ? (e.Key == Key.Down ? 0 : _list.ItemCount - 1)
                : Math.Clamp(_list.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, _list.ItemCount - 1);
            _list.ScrollIntoView(_list.SelectedIndex);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        Opened += async (_, _) => { _search.Focus(); await RefreshAsync(); };
        Closed += (_, _) => { _closed = true; ClearPreview(); };
        ShowSelection();
    }

    /// <summary>Fetch a bounded metadata snapshot off the UI thread, ignoring results after the window closes.</summary>
    private async Task RefreshAsync()
    {
        if (_busy || _closed) return;
        _busy = true; _refresh.IsEnabled = _open.IsEnabled = false;
        _count.Text = EditorLocalization.Get("ResourceLoading");
        try { _snapshot = await _load(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        { _snapshot = new([], true); }
        finally
        {
            _busy = false;
            if (!_closed) { ClearPreview(); _refresh.IsEnabled = true; ApplyFilter(); }
        }
    }

    /// <summary>Preserve a still-visible selection across filter changes and refreshes without rescanning the disk.</summary>
    private void ApplyFilter()
    {
        if (_closed) return;
        var selected = _list.SelectedItem as ProjectResourceEntry;
        var matches = ProjectResourceCatalog.Filter(_snapshot.Entries, (_category.SelectedItem as Category)?.Kind, _search.Text);
        _filtering = true;
        try
        {
            _list.ItemsSource = matches;
            _list.SelectedItem = matches.FirstOrDefault(e => selected is not null && e.Kind == selected.Kind &&
                e.RelativePath == selected.RelativePath && e.Identity == selected.Identity);
        }
        finally { _filtering = false; }
        if (!_busy)
            _count.Text = EditorLocalization.Format("ResourceCountFormat", matches.Length, _snapshot.Entries.Length) +
                (_snapshot.Incomplete ? " · " + EditorLocalization.Get("ResourceIncomplete") : "") +
                (matches.Length == 0 ? "\n" + EditorLocalization.Get("ResourceEmpty") : "");
        ShowSelection();
    }

    /// <summary>Dispose prior bitmaps and preview only the explicitly selected sprite.</summary>
    private void ClearPreview()
    {
        _image.Source = null;
        _bitmap?.Dispose(); _bitmap = null;
        _image.IsVisible = false; _previewEntry = null;
    }

    /// <summary>Display metadata, a bounded image preview, and whether navigation is available.</summary>
    private void ShowSelection()
    {
        var entry = _list.SelectedItem as ProjectResourceEntry;
        bool previewChanged = entry != _previewEntry;
        if (previewChanged) { ClearPreview(); _previewEntry = entry; }
        _open.Content = EditorLocalization.Get(entry?.Kind is ProjectResourceKind.Sprite or ProjectResourceKind.Prefab
            ? "ResourceReveal" : "ResourceOpen");
        _open.IsEnabled = !_busy && entry is not null && _canOpen(entry);
        if (entry is null) { _details.Text = EditorLocalization.Get("ResourceSelect"); return; }
        _details.Text = Label(entry.Kind) + "\n" + entry.Name + "\n" + entry.RelativePath;
        if (entry.Bytes is long bytes) _details.Text += "\n" + EditorLocalization.Format("ResourceBytes", bytes);
        if (entry.Kind == ProjectResourceKind.Sprite)
        {
            if (previewChanged)
            {
                try { _bitmap = _preview(entry); }
                catch (Exception) { _bitmap = null; }
            }
            if (_bitmap is not null)
            {
                _image.Source = _bitmap; _image.IsVisible = true;
                _details.Text += $"\n{_bitmap.PixelSize.Width} × {_bitmap.PixelSize.Height}";
            }
            else _details.Text += "\n" + EditorLocalization.Get("ResourcePreviewUnavailable");
        }
        if (!_canOpen(entry)) _details.Text += "\n" + EditorLocalization.Get("ResourceNoNavigation");
    }

    /// <summary>Return a modal selection or activate it in a floating window; the shell rechecks identity and path.</summary>
    private void Accept()
    {
        if (_closed || _busy || _list.SelectedItem is not ProjectResourceEntry entry || !_canOpen(entry)) return;
        if (_activate is null) Close(entry);
        else _activate(entry);
    }
}
