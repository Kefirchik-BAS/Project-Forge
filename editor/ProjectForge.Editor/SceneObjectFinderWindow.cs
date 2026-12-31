using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

/// <summary>One reviewed object identity, with optional viewport framing.</summary>
internal sealed record SceneObjectChoice(Guid Id, bool Frame);
internal sealed record SceneObjectFindRow(Guid Id, string Name, string Path, string State);

/// <summary>Search the current draft without changing its hierarchy filter, selection or viewport until confirmation.</summary>
internal sealed class SceneObjectFinderWindow : Window
{
    internal const int MaximumRows = 256;
    private readonly ForgeSceneEntity[] _entities;
    private readonly Dictionary<Guid, ForgeSceneEntity> _byId;
    private readonly HashSet<Guid> _hidden, _locked;
    private readonly TextBox _search = new() { Name = "SceneObjectFindQuery", MaxLength = 256 };
    private readonly ComboBox _stateFilter=new(){Name="SceneObjectFindStateFilter",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly ListBox _results = new() { Name = "SceneObjectFindResults" };
    private readonly TextBlock _count = new() { Name = "SceneObjectFindCount", TextWrapping = TextWrapping.Wrap };
    private readonly Button _select = new() { Name = "SceneObjectFindSelect", IsEnabled = false };
    private readonly Button _frame = new() { Name = "SceneObjectFindFrame", IsEnabled = false };
    private string? _reviewedQuery;
    private int _reviewedState;
    private readonly Func<ForgeSceneEntity,IImage?>? _preview;
    private readonly Image _image=new(){Name="StudioObjectFindPreview",Height=170,Stretch=Stretch.Uniform};
    private readonly TextBlock _title=new(){Name="StudioObjectFindSelected",FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
    private readonly SelectableTextBlock _detail=new(){Name="StudioObjectFindDetails",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _previewHint=new(){TextWrapping=TextWrapping.Wrap,Opacity=.8};

    private static string T(string key) => EditorLocalization.Get(key);

    internal SceneObjectFinderWindow(ForgeSceneManifest scene, IEnumerable<Guid> hidden,
        IEnumerable<Guid> locked, Guid? selected,Func<ForgeSceneEntity,IImage?>? preview=null)
    {
        _entities = scene.Entities;_preview=preview;
        _byId = _entities.ToDictionary(item => item.Id);
        _hidden = hidden.ToHashSet(); _locked = locked.ToHashSet();
        Title = T("SceneObjectFindTitle");
        Width = 860; Height = 575; MinWidth = 620; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _search.PlaceholderText = T("SceneObjectFindQuery");
        Avalonia.Automation.AutomationProperties.SetName(_search, T("SceneObjectFindQuery"));
        _stateFilter.ItemsSource=new[]{T("SceneObjectFindAllStates"),T("SceneObjectFindVisible"),T("SceneObjectFindHidden"),
            T("SceneObjectFindLocked"),T("SceneObjectFindDisabled"),T("SceneObjectFindEditable")};_stateFilter.SelectedIndex=0;
        var intro = new TextBlock { Text = T("SceneObjectFindHelp"), TextWrapping = TextWrapping.Wrap };
        _results.ItemTemplate = new FuncDataTemplate<SceneObjectFindRow>((row, _) =>
        {
            if (row is null) return new TextBlock();
            var name = new TextBlock { Text = row.Name + (row.State.Length == 0 ? "" : " · " + row.State),
                TextTrimming = TextTrimming.CharacterEllipsis,FontWeight=FontWeight.SemiBold };
            ToolTip.SetTip(name, name.Text);
            var path = new TextBlock { Text = row.Path, FontSize = 11, Opacity = 0.85,
                TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTip.SetTip(path, row.Path);
            var uuid = new TextBlock { Text = row.Id.ToString("D"), FontSize = 11, Opacity = 0.85 };
            return new StackPanel { Spacing = 2, Children = { name, path, uuid } };
        });
        _select.Content = T("SceneObjectFindSelect");
        _frame.Content = T("SceneObjectFindFrame");
        var cancel = new Button { Name = "SceneObjectFindCancel", Content = T("Cancel"), IsCancel = true };
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Orientation = Orientation.Horizontal };
        foreach (var button in new[] { cancel, _select, _frame }) { button.Margin = new Thickness(6, 2, 0, 0); buttons.Children.Add(button); }
        _frame.Classes.Add("primary");
        var previewPanel=new StackPanel{Spacing=5,Children={_image,_previewHint}};
        var details=new StackPanel{Spacing=8,Children={StudioAssetCatalog.Surface(previewPanel),StudioAssetCatalog.Surface(_detail)}};
        var filters=new StackPanel{Spacing=5,Children={_search,_stateFilter}};
        Content=StudioAssetCatalog.Build(this,Title,intro,_search,filters,_results,_count,_title,details,buttons,"StudioObjectFind");
        Closed+=(_,_)=>_image.Source=null;
        _search.TextChanged += (_, _) => Refresh();
        _stateFilter.SelectionChanged+=(_,_)=>Refresh();
        _results.SelectionChanged += (_, _) => RefreshButtons();
        _select.Click += (_, _) => Accept(false);
        _frame.Click += (_, _) => Accept(true);
        cancel.Click += (_, _) => Close();
        _search.KeyDown += (_, args) =>
        {
            if (args.Key is not (Key.Up or Key.Down) || _results.ItemCount == 0) return;
            _results.SelectedIndex = Math.Clamp(_results.SelectedIndex + (args.Key == Key.Up ? -1 : 1), 0, _results.ItemCount - 1);
            _results.ScrollIntoView(_results.SelectedIndex);
            args.Handled = true;
        };
        _results.DoubleTapped += (_, args) =>
        {
            if (args.Source is Control control && control.GetSelfAndVisualAncestors().OfType<ListBoxItem>().Any()) Accept(true);
        };
        KeyDown += (_, args) =>
        {
            if(args.Handled)return;
            if (args.Key == Key.Escape) Close();
            else if (args.Key == Key.Enter && (args.Source == _search || args.Source == _results ||
                args.Source is Control control && control.GetSelfAndVisualAncestors().Any(item => item == _search || item == _results))) Accept(true);
            else return;
            args.Handled = true;
        };
        Opened += (_, _) => _search.Focus();
        Refresh(selected);
    }

    /// <summary>List locked, hidden and runtime-disabled states explicitly; selecting never changes them.</summary>
    private SceneObjectFindRow CreateRow(ForgeSceneEntity entity)
    {
        var state = new List<string>(3);
        if (_hidden.Contains(entity.Id)) state.Add(T("SceneObjectFindHidden"));
        if (_locked.Contains(entity.Id)) state.Add(T("SceneObjectFindLocked"));
        if (!entity.Enabled) state.Add(T("SceneObjectFindDisabled"));
        return new(entity.Id, entity.Name, HierarchySearch2D.PathOf(entity, _byId), string.Join(" · ", state));
    }

    /// <summary>Keep full-scene matching, cap materialized rows, and retain an exact selected UUID when possible.</summary>
    private void Refresh(Guid? initial = null)
    {
        var previous = initial ?? (_results.SelectedItem as SceneObjectFindRow)?.Id;
        string query = _search.Text ?? "";
        var matches = HierarchySearch2D.Create(_entities, query);
        int count = 0;
        var rows = new List<SceneObjectFindRow>(Math.Min(MaximumRows, _entities.Length));
        // Front-to-back layer order agrees with the flat hierarchy.
        for (int i = _entities.Length - 1; i >= 0; i--)
            if (matches(_entities[i])&&MatchesState(_entities[i]))
            {
                count++;
                if (rows.Count < MaximumRows) rows.Add(CreateRow(_entities[i]));
            }
        _reviewedQuery = query;_reviewedState=_stateFilter.SelectedIndex;
        _results.ItemsSource = rows;
        int previousIndex = previous.HasValue ? rows.FindIndex(row => row.Id == previous.Value) : -1;
        _results.SelectedIndex = previousIndex >= 0 ? previousIndex : rows.Count > 0 ? 0 : -1;
        _count.Text = EditorLocalization.Format("SceneObjectFindCount", rows.Count, count);
        RefreshButtons();
    }

    /// <summary>Filter only current visibility, edit lock and enabled state. These independent flags remain unchanged.</summary>
    private bool MatchesState(ForgeSceneEntity entity)=>_stateFilter.SelectedIndex switch
    {
        1=>!_hidden.Contains(entity.Id),2=>_hidden.Contains(entity.Id),3=>_locked.Contains(entity.Id),
        4=>!entity.Enabled,5=>!_hidden.Contains(entity.Id)&&!_locked.Contains(entity.Id),_=>true
    };

    /// <summary>Allow confirmation only for a currently displayed exact result.</summary>
    private void RefreshButtons()
    {
        _select.IsEnabled = _frame.IsEnabled = _results.SelectedItem is SceneObjectFindRow;
        _image.Source=null;_image.IsVisible=false;_detail.Text="";
        _title.Text=T("StudioNavigationChoose");_previewHint.Text="";
        if(_results.SelectedItem is not SceneObjectFindRow row||!_byId.TryGetValue(row.Id,out var entity))return;
        _title.Text=row.Name+(row.State.Length==0?"":" · "+row.State);
        _detail.Text=row.Path+"\n"+row.Id.ToString("D");
        try{_image.Source=_preview?.Invoke(entity);}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {_image.Source=null;}
        _image.IsVisible=_image.Source is not null;
        _previewHint.Text=T(_image.IsVisible?"StudioObjectFindAuthoredImage":"StudioObjectFindNoImage");
    }

    /// <summary>Re-read raw query on click; delayed TextChanged cannot authorize an old result.</summary>
    private void Accept(bool frame)
    {
        if (_reviewedQuery != (_search.Text ?? "")||_reviewedState!=_stateFilter.SelectedIndex) { Refresh(); return; }
        if (_results.SelectedItem is SceneObjectFindRow selected) Close(new SceneObjectChoice(selected.Id, frame));
    }
}
