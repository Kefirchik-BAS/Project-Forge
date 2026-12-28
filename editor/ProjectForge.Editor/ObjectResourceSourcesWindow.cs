using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

/// <summary>Review the exact authored sources of an object before locating one of them in the resource catalog.</summary>
internal sealed class ObjectResourceSourcesWindow : Window
{
    internal const int MaximumRows = 256;
    private readonly ObjectResourceSource[] _sources;
    private readonly Func<ObjectResourceSource, bool> _available;
    private readonly ListBox _rows = new() { Name = "ObjectSourceRows" };
    private readonly TextBox _search = new() { Name = "ObjectSourceSearch", MaxLength = 256 };
    private readonly TextBlock _count = new() { Name = "ObjectSourceCount", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _state = new() { Name = "ObjectSourceState", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
    private readonly Button _locate = new() { Name = "ObjectSourceLocate", IsEnabled = false };
    private string? _reviewedQuery;
    private static string T(string key) => EditorLocalization.Get(key);

    internal ObjectResourceSourcesWindow(ForgeSceneEntity entity, ObjectResourceSource[] sources, Func<ObjectResourceSource, bool> available)
    {
        _sources = sources; _available = available;
        Title = T("ObjectSourcesTitle"); Width = 650; Height = 485; MinWidth = 440; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var body = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8 };
        _search.PlaceholderText = T("ObjectSourceSearch");
        Avalonia.Automation.AutomationProperties.SetName(_search, T("ObjectSourceSearch"));
        body.Children.Add(new StackPanel { Spacing = 6, Children = {
            new TextBlock { Text = entity.Name + " · " + entity.Id.ToString("D"), TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = T("ObjectSourcesHelp"), TextWrapping = TextWrapping.Wrap }, _search, _count } });
        _rows.ItemTemplate = new FuncDataTemplate<ObjectResourceSource>((source, _) =>
        {
            if (source is null) return new TextBlock();
            var name = new TextBlock { Text = T(source.Role) + " · " + source.Name, TextTrimming = TextTrimming.CharacterEllipsis };
            var path = new TextBlock { Text = source.Path, FontSize = 11, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 };
            ToolTip.SetTip(name, name.Text);
            return new StackPanel { Spacing = 2, Children = { name, path } };
        });
        Grid.SetRow(_rows, 1); body.Children.Add(_rows);
        _locate.Content = T("ObjectSourceLocate");
        var cancel = new Button { Name = "ObjectSourceCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        var footer = new StackPanel { Spacing = 5, Children = {
            _state, new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8, Children = { cancel, _locate } } } };
        Grid.SetRow(footer, 2); body.Children.Add(footer); Content = body;
        _search.TextChanged += (_, _) => Refresh();
        _rows.SelectionChanged += (_, _) => RefreshSelection();
        _locate.Click += (_, _) => Accept();
        _rows.DoubleTapped += (_, args) =>
        {
            if (args.Source is Control control && control.GetSelfAndVisualAncestors().OfType<ListBoxItem>().Any()) Accept();
        };
        _search.KeyDown += (_, args) =>
        {
            if (args.Key is not (Key.Up or Key.Down) || _rows.ItemCount == 0) return;
            _rows.SelectedIndex = Math.Clamp(_rows.SelectedIndex + (args.Key == Key.Up ? -1 : 1), 0, _rows.ItemCount - 1);
            _rows.ScrollIntoView(_rows.SelectedIndex); args.Handled = true;
        };
        KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape) Close();
            else if (args.Key == Key.Enter && args.Source is Control control &&
                control.GetSelfAndVisualAncestors().Any(item => item == _search || item == _rows)) Accept();
            else return;
            args.Handled = true;
        };
        Opened += (_, _) => _search.Focus();
        Refresh();
    }

    /// <summary>Search names, roles and exact paths while limiting only visible rows, not the searchable sources.</summary>
    private void Refresh()
    {
        string query = _search.Text ?? "";
        var previous = _rows.SelectedItem as ObjectResourceSource;
        var terms = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var matches = _sources.Where(source => terms.All(term =>
            source.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || source.Path.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            T(source.Role).Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
        var visible = matches.Take(MaximumRows).ToArray();
        _reviewedQuery = query;
        _rows.ItemsSource = visible;
        _rows.SelectedItem = visible.Contains(previous) ? previous : visible.FirstOrDefault();
        _count.Text = EditorLocalization.Format("ObjectSourceCount", visible.Length, matches.Length);
        RefreshSelection();
    }

    /// <summary>Check only the selected source's availability and explain a missing or unsupported reference.</summary>
    private void RefreshSelection()
    {
        bool selected = _rows.SelectedItem is ObjectResourceSource;
        _locate.IsEnabled = _rows.SelectedItem is ObjectResourceSource source && _available(source);
        _state.Text = selected && !_locate.IsEnabled ? T("ResourceUnavailable") : "";
    }

    /// <summary>Revalidate raw search text and exact selected source before explicit confirmation.</summary>
    private void Accept()
    {
        if (_reviewedQuery != (_search.Text ?? "")) { Refresh(); return; }
        if (_rows.SelectedItem is ObjectResourceSource source && _available(source)) Close(source);
        else RefreshSelection();
    }
}
