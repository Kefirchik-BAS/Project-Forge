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
    private sealed record UsageRow(Guid? Node, Guid Item, string Caption)
    {
        public override string ToString() => Caption;
    }

    /// <summary>Index the live draft and scene HUD once, without touching selection or undo history.</summary>
    private async Task ShowVariableUsesAsync(Guid? initial)
    {
        var snapshot=_draft.Document;
        var index = snapshot.Variables.ToDictionary(v => v.Id, _ => new List<UsageRow>());
        foreach (var node in _draft.Document.Nodes)
        {
            foreach (var group in SceneGraphDraft.VariableReferences(node).GroupBy(pair => pair.Id))
            {
                if (!index.TryGetValue(group.Key, out var uses)) continue;
                string roles = string.Join(", ", group.Select(pair => T(pair.Role)).Distinct());
                string note = _draft.NodeNote(node.Id) ?? "";
                string owner = _draft.FunctionScope(node.Id)?.Name ?? "";
                string label = $"{NodeLabel(node.NodeTypeId)} · {roles} · {Summary(node)} {owner} {note} [{node.Id.ToString("N")[..8]}]";
                uses.Add(new UsageRow(node.Id,node.Id, label.Replace('\n', ' ').Replace('\r', ' ')));
            }
        }
        // Keep the same HUD types as the variable deletion guard.
        void AddHud(IEnumerable<HudText> items, string key)
        {
            foreach (var item in items)
                if (item.Binding?.VariableId is Guid id && index.TryGetValue(id, out var uses))
                    uses.Add(new UsageRow(null,item.Id, $"HUD · {T(key)} · {item.Text} [{item.Id.ToString("N")[..8]}]"));
        }
        var hud = SceneHud.Read(_scene);
        AddHud(hud.Texts, "GraphUseText");
        AddHud(hud.Meters, "GraphUseMeter");

        var dialog = new Window { Name="GraphVariableUsesWindow",Title = T("GraphUses"), Width = 1010, Height = 565,
            MinWidth = 660, MinHeight = 390, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("275,6,*"),RowSpacing=8,ColumnSpacing=5};
        var search = new TextBox { Name="GraphUseSearch",PlaceholderText = T("GraphUseFilter"), MaxLength = 220 };
        var unused = new CheckBox { Content = T("GraphUseUnused"), Margin = new Thickness(8,0) };
        var scope=new ComboBox{Name="GraphUseScope",ItemsSource=new[]{T("PrefabReviewAll"),T("GraphUseGraphOnly"),T("GraphUseHudOnly")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("*,160,Auto"),ColumnSpacing=6 };
        top.Children.Add(search);Grid.SetColumn(scope,1); top.Children.Add(scope);
        Grid.SetColumn(unused,2);top.Children.Add(unused);
        var variables = new ListBox{Name="GraphUseVariables",
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<Choice>((row,_)=>row is null?null:
                new StackPanel{Spacing=3,Children={
                    new TextBlock{Text=row.Label,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                    new TextBlock{Text=row.Id.ToString("D"),FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap}
                }})};
        var references = new ListBox{Name="GraphUseReferences",
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<UsageRow>((row,_)=>row is null?null:
                new StackPanel{Spacing=3,Children={
                    new TextBlock{Text=row.Caption,TextWrapping=TextWrapping.Wrap},
                    new TextBlock{Text=row.Item.ToString("D"),FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap}
                }})};
        var info = new TextBlock {Name="GraphUseDetail",TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,6)};
        var count=new TextBlock{Name="GraphUseCount",FontSize=11};
        var actions = new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var go = MakeButton("GraphFindGo", () =>
        {
            if (references.SelectedItem is UsageRow { Node: Guid id } && ReferenceEquals(snapshot,_draft.Document)) dialog.Close(id);
        });
        go.Name="GraphUseGo";
        var filtered = new Dictionary<Guid, UsageRow[]>();
        // Freeze the visible graph rows before opening the confirmation dialog.
        async Task Replace(bool all)
        {
            if (!ReferenceEquals(snapshot,_draft.Document)||variables.SelectedItem is not Choice source || !filtered.TryGetValue(source.Id, out var matches)) return;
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
        var one = MakeButton("GraphRedirectOne", async () => await Replace(false));one.Name="GraphUseRedirectOne";
        var many = MakeButton("GraphRedirectMany", async () => await Replace(true));many.Name="GraphUseRedirectMany";
        actions.Children.Add(go);
        actions.Children.Add(one);
        actions.Children.Add(many);
        actions.Children.Add(MakeButton("GraphTraceClose", () => dialog.Close()));
        var header=StudioAssetCatalog.Surface(top);Grid.SetColumnSpan(header,3);body.Children.Add(header);
        var variablePanel=StudioDialog.Section(T("GraphUseVariablesHeading"),variables);
        Grid.SetRow(variablePanel,1);body.Children.Add(variablePanel);StudioDialog.Divider(body,1,1,"GraphUsesDivider");
        var review=new Grid{RowDefinitions=new("*,Auto,Auto"),RowSpacing=6,Children={references}};
        Grid.SetRow(count,1);review.Children.Add(count);
        var detail=StudioAssetCatalog.Surface(info);Grid.SetRow(detail,2);review.Children.Add(detail);
        var referencePanel=StudioDialog.Section(T("GraphUseReferencesHeading"),review);
        Grid.SetRow(referencePanel,1);Grid.SetColumn(referencePanel,2);body.Children.Add(referencePanel);
        Grid.SetRow(actions,2);Grid.SetColumnSpan(actions,3);body.Children.Add(actions);
        dialog.Content = body;

        // Only graph rows are navigable. A HUD row identifies the widget for the HUD editor.
        void Sync()
        {
            go.IsEnabled = ReferenceEquals(snapshot,_draft.Document)&&references.SelectedItem is UsageRow { Node: not null };
            one.IsEnabled = go.IsEnabled;
            many.IsEnabled = ReferenceEquals(snapshot,_draft.Document)&&variables.SelectedItem is Choice choice && filtered.TryGetValue(choice.Id, out var found)
                && found.Any(r => r.Node.HasValue);
            info.Text = references.SelectedItem is UsageRow row
                ? (row.Node is null ? T("GraphUseHud") + " · " : "") + row.Caption+"\n"+row.Item.ToString("D")
                : T(variables.SelectedItem is Choice ? references.Items.Count>0?"GraphUseSelectReference":"GraphUseNone" : "GraphUseNoMatch");
        }
        // A variable name match shows all its references. Otherwise narrow down to matching rows.
        void SelectVariable()
        {
            var rows = variables.SelectedItem is Choice item && filtered.TryGetValue(item.Id, out var matches)
                ? matches : Array.Empty<UsageRow>();
            var previous=references.SelectedItem as UsageRow;
            references.ItemsSource = rows;
            references.SelectedItem=rows.FirstOrDefault(row=>ReferenceEquals(row,previous));
            count.Text=EditorLocalization.Format("PrefabReviewShown",rows.Length,variables.SelectedItem is Choice selected?index[selected.Id].Count:0);
            Sync();
        }
        bool firstFilter=true;
        void Filter()
        {
            var previous = (variables.SelectedItem as Choice)?.Id;
            var words = (search.Text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            bool Matches(string value) => words.All(w => value.Contains(w, StringComparison.OrdinalIgnoreCase));
            filtered.Clear();
            var options = new List<Choice>();
            foreach (var variable in snapshot.Variables)
            {
                var all = index[variable.Id];
                if (unused.IsChecked == true && all.Count != 0) continue;
                string name = variable.Name + " " + variable.Id.ToString("D");
                bool direct = Matches(name);
                var scoped=all.Where(r=>scope.SelectedIndex switch{1=>r.Node.HasValue,2=>!r.Node.HasValue,_=>true});
                var rows=(direct?scoped:scoped.Where(r=>Matches(name+" "+r.Caption+" "+r.Item.ToString("D")))).ToArray();
                if(scope.SelectedIndex>0&&rows.Length==0)continue;
                if (!direct && rows.Length == 0) continue;
                filtered[variable.Id] = rows;
                options.Add(new Choice(variable.Id, $"{variable.Name} ({rows.Length}/{all.Count})"));
            }
            variables.ItemsSource = options;
            variables.SelectedItem=options.FirstOrDefault(v=>v.Id==(previous??(firstFilter?initial:null)))??(firstFilter?options.FirstOrDefault():null);
            firstFilter=false;
            SelectVariable();
        }
        search.TextChanged += (_, _) => Filter();
        scope.SelectionChanged+=(_,_)=>Filter();
        unused.IsCheckedChanged += (_, _) => Filter();
        variables.SelectionChanged += (_, _) => SelectVariable();
        references.SelectionChanged += (_, _) => Sync();
        references.DoubleTapped += (_, _) => { if (go.IsEnabled && references.SelectedItem is UsageRow { Node: Guid id }) dialog.Close(id); };
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); } };
        Filter();
        if (await dialog.ShowDialog<Guid?>(this) is Guid target && ReferenceEquals(snapshot,_draft.Document))
        {
            _armed = null;
            FocusNode(target);
        }
    }

    /// <summary>Show the exact scope and keep validation errors inside the dialog.</summary>
    private async Task<Guid?> ConfirmRedirectAsync(Window owner, Guid source, UsageRow[] rows)
    {
        var snapshot=_draft.Document;
        var original = snapshot.Variables.Single(v => v.Id == source);
        var dialog = new Window { Name="GraphRedirectWindow",Title = T("GraphRedirectTitle"), Width = 780, Height = 490,
            MinHeight = 350, MinWidth = 440, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto,Auto") };
        var options = _draft.Document.Variables.Where(v => v.Id != source && v.DataType == original.DataType)
            .Select(v => new Choice(v.Id, v.Name + " = " + v.DefaultValue)).ToArray();
        var picker = new ComboBox { Name="GraphRedirectDestination",ItemsSource = new[] { T("GraphRedirectCopy") }.Concat(options.Select(o => o.Label+" · "+o.Id.ToString("D"))).ToArray(),
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var name = new TextBox { MaxLength = 80, PlaceholderText = T("GraphVariableName"), Text = original.Name[..Math.Min(75, original.Name.Length)] + "_2" };
        picker.SelectionChanged += (_, _) => name.IsVisible = picker.SelectedIndex == 0;
        var hint = new TextBlock { Text = T("GraphRedirectHint"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,8) };
        var actions = new WrapPanel();
        actions.Children.Add(MakeButton("GraphRedirectApply", () =>
        {
            if (picker.SelectedIndex < 0) return;
            if(!ReferenceEquals(snapshot,_draft.Document)){hint.Text=T("GraphUseSnapshotChanged");return;}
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
            TextWrapping = TextWrapping.Wrap }, picker, name, new ListBox { ItemsSource = rows,ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<UsageRow>((row,_)=>row is null?null:new TextBlock{Text=row.Caption+"\n"+row.Item.ToString("D"),TextWrapping=TextWrapping.Wrap}) }, hint, actions };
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
