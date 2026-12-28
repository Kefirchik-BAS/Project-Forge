using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record UsageRow(Guid? Node, string Caption)
    {
        public override string ToString() => Caption;
    }

    /// <summary>Index the live draft and scene HUD once, without touching selection or undo history.</summary>
    private async Task ShowVariableUsesAsync(Guid? initial)
    {
        var index = _draft.Document.Variables.ToDictionary(v => v.Id, _ => new List<UsageRow>());
        foreach (var node in _draft.Document.Nodes)
        {
            foreach (var group in SceneGraphDraft.VariableReferences(node).GroupBy(pair => pair.Id))
            {
                if (!index.TryGetValue(group.Key, out var uses)) continue;
                string roles = string.Join(", ", group.Select(pair => T(pair.Role)).Distinct());
                string note = _draft.NodeNote(node.Id) ?? "";
                string owner = _draft.FunctionScope(node.Id)?.Name ?? "";
                string label = $"{NodeLabel(node.NodeTypeId)} · {roles} · {Summary(node)} {owner} {note} [{node.Id.ToString("N")[..8]}]";
                uses.Add(new UsageRow(node.Id, label.Replace('\n', ' ').Replace('\r', ' ')));
            }
        }
        // Keep the same HUD types as the variable deletion guard.
        void AddHud(IEnumerable<HudText> items, string key)
        {
            foreach (var item in items)
                if (item.Binding?.VariableId is Guid id && index.TryGetValue(id, out var uses))
                    uses.Add(new UsageRow(null, $"HUD · {T(key)} · {item.Text} [{item.Id.ToString("N")[..8]}]"));
        }
        var hud = SceneHud.Read(_scene);
        AddHud(hud.Texts, "GraphUseText");
        AddHud(hud.Meters, "GraphUseMeter");

        var dialog = new Window { Title = T("GraphUses"), Width = 830, Height = 510,
            MinWidth = 490, MinHeight = 340, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,*,Auto,Auto") };
        var search = new TextBox { PlaceholderText = T("GraphUseFilter"), MaxLength = 120 };
        var unused = new CheckBox { Content = T("GraphUseUnused"), Margin = new Thickness(8,0) };
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        top.Children.Add(search);
        Grid.SetColumn(unused, 1);
        top.Children.Add(unused);
        var lists = new Grid { ColumnDefinitions = new ColumnDefinitions("2*,5*"), Margin = new Thickness(0,8) };
        var variables = new ListBox();
        var references = new ListBox();
        lists.Children.Add(variables);
        Grid.SetColumn(references, 1);
        lists.Children.Add(references);
        var info = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,6) };
        var actions = new WrapPanel();
        var go = MakeButton("GraphFindGo", () =>
        {
            if (references.SelectedItem is UsageRow { Node: Guid id }) dialog.Close(id);
        });
        var filtered = new Dictionary<Guid, UsageRow[]>();
        // Freeze the visible graph rows before opening the confirmation dialog.
        async Task Replace(bool all)
        {
            if (variables.SelectedItem is not Choice source || !filtered.TryGetValue(source.Id, out var matches)) return;
            var rows = matches.Where(r => r.Node.HasValue && (all || ReferenceEquals(r, references.SelectedItem))).ToArray();
            if (rows.Length == 0) return;
            if (await ConfirmRedirectAsync(dialog, source.Id, rows) is Guid destination)
            {
                dialog.Close();
                _armed = null;
                Refresh();
                _variablePicker.SelectedItem = _variablePicker.Items.OfType<Choice>().FirstOrDefault(c => c.Id == destination);
                _status.Text = T("GraphRedirectDone") + " " + rows.Length;
            }
        }
        var one = MakeButton("GraphRedirectOne", async () => await Replace(false));
        var many = MakeButton("GraphRedirectMany", async () => await Replace(true));
        actions.Children.Add(go);
        actions.Children.Add(one);
        actions.Children.Add(many);
        actions.Children.Add(MakeButton("GraphTraceClose", () => dialog.Close()));
        Control[] controls = { top, lists, info, actions };
        for (int i = 0; i < controls.Length; i++)
        {
            Grid.SetRow(controls[i], i);
            body.Children.Add(controls[i]);
        }
        dialog.Content = body;

        // Only graph rows are navigable. A HUD row identifies the widget for the HUD editor.
        void Sync()
        {
            go.IsEnabled = references.SelectedItem is UsageRow { Node: not null };
            one.IsEnabled = go.IsEnabled;
            many.IsEnabled = variables.SelectedItem is Choice choice && filtered.TryGetValue(choice.Id, out var found)
                && found.Any(r => r.Node.HasValue);
            info.Text = references.SelectedItem is UsageRow row
                ? (row.Node is null ? T("GraphUseHud") + " · " : "") + row.Caption
                : T(variables.SelectedItem is Choice ? "GraphUseNone" : "GraphUseNoMatch");
        }
        // A variable name match shows all its references. Otherwise narrow down to matching rows.
        void SelectVariable()
        {
            var rows = variables.SelectedItem is Choice item && filtered.TryGetValue(item.Id, out var matches)
                ? matches : Array.Empty<UsageRow>();
            references.ItemsSource = rows;
            references.SelectedIndex = rows.Length == 0 ? -1 : 0;
            Sync();
        }
        void Filter()
        {
            var previous = (variables.SelectedItem as Choice)?.Id ?? initial;
            var words = (search.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            bool Matches(string value) => words.All(w => value.Contains(w, StringComparison.OrdinalIgnoreCase));
            filtered.Clear();
            var options = new List<Choice>();
            foreach (var variable in _draft.Document.Variables)
            {
                var all = index[variable.Id];
                if (unused.IsChecked == true && all.Count != 0) continue;
                string name = variable.Name + " " + variable.Id.ToString("D");
                bool direct = Matches(name);
                var rows = direct ? all.ToArray() : all.Where(r => Matches(name + " " + r.Caption)).ToArray();
                if (!direct && rows.Length == 0) continue;
                filtered[variable.Id] = rows;
                options.Add(new Choice(variable.Id, $"{variable.Name} ({rows.Length})"));
            }
            variables.ItemsSource = options;
            variables.SelectedIndex = options.Count == 0 ? -1 : Math.Max(0, options.FindIndex(v => v.Id == previous));
            SelectVariable();
        }
        search.TextChanged += (_, _) => Filter();
        unused.IsCheckedChanged += (_, _) => Filter();
        variables.SelectionChanged += (_, _) => SelectVariable();
        references.SelectionChanged += (_, _) => Sync();
        references.DoubleTapped += (_, _) => { if (references.SelectedItem is UsageRow { Node: Guid id }) dialog.Close(id); };
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); } };
        Filter();
        if (await dialog.ShowDialog<Guid?>(this) is Guid target)
        {
            _armed = null;
            FocusNode(target);
        }
    }

    /// <summary>Show the exact scope and keep validation errors inside the dialog.</summary>
    private async Task<Guid?> ConfirmRedirectAsync(Window owner, Guid source, UsageRow[] rows)
    {
        var original = _draft.Document.Variables.Single(v => v.Id == source);
        var dialog = new Window { Title = T("GraphRedirectTitle"), Width = 680, Height = 450,
            MinHeight = 350, MinWidth = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto,Auto") };
        var options = _draft.Document.Variables.Where(v => v.Id != source && v.DataType == original.DataType)
            .Select(v => new Choice(v.Id, v.Name + " = " + v.DefaultValue)).ToArray();
        var picker = new ComboBox { ItemsSource = new[] { T("GraphRedirectCopy") }.Concat(options.Select(o => o.Label)).ToArray(),
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var name = new TextBox { MaxLength = 80, PlaceholderText = T("GraphVariableName"), Text = original.Name[..Math.Min(75, original.Name.Length)] + "_2" };
        picker.SelectionChanged += (_, _) => name.IsVisible = picker.SelectedIndex == 0;
        var hint = new TextBlock { Text = T("GraphRedirectHint"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8) };
        var actions = new WrapPanel();
        actions.Children.Add(MakeButton("GraphRedirectApply", () =>
        {
            if (picker.SelectedIndex < 0) return;
            Guid? existing = picker.SelectedIndex == 0 ? null : options[picker.SelectedIndex - 1].Id;
            try
            {
                var ids = rows.Select(r => r.Node!.Value).ToHashSet();
                dialog.Close(_draft.RedirectVariable(source, existing, name.Text ?? "", ids));
            }
            catch (GraphDiagnosticException error) { hint.Text = DiagnosticText(error); }
            catch (Exception error) { hint.Text = error.Message; }
        }));
        actions.Children.Add(MakeButton("GraphTraceClose", () => dialog.Close()));
        Control[] controls = { new TextBlock { Text = $"{original.Name} = {original.DefaultValue} · {T("GraphRedirectCount")} {rows.Length} →",
            TextWrapping = TextWrapping.Wrap }, picker, name, new ListBox { ItemsSource = rows }, hint, actions };
        for (int i = 0; i < controls.Length; i++)
        {
            Grid.SetRow(controls[i], i);
            body.Children.Add(controls[i]);
        }
        dialog.Content = body;
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); } };
        return await dialog.ShowDialog<Guid?>(owner);
    }
}
