using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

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
        Title = L("CodeProjectSearchTitle"); Width = 1010; Height = 570; MinWidth = 660; MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var input = new TextBox { Name = "CodeProjectQuery", Text = query, MaxLength = 256, PlaceholderText = L("CodeFind") };
        var casing = new CheckBox { Name = "CodeProjectCase", Content = L("CodeFindCase"), IsChecked = matchCase };
        var search = new Button { Name = "CodeProjectSearchRun", Content = L("CodeProjectSearchRun") };
        var results = new ListBox { Name = "CodeProjectMatches",
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<CSharpProjectMatch>((row,_)=>row is null?null:
                new StackPanel{Spacing=3,Children={
                    new TextBlock{Text=$"{row.Source.Name}:{row.Line}:{row.Column}",FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                    new TextBlock{Text=row.Snippet,FontFamily=FontFamily.Parse("monospace"),FontSize=11,TextWrapping=TextWrapping.Wrap}
                }})};
        var fileFilter=new ComboBox{Name="CodeProjectFileFilter",HorizontalAlignment=HorizontalAlignment.Stretch,IsEnabled=false};
        var preview=new TextBox{Name="CodeProjectContext",IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.NoWrap,
            FontFamily=FontFamily.Parse("monospace")};
        var visibleCount=new TextBlock{Name="CodeProjectVisibleCount",FontSize=11};
        var previewTitle=new TextBlock{Name="CodeProjectContextTitle",TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
        var open = new Button { Name = "CodeProjectOpen", Content = L("CodeProjectOpen"), IsEnabled = false };
        var cancel = new Button { Name = "CodeProjectCancel", Content = L("Cancel") };
        var status = new TextBlock { Name = "CodeProjectStatus", TextWrapping = Avalonia.Media.TextWrapping.Wrap };
        var fields = new Grid { ColumnDefinitions = new("*,Auto,Auto"), ColumnSpacing = 8 };
        fields.Children.Add(input); Grid.SetColumn(casing, 1); fields.Children.Add(casing); Grid.SetColumn(search, 2); fields.Children.Add(search);
        var header = new StackPanel { Spacing = 6, Children = { new TextBlock { Text = L("CodeProjectSearchHelp"), TextWrapping = Avalonia.Media.TextWrapping.Wrap }, fields, status } };
        var footer = new WrapPanel { Children = { cancel, open }, Orientation = Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right };
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("*,6,*"),RowSpacing=8,ColumnSpacing=5};
        var heading=StudioAssetCatalog.Surface(header);Grid.SetColumnSpan(heading,3);root.Children.Add(heading);
        var board=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=5,Children={fileFilter}};
        Grid.SetRow(results,1);board.Children.Add(results);Grid.SetRow(visibleCount,2);board.Children.Add(visibleCount);
        var catalog=StudioDialog.Section(L("CodeProjectMatchesHeading"),board);Grid.SetRow(catalog,1);root.Children.Add(catalog);
        StudioDialog.Divider(root,1,1,"CodeProjectSearchDivider");
        var detail=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=6,Children={previewTitle}};Grid.SetRow(preview,1);detail.Children.Add(preview);
        var review=StudioDialog.Section(L("CodeProjectContextHeading"),detail);Grid.SetRow(review,1);Grid.SetColumn(review,2);root.Children.Add(review);
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);root.Children.Add(footer);Content=root;
        string? searched = null; bool searchedCase = false;
        bool IsExact() => searched == (input.Text ?? "") && searchedCase == (casing.IsChecked == true);
        CSharpProjectMatch[] captured=[];string[] sourceNames=[];bool filtering=false;
        void Selection()
        {
            open.IsEnabled=IsExact()&&results.SelectedItem is CSharpProjectMatch;
            if(!open.IsEnabled||results.SelectedItem is not CSharpProjectMatch row){
                previewTitle.Text=L("CodeProjectSelectMatch");preview.Text="";return;
            }
            previewTitle.Text=$"{row.Source.Name}:{row.Line}:{row.Column}";
            string source=row.Source.Text;int start=row.Offset,end=row.Offset+row.Length;
            // Keep a bounded context from the exact acquired editor buffer, not the current file on disk.
            for(int i=0;i<3&&start>0;i++){int found=source.LastIndexOf('\n',start-1);start=found<0?0:found;if(start>0&&i==2)start++;}
            for(int i=0;i<3&&end<source.Length;i++){int found=source.IndexOf('\n',end);end=found<0?source.Length:found+1;}
            start=Math.Max(start,row.Offset-2048);end=Math.Min(end,row.Offset+row.Length+2048);
            preview.Text=source[start..end];preview.SelectionStart=row.Offset-start;preview.SelectionEnd=row.Offset-start+row.Length;
        }
        void Filter()
        {
            if(filtering)return;
            var old=results.SelectedItem as CSharpProjectMatch;
            int index=fileFilter.SelectedIndex;
            var visible=index<=0?captured:index<=sourceNames.Length?captured.Where(row=>row.Source.Name==sourceNames[index-1]).ToArray():Array.Empty<CSharpProjectMatch>();
            results.ItemsSource=visible;results.SelectedItem=visible.FirstOrDefault(row=>ReferenceEquals(row,old));
            visibleCount.Text=EditorLocalization.Format("PrefabReviewShown",visible.Length,captured.Length);Selection();
        }
        void Clear()
        {
            captured=[];sourceNames=[];filtering=true;
            try{fileFilter.ItemsSource=null;fileFilter.IsEnabled=false;results.ItemsSource=null;visibleCount.Text="";}
            finally{filtering=false;}
            Selection();
        }
        void Invalidate()
        {
            if (IsExact()) return;
            searched = null; Clear(); status.Text = L("CodeProjectSearchNeeded");
        }
        void Search()
        {
            searched = input.Text ?? ""; searchedCase = casing.IsChecked == true;
            Clear();
            if (searched.Length == 0 || searched.Contains('\r') || searched.Contains('\n')) { status.Text = L("CodeProjectSearchNeeded"); return; }
            var snapshot = acquire();
            if (snapshot is null) { status.Text = L("CodeProjectSearchInvalid"); return; }
            var (matches, truncated) = Find(snapshot, searched, searchedCase);
            captured=matches;sourceNames=matches.Select(row=>row.Source.Name).Distinct(StringComparer.Ordinal).ToArray();
            filtering=true;try{fileFilter.ItemsSource=new[]{L("PrefabReviewAll")}.Concat(sourceNames).ToArray();fileFilter.SelectedIndex=0;fileFilter.IsEnabled=sourceNames.Length>0;}finally{filtering=false;}
            Filter();
            status.Text = truncated ? EditorLocalization.Format("CodeProjectTruncated", MaxMatches) : EditorLocalization.Format("CodeProjectCount", matches.Length);
        }
        void Open() { if (IsExact() && results.SelectedItem is CSharpProjectMatch match) Close(match); else Invalidate(); }
        input.TextChanged += (_, _) => Invalidate(); casing.IsCheckedChanged += (_, _) => Invalidate();
        fileFilter.SelectionChanged+=(_,_)=>Filter();
        results.SelectionChanged += (_, _) => Selection();
        results.DoubleTapped += (_, _) => Open();
        search.Click += (_, _) => Search(); input.KeyDown += (_, e) => { if (e.Key == Avalonia.Input.Key.Enter) { Search(); e.Handled = true; } };
        open.Click += (_, _) => Open(); cancel.Click += (_, _) => Close();
        Invalidate();
    }
}
