using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal enum AssetAuditKind { Sprite, Audio, Mesh, Material }

/// <summary>Read-only project resource audit; filters a snapshot without touching authored data or files.</summary>
internal sealed class AssetAuditWindow : Window
{
    private readonly AssetAuditEntry[] _entries;
    private readonly ComboBox _filter = new() { Name = "AssetAuditFilter", MinWidth = 180, SelectedIndex = 0 };
    private readonly TextBox _search = new() { Name = "AssetAuditSearch", MinWidth = 200 };
    private readonly ListBox _list = new() { Name = "AssetAuditList" };
    private readonly TextBox _detail = new() { Name = "AssetAuditDetail", IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _count = new() { VerticalAlignment = VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap };
    private readonly TextBlock _selectedTitle=new(){Name="StudioAuditSelected",FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
    private readonly bool _navigateSprite;
    private readonly Guid? _activeOnlyScene;
    private bool _refreshingAssets, _usageProjectionReady;
    private AssetAuditEntry? _shownUsageEntry;
    private string _shownUsageQuery = "";
    private SpriteAssetUsage[] _shownUsageRows = [];
    private readonly TextBox _usageSearch = new() { Name = "SpriteUsageSearch", MaxLength = 256,
        PlaceholderText = EditorLocalization.Get("SpriteUsageSearch") };
    private readonly ListBox _usages = new() { Name = "SpriteUsageList" };
    private readonly TextBlock _usageCount = new() { Name = "SpriteUsageCount", TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly Button _openUsage = new() { Name = "SpriteUsageOpen", Content = EditorLocalization.Get("SpriteUsageOpen"), IsEnabled = false };
    private const int UsageDisplayLimit = 512;

    public AssetAuditWindow(AssetAuditEntry[] entries, bool audio = false)
        : this(entries,audio?AssetAuditKind.Audio:AssetAuditKind.Sprite) { }

    /// <summary>Use the shared report UI for sprite, audio, mesh and material inventory snapshots.</summary>
    public AssetAuditWindow(AssetAuditEntry[] entries, AssetAuditKind kind, string? initialSearch = null, bool navigateSprite = false,
        bool exportScope = false, Guid? activeOnlyScene = null)
    {
        _entries = entries; _navigateSprite = navigateSprite && kind == AssetAuditKind.Sprite;
        _activeOnlyScene = activeOnlyScene;
        Title = EditorLocalization.Get(kind switch { AssetAuditKind.Audio=>"AudioAudit",AssetAuditKind.Mesh=>"MeshAudit",AssetAuditKind.Material=>"MaterialAudit",_=>"SpriteAudit" });
        Width = 1000; Height = 650; MinWidth = 680; MinHeight = 430;
        if (OperatingSystem.IsWindows()) FontFamily = new FontFamily("Segoe UI");
        _filter.ItemsSource = new[] { EditorLocalization.Get(kind switch { AssetAuditKind.Audio=>"AudioAuditAll",AssetAuditKind.Mesh=>"MeshAuditAll",AssetAuditKind.Material=>"MaterialAuditAll",_=>"SpriteAuditAll" }), EditorLocalization.Get("SpriteAuditMissing"),
            EditorLocalization.Get("SpriteAuditUnlinked"), EditorLocalization.Get("SpriteAuditUsed") };
        _filter.SelectedIndex = 0;
        _search.PlaceholderText = EditorLocalization.Get(kind == AssetAuditKind.Material ? "MaterialAuditSearch" : "SpriteAuditSearch");
        _search.Text = initialSearch ?? "";
        _list.ItemTemplate=new FuncDataTemplate<Row>((row,_)=>row is null?null:new StackPanel{
            Margin=new Thickness(3),Spacing=3,Children={
                new TextBlock{Text=row.Entry.AssetPath,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=Label(row.Entry.Status),FontSize=11,TextWrapping=TextWrapping.Wrap,
                    Foreground=row.Entry.Status==AssetAuditStatus.MissingOrUnsafe?Brushes.Gold:Brushes.LightGray}}});
        var left=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=5};
        left.Children.Add(new StackPanel{Spacing=5,Children={_search,_filter}});
        Grid.SetRow(_list,1);left.Children.Add(_list);Grid.SetRow(_count,2);left.Children.Add(_count);
        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("300,6,*"), ColumnSpacing = 5 };
        body.ColumnDefinitions[0].MinWidth=215;body.ColumnDefinitions[2].MinWidth=285;
        body.Children.Add(StudioDialog.Section(Title,left));
        StudioDialog.Divider(body,1,0,"StudioAuditDivider");
        Control right = _detail;
        if (_navigateSprite)
        {
            _openUsage.Classes.Add("primary");
            var pane = new Grid { RowDefinitions = new("*,Auto,Auto,2*,Auto"), RowSpacing = 6 };
            pane.Children.Add(_detail);
            var heading = new TextBlock { Text = EditorLocalization.Get("SpriteUsageHeading"), FontWeight = FontWeight.SemiBold,
                TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(heading,1); pane.Children.Add(heading);
            Grid.SetRow(_usageSearch,2); pane.Children.Add(_usageSearch);
            _usages.ItemTemplate = new FuncDataTemplate<SpriteAssetUsage>((usage, _) =>
            {
                var text = new TextBlock { Text = usage?.ToString(), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3) };
                if (usage is not null) ToolTip.SetTip(text,usage.SceneId.ToString("D")+" · "+usage.EntityId.ToString("D")+" · "+usage.ClipId?.ToString("D"));
                return text;
            });
            Grid.SetRow(_usages,3); pane.Children.Add(_usages);
            var footer = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
            footer.Children.Add(_usageCount); Grid.SetColumn(_openUsage,1); footer.Children.Add(_openUsage);
            Grid.SetRow(footer,4); pane.Children.Add(footer);
            _usageSearch.TextChanged += (_,_) => RefreshUsages();
            _usages.SelectionChanged += (_,_) => UpdateUsageAction();
            _openUsage.Click += (_,_) =>
            {
                // A denied action is a no-op, including a routed/synthetic click on the disabled button.
                // Replacing ItemsSource here can enqueue realization/selection updates after the author
                // has deliberately selected a different, permitted use.
                if (!_openUsage.IsEnabled) return;
                if (SelectedUsage() is { } usage) Close(usage);
                else RefreshUsages();
            };
            right = pane;
        }
        var selected=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=5,Children={StudioAssetCatalog.Surface(_selectedTitle)}};
        Grid.SetRow(right,1);selected.Children.Add(right);Grid.SetColumn(selected,2);body.Children.Add(selected);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 8, Margin = new Thickness(12) };
        root.Children.Add(StudioAssetCatalog.Surface(new TextBlock { Text = EditorLocalization.Get(kind switch { AssetAuditKind.Audio=>"AudioAuditScope",AssetAuditKind.Mesh=>"MeshAuditScope",AssetAuditKind.Material=>"MaterialAuditScope",_=>exportScope?"SpriteAuditExportScope":"SpriteAuditScope" }), TextWrapping = TextWrapping.Wrap }));
        Grid.SetRow(body,1);root.Children.Add(body);
        var close=new Button{Name="StudioAuditClose",Content=EditorLocalization.Get("StudioAuditClose"),IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right};
        close.Click+=(_,_)=>Close();Grid.SetRow(close,2);root.Children.Add(close);
        Content=root;
        ToolTip.SetTip(_search,_search.PlaceholderText+" · Ctrl+F");
        KeyDown+=(_,e)=>{if(!e.Handled&&e.Key==Avalonia.Input.Key.F&&e.KeyModifiers==Avalonia.Input.KeyModifiers.Control)
            {_search.Focus();_search.SelectAll();e.Handled=true;}};
        _search.KeyDown+=(_,e)=>{if(e.Key==Avalonia.Input.Key.Escape&&!string.IsNullOrEmpty(_search.Text)){_search.Text="";e.Handled=true;}};
        _filter.SelectionChanged += (_, _) => Refresh();
        _search.TextChanged += (_, _) => Refresh();
        _list.SelectionChanged += (_, _) => { if (!_refreshingAssets) ShowSelection(); };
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
        _refreshingAssets = true;
        try
        {
            _list.ItemsSource = rows;
            _list.SelectedItem = rows.FirstOrDefault(row => row.Entry == selected) ?? rows.FirstOrDefault();
        }
        finally { _refreshingAssets = false; }
        _count.Text = EditorLocalization.Format("SpriteAuditCount", rows.Length, _entries.Length);
        ShowSelection();
    }

    /// <summary>Shows references for the selected asset, including missing assets, without opening files.</summary>
    private void ShowSelection()
    {
        _selectedTitle.Text=(_list.SelectedItem as Row)?.Entry.AssetPath??EditorLocalization.Get("PrototypeGalleryNoResults");
        _detail.Text = _list.SelectedItem is Row row
            ? row.Entry.AssetPath + "\n" + Label(row.Entry.Status) + (row.Entry.Diagnostic is null ? "" : "\n" + row.Entry.Diagnostic) + "\n\n" + string.Join("\n", row.Entry.References)
            : "";
        if (_navigateSprite) RefreshUsages();
    }

    /// <summary>Filter typed exact scene uses only; report-only references above remain unchanged.</summary>
    private string CurrentUsageQuery() => _usageSearch.Text?.Trim() ?? "";

    private static bool UsageMatches(SpriteAssetUsage usage, string query)
    {
        return usage.SceneName.Contains(query,StringComparison.OrdinalIgnoreCase) || usage.SceneFile.Contains(query,StringComparison.OrdinalIgnoreCase) ||
            usage.EntityName.Contains(query,StringComparison.OrdinalIgnoreCase) || (usage.ClipName?.Contains(query,StringComparison.OrdinalIgnoreCase) ?? false) ||
            usage.Path.Contains(query,StringComparison.OrdinalIgnoreCase) ||
            usage.SceneId.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase) ||
            usage.EntityId.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase) ||
            (usage.ClipId?.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase) ?? false);
    }

    /// <summary>Format the exact same UUID spelling into reusable local scratch, without a string per candidate.</summary>
    private static bool GuidContains(Guid id, string query, Span<char> scratch) =>
        id.TryFormat(scratch,out int length,"D") && ((ReadOnlySpan<char>)scratch[..length]).Contains(query.AsSpan(),StringComparison.OrdinalIgnoreCase);

    /// <summary>Match every original field in the same order, including case-insensitive partial UUIDs.</summary>
    private static bool UsageMatches(SpriteAssetUsage usage,string query,Span<char> scratch) =>
        usage.SceneName.Contains(query,StringComparison.OrdinalIgnoreCase) || usage.SceneFile.Contains(query,StringComparison.OrdinalIgnoreCase) ||
        usage.EntityName.Contains(query,StringComparison.OrdinalIgnoreCase) || (usage.ClipName?.Contains(query,StringComparison.OrdinalIgnoreCase) ?? false) ||
        usage.Path.Contains(query,StringComparison.OrdinalIgnoreCase) || GuidContains(usage.SceneId,query,scratch) ||
        GuidContains(usage.EntityId,query,scratch) || (usage.ClipId is Guid clip && GuidContains(clip,query,scratch));

    /// <summary>Count every matching use while retaining only the first visible rows in the original order.</summary>
    private static (SpriteAssetUsage[] Rows,int Count) ProjectUsageRows(SpriteAssetUsage[] source,string query)
    {
        var rows=new List<SpriteAssetUsage>();
        int count=0;
        Span<char> scratch=stackalloc char[36];
        foreach(var usage in source)
        {
            if(!UsageMatches(usage,query,scratch))continue;
            if(count<UsageDisplayLimit)rows.Add(usage);
            count++;
        }
        return (rows.ToArray(),count);
    }

#if FORGE_EDITOR_TEST
    internal bool PreviousUsageSearchForSmoke { get; set; }
    internal bool MeasureUsageSearchForSmoke { get; set; }
    internal (int Runs,long Bytes,double Milliseconds) LastUsageSearchForSmoke { get; private set; }
#endif

    private SpriteAssetUsage? SelectedUsage() =>
        _usageProjectionReady && _list.SelectedItem is Row row && ReferenceEquals(row.Entry,_shownUsageEntry) &&
        _shownUsageQuery==CurrentUsageQuery() && _usages.SelectedItem is SpriteAssetUsage usage &&
        _shownUsageRows.Any(shown=>ReferenceEquals(shown,usage)) &&
        row.Entry.SpriteUsages?.Contains(usage)==true &&
        (!_activeOnlyScene.HasValue || usage.SceneId == _activeOnlyScene.Value) ? usage : null;

    private void UpdateUsageAction()
    {
        _openUsage.IsEnabled = SelectedUsage() is not null;
        bool dirtyCrossScene = _activeOnlyScene.HasValue && _usages.SelectedItem is SpriteAssetUsage selected &&
            selected.SceneId != _activeOnlyScene.Value;
        _openUsage.Content = EditorLocalization.Get(dirtyCrossScene ? "InspectCrossSceneSaveFirst" : "SpriteUsageOpen");
        ToolTip.SetTip(_openUsage, dirtyCrossScene ? EditorLocalization.Get("InspectCrossSceneDirty") : null);
    }

    /// <summary>Render a bounded use list, retaining the selected exact frame only while it is still visible.</summary>
    private void RefreshUsages()
    {
        var entry = (_list.SelectedItem as Row)?.Entry;
        string query = CurrentUsageQuery();
        // Avalonia can deliver duplicate SelectionChanged/TextChanged notifications after native layout.
        // Replacing an unchanged ItemsSource would discard realized containers and queue another
        // selection, potentially undoing the author's explicit row choice. Keep the exact projection.
        if (_usageProjectionReady && ReferenceEquals(entry,_shownUsageEntry) && query==_shownUsageQuery)
        {
            UpdateUsageAction();
            return;
        }
        var selected = _usages.SelectedItem as SpriteAssetUsage;
        var source = entry?.SpriteUsages ?? [];
#if FORGE_EDITOR_TEST
        long bytes=0,tick=0;
        if(MeasureUsageSearchForSmoke){bytes=GC.GetAllocatedBytesForCurrentThread();tick=System.Diagnostics.Stopwatch.GetTimestamp();}
#endif
        bool previous=source.Length<UsageDisplayLimit;
#if FORGE_EDITOR_TEST
        previous|=PreviousUsageSearchForSmoke;
#endif
        SpriteAssetUsage[] rows;
        int matchCount;
        if(previous)
        {
            var matched=source.Where(usage=>UsageMatches(usage,query)).ToArray();
            rows=matched.Take(UsageDisplayLimit).ToArray();matchCount=matched.Length;
        }
        else (rows,matchCount)=ProjectUsageRows(source,query);
        _shownUsageEntry=entry; _shownUsageQuery=query; _shownUsageRows=rows; _usageProjectionReady=true;
        _usages.ItemsSource = rows;
        _usages.SelectedItem = rows.FirstOrDefault(row=>row==selected) ?? rows.FirstOrDefault();
        _usageCount.Text = EditorLocalization.Format("SpriteUsageCount",rows.Length,matchCount) +
            (matchCount>rows.Length ? " · "+EditorLocalization.Get("DependencyRefine") : "");
        UpdateUsageAction();
#if FORGE_EDITOR_TEST
        if(MeasureUsageSearchForSmoke)LastUsageSearchForSmoke=(LastUsageSearchForSmoke.Runs+1,
            GC.GetAllocatedBytesForCurrentThread()-bytes,System.Diagnostics.Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
#endif
    }
}
