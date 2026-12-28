using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;

namespace ProjectForge.Editor;

/// <summary>One read-only match in an exact, bounded source snapshot.</summary>
internal sealed record CSharpProjectMatch(CSharpSourceSnapshot Source, int Offset, int Length, int Line, int Column, string Snippet)
{
    public override string ToString() => $"{Source.Name}:{Line}:{Column}  ·  {Snippet}";
}

/// <summary>Explicit literal search across project source snapshots and unsaved buffers; never saves or compiles.</summary>
internal sealed class CSharpProjectSearchWindow : Window
{
    internal const int MaxMatches = 512;

    /// <summary>Find ordered non-overlapping matches; scan each line once and cap retained result rows.</summary>
    internal static (CSharpProjectMatch[] Matches, bool Truncated) Find(IReadOnlyList<CSharpSourceSnapshot> sources, string query, bool matchCase)
    {
        if (query.Length is 0 or > 256 || query.Contains('\r') || query.Contains('\n')) return ([], false);
        var matches = new List<CSharpProjectMatch>();
        var comparison = matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        foreach (var source in sources.OrderBy(x => x.Name, StringComparer.Ordinal))
        {
            int line = 1, lineStart = 0;
            while (lineStart <= source.Text.Length)
            {
                int lineEnd = lineStart;
                while (lineEnd < source.Text.Length && source.Text[lineEnd] is not ('\r' or '\n')) lineEnd++;
                var span = source.Text.AsSpan(lineStart, lineEnd - lineStart);
                int start = 0;
                while (start < span.Length)
                {
                    int relative = span[start..].IndexOf(query.AsSpan(), comparison);
                    if (relative < 0) break;
                    int column = start + relative;
                    if (matches.Count == MaxMatches) return (matches.ToArray(), true);
                    int snippetStart = Math.Max(0, column - 34);
                    int snippetEnd = Math.Min(span.Length, column + Math.Max(48, query.Length));
                    string snippet = (snippetStart > 0 ? "…" : "") + span[snippetStart..snippetEnd].ToString() + (snippetEnd < span.Length ? "…" : "");
                    matches.Add(new(source, lineStart + column, query.Length, line, column + 1, snippet));
                    start = column + query.Length;
                }
                if (lineEnd == source.Text.Length) break;
                lineStart = lineEnd + (source.Text[lineEnd] == '\r' && lineEnd + 1 < source.Text.Length && source.Text[lineEnd + 1] == '\n' ? 2 : 1);
                line++;
            }
        }
        return (matches.ToArray(), false);
    }

    internal CSharpProjectSearchWindow(Func<CSharpSourceSnapshot[]?> acquire, string query, bool matchCase)
    {
        string L(string key) => EditorLocalization.Get(key);
        Title = L("CodeProjectSearchTitle"); Width = 780; Height = 530; MinWidth = 480; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var input = new TextBox { Name = "CodeProjectQuery", Text = query, MaxLength = 256, PlaceholderText = L("CodeFind") };
        var casing = new CheckBox { Name = "CodeProjectCase", Content = L("CodeFindCase"), IsChecked = matchCase };
        var search = new Button { Name = "CodeProjectSearchRun", Content = L("CodeProjectSearchRun") };
        var results = new ListBox { Name = "CodeProjectMatches" };
        var open = new Button { Name = "CodeProjectOpen", Content = L("CodeProjectOpen"), IsEnabled = false };
        var cancel = new Button { Name = "CodeProjectCancel", Content = L("Cancel") };
        var status = new TextBlock { Name = "CodeProjectStatus", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var fields = new Grid { ColumnDefinitions = new("*,Auto,Auto"), ColumnSpacing = 8 };
        fields.Children.Add(input); Grid.SetColumn(casing, 1); fields.Children.Add(casing); Grid.SetColumn(search, 2); fields.Children.Add(search);
        var header = new StackPanel { Spacing = 6, Children = { new TextBlock { Text = L("CodeProjectSearchHelp"), TextWrapping = Avalonia.Media.TextWrapping.Wrap }, fields, status } };
        var footer = new WrapPanel { Children = { cancel, open }, Orientation = Orientation.Horizontal };
        var root = new Grid { Margin = new Thickness(14), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 10 };
        root.Children.Add(header); Grid.SetRow(results, 1); root.Children.Add(results); Grid.SetRow(footer, 2); root.Children.Add(footer); Content = root;
        string? searched = null; bool searchedCase = false;
        bool IsExact() => searched == (input.Text ?? "") && searchedCase == (casing.IsChecked == true);
        void Selection() => open.IsEnabled = IsExact() && results.SelectedItem is CSharpProjectMatch;
        void Invalidate()
        {
            if (IsExact()) return;
            searched = null; results.ItemsSource = null; status.Text = L("CodeProjectSearchNeeded"); Selection();
        }
        void Search()
        {
            searched = input.Text ?? ""; searchedCase = casing.IsChecked == true;
            results.ItemsSource = null; Selection();
            if (searched.Length == 0 || searched.Contains('\r') || searched.Contains('\n')) { status.Text = L("CodeProjectSearchNeeded"); return; }
            var snapshot = acquire();
            if (snapshot is null) { status.Text = L("CodeProjectSearchInvalid"); return; }
            var (matches, truncated) = Find(snapshot, searched, searchedCase);
            results.ItemsSource = matches;
            status.Text = truncated ? EditorLocalization.Format("CodeProjectTruncated", MaxMatches) : EditorLocalization.Format("CodeProjectCount", matches.Length);
        }
        void Open() { if (IsExact() && results.SelectedItem is CSharpProjectMatch match) Close(match); else Invalidate(); }
        input.TextChanged += (_, _) => Invalidate(); casing.IsCheckedChanged += (_, _) => Invalidate();
        results.SelectionChanged += (_, _) => Selection();
        results.DoubleTapped += (_, _) => Open();
        search.Click += (_, _) => Search(); input.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { Search(); e.Handled = true; } };
        open.Click += (_, _) => Open(); cancel.Click += (_, _) => Close();
        Invalidate();
    }
}
