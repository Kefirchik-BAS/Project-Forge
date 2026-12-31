using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Grid? _studioGraphWithRule;
    private readonly ComboBox _studioRuleRoot = new() { Name = "StudioGraphRuleRoot", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly WrapPanel _studioRulePhrase = new() { Name = "StudioGraphRulePhrase", Orientation = Orientation.Horizontal };
    private readonly Button _studioRuleEdit = new() { Name = "StudioGraphRuleEdit" };
    private readonly Button _studioRuleFit = new() { Name = "StudioGraphRuleFit" };
    private GraphDocument? _studioRuleDocument;
    private ILookup<Guid, Guid>? _studioRuleIncoming, _studioRuleOutgoing;
    private Choice[] _studioRuleChoices = [];
    private Guid? _studioRuleEntry, _studioRuleSelection;
    private bool _refreshingStudioRule;

    /// <summary>Show a compact, navigable rule above the same graph canvas; there is no second editable model.</summary>
    private Control BuildStudioGraphWithRule()
    {
        _studioRuleEdit.Content = T("StudioGraphRuleEdit");
        _studioRuleEdit.Padding = new Thickness(7, 4);
        _studioRuleFit.Content = T("StudioGraphRuleFit");
        _studioRuleFit.Padding = new Thickness(7, 4);
        ToolTip.SetTip(_studioRuleFit, T("StudioGraphRuleFitHelp"));
        _studioRuleFit.Click += (_, _) => FitStudioRule();
        ToolTip.SetTip(_studioRuleRoot, T("StudioGraphRuleHint"));
        ToolTip.SetTip(_studioRuleEdit, T("RuleViewHelp"));
        _studioRuleEdit.Click += (_, _) =>
        {
            if (_studioRuleRoot.SelectedItem is not Choice choice || _draft.Find(choice.Id) is null) return;
            FocusNode(choice.Id);
            ShowRules(true);
        };
        _studioRuleRoot.SelectionChanged += (_, _) =>
        {
            if (!_refreshingStudioRule && _studioRuleRoot.SelectedItem is Choice choice && _draft.Find(choice.Id) is not null)
            {
                FocusNode(choice.Id);
                FitStudioRule();
            }
        };
        var label = Label(T("StudioGraphRule"), true);
        label.VerticalAlignment = VerticalAlignment.Center;
        var header = new Grid { ColumnDefinitions = new("Auto,*,Auto,Auto"), ColumnSpacing = 6 };
        header.Children.Add(label);
        Grid.SetColumn(_studioRuleRoot, 1); header.Children.Add(_studioRuleRoot);
        Grid.SetColumn(_studioRuleFit, 2); header.Children.Add(_studioRuleFit);
        Grid.SetColumn(_studioRuleEdit, 3); header.Children.Add(_studioRuleEdit);
        var phrase = new ScrollViewer
        {
            Content = _studioRulePhrase, MaxHeight = 75, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        var strip = StudioSurface(new StackPanel { Spacing = 4, Children = { header, phrase } });
        _studioGraphWithRule = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 4 };
        _studioGraphWithRule.Children.Add(strip);
        Grid.SetRow(_scroll, 1); _studioGraphWithRule.Children.Add(_scroll);
        return _studioGraphWithRule;
    }

    /// <summary>Reverse-read the exact authored connections once per selected node, including shared paths and cycles.</summary>
    private HashSet<Guid> StudioRuleAncestors(Guid node)
    {
        var seen = new HashSet<Guid>();
        var pending = new Stack<Guid>();
        pending.Push(node);
        while (pending.TryPop(out var id))
        {
            if (!seen.Add(id) || _studioRuleIncoming is null) continue;
            foreach (var parent in _studioRuleIncoming[id]) pending.Push(parent);
        }
        return seen;
    }

    /// <summary>Fit all exact downstream cards of the selected rule; repeated/shared edges are visited once, never change the graph or selection.</summary>
    private void FitStudioRule()
    {
        if (_studioRuleEntry is not Guid entry || _studioRuleDocument is not {} document ||
            !ReferenceEquals(document, _draft.Document)) return;
        var outgoing = _studioRuleOutgoing ??= document.Connections.ToLookup(edge => edge.FromNodeId, edge => edge.ToNodeId);
        var visited = new HashSet<Guid>();
        var pending = new Stack<Guid>();
        pending.Push(entry);
        while (pending.TryPop(out var id))
        {
            if (!visited.Add(id)) continue;
            foreach (var child in outgoing[id]) pending.Push(child);
        }
        var cards = visited.Where(_cards.ContainsKey).Select(id => _cards[id]).ToArray();
        UpdateLayout();
        var view = _scroll.Viewport;
        if (cards.Length == 0 || view.Width <= 56 || view.Height <= 56) return;
        double left = cards.Min(Canvas.GetLeft), top = cards.Min(Canvas.GetTop);
        double right = cards.Max(card => Canvas.GetLeft(card) + card.Width);
        double bottom = cards.Max(card => Canvas.GetTop(card) + card.Height);
        if (right <= left || bottom <= top) return;
        SetGraphZoom(Math.Min(1, Math.Min((view.Width - 48) / (right - left), (view.Height - 48) / (bottom - top))));
        view = _scroll.Viewport;
        _scroll.Offset = new Vector(Math.Max(0, (left + right) * _zoom / 2 - view.Width / 2),
            Math.Max(0, (top + bottom) * _zoom / 2 - view.Height / 2));
        _miniMap?.InvalidateVisual();
    }

    /// <summary>Keep the authored root and branch captions synchronized on selection, undo, redo and graph changes.</summary>
    private void RefreshStudioRuleStrip()
    {
        if (_studioGraphWithRule?.IsVisible != true || _refreshingStudioRule) return;
        var document = _draft.Document;
        bool changed = !ReferenceEquals(document, _studioRuleDocument);
        if (!changed && _studioRuleSelection == _selected) return;
        _refreshingStudioRule = true;
        try
        {
            if (changed)
            {
                _studioRuleIncoming = document.Connections.ToLookup(edge => edge.ToNodeId, edge => edge.FromNodeId);
                _studioRuleOutgoing = null;
                var owners = SceneGraphDraft.ObjectRuleOwners(document);
                var entities = _scene.Entities.ToDictionary(entity => entity.Id);
                _studioRuleChoices = OutlineEntries().Where(entry => _draft.Find(entry.EntryNodeId) is not null)
                    .Select(entry =>
                    {
                        string owner = owners.TryGetValue(entry.EntryNodeId, out var ownerId)
                            ? (entities.TryGetValue(ownerId, out var entity) ? entity.Name : T("GraphMissing"))
                                + " [" + ownerId.ToString("N")[..8] + "] · " : "";
                        return new Choice(entry.EntryNodeId, owner + NoteLabel(entry.EntryNodeId, entry.Label)
                            + " [" + entry.EntryNodeId.ToString("N")[..8] + "]");
                    }).ToArray();
                _studioRuleRoot.ItemsSource = _studioRuleChoices;
            }
            var ancestors = _selected is Guid id ? StudioRuleAncestors(id) : null;
            var candidates = ancestors is not null
                ? _studioRuleChoices.Where(choice => ancestors.Contains(choice.Id)).ToArray()
                : _studioRuleChoices;
            Guid? next = candidates.FirstOrDefault(choice => choice.Id == _studioRuleEntry)?.Id;
            next ??= candidates.Length == 1 || _selected is null ? candidates.FirstOrDefault()?.Id : null;
            bool rebuild = changed || next != _studioRuleEntry || _studioRuleSelection != _selected && next is null;
            _studioRuleRoot.SelectedItem = _studioRuleChoices.FirstOrDefault(choice => choice.Id == next);
            _studioRuleRoot.IsEnabled = _studioRuleChoices.Length > 0;
            _studioRuleEdit.IsEnabled = _studioRuleFit.IsEnabled = next.HasValue;
            _studioRuleDocument = document;
            _studioRuleEntry = next;
            _studioRuleSelection = _selected;
            if (!rebuild) return;
            _studioRulePhrase.Children.Clear();
            if (next is not Guid entry)
            {
                string key = _studioRuleChoices.Length == 0 ? "RuleNone" :
                    candidates.Length > 1 ? "StudioGraphRuleChoose" : "StudioGraphRuleUnlinked";
                _studioRulePhrase.Children.Add(new TextBlock { Text = T(key), Opacity = .8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3) });
                return;
            }
            var steps = GraphRuleProjection.Read(document, entry);
            var animationReads = new Dictionary<ForgeSceneEntity, SceneAnimationLibrary?>();
            foreach (var step in steps.Take(5))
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
                string caption = route + T(kind) + (node is null ? "" : " " + RuleCaption(node, animationReads));
                var text = new TextBlock { Text = caption, MaxWidth = 210, TextTrimming = TextTrimming.CharacterEllipsis };
                var button = new Button { Content = text, Tag = step.Node, IsEnabled = node is not null, Padding = new Thickness(7, 4), Margin = new Thickness(0, 0, 4, 4),
                    BorderBrush = Brush.Parse(step.Kind switch
                    {
                        GraphRuleProjection.StepKind.Entry => "#7197C8", GraphRuleProjection.StepKind.Condition => "#D6A450",
                        GraphRuleProjection.StepKind.Action => "#799C80", _ => "#646E80"
                    }), BorderThickness = new Thickness(1) };
                ToolTip.SetTip(button, caption);
                button.Click += (_, _) => { if (_draft.Find(step.Node) is not null) FocusNode(step.Node); };
                _studioRulePhrase.Children.Add(button);
            }
            if (steps.Length > 5)
                _studioRulePhrase.Children.Add(new TextBlock { Text = "+" + (steps.Length - 5), VerticalAlignment = VerticalAlignment.Center });
        }
        finally { _refreshingStudioRule = false; }
    }
}
