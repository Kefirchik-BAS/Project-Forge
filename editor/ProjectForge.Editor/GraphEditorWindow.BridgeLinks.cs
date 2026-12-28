using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _readingBridge;

    /// <summary>Only explicitly opted-in scene bindings may lead to a source file.</summary>
    private SceneCSharpBehaviour? BridgeBinding(Guid id) =>
        _scene.Entities.FirstOrDefault(e => e.Id == id) is { } entity &&
        SceneCSharpBehaviour.Read(entity) is { GraphBridge: true } binding ? binding : null;

    /// <summary>Follow the inspector's current target without committing the inspector draft.</summary>
    private void AddBridgeNavigation(ComboBox picker)
    {
        var label = new TextBlock { TextWrapping = TextWrapping.Wrap, FontSize = 12 };
        var open = MakeButton("GraphBridgeOpen", async () =>
        {
            if (picker.SelectedItem is Choice choice) await OpenBridgeSourceAsync(choice.Id);
        });
        var related = MakeButton("GraphBridgeLinks", async () =>
        {
            if (picker.SelectedItem is Choice choice) await ShowBridgeLinksAsync(choice.Id);
        });
        void Sync()
        {
            var target = picker.SelectedItem as Choice;
            var binding = target is null ? null : BridgeBinding(target.Id);
            open.IsVisible = label.IsVisible = binding.HasValue;
            label.Text = binding?.ClassName;
            related.IsEnabled = target is not null;
        }
        picker.SelectionChanged += (_, _) => Sync();
        Sync();
        _inspector.Children.Add(label);
        _inspector.Children.Add(open);
        _inspector.Children.Add(related);
    }

    /// <summary>Reuse the source editor's snapshot validation. Ambiguous class names open the file list.</summary>
    private async Task OpenBridgeSourceAsync(Guid id)
    {
        if (_readingBridge || _saving || BridgeBinding(id) is not { } binding) return;
        _readingBridge = true;
        try
        {
            var exact = await Task.Run(() =>
            {
                var files = ProjectService.ReadSavedCSharpSources(_project);
                var match = CSharpBindingSourceNavigation.Resolve(binding.ClassName, files);
                return match is not null && ProjectService.ReadSavedCSharpSources(_project).SequenceEqual(files) ? match : null;
            });
            if (IsVisible && !_saving && IsEnabled)
                await new ProjectCodeWindow(_project, exact?.Name, exact?.Text, bindingNavigation: true).ShowDialog(this);
        }
        catch (Exception ex) { _status.Text = ex.Message; }
        finally { _readingBridge = false; }
    }

    private sealed record LinkRow(Guid Node, Guid Entity, string Caption)
    {
        public override string ToString() => Caption;
    }

    /// <summary>Index the live graph by exact entity UUID, including unsaved edits and unresolved targets.</summary>
    private async Task ShowBridgeLinksAsync(Guid? filter)
    {
        if (_saving) return;
        var entities = _scene.Entities.ToDictionary(e => e.Id);
        var rows = new List<LinkRow>();
        foreach (var node in _draft.Document.Nodes)
        {
            if (node.NodeTypeId is not (GraphNodeTypes.BehaviourIntEvent or GraphNodeTypes.SendBehaviourInt)) continue;
            var id = SceneGraphDraft.ReadId(node, "entity_id") ?? Guid.Empty;
            if (filter.HasValue && filter.Value != id) continue;
            var label = entities.TryGetValue(id, out var entity) ? entity.Name : T("GraphMissing");
            rows.Add(new(node.Id, id, $"{NodeLabel(node.NodeTypeId)} · {label} · {BridgeBinding(id)?.ClassName}\n{CardSummary(node)}\n{id:D} · {node.Id:D}"));
        }
        var window = new Window { Title = T("GraphBridgeLinks"), Width = 760, Height = 470,
            MinWidth = 440, MinHeight = 290, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new Grid { RowDefinitions = new("Auto,*,Auto"), Margin = new Thickness(12), RowSpacing = 8 };
        var query = new TextBox { PlaceholderText = T("GraphBridgeSearch"), MaxLength = 180 };
        var results = new ListBox { ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<LinkRow>((row, _) =>
            new TextBlock { Text = row?.Caption, TextWrapping = TextWrapping.Wrap }) };
        var count = new TextBlock { VerticalAlignment = VerticalAlignment.Center };
        var go = MakeButton("GraphBridgeGo", () =>
        {
            if (results.SelectedItem is LinkRow row) window.Close(row);
        });
        go.IsDefault = true;
        var code = MakeButton("GraphBridgeOpen", () =>
        {
            if (results.SelectedItem is LinkRow row) window.Close(row.Entity);
        });
        var actions = new WrapPanel { Children = { count, go, code } };
        Grid.SetRow(results,1); Grid.SetRow(actions,2);
        body.Children.Add(query); body.Children.Add(results); body.Children.Add(actions);
        window.Content = body;
        void Sync()
        {
            go.IsEnabled = results.SelectedItem is LinkRow;
            code.IsEnabled = results.SelectedItem is LinkRow row && BridgeBinding(row.Entity) is not null;
        }
        void Filter()
        {
            var words = (query.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var matches = rows.Where(r => words.All(w => r.Caption.Contains(w, StringComparison.OrdinalIgnoreCase))).ToArray();
            results.ItemsSource = matches;
            results.SelectedIndex = matches.Length > 0 ? 0 : -1;
            count.Text = $"{matches.Length} / {rows.Count}    ";
            Sync();
        }
        query.TextChanged += (_, _) => Filter();
        results.SelectionChanged += (_, _) => Sync();
        window.Opened += (_, _) => query.Focus();
        Filter();
        var result = await window.ShowDialog<object?>(this);
        if (result is LinkRow selected) FocusNode(selected.Node);
        else if (result is Guid target) await OpenBridgeSourceAsync(target);
    }
}
