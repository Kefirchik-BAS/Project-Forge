using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Ordered resource basket or a direct atlas grid, named clip setup and exact review.</summary>
internal sealed class NewAnimationClipWindow : Window
{
    private readonly ProjectResourceEntry[] _all;
    private readonly List<ProjectResourceEntry> _chosen = [];
    private readonly int _capacity;
    private readonly HashSet<string> _existing;
    private readonly Func<NewAnimationClipRequest, CancellationToken, Task<NewAnimationClipReview>> _inspect;
    private readonly CancellationTokenSource _stop = new();
    private readonly string? _directory;
    private readonly Button _preview = new(){Name="StudioNewClipPreview",Content=T("AnimationPreview"),IsEnabled=false};
    private readonly ListBox _available = new() { Name = "NewClipAvailable", SelectionMode = SelectionMode.Multiple };
    private readonly ListBox _basket = new() { Name = "NewClipBasket" };
    private readonly TextBox _search = new() { Name = "NewClipSearch", MaxLength = 200 };
    private readonly TextBox _name = new() { Name = "NewClipName", MaxLength = SceneAnimationLibrary.MaxName };
    private readonly TextBox _fps = new() { Name = "NewClipFps", Text = "12", MaxLength = 2 };
    private readonly TextBox _columns = new() { Name = "NewClipColumns", Text = "2", MaxLength = 3 };
    private readonly TextBox _rows = new() { Name = "NewClipRows", Text = "1", MaxLength = 3 };
    private readonly WrapPanel _atlasSetup=new(){Name="StudioNewClipAtlasFields"};
    private readonly CheckBox _loop = new() { Name = "NewClipLoop", IsChecked = true };
    private readonly ComboBox _mode = new() { Name = "NewClipMode" };
    private readonly Button _reviewButton = new() { Name = "NewClipReview" };
    private readonly Button _apply = new() { Name = "NewClipApply", IsEnabled = false };
    private readonly SelectableTextBlock _report = new() { Name = "NewClipReport", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _count = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _add = new() { Name = "NewClipAdd" }, _remove = new() { Name = "NewClipRemove" },
        _up = new() { Name = "NewClipUp" }, _down = new() { Name = "NewClipDown" };
    private NewAnimationClipReview? _review;
    private bool _busy, _closed;
    private static string T(string key) => EditorLocalization.Get(key);

    internal NewAnimationClipWindow(ProjectResourceEntry[] entries, int capacity, IEnumerable<string> existing, string target,
        Func<NewAnimationClipRequest, CancellationToken, Task<NewAnimationClipReview>> inspect,string? directory=null)
    {
        _all = entries; _capacity = capacity; _existing = existing.ToHashSet(StringComparer.OrdinalIgnoreCase); _inspect = inspect; _directory=directory;
        string stem = T("NewAnimationClipDefaultName"), name = stem;
        for (int i = 2; _existing.Contains(name); i++) name = stem + " " + i.ToString(CultureInfo.InvariantCulture);
        _name.Text = name;
        Title = T("NewAnimationClipTitle"); Width = 1120; Height = 720; MinWidth = 740; MinHeight = 510;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,*,Auto"),ColumnDefinitions=new("*,6,320"),RowSpacing = 8,ColumnSpacing=5 };
        root.ColumnDefinitions[0].MinWidth=380;root.ColumnDefinitions[2].MinWidth=240;
        var header=StudioAssetCatalog.Surface(new StackPanel { Spacing = 4, Children = {
            new TextBlock { Text = target, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = T("NewAnimationClipHelp"), TextWrapping = TextWrapping.Wrap } } });
        Grid.SetColumnSpan(header,3);root.Children.Add(header);
        _mode.ItemsSource = new[] { T("NewAnimationClipImages"), T("NewAnimationClipAtlas") }; _mode.SelectedIndex = 0;
        _loop.Content = T("AnimationLoop");
        var fields = new StackPanel{Spacing=5};
        void Field(string label,Control input)
        {fields.Children.Add(new TextBlock{Text=T(label),TextWrapping=TextWrapping.Wrap});fields.Children.Add(input);}
        Field("AnimationClipName",_name);Field("NewAnimationClipMode",_mode);
        _fps.Width=70;_columns.Width=_rows.Width=70;
        Field("AnimationRate",_fps);
        _atlasSetup.Children.Add(StudioDialog.Section(T("SheetColumns"),_columns));
        _atlasSetup.Children.Add(StudioDialog.Section(T("SheetRows"),_rows));
        fields.Children.Add(_atlasSetup);fields.Children.Add(_loop);
        var lists = new Grid { ColumnDefinitions = new("*,6,*"), ColumnSpacing = 5 };
        lists.ColumnDefinitions[0].MinWidth=120;lists.ColumnDefinitions[2].MinWidth=120;
        var left = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 5 };
        var right = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 5 };
        _search.PlaceholderText = T("ResourceSearch");
        _available.ItemTemplate = new FuncDataTemplate<ProjectResourceEntry>((entry, _) => new TextBlock {
            Text = entry?.RelativePath ?? "", TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2) });
        _basket.ItemTemplate=new FuncDataTemplate<string>((entry,_)=>new TextBlock{Text=entry??"",TextWrapping=TextWrapping.Wrap,Margin=new Thickness(2)});
        _add.Content = T("BatchSpriteAdd"); _remove.Content = T("BatchSpriteRemove");
        _up.Content = "↑"; _down.Content = "↓";
        ToolTip.SetTip(_up, T("MoveAnimationFrameUp")); ToolTip.SetTip(_down, T("MoveAnimationFrameDown"));
        left.Children.Add(_search); Grid.SetRow(_available, 1); left.Children.Add(_available); Grid.SetRow(_add, 2); left.Children.Add(_add);
        right.Children.Add(_count); Grid.SetRow(_basket, 1); right.Children.Add(_basket);
        var order = new WrapPanel { Children = { _remove, _up, _down } };
        Grid.SetRow(order, 2); right.Children.Add(order);
        var resources=StudioDialog.Section(T("NewAnimationClipImages"),left);resources.Name="StudioNewClipSources";lists.Children.Add(resources);
        StudioDialog.Divider(lists,1,0,"StudioNewClipBasketDivider");
        var selected=StudioDialog.Section(T("AnimationPreviewTimeline"),right);selected.Name="StudioNewClipBasket";Grid.SetColumn(selected,2);lists.Children.Add(selected);
        Grid.SetRow(lists,1);root.Children.Add(lists);
        var divider=StudioDialog.Divider(root,1,1,"StudioNewClipDivider");
        var side=new Grid{RowDefinitions=new("Auto,Auto,*"),RowSpacing=6};
        side.Children.Add(new ScrollViewer{MaxHeight=280,Content=StudioDialog.Section(T("NewAnimationClipMode"),fields),
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        Grid.SetRow(_preview,1);side.Children.Add(_preview);
        var scroll=new ScrollViewer{Name="StudioNewClipReportScroll",Content=_report,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        var report=StudioDialog.Section(T("NewAnimationClipReview"),scroll);Grid.SetRow(report,2);side.Children.Add(report);
        Grid.SetRow(side,1);Grid.SetColumn(side,2);root.Children.Add(side);
        var focus=StudioPaneFocus.Create(this,root,divider,side,"StudioNewClipFocus",()=>!_busy);
        _reviewButton.Content = T("NewAnimationClipReview"); _apply.Content = T("NewAnimationClipApply");_apply.Classes.Add("primary");
        var cancel = new Button { Name = "NewClipCancel", Content = T("Cancel"), IsCancel = true };
        var footer = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = {focus,cancel,_reviewButton,_apply} };
        foreach (var button in footer.Children.OfType<Button>()) button.Margin = new Thickness(4,0,0,0);
        Grid.SetRow(footer, 2);Grid.SetColumnSpan(footer,3);root.Children.Add(footer); Content = root;
        ToolTip.SetTip(_search,T("ResourceSearch")+" · Ctrl+F");
        KeyDown+=(_,e)=>{if(!e.Handled&&e.Key==Avalonia.Input.Key.F&&e.KeyModifiers==Avalonia.Input.KeyModifiers.Control)
            {_search.Focus();_search.SelectAll();e.Handled=true;}};
        _search.KeyDown+=(_,e)=>{if(e.Key==Avalonia.Input.Key.Escape&&!string.IsNullOrEmpty(_search.Text)){_search.Text="";e.Handled=true;}};
        _preview.Click+=async(_,_)=>{
            if(_directory is null||_busy||_review is not {} reviewed||Request() is not {} current||!reviewed.Request.Same(current))return;
            var regions=reviewed.Frames.Select(frame=>frame.Region).ToArray();
            var clip=new SceneSpriteAnimation(reviewed.Frames.Select(frame=>frame.Path).ToArray(),current.Fps,current.Loop,
                Regions:regions.Any(region=>region.HasValue)?regions:null);
            await new AnimationPreviewWindow(_directory,clip).ShowDialog(this);
        };
        _search.TextChanged += (_, _) => Filter();
        foreach (var input in new[] { _name, _fps, _columns, _rows }) input.TextChanged += (_, _) => Invalidate();
        _loop.IsCheckedChanged += (_, _) => Invalidate();
        _mode.SelectionChanged += (_, _) => Invalidate();
        _add.Click += (_, _) =>
        {
            var selected = _available.SelectedItems!.OfType<ProjectResourceEntry>().Select(e => e.RelativePath).ToHashSet(StringComparer.Ordinal);
            var adding = _available.Items.OfType<ProjectResourceEntry>().Where(e => selected.Contains(e.RelativePath) &&
                !_chosen.Any(c => c.RelativePath == e.RelativePath)).ToArray();
            if (_chosen.Count + adding.Length > NewAnimationClipPlan.ImageLimit ||
                (_mode.SelectedIndex == 1 && _chosen.Count + adding.Length > 1))
            { _review = null; _apply.IsEnabled = _preview.IsEnabled = false; _report.Text = T("NewAnimationClipInvalid"); return; }
            _chosen.AddRange(adding); RefreshBasket(_chosen.Count - 1);
        };
        _remove.Click += (_, _) => { int i = _basket.SelectedIndex; if (i >= 0) { _chosen.RemoveAt(i); RefreshBasket(Math.Min(i, _chosen.Count - 1)); } };
        _up.Click += (_, _) => Move(-1); _down.Click += (_, _) => Move(1);
        _basket.SelectionChanged += (_, _) => UpdateOrderButtons();
        _reviewButton.Click += async (_, _) => await ReviewAsync();
        _apply.Click += (_, _) =>
        {
            if (!_busy && _review is { } reviewed && Request() is { } current && reviewed.Request.Same(current)) Close(reviewed);
        };
        cancel.Click += (_, _) => Close();
        Closed += (_, _) => { _closed = true; _stop.Cancel(); };
        Filter(); RefreshBasket(-1);
    }

    /// <summary>Filtering never changes the already ordered basket.</summary>
    private void Filter() => _available.ItemsSource = ProjectResourceCatalog.Filter(_all, ProjectResourceKind.Sprite, _search.Text);
    private void RefreshBasket(int index)
    {
        _basket.ItemsSource = _chosen.Select((entry, i) => (i + 1) + ". " + entry.RelativePath).ToArray();
        _basket.SelectedIndex = index;
        _count.Text = EditorLocalization.Format("NewAnimationClipCount", _chosen.Count, _capacity);
        Invalidate(); UpdateOrderButtons();
    }
    private void UpdateOrderButtons()
    {
        int i = _basket.SelectedIndex;
        _remove.IsEnabled = !_busy && i >= 0; _up.IsEnabled = !_busy && i > 0;
        _down.IsEnabled = !_busy && i >= 0 && i < _chosen.Count - 1;
    }
    private void Move(int delta)
    {
        int i = _basket.SelectedIndex, next = i + delta;
        if (_busy || i < 0 || next < 0 || next >= _chosen.Count) return;
        (_chosen[i], _chosen[next]) = (_chosen[next], _chosen[i]); RefreshBasket(next);
    }

    /// <summary>Read current raw settings for both review and confirmation.</summary>
    private NewAnimationClipRequest? Request()
    {
        if (!int.TryParse(_fps.Text, out int fps) || _mode.SelectedIndex is < 0 or > 1) return null;
        bool atlas = _mode.SelectedIndex == 1; int columns = 0, rows = 0;
        if (atlas && (!int.TryParse(_columns.Text, out columns) || !int.TryParse(_rows.Text, out rows))) return null;
        var request = new NewAnimationClipRequest((_name.Text ?? "").Trim(), fps, _loop.IsChecked == true,
            atlas, columns, rows, _chosen.ToArray());
        return NewAnimationClipPlan.Valid(request, _capacity, _existing) ? request : null;
    }
    private void Invalidate()
    {
        var current = Request();
        _atlasSetup.IsVisible = _mode.SelectedIndex == 1;
        _columns.IsEnabled = _rows.IsEnabled = !_busy && _mode.SelectedIndex == 1;
        _reviewButton.IsEnabled = !_busy && current is not null;
        if (_review is { } reviewed && current is not null && reviewed.Request.Same(current))
        { _apply.IsEnabled = !_busy; _preview.IsEnabled = !_busy && _directory is not null; return; }
        _review = null; _apply.IsEnabled = _preview.IsEnabled = false;
        if (!_busy) _report.Text = T(current is null ? "NewAnimationClipInvalid" : "NewAnimationClipReviewFirst");
    }

    /// <summary>Review exact decoded frame sequence without allocating a scene component or image file.</summary>
    private async Task ReviewAsync()
    {
        if (_busy || Request() is not { } request) return;
        _busy = true; _review = null; Invalidate(); UpdateOrderButtons();
        _add.IsEnabled = _search.IsEnabled = _available.IsEnabled = _basket.IsEnabled =
            _name.IsEnabled = _fps.IsEnabled = _mode.IsEnabled = _loop.IsEnabled = false;
        _report.Text = T("ResourceLoading");
        try
        {
            var reviewed = await _inspect(request, _stop.Token);
            if (_closed || Request() is not { } current || !reviewed.Request.Same(current)) return;
            _review = reviewed;
            _report.Text = EditorLocalization.Format("NewAnimationClipSummary", request.Name, reviewed.Frames.Length, request.Fps) + "\n\n" +
                string.Join("\n", reviewed.Frames.Select((frame, i) => $"{i + 1}. {frame.Path}" +
                    (frame.Region is { } region ? $" [{region.X},{region.Y} {region.Width}×{region.Height}]" : ""))) +
                "\n\n" + T("GroupAnimationFrameSources") + "\n" +
                string.Join("\n", reviewed.Assets.Select(asset => asset.Entry.RelativePath + $" · {asset.Size.Width}×{asset.Size.Height}"));
        }
        catch (Exception error) { if (!_closed) _report.Text = error.Message; }
        finally
        {
            _busy = false;
            if (!_closed)
            {
                _add.IsEnabled = _search.IsEnabled = _available.IsEnabled = _basket.IsEnabled =
                    _name.IsEnabled = _fps.IsEnabled = _mode.IsEnabled = _loop.IsEnabled = true;
                _columns.IsEnabled = _rows.IsEnabled = _mode.SelectedIndex == 1;
                _reviewButton.IsEnabled = Request() is not null;
                _apply.IsEnabled = _review is { } currentReview && Request() is { } current && currentReview.Request.Same(current);
                _preview.IsEnabled = _apply.IsEnabled && _directory is not null;
                UpdateOrderButtons();
            }
        }
    }
}
