using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A direct authored transition, not a prediction of runtime reachability.</summary>
internal sealed record SceneConnection(Guid SourceId, string SourceName, string SourceFile,
    Guid? TargetId, string TargetName, Guid ReferenceId, string ReferenceName, bool Graph, bool Disabled, bool Invalid, string? GraphDigest = null);

/// <summary>Bounded read-only view of portals and graph scene transitions.</summary>
internal sealed record SceneMapNode(Guid Id, string Name, string File, bool Startup);
internal sealed record SceneConnectionsReport(SceneConnection[] Links, string[] UnreadableGraphs, bool Truncated, SceneMapNode[] Scenes);
internal sealed record SceneMapNavigation(SceneMapNode Node, Guid? ReferenceId = null, bool Graph = false, string? GraphDigest = null, string? CreateName = null, bool SetStartup = false);

public sealed partial class ProjectService
{
    /// <summary>Finds authored scene references, including the unsaved active scene and disabled portals.</summary>
    internal async Task<SceneConnectionsReport> ReadSceneConnectionsAsync(ForgeProjectManifest project, ForgeSceneManifest? active = null)
    {
        var catalog = await LoadSceneCatalogAsync(project, active).ConfigureAwait(false);
        return await ReadSceneConnectionsFromCatalogAsync(project, catalog).ConfigureAwait(false);
    }

    /// <summary>Reuse the same immutable live scene catalog for the map and project dependency report.</summary>
    private static async Task<SceneConnectionsReport> ReadSceneConnectionsFromCatalogAsync(ForgeProjectManifest project, ForgeSceneManifest[] catalog)
    {
        const int linkLimit = 1024;
        const long graphLimit = 16L * 1024 * 1024;
        var names = catalog.ToDictionary(scene => scene.SceneId, scene => scene.Name + " (" + Path.GetFileName(scene.SceneFilePath) + ")");
        var links = new List<SceneConnection>();
        var errors = new List<string>();
        long graphBytes = 0;
        bool truncated = false;
        void Add(ForgeSceneManifest source, Guid? target, Guid reference, string label, bool graph, bool disabled, string? graphDigest = null)
        {
            if (links.Count == linkLimit) { truncated = true; return; }
            var invalid = target is not Guid id || id == source.SceneId || !names.ContainsKey(id);
            links.Add(new(source.SceneId, names[source.SceneId], Path.GetFileName(source.SceneFilePath), target,
                target is Guid value && names.TryGetValue(value, out var name) ? name : target?.ToString("D") ?? "—",
                reference, label, graph, disabled, invalid, graphDigest));
        }
        foreach (var scene in catalog)
        {
            foreach (var entity in scene.Entities)
                if (SceneBox2D.Read(entity) is { IsTrigger: true, TriggerAction: 7 } portal)
                    Add(scene, portal.TargetScene, entity.Id, entity.Name, false, !entity.Enabled);
            if (graphBytes >= graphLimit) { truncated = true; continue; }
            try
            {
                var graph = await ReadSceneGraphSourceAsync(project, scene).ConfigureAwait(false);
                if (graph is null) continue;
                graphBytes += graph.Bytes.Length;
                if (graphBytes > graphLimit) { truncated = true; continue; }
                foreach (var node in graph.Document.Nodes.Where(node => node.NodeTypeId == GraphNodeTypes.ChangeScene))
                {
                    Guid? target = node.Properties.TryGetValue("scene_id", out var property) &&
                        property.ValueKind == System.Text.Json.JsonValueKind.String && property.TryGetGuid(out var id) ? id : null;
                    Add(scene, target, node.Id, node.Id.ToString("D"), true, false, graph.Digest);
                }
            }
            catch (Exception error) when (IsInspectionInputError(error)) { errors.Add(names[scene.SceneId]); }
        }
        return new(links.ToArray(), errors.ToArray(), truncated, catalog.Select(scene =>
            new SceneMapNode(scene.SceneId, scene.Name, Path.GetFileName(scene.SceneFilePath), scene.SceneId == project.DefaultScene)).ToArray());
    }
}

/// <summary>All scene identities, direct links and explicit level creation/startup actions in one map.</summary>
internal sealed class SceneConnectionsWindow : Window
{
    private sealed record DisplayRow(SceneConnection Link, string Label)
    {
        public override string ToString() => Label;
    }

    private readonly SceneConnectionsReport _report;
    private readonly Guid _active;
    private readonly Dictionary<Guid, SceneMapNode> _nodes;
    private readonly TextBox _sceneSearch = new() { Name = "SceneMapSearch", PlaceholderText = T("SceneMapSearch") };
    private readonly ListBox _scenes = new() { Name = "SceneMapScenes" };
    private readonly StackPanel _incoming = new() { Name = "SceneMapIncoming", Spacing = 5 };
    private readonly StackPanel _outgoing = new() { Name = "SceneMapOutgoing", Spacing = 5 };
    private readonly TextBlock _center = new() { Name = "SceneMapCenter", TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center };
    private readonly TextBlock _linkDetails = new() { Name = "SceneMapLinkDetails", TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly TextBlock _partial = new() { TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
    private readonly ComboBox _filter = new() { Name = "ConnectionFilter", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _search = new() { Name = "ConnectionSearch", PlaceholderText = T("SceneConnectionsSearch") };
    private readonly ListBox _links = new() { Name = "ConnectionList" };
    private readonly Button _openScene = new() { Name = "SceneMapOpenScene", Content = T("SceneMapOpenScene"), IsEnabled = false };
    private readonly Button _openSource = new() { Name = "ConnectionOpenSource", Content = T("SceneConnectionsOpen"), IsEnabled = false };
    private readonly TextBox _newLevel = new() { Name = "SceneMapNewLevelName", PlaceholderText = T("NewSceneName"), MaxLength = 256 };
    private readonly Button _createLevel = new() { Name = "SceneMapCreateLevel", Content = T("SceneMapCreateLevel"), IsEnabled = false };
    private readonly Button _setStartup = new() { Name = "SceneMapSetStartup", Content = T("SceneMapSetStartup"), IsEnabled = false };
    private readonly bool _allowManagement;
    private bool Incomplete => _report.Truncated || _report.UnreadableGraphs.Length > 0;
    private static string T(string key) => EditorLocalization.Get(key);
    private sealed record LevelRow(SceneMapNode Node, string Label, string Summary)
    {
        public override string ToString() => Label + " · " + Summary;
    }

    internal SceneConnectionsWindow(SceneConnectionsReport report, Guid active, bool allowManagement = false, Guid? preferred = null)
    {
        _report = report; _active = active; _allowManagement = allowManagement; _nodes = report.Scenes.ToDictionary(node => node.Id);
        Title = T("SceneConnections"); Width = 1040; Height = 680; MinWidth = 680; MinHeight = 475;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(12), RowDefinitions = new("Auto,*,Auto"), RowSpacing = 8 };
        var intro = new StackPanel { Spacing = 5 };
        intro.Children.Add(new TextBlock { Text = T("SceneMapHelp"), TextWrapping = TextWrapping.Wrap });
        if (Incomplete)
        {
            _partial.Text = EditorLocalization.Format("SceneConnectionsPartial", report.UnreadableGraphs.Length);
            if (report.UnreadableGraphs.Length > 0)
                ToolTip.SetTip(_partial, string.Join("\n", report.UnreadableGraphs));
            intro.Children.Add(_partial);
        }
        root.Children.Add(StudioAssetCatalog.Surface(intro));
        var main = new Grid { ColumnDefinitions = new("262,6,*"), ColumnSpacing = 5 };
        main.ColumnDefinitions[0].MinWidth = 180; main.ColumnDefinitions[2].MinWidth = 420;
        var levels = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 5, Children = { _sceneSearch } };
        _scenes.ItemTemplate = new FuncDataTemplate<LevelRow>((row, _) =>
        {
            var panel = new StackPanel { Spacing = 2, Margin = new Thickness(2) };
            if (row is null) return panel;
            panel.Children.Add(new TextBlock { Text = row.Label, TextWrapping = TextWrapping.Wrap });
            panel.Children.Add(new TextBlock { Text = row.Summary, TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = .8 });
            ToolTip.SetTip(panel, row.Node.Id.ToString("D"));
            return panel;
        });
        Grid.SetRow(_scenes,1); levels.Children.Add(_scenes);
        if (_allowManagement)
        {
            var management = new StackPanel { Spacing = 5, Children = {
                _setStartup,
                new TextBlock { Text = T("SceneMapCreateEmptyHelp"), TextWrapping = TextWrapping.Wrap, FontSize = 11 },
                _newLevel, _createLevel
            }};
            _setStartup.HorizontalAlignment = HorizontalAlignment.Stretch;
            _createLevel.HorizontalAlignment = HorizontalAlignment.Stretch;
            ToolTip.SetTip(_setStartup,T("SceneSetStartHelp"));
            Avalonia.Automation.AutomationProperties.SetName(_newLevel,T("NewSceneName"));
            Grid.SetRow(management,2); levels.Children.Add(management);
        }
        main.Children.Add(StudioDialog.Section(T("SceneMapAllLevels"), levels));
        StudioDialog.Divider(main,1,0,"SceneMapDivider");

        var detail = new Grid { RowDefinitions = new("2*,Auto,3*,Auto"), RowSpacing = 6 };
        var neighborhood = new Grid { ColumnDefinitions = new("*,1.05*,*"), ColumnSpacing = 7 };
        AddNeighborhoodColumn(_incoming, T("SceneMapIncoming"), 0);
        AddNeighborhoodColumn(_outgoing, T("SceneMapOutgoing"), 2);
        var center = new Border { Background = Brush.Parse("#3D3124"), BorderBrush = Brush.Parse("#FFC678"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(6),
            VerticalAlignment = VerticalAlignment.Center, Child = _center };
        Grid.SetColumn(center,1); neighborhood.Children.Add(center);
        void AddNeighborhoodColumn(StackPanel cards, string heading, int col)
        {
            var column = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 5 };
            column.Children.Add(new TextBlock { Text = heading, FontWeight = FontWeight.SemiBold, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap });
            var scroll = new ScrollViewer { Content = cards, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled };
            Grid.SetRow(scroll,1); column.Children.Add(scroll); Grid.SetColumn(column,col); neighborhood.Children.Add(column);
        }
        detail.Children.Add(StudioDialog.Section(T("SceneMapNeighborhood"), neighborhood));
        _filter.ItemsSource = new[] { "SceneConnectionsAll", "SceneMapFilterOutgoing", "SceneMapFilterIncoming" }.Select(T).ToArray();
        _filter.SelectedIndex = 0;
        var filters = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 5 };
        filters.Children.Add(_filter); Grid.SetColumn(_search,1); filters.Children.Add(_search);
        Grid.SetRow(filters,1); detail.Children.Add(filters);
        _links.ItemTemplate = new FuncDataTemplate<DisplayRow>((row, _) =>
            new TextBlock { Text = row?.Label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3) });
        Grid.SetRow(_links,2); detail.Children.Add(_links);
        var detailSurface = StudioAssetCatalog.Surface(_linkDetails); Grid.SetRow(detailSurface,3); detail.Children.Add(detailSurface);
        Grid.SetColumn(detail,2); main.Children.Add(detail);
        Grid.SetRow(main,1); root.Children.Add(main);

        var close = new Button { Content = T("Cancel"), IsCancel = true };
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { close, _openScene, _openSource } };
        Grid.SetRow(controls,2); root.Children.Add(controls); Content = root;
        close.Click += (_, _) => Close(null);
        _sceneSearch.TextChanged += (_, _) => RefreshScenes();
        _scenes.SelectionChanged += (_, _) => RefreshSelected();
        _links.SelectionChanged += (_, _) => RefreshLinkDetail();
        KeyDown += (_, e) => { if (!e.Handled && e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control) { _sceneSearch.Focus(); _sceneSearch.SelectAll(); e.Handled = true; } };
        _filter.SelectionChanged += (_, _) => RefreshLinks();
        _search.TextChanged += (_, _) => RefreshLinks();
        _openScene.Click += (_, _) =>
        {
            if (_scenes.SelectedItem is LevelRow row) Close(new SceneMapNavigation(row.Node));
        };
        _openSource.Click += (_, _) =>
        {
            if (_links.SelectedItem is DisplayRow row && _nodes.TryGetValue(row.Link.SourceId,out var owner))
                Close(new SceneMapNavigation(owner,row.Link.ReferenceId,row.Link.Graph,row.Link.GraphDigest));
        };
        _newLevel.TextChanged += (_, _) => RefreshManagement();
        _createLevel.Click += (_, _) =>
        {
            if (_allowManagement && _report.Scenes.Length < 256 && _nodes.TryGetValue(_active,out var owner) &&
                _newLevel.Text?.Trim() is { Length: > 0 } name &&
                !_report.Scenes.Any(node => node.File.Equals(name+".forgeScene",StringComparison.OrdinalIgnoreCase)))
                Close(new SceneMapNavigation(owner,CreateName:name));
        };
        _setStartup.Click += (_, _) =>
        {
            if (_allowManagement && _scenes.SelectedItem is LevelRow row && !row.Node.Startup && MatchesScene(row))
                Close(new SceneMapNavigation(row.Node,SetStartup:true));
        };
        RefreshScenes(preferred ?? active);
    }

    /// <summary>Filter by exact stable level identity or searchable display label.</summary>
    private bool MatchesScene(LevelRow row)
    {
        var query = _sceneSearch.Text?.Trim() ?? "";
        return row.Label.Contains(query,StringComparison.OrdinalIgnoreCase) || row.Node.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Enable only the explicit valid operation on the current reviewed selection.</summary>
    private void RefreshManagement()
    {
        var name=_newLevel.Text?.Trim()??"";
        _createLevel.IsEnabled = _allowManagement && _report.Scenes.Length < 256 && name.Length>0 &&
            !_report.Scenes.Any(node=>node.File.Equals(name+".forgeScene",StringComparison.OrdinalIgnoreCase));
        _setStartup.IsEnabled = _allowManagement && _scenes.SelectedItem is LevelRow row && !row.Node.Startup && MatchesScene(row);
    }

    /// <summary>Keep full UUID and file visible in the level browser; all levels exist even without edges.</summary>
    private string Label(SceneMapNode node) => (node.Startup ? "★ " : "") + (node.Id == _active ? "● " : "") +
        node.Name + " (" + node.File + ")";

    private string NodeSummary(SceneMapNode node)
    {
        int incoming = _report.Links.Count(link => link.TargetId == node.Id);
        int outgoing = _report.Links.Count(link => link.SourceId == node.Id);
        var parts = new List<string>();
        if (node.Startup) parts.Add(T("SceneMapStartup"));
        if (node.Id == _active) parts.Add(T("SceneMapActive"));
        if (incoming + outgoing == 0) parts.Add(T(Incomplete ? "SceneMapNoKnownLinks" : "SceneMapNoLinks"));
        else parts.Add(EditorLocalization.Format("SceneMapCounts",incoming,outgoing));
        return string.Join(" · ",parts);
    }

    /// <summary>Search exact scene labels, filenames or UUID without affecting the active authoring project.</summary>
    private void RefreshScenes(Guid? preferred = null)
    {
        var selected = preferred ?? (_scenes.SelectedItem as LevelRow)?.Node.Id;
        var rows = _report.Scenes.Select(node => new LevelRow(node, Label(node), NodeSummary(node)))
            .Where(MatchesScene).ToArray();
        _scenes.ItemsSource = rows;
        _scenes.SelectedItem = rows.FirstOrDefault(row => row.Node.Id == selected) ?? rows.FirstOrDefault();
        RefreshSelected();
    }

    /// <summary>Clicking a neighboring card selects its exact level in this local map; no scene switch occurs yet.</summary>
    private void FocusNode(Guid id)
    {
        _sceneSearch.Text = "";
        RefreshScenes(id);
    }

    /// <summary>Group each real set of authored links by its other endpoint; expose every invalid/disabled count.</summary>
    private void AddCards(StackPanel panel, IEnumerable<SceneConnection> links, bool incoming)
    {
        panel.Children.Clear();
        foreach (var group in links.GroupBy(link => incoming ? link.SourceId : link.TargetId))
        {
            int invalid = group.Count(link => link.Invalid), disabled = group.Count(link => link.Disabled), valid = group.Count(link => !link.Invalid && !link.Disabled);
            var first = group.First();
            var text = group.Key is Guid id && _nodes.TryGetValue(id,out var node) ? Label(node) :
                (incoming ? first.SourceName : first.TargetName);
            var parts = new List<string>();
            if (valid > 0) parts.Add(EditorLocalization.Format("SceneMapEnabledLinks",valid));
            if (disabled > 0) parts.Add(EditorLocalization.Format("SceneMapDisabledLinks",disabled));
            if (invalid > 0) parts.Add(EditorLocalization.Format("SceneMapInvalidLinks",invalid));
            var card = new Button { HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch, IsEnabled = group.Key is Guid known && _nodes.ContainsKey(known),
                Content = new TextBlock { Text = text + "\n" + string.Join(" · ",parts), TextWrapping = TextWrapping.Wrap,
                    Foreground = invalid > 0 ? Brushes.Gold : Brushes.White } };
            ToolTip.SetTip(card,group.Key?.ToString("D") ?? T("SceneMapMissingTarget"));
            if (group.Key is Guid target) card.Click += (_,_) => FocusNode(target);
            var row = new Grid { ColumnDefinitions = incoming ? new("*,Auto") : new("Auto,*"), ColumnSpacing = 3 };
            var arrow = new TextBlock { Text = "→", FontSize = 18, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(card,incoming ? 0 : 1); Grid.SetColumn(arrow,incoming ? 1 : 0);
            row.Children.Add(card); row.Children.Add(arrow); panel.Children.Add(row);
        }
        if (panel.Children.Count == 0)
            panel.Children.Add(new TextBlock { Text = T(Incomplete ? "SceneMapNoKnownLinks" : "SceneMapNoLinks"), TextWrapping = TextWrapping.Wrap,
                Opacity = .7, HorizontalAlignment = HorizontalAlignment.Center });
    }

    /// <summary>Selected level is the central card, with independent incoming/outgoing neighborhoods.</summary>
    private void RefreshSelected()
    {
        var node = (_scenes.SelectedItem as LevelRow)?.Node;
        _openScene.IsEnabled = node is not null;
        RefreshManagement();
        _center.Text = node is null ? T("SceneMapChoose") : Label(node) + "\n" + node.Id.ToString("D") + "\n" + NodeSummary(node);
        AddCards(_incoming,node is null ? [] : _report.Links.Where(link => link.TargetId == node.Id),true);
        AddCards(_outgoing,node is null ? [] : _report.Links.Where(link => link.SourceId == node.Id),false);
        RefreshLinks();
    }

    /// <summary>Show the exact selected transition rather than relying on a display label or name match.</summary>
    private void RefreshLinkDetail()
    {
        var link = (_links.SelectedItem as DisplayRow)?.Link;
        _openSource.IsEnabled = link is not null;
        _linkDetails.Text = link is null ? T("SceneMapChoose") :
            link.SourceId.ToString("D") + " → " + (link.TargetId?.ToString("D") ?? "—") + "\n" +
            T(link.Graph ? "GraphEditor" : "ZonePortal") + ": " + link.ReferenceId.ToString("D");
    }

    /// <summary>Keep the original complete link table and exact source action; the focus filters only when requested.</summary>
    private void RefreshLinks()
    {
        var previous = (_links.SelectedItem as DisplayRow)?.Link;
        var query = _search.Text?.Trim() ?? "";
        Guid? focused = (_scenes.SelectedItem as LevelRow)?.Node.Id;
        var rows = _report.Links.Where(link => _filter.SelectedIndex switch
            { 1 => focused.HasValue && link.SourceId == focused, 2 => focused.HasValue && link.TargetId == focused, _ => true })
            .Select(link => new DisplayRow(link, (link.Invalid ? "⚠ " : "") + link.SourceName + " → " + link.TargetName + "\n" +
                T(link.Graph ? "GraphEditor" : "ZonePortal") + ": " + link.ReferenceName +
                (link.Disabled ? " · " + T("SceneEventsDisabled") : "")))
            .Where(row => row.Label.Contains(query,StringComparison.OrdinalIgnoreCase) ||
                row.Link.ReferenceId.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase) ||
                row.Link.SourceId.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase) ||
                (row.Link.TargetId?.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase) ?? false)).ToArray();
        _links.ItemsSource = rows;
        _links.SelectedItem = rows.FirstOrDefault(row => row.Link == previous) ?? rows.FirstOrDefault();
        RefreshLinkDetail();
    }
}

public partial class MainWindow
{
    private bool _sceneMapBusy;

    /// <summary>Do not author levels during ongoing scene edits, preview or binding activity.</summary>
    private bool CanManageSceneMap() => !_saving && !_switching && !_confirming && !_dragEntityId.HasValue &&
        _marquee is null && _brushStroke is null && _runtimeService is null && !_boundPreviewBusy && !_bindingBusy;

    /// <summary>Inspect all direct scene links and navigate to the selected source without losing unsaved work.</summary>
    private async void OnSceneConnectionsClick(object? sender, RoutedEventArgs args) => await ShowSceneConnectionsAsync();

    /// <summary>Share the ordinary live map with the fresh-template contextual guide.</summary>
    private async Task ShowSceneConnectionsAsync()
    {
        if (_sceneMapBusy || _currentProject is not { } project || _currentScene is not { } scene || _saving || _switching || _confirming || _dragEntityId.HasValue) return;
        _sceneMapBusy = true;
        try
        {
            Guid? preferred = null;
            SceneMapNavigation selected;
            while (true)
            {
                var report = await Task.Run(() => _projectService.ReadSceneConnectionsAsync(project, scene));
                if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene)) return;
                var choice = await new SceneConnectionsWindow(report, scene.SceneId,CanManageSceneMap(),preferred).ShowDialog<SceneMapNavigation?>(this);
                if (choice is null || !ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene,_currentScene)) return;
                selected = choice;
                if (selected.CreateName is string name)
                {
                    if (!CanManageSceneMap()) return;
                    await ProjectService.VerifyProjectRevisionAsync(project);
                    await SwitchSceneAsync(async () =>
                    {
                        await ProjectService.VerifyProjectRevisionAsync(project);
                        return await _projectService.CreateSceneAsync(project,name);
                    });
                    return;
                }
                if (!selected.SetStartup) break;
                if (!CanManageSceneMap() || !await SetStartSceneChoiceAsync(new SceneChoice(selected.Node.File,selected.Node.Name,selected.Node.Id))) return;
                if (_currentProject is not { } updated || !ReferenceEquals(scene,_currentScene)) return;
                project = updated; preferred = selected.Node.Id;
            }
            if (selected.Node.Id != _currentScene?.SceneId &&
                !await SwitchSceneAsync(async () =>
                {
                    var current = await _projectService.LoadSceneAsync(project,selected.Node.File);
                    if (current.SceneId != selected.Node.Id)
                        throw new InvalidDataException(EditorLocalization.Get("SceneMapChanged"));
                    if (selected.Graph && selected.ReferenceId is Guid graphNode &&
                        (selected.GraphDigest is not string digest || !await MatchesRuntimeGraphSourceAsync(project, current, digest, graphNode)))
                        throw new InvalidDataException(EditorLocalization.Get("InspectGraphSourceChanged"));
                    return current;
                })) return;
            if (selected.Graph && selected.ReferenceId is Guid node && selected.GraphDigest is string graphDigest)
                await ShowSceneGraphAsync(node, graphDigest);
            else if (!selected.Graph && selected.ReferenceId is Guid reference &&
                _currentScene?.Entities.Any(entity => entity.Id == reference) == true)
                RefreshHierarchy(selectedEntityId: reference);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("SceneConnectionsFailed"), error); }
        finally { _sceneMapBusy = false; }
    }
}
