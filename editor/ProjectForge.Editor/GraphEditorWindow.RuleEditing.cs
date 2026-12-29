using Avalonia;
using Avalonia.Controls;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Offer only exact operations on the selected row of the current rule. Both views edit one draft.</summary>
    private void RefreshRuleActions()
    {
        _ruleActions.Children.Clear();
        if (_rulesPanel?.IsVisible != true || !ReferenceEquals(_ruleDocument, _draft.Document) ||
            _ruleRows.SelectedItem is not ListBoxItem row || row.Tag is not GraphRuleProjection.Step step ||
            step.Kind is GraphRuleProjection.StepKind.Reference or GraphRuleProjection.StepKind.Missing ||
            _draft.Find(step.Node) is not { } node) return;
        var original = _draft.Document;
        var incoming = original.Connections.Where(e => e.ToNodeId == node.Id).ToArray();
        // A shared entry is intentionally edited on the graph, where its multiple sources are visible.
        if (incoming.Length > 1) { _ruleActions.Children.Add(Label(T("RuleSharedEdit"))); return; }
        bool Current() => _rulesPanel?.IsVisible == true && ReferenceEquals(original, _draft.Document) &&
            ReferenceEquals(row, _ruleRows.SelectedItem) && !_quickAddPending && !_saving;
        void Add(string name, string label, Action operation)
        {
            var button = new Button { Name = name, Content = T(label), Margin = new Thickness(0, 0, 4, 4) };
            button.Click += (_, _) => { if (Current()) operation(); else _status.Text = T("GraphQuickConnectStale"); };
            _ruleActions.Children.Add(button);
        }
        void Insert(string name, string label, Guid source, string port)
        {
            bool linked = original.Connections.Any(e => e.FromNodeId == source && e.FromPortId == port);
            if (!(linked ? _draft.CanInsertOnConnection(source, port, GraphNodeTypes.Message) :
                _draft.CanAppendOnOutput(source, port, GraphNodeTypes.Message))) return;
            Add(name, label, async () =>
            {
                var anchor = _draft.Find(source)!;
                await ShowQuickAddAsync(anchor.Position.X + NodeWidth(anchor.NodeTypeId) + 60,
                    anchor.Position.Y + (port == "false" ? 200 : 0), (source, port),
                    linked ? original.Connections.Single(e => e.FromNodeId == source && e.FromPortId == port) : null, fromRule: true);
            });
        }
        if (incoming.Length == 1 && step.Kind != GraphRuleProjection.StepKind.Entry)
            Insert("GraphRuleInsertBefore", "RuleInsertBefore", incoming[0].FromNodeId, incoming[0].FromPortId);
        foreach (var port in GraphNodeTypes.Ports(node.NodeTypeId).Where(p => p.Direction == "output" && p.DataType == "Flow"))
        {
            var (name, label) = port.Id switch
            {
                "true" => ("GraphRuleInsertTrue", "RuleInsertTrue"),
                "false" => ("GraphRuleInsertFalse", "RuleInsertFalse"),
                _ => ("GraphRuleInsertAfter", "RuleInsertAfter")
            };
            Insert(name, label, node.Id, port.Id);
        }
        if (step.Kind != GraphRuleProjection.StepKind.Action) return;
        if(node.NodeTypeId==GraphNodeTypes.CallFunction&&_draft.LocalFunctions().Any(f=>f.Id==SceneGraphDraft.ReadId(node,"function_id")))
            Add("GraphRuleConfigureFunction","GraphEditCall",async()=>await ConfigureExistingCallAsync(node.Id));
        void Complete(Guid selected)
        {
            _armed = null; _selected = selected; _ruleFilter.Text = "";
            Refresh(); FocusNode(selected); _ruleRows.Focus();
        }
        if (_draft.CanMoveRuleStep(node.Id, false)) Add("GraphRuleMoveUp", "RuleMoveUp", () => TryEdit(() =>
        { _draft.MoveRuleStep(node.Id, false); Complete(node.Id); _status.Text = T("RuleMoved"); }));
        if (_draft.CanMoveRuleStep(node.Id, true)) Add("GraphRuleMoveDown", "RuleMoveDown", () => TryEdit(() =>
        { _draft.MoveRuleStep(node.Id, true); Complete(node.Id); _status.Text = T("RuleMoved"); }));
        if (_draft.CanBypassNode(node.Id)) Add("GraphRuleRemove", "RuleRemoveStep", () => TryEdit(() =>
        { Complete(_draft.BypassNode(node.Id)); _status.Text = T("GraphBypassDone"); }));
    }
}
