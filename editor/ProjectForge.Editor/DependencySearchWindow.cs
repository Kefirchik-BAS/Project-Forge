using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Read-only cross-family view of an immutable, possibly incomplete dependency scan.</summary>
internal sealed class DependencySearchWindow : Window
{
    private readonly DependencySearchSnapshot _snapshot;
    private readonly ComboBox _kind = new() { Name = "DependencyKind", MinWidth = 140 };
    private readonly ComboBox _status = new() { Name = "DependencyStatus", MinWidth = 185 };
    private readonly TextBox _search = new() { Name = "DependencySearchText", MaxLength = 256, MinWidth = 180 };
    private readonly ListBox _rows = new() { Name = "DependencyRows" };
    private readonly TextBox _detail = new() { Name = "DependencyDetail", TextWrapping = TextWrapping.Wrap, IsReadOnly = true, AcceptsReturn = true };
    private readonly TextBlock _count = new() { Name = "DependencyCount", TextWrapping = TextWrapping.Wrap };
    private static string T(string key) => EditorLocalization.Get(key);
    private sealed record KindChoice(DependencyResourceKind? Value, string Label) { public override string ToString() => Label; }
    private sealed record StatusChoice(AssetAuditStatus? Value, string Label) { public override string ToString() => Label; }
    private sealed record Row(DependencyResourceRow Value)
    {
        public override string ToString() => KindLabel(Value.Kind) + " · " + StatusLabel(Value.Entry.Status) + " · " + Value.Entry.AssetPath;
    }

    /// <summary>Build a report, without any action that changes, loads, plays or deletes a referenced resource.</summary>
    internal DependencySearchWindow(DependencySearchSnapshot snapshot)
    {
        _snapshot = snapshot;
        Title = T("DependencyTitle"); Width = 990; Height = 620; MinWidth = 620; MinHeight = 380;
        if (OperatingSystem.IsWindows()) FontFamily = new("Segoe UI");
        _kind.ItemsSource = new[] { new KindChoice(null, T("ResourceKindAll")) }.Concat(
            Enum.GetValues<DependencyResourceKind>().Select(kind => new KindChoice(kind, KindLabel(kind)))).ToArray();
        _status.ItemsSource = new[] { new StatusChoice(null, T("ResourceKindAll")) }.Concat(
            Enum.GetValues<AssetAuditStatus>().Select(status => new StatusChoice(status, StatusLabel(status)))).ToArray();
        _kind.SelectedIndex = _status.SelectedIndex = 0;
        _search.PlaceholderText = T("DependencySearchHint");
        var scope = new TextBlock { Text = T("DependencyScope"), TextWrapping = TextWrapping.Wrap };
        var incomplete = new TextBlock { Name = "DependencyIssues", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold,
            IsVisible = snapshot.Issues.Length > 0, Text = T("DependencyIncomplete") + "\n" +
            string.Join("\n", snapshot.Issues.Select(issue => KindLabel(issue.Kind) + " · " + issue.Reason)) };
        // Bounded visible warnings with scrolling for lengthy diagnostics.
        var issues = new ScrollViewer { MaxHeight = 94, Content = incomplete, IsVisible = incomplete.IsVisible };
        var filters = new Grid { ColumnDefinitions = new("Auto,Auto,*"), ColumnSpacing = 8 };
        filters.Children.Add(_kind); Grid.SetColumn(_status, 1); filters.Children.Add(_status);
        Grid.SetColumn(_search, 2); filters.Children.Add(_search);
        var header = new StackPanel { Spacing = 6, Children = { scope, issues, filters, _count } };
        var body = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 10 };
        body.Children.Add(_rows); Grid.SetColumn(_detail, 1); body.Children.Add(_detail);
        var root = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 10, Margin = new Thickness(12) };
        root.Children.Add(header); Grid.SetRow(body, 1); root.Children.Add(body); Content = root;
        _kind.SelectionChanged += (_, _) => Refresh(); _status.SelectionChanged += (_, _) => Refresh();
        _search.TextChanged += (_, _) => Refresh(); _rows.SelectionChanged += (_, _) => ShowSelection();
        Opened += (_, _) => _search.Focus();
        Refresh();
    }

    internal static string KindLabel(DependencyResourceKind kind) => T(kind switch
    { DependencyResourceKind.Sprite => "ResourceKindSprite", DependencyResourceKind.Audio => "ResourceKindAudio", DependencyResourceKind.Scene => "ResourceKindScene", DependencyResourceKind.Graph => "ResourceKindGraph", _ => "ResourceKindMaterial" });

    private static string StatusLabel(AssetAuditStatus status) => T(status switch
    { AssetAuditStatus.MissingOrUnsafe => "SpriteAuditMissing", AssetAuditStatus.NoKnownReferences => "SpriteAuditUnlinked", _ => "SpriteAuditUsed" });

    /// <summary>Filter the captured report, preserving the selected row when still visible and limiting UI materialization.</summary>
    private void Refresh()
    {
        var selected = (_rows.SelectedItem as Row)?.Value;
        var matched = ProjectDependencySearch.Filter(_snapshot.Rows, (_kind.SelectedItem as KindChoice)?.Value,
            (_status.SelectedItem as StatusChoice)?.Value, _search.Text);
        var rows = matched.Take(ProjectDependencySearch.MaxDisplayedRows).Select(value => new Row(value)).ToArray();
        _rows.ItemsSource = rows;
        _rows.SelectedItem = rows.FirstOrDefault(row => row.Value == selected) ?? rows.FirstOrDefault();
        _count.Text = EditorLocalization.Format("DependencyCount", rows.Length, matched.Length, _snapshot.Rows.Length) +
            (rows.Length < matched.Length ? " · " + T("DependencyRefine") : "");
        ShowSelection();
    }

    /// <summary>Display only known references and exact audit scope; do not infer that unlinked resources are safe to delete.</summary>
    private void ShowSelection()
    {
        if (_rows.SelectedItem is not Row row) { _detail.Text = ""; return; }
        var entry = row.Value.Entry;
        var terms = (_search.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        bool Matches(string reference) => terms.Any(term => reference.Contains(term, StringComparison.OrdinalIgnoreCase));
        // A reference found deep in a long list must be visible even when the detail list is bounded.
        var references = terms.Length == 0 ? entry.References.AsEnumerable() :
            entry.References.Where(Matches).Concat(entry.References.Where(reference => !Matches(reference)));
        _detail.Text = row + "\n\n" + T(row.Value.Kind switch
        { DependencyResourceKind.Sprite => "SpriteAuditScope", DependencyResourceKind.Audio => "AudioAuditScope", DependencyResourceKind.Scene => "DependencySceneScope", DependencyResourceKind.Graph => "DependencyGraphScope", _ => "MaterialAuditScope" }) +
            (entry.Diagnostic is null ? "" : "\n\n" + entry.Diagnostic) +
            "\n\n" + EditorLocalization.Format("DependencyReferenceCount", entry.References.Length) + "\n" +
            string.Join("\n", references.Take(ProjectDependencySearch.MaxDisplayedReferences)) +
            (entry.References.Length > ProjectDependencySearch.MaxDisplayedReferences ? "\n" + EditorLocalization.Format("DependencyReferenceLimit", ProjectDependencySearch.MaxDisplayedReferences) : "");
    }
}
