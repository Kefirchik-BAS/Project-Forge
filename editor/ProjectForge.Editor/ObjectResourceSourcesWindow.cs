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
    private sealed record RoleChoice(string? Role,string Label){public override string ToString()=>Label;}
    private readonly ComboBox _roleFilter=new(){Name="ObjectSourceRoleFilter",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly ListBox _rows = new() { Name = "ObjectSourceRows" };
    private readonly TextBox _search = new() { Name = "ObjectSourceSearch", MaxLength = 256 };
    private readonly TextBlock _count = new() { Name = "ObjectSourceCount", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _state = new() { Name = "ObjectSourceState", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
    private readonly Button _locate = new() { Name = "ObjectSourceLocate", IsEnabled = false };
    private string? _reviewedQuery;
    private RoleChoice? _reviewedRole;
    private readonly TextBlock _title=new(){Name="StudioObjectSourceSelected",FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
    private readonly SelectableTextBlock _path=new(){Name="StudioObjectSourcePath",TextWrapping=TextWrapping.Wrap};
    private static string T(string key) => EditorLocalization.Get(key);

    internal ObjectResourceSourcesWindow(ForgeSceneEntity entity, ObjectResourceSource[] sources, Func<ObjectResourceSource, bool> available)
    {
        _sources = sources; _available = available;
        Title = T("ObjectSourcesTitle"); Width = 840; Height = 550; MinWidth = 620; MinHeight = 390;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _search.PlaceholderText = T("ObjectSourceSearch");
        Avalonia.Automation.AutomationProperties.SetName(_search, T("ObjectSourceSearch"));
        _roleFilter.ItemsSource=new[]{new RoleChoice(null,T("ObjectSourceAllRoles"))}.Concat(sources.Select(x=>x.Role).Distinct(StringComparer.Ordinal)
            .Select(role=>new RoleChoice(role,T(role)))).ToArray();_roleFilter.SelectedIndex=0;
        var header=new StackPanel { Spacing = 6, Children = {
            new TextBlock { Text = entity.Name + " · " + entity.Id.ToString("D"), FontWeight=FontWeight.SemiBold,TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = T("ObjectSourcesHelp"), TextWrapping = TextWrapping.Wrap } } };
        _rows.ItemTemplate = new FuncDataTemplate<ObjectResourceSource>((source, _) =>
        {
            if (source is null) return new TextBlock();
            var name = new TextBlock { Text = T(source.Role) + " · " + source.Name, TextTrimming = TextTrimming.CharacterEllipsis,FontWeight=FontWeight.SemiBold };
            var path = new TextBlock { Text = source.Path, FontSize = 11, TextWrapping = TextWrapping.Wrap, Opacity = 0.85 };
            ToolTip.SetTip(name, name.Text);
            return new StackPanel { Spacing = 2, Children = { name, path } };
        });
        _locate.Content = T("ObjectSourceLocate");
        var cancel = new Button { Name = "ObjectSourceCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        _locate.Classes.Add("primary");
        var details=new StackPanel{Spacing=8,Children={StudioAssetCatalog.Surface(_path),StudioAssetCatalog.Surface(_state)}};
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Spacing = 8, Children = { cancel, _locate } };
        var filters=new StackPanel{Spacing=5,Children={_search,_roleFilter}};
        Content=StudioAssetCatalog.Build(this,Title,header,_search,filters,_rows,_count,_title,details,footer,"StudioObjectSources");
        _search.TextChanged += (_, _) => Refresh();
        _roleFilter.SelectionChanged+=(_,_)=>Refresh();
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
            if(args.Handled)return;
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
        var role=_roleFilter.SelectedItem as RoleChoice;
        var matches = _sources.Where(source=>role?.Role is null||source.Role==role.Role).Where(source => terms.All(term =>
            source.Name.Contains(term, StringComparison.OrdinalIgnoreCase) || source.Path.Contains(term, StringComparison.OrdinalIgnoreCase) ||
            T(source.Role).Contains(term, StringComparison.OrdinalIgnoreCase))).ToArray();
        var visible = matches.Take(MaximumRows).ToArray();
        _reviewedQuery = query;_reviewedRole=role;
        _rows.ItemsSource = visible;
        _rows.SelectedItem = visible.Contains(previous) ? previous : visible.FirstOrDefault();
        _count.Text = EditorLocalization.Format("ObjectSourceCount", visible.Length, matches.Length);
        RefreshSelection();
    }

    /// <summary>Check only the selected source's availability and explain a missing or unsupported reference.</summary>
    private void RefreshSelection()
    {
        var selected=_rows.SelectedItem as ObjectResourceSource;
        _locate.IsEnabled=selected is not null&&_available(selected);
        _title.Text=selected is null?T("StudioNavigationChoose"):T(selected.Role)+" · "+selected.Name;
        _path.Text=selected?.Path??"";
        _state.Text=selected is null?"":T(_locate.IsEnabled?"StudioSourceAvailable":"ResourceUnavailable");
        _state.Foreground=_locate.IsEnabled?Brushes.LightGray:Brushes.Gold;
    }

    /// <summary>Revalidate raw search text and exact selected source before explicit confirmation.</summary>
    private void Accept()
    {
        if (_reviewedQuery != (_search.Text ?? "")||_reviewedRole!=(_roleFilter.SelectedItem as RoleChoice)) { Refresh(); return; }
        if (_rows.SelectedItem is ObjectResourceSource source && _available(source)) Close(source);
        else RefreshSelection();
    }
}
