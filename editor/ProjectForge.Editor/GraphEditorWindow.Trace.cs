using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record TraceRow(Guid Id, string Caption)
    {
        public override string ToString() => Caption;
    }

    /// <summary>Inspect explicit connections in the live draft without running or changing it.</summary>
    private async Task ShowNodeTraceAsync(Guid origin)
    {
        var nodes = _draft.Document.Nodes.ToDictionary(n => n.Id);
        if (!nodes.ContainsKey(origin)) return;
        var labels = new Dictionary<Guid, string>();
        // Compute summaries only for reachable nodes and reuse them when filtering.
        string Caption(Guid id)
        {
            if (labels.TryGetValue(id, out var cached)) return cached;
            var node = nodes[id];
            string note = _draft.NodeNote(id) ?? "";
            return labels[id] = (NodeLabel(node.NodeTypeId) + " · " + Summary(node) +
                (note.Length == 0 ? "" : " · " + note) + " [" + id.ToString("N")[..8] + "]")
                .Replace('\n', ' ').Replace('\r', ' ');
        }

        var dialog = new Window { Title = T("GraphTrace"), Width = 780, Height = 560,
            MinWidth = 480, MinHeight = 360, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,*,Auto") };
        var direction = new ComboBox { ItemsSource = new[] { T("GraphTraceAfter"), T("GraphTraceBefore") }, SelectedIndex = 0 };
        var query = new TextBox { PlaceholderText = T("GraphTraceFilter"), MaxLength = 120 };
        var filter = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*"), Margin = new Thickness(0,8) };
        filter.Children.Add(direction);
        Grid.SetColumn(query, 1);
        filter.Children.Add(query);
        var results = new ListBox();
        var route = new ListBox();
        var message = new TextBlock { Margin = new Thickness(0,8), TextWrapping = TextWrapping.Wrap };
        var go = MakeButton("GraphFindGo", () =>
        {
            if (route.SelectedItem is TraceRow step) dialog.Close(step.Id);
        });
        var footer = new WrapPanel();
        footer.Children.Add(go);
        footer.Children.Add(MakeButton("GraphTraceClose", () => dialog.Close()));
        Control[] controls = { new TextBlock { Text = Caption(origin), MaxHeight = 48, TextWrapping = TextWrapping.Wrap },
            filter, results, message, route, footer };
        for (int i = 0; i < controls.Length; i++)
        {
            Grid.SetRow(controls[i], i);
            body.Children.Add(controls[i]);
        }
        dialog.Content = body;
        var parents = new Dictionary<Guid, (Guid Parent, string Ports)>();
        var rows = new List<TraceRow>();

        // Show the path in execution order even when walking upstream.
        void ShowRoute()
        {
            var steps = new List<TraceRow>();
            if (results.SelectedItem is TraceRow hit)
            {
                Guid id = hit.Id;
                bool upstream = direction.SelectedIndex == 1;
                while (parents.TryGetValue(id, out var edge))
                {
                    steps.Add(new TraceRow(id, upstream ? Caption(id) + "  → " + edge.Ports : edge.Ports + " →  " + Caption(id)));
                    id = edge.Parent;
                }
                steps.Add(new TraceRow(origin, "● " + Caption(origin)));
                if (!upstream) steps.Reverse();
            }
            route.ItemsSource = steps;
            route.SelectedIndex = steps.Count == 0 ? -1 : direction.SelectedIndex == 1 ? 0 : steps.Count - 1;
            go.IsEnabled = steps.Count > 0;
        }

        // Filtering keeps intermediate steps visible even if their names do not match.
        void Filter()
        {
            var words = (query.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var matches = rows.Where(r => words.All(w => r.Caption.Contains(w, StringComparison.OrdinalIgnoreCase))).ToArray();
            message.Text = $"{matches.Length} / {rows.Count} · " + T(matches.Length == 0 ? "GraphTraceEmpty" : "GraphTraceRoute");
            results.ItemsSource = matches;
            results.SelectedIndex = matches.Length > 0 ? 0 : -1;
            ShowRoute();
        }

        // Breadth-first traversal retains one shortest route and terminates on cycles.
        void Traverse()
        {
            bool reverse = direction.SelectedIndex == 1;
            var edges = _draft.Document.Connections.ToLookup(e => reverse ? e.ToNodeId : e.FromNodeId);
            parents.Clear();
            rows.Clear();
            var queue = new Queue<(Guid Id, int Depth)>();
            queue.Enqueue((origin, 0));
            while (queue.TryDequeue(out var current))
            {
                foreach (var edge in edges[current.Id])
                {
                    var next = reverse ? edge.FromNodeId : edge.ToNodeId;
                    if (next == origin || !nodes.ContainsKey(next) || parents.ContainsKey(next)) continue;
                    string ports = PortLabel(edge.FromPortId) + " → " + PortLabel(edge.ToPortId);
                    parents.Add(next, (current.Id, ports));
                    queue.Enqueue((next, current.Depth + 1));
                    rows.Add(new TraceRow(next, $"{current.Depth + 1} · {ports} · {Caption(next)}"));
                }
            }
            Filter();
        }

        direction.SelectionChanged += (_, _) => Traverse();
        query.TextChanged += (_, _) => Filter();
        results.SelectionChanged += (_, _) => ShowRoute();
        route.DoubleTapped += (_, _) => { if (route.SelectedItem is TraceRow row) dialog.Close(row.Id); };
        dialog.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); }
        };
        Traverse();
        if (await dialog.ShowDialog<Guid?>(this) is Guid target)
        {
            _armed = null;
            FocusNode(target);
        }
    }
}
