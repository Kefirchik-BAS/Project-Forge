using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Read-only project resource audit; filters a snapshot without touching authored data or files.</summary>
internal sealed class AssetAuditWindow : Window
{
    private readonly AssetAuditEntry[] _entries;
    private readonly ComboBox _filter = new() { MinWidth = 180, SelectedIndex = 0 };
    private readonly TextBox _search = new() { MinWidth = 200 };
    private readonly ListBox _list = new();
    private readonly TextBox _detail = new() { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center };

    public AssetAuditWindow(AssetAuditEntry[] entries, bool audio = false)
    {
        _entries = entries;
        Title = EditorLocalization.Get(audio ? "AudioAudit" : "SpriteAudit");
        Width = 900; Height = 560; MinWidth = 600; MinHeight = 350;
        if (OperatingSystem.IsWindows()) FontFamily = new FontFamily("Segoe UI");
        _filter.ItemsSource = new[] { EditorLocalization.Get(audio ? "AudioAuditAll" : "SpriteAuditAll"), EditorLocalization.Get("SpriteAuditMissing"),
            EditorLocalization.Get("SpriteAuditUnlinked"), EditorLocalization.Get("SpriteAuditUsed") };
        _filter.SelectedIndex = 0;
        _search.PlaceholderText = EditorLocalization.Get("SpriteAuditSearch");
        var header = new WrapPanel { Children = { _filter, _search, _count } };
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 10 };
        body.Children.Add(_list);
        Grid.SetColumn(_detail, 1);
        body.Children.Add(_detail);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*"), RowSpacing = 8, Margin = new Thickness(14) };
        root.Children.Add(new TextBlock { Text = EditorLocalization.Get(audio ? "AudioAuditScope" : "SpriteAuditScope"), TextWrapping = TextWrapping.Wrap });
        Grid.SetRow(header, 1); root.Children.Add(header);
        Grid.SetRow(body, 2); root.Children.Add(body);
        Content = root;
        _filter.SelectionChanged += (_, _) => Refresh();
        _search.TextChanged += (_, _) => Refresh();
        _list.SelectionChanged += (_, _) => ShowSelection();
        Refresh();
    }

    /// <summary>Localized list view that retains the immutable inventory record.</summary>
    private sealed record Row(AssetAuditEntry Entry)
    {
        public override string ToString() => Label(Entry.Status) + " · " + Entry.AssetPath;
    }

    private static string Label(AssetAuditStatus status) => EditorLocalization.Get(status switch
    {
        AssetAuditStatus.MissingOrUnsafe => "SpriteAuditMissing",
        AssetAuditStatus.NoKnownReferences => "SpriteAuditUnlinked",
        _ => "SpriteAuditUsed"
    });

    /// <summary>Filter by reference status and project-relative filename; no filesystem re-scan on typing.</summary>
    private void Refresh()
    {
        var status = _filter.SelectedIndex switch
        { 1 => AssetAuditStatus.MissingOrUnsafe, 2 => AssetAuditStatus.NoKnownReferences, 3 => AssetAuditStatus.Used, _ => (AssetAuditStatus?)null };
        var selected = (_list.SelectedItem as Row)?.Entry;
        var rows = _entries.Where(entry => (!status.HasValue || entry.Status == status) &&
            entry.AssetPath.Contains(_search.Text?.Trim() ?? "", StringComparison.OrdinalIgnoreCase)).Select(entry => new Row(entry)).ToArray();
        _list.ItemsSource = rows;
        _list.SelectedItem = rows.FirstOrDefault(row => row.Entry == selected) ?? rows.FirstOrDefault();
        _count.Text = EditorLocalization.Format("SpriteAuditCount", rows.Length, _entries.Length);
        ShowSelection();
    }

    /// <summary>Shows references for the selected asset, including missing assets, without opening files.</summary>
    private void ShowSelection()
    {
        _detail.Text = _list.SelectedItem is Row row
            ? row.Entry.AssetPath + "\n" + Label(row.Entry.Status) + (row.Entry.Diagnostic is null ? "" : "\n" + row.Entry.Diagnostic) + "\n\n" + string.Join("\n", row.Entry.References)
            : "";
    }
}
