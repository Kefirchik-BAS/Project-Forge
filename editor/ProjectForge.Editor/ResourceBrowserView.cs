using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

/// <summary>Only transient UI state travels between the bottom panel and a separate window.</summary>
internal sealed record ResourceViewState(ProjectResourceKind? Kind, string Query, bool Starred, bool SceneOnly, string? Path,
    ProjectResourceKind? SelectionKind = null, Guid? SelectionIdentity = null);

/// <summary>One metadata browser shared by the dock, modal picker and floating window.</summary>
internal sealed class ResourceBrowserView : UserControl
{
    private sealed record Category(ProjectResourceKind? Kind, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly Func<Task<ProjectResourceSnapshot>> _load;
    private readonly Func<ProjectResourceEntry, Bitmap?> _preview;
    private readonly Func<ProjectResourceEntry, bool> _canOpen;
    private readonly ComboBox _category = new() { Name = "ResourceCategory", Width = 135 };
    private readonly TextBox _search = new() { Name = "ResourceSearch", MaxLength = 200 };
    private readonly ListBox _list = new() { Name = "ResourceResults" };
    private readonly TextBlock _count = new() { Name = "ResourceCount", FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _details = new() { Name = "ResourceDetails", TextWrapping = TextWrapping.Wrap };
    private readonly Image _image = new() { Name = "ResourcePreview", Height = 145, Stretch = Stretch.Uniform };
    private readonly Button _open = new() { Name = "ResourceOpen", IsEnabled = false };
    private readonly Button _refresh = new() { Name = "ResourceRefresh", Content = "↻" };
    private ProjectResourceSnapshot _snapshot = new([], false);
    private Bitmap? _bitmap;
    private ProjectResourceEntry? _previewEntry;
    private bool _busy, _closed, _filtering;

    /// <summary>Localize resource family labels consistently in the list and the category selector.</summary>
    private static string Label(ProjectResourceKind kind) => EditorLocalization.Get("ResourceKind" + kind);

    private readonly ResourceFavorites _favorites;
    private readonly CheckBox _sceneOnly = new() { Name = "ResourceSceneOnly" };
    private ForgeSceneManifest? _sourceScene;
    private IReadOnlyDictionary<string,SceneResourceUse> _usage=SceneResourceUsageIndex.Empty;
    private bool _usageError,_indexedSceneOnly;
    private readonly CheckBox _starred = new() { Name = "ResourceStarred" };
    private readonly Button _star = new() { Name = "ResourceStar" };
    private readonly Button _place = new() { Name = "ResourcePlace", IsVisible = false };
    private readonly Button _uses = new() { Name = "ResourceUses", IsVisible = false };
    private readonly Button _rename = new() { Name = "ResourceRename", IsVisible = false };
    private readonly Button _copy = new() { Name = "ResourceCopy", IsVisible = false };
    private readonly Button _swap = new() { Name = "ResourceSpriteSwap", IsVisible = false };
    private readonly Button _assign = new() { Name = "ResourceAssignSelection", IsVisible = false };
    private readonly Button _batch = new() { Name = "ResourceBatchCreate", IsVisible = false };
    private readonly Button _more = new() { Name = "ResourceMore", IsVisible = false, IsEnabled = false };
    private readonly bool _compact;
    private readonly Button[] _secondaryActions;
    private sealed record SelectionKey(ProjectResourceKind Kind, string Path, Guid? Identity)
    {
        internal static SelectionKey From(ProjectResourceEntry entry) => new(entry.Kind, entry.RelativePath, entry.Identity);
        internal bool Matches(ProjectResourceEntry entry) => Kind == entry.Kind && Path == entry.RelativePath && Identity == entry.Identity;
    }
    private SelectionKey? _rememberedSelection;
    private string? _requestedPath;
    private ProjectResourceKind? _requestedKind;
    internal Action<ProjectResourceEntry>? ActivateEntry { get; set; }
    internal Action? CategoryChanged { get; set; }
    internal Action? CloseView { get; set; }
    internal Action? DockView { get; set; }
    internal Action<ProjectResourceEntry>? PlaceSprite { get; set; }
    internal Action<ProjectResourceEntry>? SelectUses { get; set; }
    internal Func<ProjectResourceEntry, Task>? RenameResource { get; set; }
    internal Func<ProjectResourceEntry, Task>? CopyResource { get; set; }
    internal Func<ProjectResourceEntry, Task>? SwapSprite { get; set; }
    internal Func<ProjectResourceEntry, Task>? AssignResource { get; set; }
    internal Func<ProjectResourceEntry, Task>? CreateSpriteBatch { get; set; }
    internal Func<bool>? HasObjectSelection { get; set; }
    internal Image Preview => _image;
    internal ProjectResourceEntry? Selected => _closed || _busy ? null : _list.SelectedItem as ProjectResourceEntry;
    internal ResourceViewState State => new((_category.SelectedItem as Category)?.Kind,
        _search.Text ?? "", _starred.IsChecked == true, _sceneOnly.IsChecked == true,
        _requestedPath ?? _rememberedSelection?.Path,
        _requestedPath is null ? _rememberedSelection?.Kind : null,
        _requestedPath is null ? _rememberedSelection?.Identity : null);

    /// <summary>Build both presentations from the same inventory, filters and keyboard commands.</summary>
    internal ResourceBrowserView(Func<Task<ProjectResourceSnapshot>> load, Func<ProjectResourceEntry, Bitmap?> preview,
        Func<ProjectResourceEntry, bool> canOpen, ResourceFavorites favorites, bool compact, bool floating, ResourceViewState? initial)
    {
        _load = load; _preview = preview; _canOpen = canOpen; _favorites = favorites; _compact = compact;
        _secondaryActions=[_batch,_uses,_rename,_copy,_swap];
        string T(string key) => EditorLocalization.Get(key);
        var root = new Grid { Margin = new Thickness(compact ? 0 : 12),
            RowDefinitions = new("Auto,Auto,*,Auto"), RowSpacing = compact ? 3 : 8 };
        var filters = new Grid { ColumnDefinitions = new("Auto,*,Auto,Auto,Auto"), ColumnSpacing = 6 };
        var categories = new[] { new Category(null, T("ResourceKindAll")) }.Concat(
            Enum.GetValues<ProjectResourceKind>().Select(kind => new Category(kind, Label(kind)))).ToArray();
        _category.ItemsSource = categories;
        _category.SelectedItem = categories.FirstOrDefault(c => c.Kind == initial?.Kind) ?? categories[0];
        _search.PlaceholderText = T("ResourceSearch");
        _search.Text = initial?.Query ?? "";
        _starred.IsChecked = initial?.Starred ?? false;
        _starred.Content = T("DockFavorites");
        _sceneOnly.Content = T("DockSceneOnly");
        _sceneOnly.IsChecked = initial?.SceneOnly ?? false;
        Describe(_sceneOnly, T("DockSceneHelp"));
        if (initial is { Path: { } path, SelectionKind: { } selectedKind })
            _rememberedSelection = new(selectedKind, path, initial.SelectionIdentity);
        else
        {
            _requestedPath = initial?.Path;
            _requestedKind = initial?.Kind;
        }
        _refresh.FontSize = 17;
        Describe(_refresh, T("DockRefresh"));
        Describe(_category, T("ResourceCategory"));
        Describe(_search, T(compact ? "DockKeyHelp" : "ResourceSearch"));
        Describe(_starred, T("DockFavoritesTip"));
        filters.Children.Add(_category);
        Grid.SetColumn(_search, 1); filters.Children.Add(_search);
        Grid.SetColumn(_starred, 2); filters.Children.Add(_starred);
        Grid.SetColumn(_sceneOnly, 3); filters.Children.Add(_sceneOnly);
        Grid.SetColumn(_refresh, 4); filters.Children.Add(_refresh);
        root.Children.Add(filters); Grid.SetRow(_count, 1); root.Children.Add(_count);
        var body = new Grid { ColumnDefinitions = new(compact ? "*,6,306" : "*,6,245"), ColumnSpacing = 2 };
        // Keep both the file list and preview reachable while dragging the divider.
        body.ColumnDefinitions[0].MinWidth = 120;
        body.ColumnDefinitions[2].MinWidth = 170;
        var divider = new GridSplitter { Name = "ResourcePreviewDivider",
            ResizeDirection = GridResizeDirection.Columns, ResizeBehavior = GridResizeBehavior.PreviousAndNext,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
        Describe(divider, T("StudioPreviewResize"));
        Grid.SetColumn(divider, 1);
        body.Children.Add(divider);
        _list.ItemTemplate = new FuncDataTemplate<ProjectResourceEntry>((entry, _) =>
        {
            if (entry is null) return new TextBlock();
            var label = (_favorites.Contains(entry) ? "★  " : "") + entry.Name;
            SceneResourceUse used=default;
            bool counted=_sceneOnly.IsChecked==true&&_usage.TryGetValue(entry.RelativePath,out used);
            if(counted)label="×"+used.Total+"   "+label;
            var row = new StackPanel { Spacing = 2 };
            var header = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 5 };
            header.Children.Add(new TextBlock { Text = label, TextTrimming = TextTrimming.CharacterEllipsis });
            var kind = new TextBlock { Text = Label(entry.Kind), FontSize = 11, MaxWidth = 86,
                TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
                Foreground = Brush.Parse("#FFC070") };
            Grid.SetColumn(kind, 1);
            header.Children.Add(kind);
            row.Children.Add(header);
            if (!compact) row.Children.Add(new TextBlock { Text = entry.RelativePath, FontSize = 11,
                Opacity = 0.72, TextTrimming = TextTrimming.CharacterEllipsis });
            ToolTip.SetTip(row,entry.RelativePath+(counted?"\n"+SceneResourceUsageIndex.Describe(entry.Kind,used):""));
            return row;
        });
        body.Children.Add(_list);
        _open.Padding = _star.Padding = _place.Padding = _uses.Padding = _rename.Padding = _copy.Padding = _swap.Padding = _assign.Padding = _batch.Padding = _more.Padding = new Thickness(7, 3);
        _rename.Content = T("RenameTitle");
        Describe(_rename, T("RenameHelp"));
        _copy.Content = T("CopyResourceTitle");
        Describe(_copy, T("CopyResourceHelp"));
        _swap.Content = T("SpriteSwapTitle");
        Describe(_swap, T("SpriteSwapHelp"));
        _batch.Content = T("BatchSpriteShort");
        Describe(_batch, T("BatchSpriteTip"));
        _assign.Content = T("ResourceAssignShort");
        Describe(_assign, T("ResourceAssignTip"));
        _place.Content = T("DockPlace");
        _uses.Content = T("DockUses");
        _more.Content = T("DockMoreActions");
        Describe(_more,T("DockMoreActionsHelp"));
        Describe(_place, T("DockPlaceHelp"));
        Describe(_uses, T("DockUsesHelp"));
        var detail = new Grid { ColumnDefinitions = new(compact ? "Auto,*" : "*"), ColumnSpacing = 8,
            RowDefinitions = new(compact ? "*" : "Auto,*") };
        if (compact)
        {
            _image.Height = 80; _image.Width = 82;
            _image.VerticalAlignment=VerticalAlignment.Top;
            _details.VerticalAlignment=VerticalAlignment.Top;
            _image.Cursor = new Cursor(StandardCursorType.Hand);
            Describe(_image, T("DockDrag"));
            Grid.SetColumn(_details, 1);
        }
        else Grid.SetRow(_details, 1);
        _details.FontSize = compact ? 12 : 13;
        detail.Children.Add(_image); detail.Children.Add(_details);
        var detailScroll = new ScrollViewer { Name="ResourceDetailsScroll", Content = detail, HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled };
        if (compact) detailScroll.SizeChanged += (_,_) =>
        {
            // Use the available thumbnail height after the compact action tray is arranged;
            // no extra decoding or thumbnail regeneration is needed when the splitter moves.
            if(detailScroll.Bounds.Height>0)
                _image.Height=Math.Clamp(detailScroll.Bounds.Height-4,32,80);
        };
        var side = new Grid { RowDefinitions = new("*,Auto"), RowSpacing = 3 };
        side.Children.Add(detailScroll);
        var actions = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var button in compact ? new[] { _star, _open, _assign, _place, _more } :
            new[] { _star, _open, _assign, _place, _batch, _uses, _rename, _copy, _swap })
        {
            button.Margin = new Thickness(0, 1, 4, 1);
            actions.Children.Add(button);
        }
        Grid.SetRow(actions, 1);
        side.Children.Add(actions);
        Grid.SetColumn(side, 2); body.Children.Add(side);
        Grid.SetRow(body, 2); root.Children.Add(body);
        if (!compact)
        {
            var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
            if (floating)
            {
                var dock = new Button { Content = T("DockAttach"), Name = "ResourceAttach" };
                dock.Click += (_, _) => DockView?.Invoke();
                footer.Children.Add(dock);
            }
            var close = new Button { Content = T("WorkspaceProfileClose"), IsCancel = true };
            close.Click += (_, _) => CloseView?.Invoke();
            footer.Children.Add(close);
            Grid.SetRow(footer, 3); root.Children.Add(footer);
        }
        Content = root;
        _sceneOnly.IsCheckedChanged += (_, _) => IndexScene();
        _starred.IsCheckedChanged += (_, _) => ApplyFilter();
        _star.Click += (_, _) => ToggleFavorite();
        _place.Click += (_, _) => Place();
        foreach(var button in _secondaryActions)
            button.Click += async (_,_) => { if(Selected is {} entry) await InvokeSecondaryAsync(button,entry); };
        _more.Click += (_,_) => OpenSecondaryMenu();
        _category.SelectionChanged += (_, _) => { ApplyFilter(); CategoryChanged?.Invoke(); };
        _search.TextChanged += (_, _) => ApplyFilter();
        _list.SelectionChanged += (_, _) =>
        {
            if (_filtering || _busy) return;
            _requestedPath = null; _requestedKind = null;
            _rememberedSelection = _list.SelectedItem is ProjectResourceEntry entry ? SelectionKey.From(entry) : null;
            ShowSelection();
        };
        _refresh.Click += async (_, _) => await RefreshAsync();
        _open.Click += (_, _) => Accept();
        _assign.Click += async (_, _) => { if (_assign.IsEnabled && Selected is { } entry && AssignResource is { } assign) await assign(entry); };
        _list.DoubleTapped += (_, e) =>
        {
            if (e.Source is Control control && control.GetSelfAndVisualAncestors().OfType<ListBoxItem>().Any()) Accept();
        };
        _list.KeyDown += (_, e) => { if (e.Key == Key.Enter) ActivateKey(e); };
        _search.AddHandler(KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Enter) { ActivateKey(e); return; }
            if (e.Key is not (Key.Up or Key.Down) || _list.ItemCount == 0) return;
            _list.SelectedIndex = _list.SelectedIndex < 0
                ? (e.Key == Key.Down ? 0 : _list.ItemCount - 1)
                : Math.Clamp(_list.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, _list.ItemCount - 1);
            _list.ScrollIntoView(_list.SelectedIndex);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        ShowSelection();
    }

    /// <summary>Revalidate the exact entry and the currently available action after any popup interaction.</summary>
    private async Task InvokeSecondaryAsync(Button action,ProjectResourceEntry expected)
    {
        if(Selected!=expected||!action.IsVisible||!action.IsEnabled)return;
        if(action==_uses)SelectUses?.Invoke(expected);
        else if(action==_rename&&expected.Kind is (ProjectResourceKind.Sprite or ProjectResourceKind.Audio)&&RenameResource is {} rename)await rename(expected);
        else if(action==_copy&&expected.Kind is (ProjectResourceKind.Sprite or ProjectResourceKind.Audio)&&CopyResource is {} copy)await copy(expected);
        else if(action==_swap&&expected.Kind==ProjectResourceKind.Sprite&&SwapSprite is {} swap)await swap(expected);
        else if(action==_batch&&expected.Kind==ProjectResourceKind.Sprite&&CreateSpriteBatch is {} batch)await batch(expected);
    }

    /// <summary>Keep primary selection and placement visible; expose secondary operations without consuming preview height.</summary>
    private void OpenSecondaryMenu()
    {
        if(!_compact||!_more.IsEffectivelyVisible||!_more.IsEnabled||Selected is not {} entry)return;
        var menu=new ContextMenu();
        foreach(var action in _secondaryActions.Where(button=>button.IsVisible))
        {
            var item=new MenuItem { Name="ResourceMore"+action.Name!["Resource".Length..], Header=action.Content, IsEnabled=action.IsEnabled };
            if(ToolTip.GetTip(action) is string tip)Describe(item,tip);
            item.Click+=async (_,_)=>{menu.Close();await InvokeSecondaryAsync(action,entry);};
            menu.Items.Add(item);
        }
        if(menu.Items.Count==0)return;
        _more.ContextMenu=menu;
        menu.Open(_more);
    }

    /// <summary>Keep concise buttons discoverable to pointer and screen reader users.</summary>
    private static void Describe(Control control, string text)
    {
        ToolTip.SetTip(control, text);
        Avalonia.Automation.AutomationProperties.SetName(control, text);
    }

    /// <summary>Switch the existing catalog family without recreating the view or changing its search and bookmark filters.</summary>
    internal void SelectCategory(ProjectResourceKind? kind)
    {
        if (_closed) return;
        _category.SelectedItem = _category.Items.OfType<Category>().FirstOrDefault(item => item.Kind == kind);
    }

    /// <summary>Put the query in reach after the user explicitly opens the browser.</summary>
    internal void FocusSearch()
    {
        _search.Focus();
        _search.SelectAll();
    }

    /// <summary>Discard delayed loads and release only this view's private preview.</summary>
    internal void Release()
    {
        _closed = true;
        _more.ContextMenu?.Close();
        ClearPreview();
    }

    /// <summary>Skip ordinary selection changes and rebuild the optional filter only for a new scene snapshot.</summary>
    internal void UpdateScene(ForgeSceneManifest? scene)
    {
        if (_closed || ReferenceEquals(_sourceScene, scene)) return;
        _sourceScene = scene;
        if (_sceneOnly.IsChecked == true) IndexScene();
    }

    /// <summary>Index exact supported authored references only for this optional filter, not per search keystroke.</summary>
    private void IndexScene()
    {
        bool sceneOnly=_sceneOnly.IsChecked==true, previousMode=_indexedSceneOnly, previousError=_usageError;
        var previous=_usage;
        _indexedSceneOnly=sceneOnly;_usage=SceneResourceUsageIndex.Empty;_usageError=false;
        if(sceneOnly&&_sourceScene is {} scene)
        {
            try{_usage=SceneResourceUsageIndex.For(scene);}
            catch(InvalidDataException){_usageError=true;}
        }
        bool changed=previousMode!=sceneOnly||previousError!=_usageError||
            (!ReferenceEquals(previous,_usage)&&(previous.Count!=_usage.Count||
                previous.Any(pair=>!_usage.TryGetValue(pair.Key,out var value)||value!=pair.Value)));
        // A pose-only revision with the same counts need not rebuild the visible resource list.
        if(_snapshot.Entries.Length>0&&changed)ApplyFilter(refreshUsageRows:true);
    }

    /// <summary>Save a bookmark without affecting either the project or the selected entry's identity.</summary>
    private void ToggleFavorite()
    {
        if (Selected is not { } entry) return;
        if (!_favorites.TryToggle(entry))
        {
            _count.Text = EditorLocalization.Get("DockFavoriteLimit");
            return;
        }
        ApplyFilter();
        if (!_favorites.TrySave()) _count.Text = EditorLocalization.Get("DockFavoriteSession");
    }

    /// <summary>Repaint local bookmarks changed by the visual prefab catalog without scanning files.</summary>
    internal void RefreshFavorites()
    {
        if(!_busy&&!_closed)ApplyFilter(refreshUsageRows:true);
    }

    /// <summary>Explicitly locate a selected object's source even when filters would hide it.</summary>
    internal async Task LocateAsync(ProjectResourceKind kind, string path)
    {
        _category.SelectedItem = _category.Items.OfType<Category>().First(item => item.Kind == kind);
        _search.Text = "";
        _starred.IsChecked = false;
        _sceneOnly.IsChecked = false;
        _rememberedSelection = null;
        _requestedPath = path;
        _requestedKind = kind;
        if (!_busy) await RefreshAsync();
    }

    /// <summary>Fetch a bounded metadata snapshot off the UI thread, ignoring results after the window closes.</summary>
    internal async Task RefreshAsync()
    {
        if (_busy || _closed) return;
        _busy = true; _more.ContextMenu?.Close();
        _refresh.IsEnabled = _list.IsEnabled = false;
        // An old preview and its actions are not actionable while metadata is being refreshed.
        ShowSelection();
        _count.Text = EditorLocalization.Get("ResourceLoading");
        try { _snapshot = await _load(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
        { _snapshot = new([], true); }
        finally
        {
            _busy = false;
            if (!_closed) { ClearPreview(); _refresh.IsEnabled = _list.IsEnabled = true; ApplyFilter(); }
        }
    }

    /// <summary>Filter in memory and restore only the precise path requested by the user.</summary>
    private void ApplyFilter(bool refreshUsageRows=false)
    {
        if (_closed) return;
        var matches = ProjectResourceCatalog.Filter(_snapshot.Entries, (_category.SelectedItem as Category)?.Kind, _search.Text);
        if (_starred.IsChecked == true) matches = matches.Where(_favorites.Contains).ToArray();
        if (_sceneOnly.IsChecked == true) matches = matches.Where(e => _usage.ContainsKey(e.RelativePath)).ToArray();
        string? target = _busy ? null : _requestedPath ?? _rememberedSelection?.Path;
        ProjectResourceEntry? exact = null;
        if (!_busy && target is not null)
        {
            // Search the full snapshot first. A filter must never erase the identity of an existing resource.
            exact = _snapshot.Entries.FirstOrDefault(e => _requestedPath is not null
                ? e.RelativePath == _requestedPath && (_requestedKind is null || e.Kind == _requestedKind)
                : _rememberedSelection!.Matches(e));
            if (exact is not null) _rememberedSelection = SelectionKey.From(exact);
            else if (!_snapshot.Incomplete) _rememberedSelection = null;
        }
        _filtering = true;
        try
        {
            // Existing row templates contain count text, not a binding. Force fresh visuals only if usage counts changed.
            if(refreshUsageRows)_list.ItemsSource=Array.Empty<ProjectResourceEntry>();
            _list.ItemsSource = matches;
            _list.SelectedItem = exact is null ? null : matches.FirstOrDefault(e => e == exact);
        }
        finally { _filtering = false; }
        if (!_busy)
        {
            _requestedPath = null; _requestedKind = null;
            var count = EditorLocalization.Format("ResourceCountFormat", matches.Length, _snapshot.Entries.Length);
            if (target is not null && exact is null) count = EditorLocalization.Get("ResourceUnavailable");
            else if (matches.Length == 0) count = EditorLocalization.Get("ResourceEmpty");
            if (_snapshot.Incomplete) count = "⚠ " + count + " · " + EditorLocalization.Get("ResourceIncomplete");
            if(_sceneOnly.IsChecked==true&&_usageError)count="⚠ "+EditorLocalization.Get("DockUsageUnavailable");
            _count.Text = count;
            ToolTip.SetTip(_count, count);
            if (_list.SelectedIndex >= 0) _list.ScrollIntoView(_list.SelectedIndex);
        }
        ShowSelection();
    }

    /// <summary>Dispose prior bitmaps and preview only the explicitly selected sprite.</summary>
    private void ClearPreview()
    {
        _image.Source = null;
        _bitmap?.Dispose(); _bitmap = null;
        _image.IsVisible = false; _previewEntry = null;
    }

    /// <summary>Refresh only assignment enablement on editor selection changes, without another resource scan or preview decode.</summary>
    internal void UpdateAssignmentAvailability()
    {
        var entry = Selected;
        _assign.IsVisible = AssignResource is not null && entry?.Kind is ProjectResourceKind.Sprite or ProjectResourceKind.Material;
        _assign.IsEnabled = _assign.IsVisible && entry is not null && _canOpen(entry) && HasObjectSelection?.Invoke() == true;
    }

    /// <summary>Decode at most one explicitly selected sprite, never an entire collection.</summary>
    private void ShowSelection()
    {
        var entry = Selected;
        bool previewChanged = entry != _previewEntry;
        if (previewChanged) { _more.ContextMenu?.Close(); ClearPreview(); _previewEntry = entry; }
        bool reveal = entry?.Kind is ProjectResourceKind.Sprite or ProjectResourceKind.Prefab;
        var action = EditorLocalization.Get(reveal ? "ResourceReveal" : "ResourceOpen");
        _open.Content = _compact ? EditorLocalization.Get(reveal ? "DockReveal" : "DockOpen") : action;
        Describe(_open, action);
        _open.IsEnabled = entry is not null && _canOpen(entry);
        _star.IsEnabled = entry is not null;
        bool favorite = entry is not null && _favorites.Contains(entry);
        _star.Content = favorite ? "★" : "☆";
        Describe(_star, EditorLocalization.Get(favorite ? "DockUnstar" : "DockStar"));
        _uses.IsVisible = SelectUses is not null && entry?.Kind is ProjectResourceKind.Sprite or ProjectResourceKind.Material;
        _uses.IsEnabled = _uses.IsVisible;
        _place.IsVisible = _compact && entry?.Kind == ProjectResourceKind.Sprite;
        _place.IsEnabled = false;
        _rename.IsVisible = RenameResource is not null && entry?.Kind is ProjectResourceKind.Sprite or ProjectResourceKind.Audio;
        _rename.IsEnabled = _rename.IsVisible && entry is not null && _canOpen(entry);
        _copy.IsVisible = CopyResource is not null && entry?.Kind is ProjectResourceKind.Sprite or ProjectResourceKind.Audio;
        _copy.IsEnabled = _copy.IsVisible && entry is not null && _canOpen(entry);
        _swap.IsVisible = SwapSprite is not null && entry?.Kind == ProjectResourceKind.Sprite;
        _swap.IsEnabled = _swap.IsVisible && entry is not null && _canOpen(entry);
        UpdateAssignmentAvailability();
        _batch.IsVisible = CreateSpriteBatch is not null && entry?.Kind == ProjectResourceKind.Sprite;
        _batch.IsEnabled = _batch.IsVisible && entry is not null && _canOpen(entry);
        _more.IsVisible=_compact&&_secondaryActions.Any(button=>button.IsVisible);
        _more.IsEnabled=_more.IsVisible&&_secondaryActions.Any(button=>button.IsVisible&&button.IsEnabled);
        if (entry is null)
        {
            if (_busy) _details.Text = EditorLocalization.Get("ResourceLoading");
            else if (_rememberedSelection is { } remembered && _snapshot.Entries.Any(remembered.Matches))
                _details.Text = EditorLocalization.Format("ResourceSelectionHidden", remembered.Path);
            else _details.Text = EditorLocalization.Get("ResourceSelect");
            return;
        }
        _details.Text = (_compact ? "" : Label(entry.Kind) + "\n") + entry.Name + "\n" + entry.RelativePath;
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
                _details.Text += $" · {_bitmap.PixelSize.Width} × {_bitmap.PixelSize.Height}";
                _place.IsEnabled = _compact;
            }
            else _details.Text += "\n" + EditorLocalization.Get("ResourcePreviewUnavailable");
        }
        if(_sceneOnly.IsChecked==true&&_usage.TryGetValue(entry.RelativePath,out var use))
            _details.Text+="\n"+SceneResourceUsageIndex.Describe(entry.Kind,use);
        if (!_open.IsEnabled) _details.Text += "\n" + EditorLocalization.Get("ResourceNoNavigation");
    }

    /// <summary>Enter opens, Shift+Enter stages placement in the dock without editing the scene.</summary>
    private void ActivateKey(KeyEventArgs e)
    {
        if (e.KeyModifiers == KeyModifiers.Shift && _compact) Place();
        else if (e.KeyModifiers == KeyModifiers.None) Accept();
        e.Handled = true;
    }

    /// <summary>Offer placement only for a valid selected image.</summary>
    private void Place()
    {
        if (Selected is { Kind: ProjectResourceKind.Sprite } sprite && _bitmap is not null) PlaceSprite?.Invoke(sprite);
    }

    /// <summary>Ask the owning editor to revalidate and handle the selected resource.</summary>
    private void Accept()
    {
        if (Selected is { } entry && _canOpen(entry)) ActivateEntry?.Invoke(entry);
    }
}
