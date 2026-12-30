using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private readonly ToggleButton _rulesToggle = new() { Name = "GraphRulesToggle" };
    private readonly ComboBox _ruleRoot = new() { Name = "GraphRuleRoot", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _ruleFilter = new() { Name = "GraphRuleFilter", MaxLength = 120 };
    private readonly ListBox _ruleRows = new() { Name = "GraphRuleRows" };
    private readonly WrapPanel _ruleActions = new() { Name = "GraphRuleActions" };
    private Grid? _rulesPanel;
    private GraphDocument? _ruleDocument;
    private Guid _ruleEntry;
    private string? _ruleQuery;
    private bool _refreshingRules;

    /// <summary>Switch the main workspace without changing the graph, selected object or undo history.</summary>
    private Control BuildRuleWorkspace()
    {
        var host = new Grid();
        host.Children.Add(_scroll);
        _rulesToggle.Content = T("RuleView");
        ToolTip.SetTip(_rulesToggle, T("RuleViewHelp"));
        _rulesToggle.Click += (_, _) => ShowRules(_rulesToggle.IsChecked == true);
        _ruleFilter.PlaceholderText = T("RuleFind");
        var header = new StackPanel { Spacing = 6, Children =
            { Label(T("RuleViewHelp")), _ruleRoot, _ruleFilter } };
        var actions = new WrapPanel();
        var openGraph = MakeButton("RuleOpenGraph", () => ShowRules(false));
        actions.Children.Add(openGraph);
        var lookup=MakeButton("RuleLookup",async ()=>{
            try { await FindAcrossRulesAsync(); }
            catch(Exception error){_status.Text=error.Message;}
        });
        lookup.Name="OpenRuleLookup";
        ToolTip.SetTip(lookup,T("RuleLookupHint"));
        actions.Children.Add(lookup);
        var dependencies=MakeButton("GraphDependencies",async ()=>{
            try{await ShowGraphDependenciesAsync();}
            catch(Exception error){_status.Text=error.Message;}
        });
        dependencies.Name="OpenGraphDependencies";actions.Children.Add(dependencies);
        actions.Children.Add(MakeButton("ObjScripts", async () =>
        {
            try { await ObjectScriptsAsync(null); }
            catch (Exception error) { _status.Text = error.Message; }
        }));
        header.Children.Add(actions);
        header.Children.Add(_ruleActions);
        _rulesPanel = new Grid { Name = "GraphRulesPanel", IsVisible = false,
            RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8, Margin = new Thickness(6) };
        _rulesPanel.Children.Add(header);
        Grid.SetRow(_ruleRows, 1); _rulesPanel.Children.Add(_ruleRows);
        host.Children.Add(_rulesPanel);
        _ruleRoot.SelectionChanged += (_, _) => RefreshRules();
        _ruleFilter.TextChanged += (_, _) => RefreshRules();
        _ruleRows.SelectionChanged += (_, _) =>
        {
            if (_refreshingRules) return;
            RefreshRuleActions();
            if (!ReferenceEquals(_ruleDocument, _draft.Document) ||
                _ruleRows.SelectedItem is not ListBoxItem { Tag: GraphRuleProjection.Step step } ||
                _draft.Find(step.Node) is null) return;
            _armed = null; FocusNode(step.Node);
            ShowGraphSidebar(GraphSidebarSection.Properties);
            RefreshRuleActions();
        };
        return host;
    }

    /// <summary>Both modes use the same draft and typed inspector; selecting a row edits the original node.</summary>
    private void ShowRules(bool visible)
    {
        if (_rulesPanel is null) return;
        _rulesToggle.IsChecked = visible;
        _rulesPanel.IsVisible = visible;
        _scroll.IsVisible = !visible;
        if (visible)
        {
            RefreshRules();
            if (_selected is Guid selected) FocusRuleNode(selected);
        }
        else if (_selected is Guid id && _cards.TryGetValue(id, out var card))
            _scroll.Offset = new Vector(Math.Max(0, Canvas.GetLeft(card) * _zoom - 25),
                Math.Max(0, Canvas.GetTop(card) * _zoom - 25));
    }

    /// <summary>Navigation from the shared inspector, finder or history selects the matching rule row.</summary>
    private void FocusRuleNode(Guid id)
    {
        if (_rulesPanel?.IsVisible != true || _refreshingRules) return;
        RefreshRules();
        var root = (_ruleRoot.SelectedItem as Choice)?.Id;
        if (root is not Guid entry || !GraphRuleProjection.Read(_draft.Document, entry).Any(s => s.Node == id))
        {
            var match = _ruleRoot.Items.OfType<Choice>().FirstOrDefault(c =>
                GraphRuleProjection.Read(_draft.Document, c.Id).Any(s => s.Node == id));
            if (match is null) return;
            _ruleRoot.SelectedItem = match;
        }
        _refreshingRules = true;
        try
        {
            _ruleRows.SelectedItem = _ruleRows.Items.OfType<ListBoxItem>().FirstOrDefault(r =>
                r.Tag is GraphRuleProjection.Step step && step.Node == id);
        }
        finally { _refreshingRules = false; RefreshRuleActions(); }
    }

    /// <summary>Show the authored rule name and real node type/values, not an inferred title.</summary>
    private string RuleCaption(GraphNode node, Dictionary<ForgeSceneEntity, SceneAnimationLibrary?> animationReads)
    {
        var note = _draft.NodeNote(node.Id);
        var label = node.NodeTypeId == GraphNodeTypes.Timer && SceneGraphDraft.ReadId(node,"variable_id") is not null
            ? T("OwnParameters") : NodeLabel(node.NodeTypeId);
        var summary = Summary(node, animationReads);
        if(node.NodeTypeId==GraphNodeTypes.CallFunction&&_draft.LocalFunctions().FirstOrDefault(f=>f.Id==SceneGraphDraft.ReadId(node,"function_id")) is { } function)
        {
            // Show a compact actual binding preview rather than forcing readers to open the inspector for every call.
            string Value(GraphFunctionParameter parameter,bool output)
            {
                var binding=SceneGraphDraft.ReadCallBinding(node,output?"outputs":"inputs",parameter.Id);
                if(binding.ValueKind==System.Text.Json.JsonValueKind.Undefined)
                    return output?T("GraphFunctionDiscard"):parameter.DefaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
                if(!output&&binding.ValueKind==System.Text.Json.JsonValueKind.Number)return binding.GetRawText();
                if(binding.ValueKind==System.Text.Json.JsonValueKind.String&&binding.TryGetGuid(out var variable))
                    return _draft.VariableNameForNode(node.Id,variable)??T("GraphMissing");
                return T("GraphMissing");
            }
            string Bindings(GraphFunctionParameter[] parameters,bool output)=>string.Join(", ",parameters.Take(2).Select(p=>
                GraphNodeNotes.Preview(p.Name,24)+(output?" → ":" = ")+GraphNodeNotes.Preview(Value(p,output),32)))+(parameters.Length>2?", …":"");
            if(function.Inputs.Length>0)summary+=" · "+Bindings(function.Inputs,false);
            if(function.Outputs.Length>0)summary+=" · "+Bindings(function.Outputs,true);
        }
        return (string.IsNullOrWhiteSpace(note) ? "" : GraphNodeNotes.Preview(note, 80) + " · ") +
            label + (summary.Length == 0 ? "" : " · " + summary);
    }

    private void RefreshRules()
    {
        if (_rulesPanel?.IsVisible != true || _refreshingRules) return;
        var document = _draft.Document;
        string query = _ruleFilter.Text?.Trim() ?? "";
        var selectedRoot = (_ruleRoot.SelectedItem as Choice)?.Id ?? Guid.Empty;
        if (ReferenceEquals(document, _ruleDocument) && selectedRoot == _ruleEntry && query == _ruleQuery) return;
        _refreshingRules = true;
        try
        {
            var animationReads = new Dictionary<ForgeSceneEntity, SceneAnimationLibrary?>();
            if (!ReferenceEquals(document, _ruleDocument))
            {
                var roots = OutlineEntries().Where(e => _draft.Find(e.EntryNodeId) is not null)
                    .Select(e => new Choice(e.EntryNodeId, RuleCaption(_draft.Find(e.EntryNodeId)!, animationReads) +
                        " [" + e.EntryNodeId.ToString("N")[..8] + "]")).ToArray();
                _ruleRoot.ItemsSource = roots;
                int previous = Array.FindIndex(roots, r => r.Id == selectedRoot);
                if (previous < 0 && _selected is Guid id)
                    previous = Array.FindIndex(roots, r => GraphRuleProjection.Read(document, r.Id).Any(s => s.Node == id));
                _ruleRoot.SelectedIndex = roots.Length == 0 ? -1 : Math.Max(0, previous);
                selectedRoot = (_ruleRoot.SelectedItem as Choice)?.Id ?? Guid.Empty;
            }
            var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            var rows = new List<ListBoxItem>();
            var owners = SceneGraphDraft.ParameterOwners(document);
            var ruleOwners=SceneGraphDraft.ObjectRuleOwners(document);
            var entities = _scene.Entities.ToDictionary(e => e.Id);
            if (selectedRoot != Guid.Empty)
                foreach (var step in GraphRuleProjection.Read(document, selectedRoot))
                {
                    var node = _draft.Find(step.Node);
                    string kind = step.Kind switch
                    {
                        GraphRuleProjection.StepKind.Entry => node?.NodeTypeId == GraphNodeTypes.FunctionEntry ? "GraphFunctionEntry" : "RuleWhen",
                        GraphRuleProjection.StepKind.Condition => "RuleIf",
                        GraphRuleProjection.StepKind.Reference => "RuleReference",
                        GraphRuleProjection.StepKind.Missing => "RuleMissing",
                        _ => "RuleDo"
                    };
                    string route = step.Port switch { "true" => T("RuleThen") + " · ", "false" => T("RuleElse") + " · ",
                        "" or "out" => "", _ => PortLabel(step.Port) + " · " };
                    string caption = route + T(kind) + (node is null ? "" : " · " + RuleCaption(node, animationReads));
                    // A variable UUID by itself is not an entity reference. Explicit parameter owners are.
                    Guid[] targets = node is null ? [] : LinkedEntities(node).Concat(ruleOwners.TryGetValue(node.Id,out var ownerId)?new[]{ownerId}:Array.Empty<Guid>()).Concat(SceneGraphDraft.VariableReferences(node)
                        .Where(v => owners.ContainsKey(v.Id)).Select(v => owners[v.Id].Entity)).Distinct().ToArray();
                    if (targets.Length != 0) caption += " · " + string.Join(", ", targets.Select(id =>
                        (entities.TryGetValue(id, out var entity) ? entity.Name : T("GraphMissing")) + " [" + id.ToString("N")[..8] + "]"));
                    string identities = step.Node.ToString("D") + " " + string.Join(" ", targets.Select(id => id.ToString("D")));
                    if (!words.All(w => (caption + " " + identities).Contains(w, StringComparison.OrdinalIgnoreCase))) continue;
                    var text = Label(caption, step.Kind is GraphRuleProjection.StepKind.Entry or GraphRuleProjection.StepKind.Condition);
                    text.Margin = new Thickness(Math.Min(6, step.Depth) * 18, 5, 6, 5);
                    if (step.Kind is GraphRuleProjection.StepKind.Entry or GraphRuleProjection.StepKind.Condition)
                        text.Foreground = Brush.Parse("#FFC070");
                    var row = new ListBoxItem { Content = text, Tag = step, IsEnabled = node is not null };
                    ToolTip.SetTip(row, caption + "\n" + identities);
                    rows.Add(row);
                }
            if (rows.Count == 0) rows.Add(new ListBoxItem { Content = Label(T("RuleNone")), IsEnabled = false });
            _ruleDocument = document; _ruleEntry = selectedRoot; _ruleQuery = query;
            _ruleRows.ItemsSource = rows;
            _ruleRows.SelectedItem = rows.FirstOrDefault(r => r.Tag is GraphRuleProjection.Step s && s.Node == _selected);
        }
        finally { _refreshingRules = false; RefreshRuleActions(); }
    }
}
