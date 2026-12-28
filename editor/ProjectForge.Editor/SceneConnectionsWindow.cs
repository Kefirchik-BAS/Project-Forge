using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A direct authored transition, not a prediction of runtime reachability.</summary>
internal sealed record SceneConnection(Guid SourceId, string SourceName, string SourceFile,
    Guid? TargetId, string TargetName, Guid ReferenceId, string ReferenceName, bool Graph, bool Disabled, bool Invalid);

/// <summary>Bounded read-only view of portals and graph scene transitions.</summary>
internal sealed record SceneConnectionsReport(SceneConnection[] Links, string[] UnreadableGraphs, bool Truncated);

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
        void Add(ForgeSceneManifest source, Guid? target, Guid reference, string label, bool graph, bool disabled)
        {
            if (links.Count == linkLimit) { truncated = true; return; }
            var invalid = target is not Guid id || id == source.SceneId || !names.ContainsKey(id);
            links.Add(new(source.SceneId, names[source.SceneId], Path.GetFileName(source.SceneFilePath), target,
                target is Guid value && names.TryGetValue(value, out var name) ? name : target?.ToString("D") ?? "—",
                reference, label, graph, disabled, invalid));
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
                    Add(scene, target, node.Id, node.Id.ToString("D"), true, false);
                }
            }
            catch (Exception error) when (IsInspectionInputError(error)) { errors.Add(names[scene.SceneId]); }
        }
        return new(links.ToArray(), errors.ToArray(), truncated);
    }
}

/// <summary>Filter direct connections and jump back to an owning scene without editing the project.</summary>
internal sealed class SceneConnectionsWindow : Window
{
    private sealed record DisplayRow(SceneConnection Link, string Label)
    {
        public override string ToString() => Label;
    }

    internal SceneConnectionsWindow(SceneConnectionsReport report, Guid active)
    {
        Title = EditorLocalization.Get("SceneConnections"); Width = 820; Height = 560; MinWidth = 480; MinHeight = 360;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var root = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 10 };
        var intro = new StackPanel { Spacing = 8 };
        intro.Children.Add(new TextBlock { Text = EditorLocalization.Get("SceneConnectionsHelp"), TextWrapping = TextWrapping.Wrap });
        if (report.Truncated || report.UnreadableGraphs.Length > 0)
            intro.Children.Add(new TextBlock { Text = EditorLocalization.Format("SceneConnectionsPartial", report.UnreadableGraphs.Length),
                Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap });
        var filter = new ComboBox { Name = "ConnectionFilter", ItemsSource = new[] { "SceneConnectionsAll", "SceneConnectionsOutgoing", "SceneConnectionsIncoming" }.Select(EditorLocalization.Get).ToArray(),
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var search = new TextBox { Name = "ConnectionSearch", PlaceholderText = EditorLocalization.Get("SceneConnectionsSearch") };
        intro.Children.Add(filter); intro.Children.Add(search);
        root.Children.Add(intro);
        var list = new ListBox { Name = "ConnectionList",
            ItemTemplate = new FuncDataTemplate<DisplayRow>((row, _) => new TextBlock
            { Text = row?.Label, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(4) }) };
        Grid.SetRow(list, 1); root.Children.Add(list);
        var open = new Button { Content = EditorLocalization.Get("SceneConnectionsOpen"), Name = "ConnectionOpenSource", IsEnabled = false };
        var close = new Button { Content = EditorLocalization.Get("Cancel"), IsCancel = true };
        var controls = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Children = { close, open } };
        Grid.SetRow(controls, 2); root.Children.Add(controls);
        void Refresh()
        {
            var query = search.Text?.Trim() ?? "";
            var rows = report.Links.Where(link => filter.SelectedIndex switch
                { 1 => link.SourceId == active, 2 => link.TargetId == active, _ => true })
                .Select(link => new DisplayRow(link, (link.Invalid ? "⚠ " : "") + link.SourceName + " → " + link.TargetName + "\n" +
                    EditorLocalization.Get(link.Graph ? "GraphEditor" : "ZonePortal") + ": " + link.ReferenceName +
                    (link.Disabled ? " · " + EditorLocalization.Get("SceneEventsDisabled") : "")))
                .Where(row => row.Label.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            list.ItemsSource = rows; list.SelectedIndex = rows.Length > 0 ? 0 : -1;
            open.IsEnabled = rows.Length > 0;
        }
        list.SelectionChanged += (_, _) => open.IsEnabled = list.SelectedItem is DisplayRow;
        filter.SelectionChanged += (_, _) => Refresh();
        search.TextChanged += (_, _) => Refresh();
        open.Click += (_, _) => { if (list.SelectedItem is DisplayRow row) Close(row.Link); };
        close.Click += (_, _) => Close(null);
        Content = root; Refresh();
    }
}

public partial class MainWindow
{
    /// <summary>Inspect all direct scene links and navigate to the selected source without losing unsaved work.</summary>
    private async void OnSceneConnectionsClick(object? sender, RoutedEventArgs args) => await ShowSceneConnectionsAsync();

    /// <summary>Share the ordinary live map with the fresh-template contextual guide.</summary>
    private async Task ShowSceneConnectionsAsync()
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _saving || _switching || _confirming || _dragEntityId.HasValue) return;
        try
        {
            var report = await Task.Run(() => _projectService.ReadSceneConnectionsAsync(project, scene));
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene)) return;
            var selected = await new SceneConnectionsWindow(report, scene.SceneId).ShowDialog<SceneConnection?>(this);
            if (selected is null || !ReferenceEquals(project, _currentProject)) return;
            if (selected.SourceId != _currentScene?.SceneId &&
                !await SwitchSceneAsync(() => _projectService.LoadSceneAsync(project, selected.SourceFile))) return;
            if (!selected.Graph && _currentScene?.Entities.Any(entity => entity.Id == selected.ReferenceId) == true)
                RefreshHierarchy(selectedEntityId: selected.ReferenceId);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("SceneConnectionsFailed"), error); }
    }
}
