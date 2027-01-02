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
    private ScrollViewer? _studioRulePhraseScroll;
    private double _studioRuleCaptionWidth=205;
    private readonly Button _studioRulePrevious = new(){Name="StudioGraphRulePrevious",Content="‹",IsEnabled=false};
    private readonly Button _studioRuleNext = new(){Name="StudioGraphRuleNext",Content="›",IsEnabled=false};
    private readonly ComboBox _studioRuleRoot = new() { Name = "StudioGraphRuleRoot", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly WrapPanel _studioRulePhrase = new() { Name = "StudioGraphRulePhrase", Orientation = Orientation.Horizontal };
    private readonly Button _studioRuleEdit = new() { Name = "StudioGraphRuleEdit" };
    private readonly Button _studioRuleFit = new() { Name = "StudioGraphRuleFit" };
    private readonly Button _studioRuleOwnerButton = new() { Name = "StudioGraphRuleOwner", IsVisible = false };
    private readonly Image _studioRuleOwnerImage = new() { Name = "StudioGraphRuleOwnerImage", Width = 24, Height = 24, Stretch = Stretch.Uniform, IsVisible = false };
    private readonly TextBlock _studioRuleOwnerLabel = new() { Text = "◫", VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly TextBlock _studioRuleHeaderLabel = Label("", true);
    private Dictionary<Guid,Guid> _studioRuleOwners = new();
    private Guid? _studioRuleShownOwner;
    private GraphDocument? _studioRuleDocument;
    private ILookup<Guid, Guid>? _studioRuleIncoming, _studioRuleOutgoing;
    private Choice[] _studioRuleChoices = [];
    private Guid? _studioRuleEntry, _studioRuleSelection;
    private bool _studioRuleManualScroll;
    private readonly Dictionary<Button,IBrush> _studioRuleStepBrushes = new();
    private static readonly IBrush StudioRuleSelectedBrush = Brush.Parse("#FFC678");
    private bool _refreshingStudioRule;

    /// <summary>Show a compact, navigable rule above the same graph canvas; there is no second editable model.</summary>
    private Control BuildStudioGraphWithRule()
    {
        _studioRuleEdit.Content = T("StudioGraphRuleEdit");
        _studioRuleEdit.Padding = new Thickness(7, 4);
        _studioRuleFit.Content = T("StudioGraphRuleFit");
        // Keep the full localized command for accessibility, but reserve the visible width for the selected rule name.
        _studioRuleFit.MinWidth=30;_studioRuleFit.Width=30;_studioRuleFit.Padding = new Thickness(4, 3);
        _studioRuleFit.ContentTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<string>((_,_)=>new TextBlock
            {Text="⤢",FontSize=15,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
        Avalonia.Automation.AutomationProperties.SetName(_studioRuleFit,T("StudioGraphRuleFit"));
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
        // The root picker already carries the exact owner's caption, so its thumbnail is the compact entry to scripts.
        // Leave the rule label in the same slot for unowned events/functions; no separate owner row is needed.
        _studioRuleHeaderLabel.Text = T("StudioGraphRule");
        _studioRuleHeaderLabel.VerticalAlignment = VerticalAlignment.Center;
        var header = new Grid { Name = "StudioGraphRuleHeader", ColumnDefinitions = new("Auto,*,Auto,Auto"), ColumnSpacing = 6 };
        header.Children.Add(new Grid { Children = { _studioRuleHeaderLabel, _studioRuleOwnerButton } });
        Grid.SetColumn(_studioRuleRoot, 1); header.Children.Add(_studioRuleRoot);
        Grid.SetColumn(_studioRuleFit, 2); header.Children.Add(_studioRuleFit);
        Grid.SetColumn(_studioRuleEdit, 3); header.Children.Add(_studioRuleEdit);
        var phrase = new ScrollViewer
        {
            Name = "StudioGraphRulePhraseScroll", Content = _studioRulePhrase, MaxHeight = 73,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        _studioRulePhraseScroll=phrase;
        phrase.SizeChanged+=(_,_)=>{UpdateStudioRuleCaptionWidth();RefreshStudioRulePhraseSelection();RefreshStudioRulePhraseNavigation();};
        phrase.ScrollChanged+=(_,_)=>{UpdateStudioRuleCaptionWidth();RefreshStudioRulePhraseNavigation();};
        // Keep the affordance visible even when the OS scroll bar is hidden. Scrolling does not select or edit nodes.
        foreach(var (button,key) in new[]{(_studioRulePrevious,"CodeFindPrevious"),(_studioRuleNext,"CodeFindNext")})
        {
            button.Width=28;button.MinWidth=28;button.Height=23;button.MinHeight=20;
            button.Padding=new Thickness(2);button.FontSize=16;
            string label=T("StudioGraphRule")+" · "+T(key);
            ToolTip.SetTip(button,label);Avalonia.Automation.AutomationProperties.SetName(button,label);
        }
        _studioRulePrevious.Click+=(_,_)=>ScrollStudioRulePhrase(false);
        _studioRuleNext.Click+=(_,_)=>ScrollStudioRulePhrase(true);
        var phraseNav=new StackPanel{Spacing=2,VerticalAlignment=VerticalAlignment.Center,Children={_studioRulePrevious,_studioRuleNext}};
        var phraseRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=3,Children={phrase}};
        Grid.SetColumn(phraseNav,1);phraseRow.Children.Add(phraseNav);
        var ownerRow = new Grid { Children = { _studioRuleOwnerLabel, _studioRuleOwnerImage } };
        _studioRuleOwnerButton.Content = ownerRow;
        _studioRuleOwnerButton.Width = 36;
        _studioRuleOwnerButton.Padding = new Thickness(4,2);
        _studioRuleOwnerButton.HorizontalContentAlignment = HorizontalAlignment.Center;
        _studioRuleOwnerButton.Click += async (_,_) =>
        {
            if (_studioRuleEntry is Guid root && ReferenceEquals(_studioRuleDocument,_draft.Document) &&
                _studioRuleOwners.TryGetValue(root,out Guid owner) && owner==_studioRuleShownOwner &&
                _scene.Entities.Any(e=>e.Id==owner))
                try { await ObjectScriptsAsync(owner); } catch(Exception error) { _status.Text=error.Message; }
        };
        var strip = StudioSurface(new StackPanel { Spacing = 2, Children = { header, phraseRow } });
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

    /// <summary>Only duplicate or missing object names require a visible identity; the exact UUID is always retained.</summary>
    private string StudioRuleOwnerCaption(Guid id,ForgeSceneEntity? entity, IReadOnlySet<string>? duplicateNames=null)
    {
        if(entity is null)return T("GraphMissing")+" ["+id.ToString("N")[..8]+"]";
        bool duplicate=duplicateNames?.Contains(entity.Name)??_scene.Entities.Any(other=>other.Id!=id&&
            string.Equals(other.Name,entity.Name,StringComparison.OrdinalIgnoreCase));
        return duplicate?entity.Name+" ["+id.ToString("N")[..8]+"]":entity.Name;
    }

    /// <summary>Show the exact declared owner and authored sprite; an unowned or ambiguous rule never uses the selected scene object by guess.</summary>
    private void RefreshStudioRuleOwner(Guid? entry)
    {
        Guid? owner = entry is Guid root && _studioRuleOwners.TryGetValue(root,out Guid id) ? id : null;
        if(owner==_studioRuleShownOwner)return;
        _studioRuleShownOwner=owner;
        _studioRuleOwnerImage.Source=null; _studioRuleOwnerImage.IsVisible=false;
        _studioRuleOwnerButton.IsVisible=owner.HasValue;
        _studioRuleHeaderLabel.IsVisible=!owner.HasValue;
        _studioRuleOwnerLabel.IsVisible=true;
        var entity=_scene.Entities.FirstOrDefault(e=>e.Id==owner);
        _studioRuleOwnerButton.IsEnabled=entity is not null;
        _studioRuleOwnerButton.Tag=owner;
        if(owner is not Guid actual)return;
        string caption=T("GraphDependencyKindOwner")+" · "+StudioRuleOwnerCaption(actual,entity);
        ToolTip.SetTip(_studioRuleOwnerButton,caption+"\n"+actual.ToString("D")+"\n"+T("ObjScripts"));
        Avalonia.Automation.AutomationProperties.SetName(_studioRuleOwnerButton,caption+" · "+T("ObjScripts"));
        if(entity is null||ForgeSceneSprite2D.ReadAssetPath(entity) is not string path)return;
        try
        {
            _objectImages??=new ProjectBitmapCache(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_project.ProjectFilePath))!,33554432);
            if(_objectImages.Get(path) is not {} image)return;
            var region=SceneSpriteRegion.Displayed(entity);
            if(SceneSpriteRegion.Pixels(image,region) is null)return;
            _studioRuleOwnerImage.Source=SceneSpriteRegion.Image(image,region);
            _studioRuleOwnerImage.IsVisible=true;
            _studioRuleOwnerLabel.IsVisible=false;
        }
        catch(Exception error){ToolTip.SetTip(_studioRuleOwnerImage,error.Message);}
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
                var owners = _studioRuleOwners = SceneGraphDraft.ObjectRuleOwners(document);
                var entities = _scene.Entities.ToDictionary(entity => entity.Id);
                var duplicateOwners=entities.Values.GroupBy(entity=>entity.Name,StringComparer.OrdinalIgnoreCase)
                    .Where(group=>group.Count()>1).Select(group=>group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                var events=document.Events.ToLookup(item=>item.EntryNodeId);
                var labels = OutlineEntries().Where(entry => _draft.Find(entry.EntryNodeId) is not null)
                    .Select(entry =>
                    {
                        string owner = owners.TryGetValue(entry.EntryNodeId, out var ownerId)
                            ? StudioRuleOwnerCaption(ownerId,entities.GetValueOrDefault(ownerId),duplicateOwners)+" · " : "";
                        var authored=events[entry.EntryNodeId].FirstOrDefault();
                        string name=StudioNodeCaption(entry.EntryNodeId,entry.Label,authored?.Name,authored?.EventTypeId);
                        return new Choice(entry.EntryNodeId,owner+name);
                    }).ToArray();
                var duplicateLabels=labels.GroupBy(choice=>choice.Label,StringComparer.OrdinalIgnoreCase)
                    .Where(group=>group.Count()>1).Select(group=>group.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
                _studioRuleChoices=labels.Select(choice=>duplicateLabels.Contains(choice.Label)
                    ?choice with {Label=choice.Label+" ["+choice.Id.ToString("N")[..8]+"]"}:choice).ToArray();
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
            ToolTip.SetTip(_studioRuleRoot,_studioRuleRoot.SelectedItem is Choice selectedChoice?
                selectedChoice.Label+"\n"+selectedChoice.Id.ToString("D")+"\n"+T("StudioGraphRuleHint"):T("StudioGraphRuleHint"));
            _studioRuleRoot.IsEnabled = _studioRuleChoices.Length > 0;
            _studioRuleEdit.IsEnabled = _studioRuleFit.IsEnabled = next.HasValue;
            // A new node or rule may reveal its selection; resizing the same phrase must not undo arrow navigation.
            if(rebuild||_studioRuleSelection!=_selected)_studioRuleManualScroll=false;
            _studioRuleDocument = document;
            _studioRuleEntry = next;
            _studioRuleSelection = _selected;
            RefreshStudioRuleOwner(next);
            if (!rebuild) { RefreshStudioRulePhraseSelection(); return; }
            _studioRulePhrase.Children.Clear();
            _studioRuleStepBrushes.Clear();
            if(_studioRulePhraseScroll is {} phraseScroll)phraseScroll.Offset=default;
            if (next is not Guid entry)
            {
                string key = _studioRuleChoices.Length == 0 ? "RuleNone" :
                    candidates.Length > 1 ? "StudioGraphRuleChoose" : "StudioGraphRuleUnlinked";
                _studioRulePhrase.Children.Add(new TextBlock { Text = T(key), Opacity = .8, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(3) });
                RefreshStudioRulePhraseNavigation();return;
            }
            var steps = GraphRuleProjection.Read(document, entry);
            var animationReads = new Dictionary<ForgeSceneEntity, SceneAnimationLibrary?>();
            // Keep the overview bounded, even for large or cyclic graphs; longer rules remain one click away.
            const int previewSteps = 12;
            foreach (var step in steps.Take(previewSteps))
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
                var text = new TextBlock { Text = caption, MaxWidth = _studioRuleCaptionWidth, MaxLines=2, TextWrapping=TextWrapping.Wrap,
                    TextTrimming = TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center };
                var button = new Button { Content = text, Tag = step.Node, IsEnabled = node is not null, MinHeight=42, Padding = new Thickness(7, 4), Margin = new Thickness(0, 0, 4, 0),
                    BorderBrush = StudioRuleStepBrush(step.Kind), BorderThickness = new Thickness(1) };
                // Store the role independently of the visible selection; repeated branch references retain exact IDs.
                _studioRuleStepBrushes[button] = button.BorderBrush!;
                string outcomes = step.Kind == GraphRuleProjection.StepKind.Condition && node is not null
                    ? "\n" + string.Join("\n", RuleOutcomes(document, node, animationReads).Select(outcome => outcome.Caption)) : "";
                ToolTip.SetTip(button, caption+outcomes+"\n"+step.Node.ToString("D"));
                Avalonia.Automation.AutomationProperties.SetName(button, caption+outcomes);
                button.Click += (_, _) => { if (_draft.Find(step.Node) is not null) FocusNode(step.Node); };
                _studioRulePhrase.Children.Add(button);
            }
            if (steps.Length > previewSteps)
            {
                var more = new Button { Name="StudioGraphRuleMore", Content="+"+(steps.Length-previewSteps), Padding=new Thickness(7,4) };
                ToolTip.SetTip(more,T("StudioGraphRuleEdit"));
                Avalonia.Automation.AutomationProperties.SetName(more,T("StudioGraphRuleEdit")+" · "+more.Content);
                more.Click+=(_,_)=>{ if(_studioRuleEntry is Guid ruleRoot&&_draft.Find(ruleRoot) is not null){ FocusNode(ruleRoot); ShowRules(true); } };
                _studioRulePhrase.Children.Add(more);
            }
            UpdateStudioRuleCaptionWidth();RefreshStudioRulePhraseSelection();RefreshStudioRulePhraseNavigation();
        }
        finally { _refreshingStudioRule = false; }
    }

    /// <summary>At ordinary desktop widths budget room for the first three rule roles;
    /// retain two full text lines and the exact tooltip even when the display caption needs an ellipsis.</summary>
    private void UpdateStudioRuleCaptionWidth()
    {
        if(_studioRulePhraseScroll is not {} scroll||scroll.Viewport.Width<=0)return;
        // Three cards with padding, border, trailing margin and a small layout-rounding allowance.
        double width=Math.Clamp((scroll.Viewport.Width-72)/3,110,205);
        if(Math.Abs(width-_studioRuleCaptionWidth)<.5)return;
        _studioRuleCaptionWidth=width;
        foreach(var label in _studioRulePhrase.Children.OfType<Button>().Select(button=>button.Content).OfType<TextBlock>())
            label.MaxWidth=width;
    }

    /// <summary>Expose only available directions; a view offset is never part of graph history.</summary>
    private void RefreshStudioRulePhraseNavigation()
    {
        if(_studioRulePhraseScroll is not {} scroll||!_studioRuleEntry.HasValue||scroll.Viewport.Width<=0)
        { _studioRulePrevious.IsEnabled=_studioRuleNext.IsEnabled=false;return; }
        double maximum=Math.Max(0,scroll.Extent.Width-scroll.Viewport.Width);
        _studioRulePrevious.IsEnabled=scroll.Offset.X>1;
        _studioRuleNext.IsEnabled=scroll.Offset.X<maximum-1;
    }

    /// <summary>Reveal the first partially or fully hidden card in the chosen direction, without focusing its graph node.</summary>
    private void ScrollStudioRulePhrase(bool next)
    {
        if(_studioRulePhraseScroll is not {} scroll)return;
        double view=scroll.Viewport.Width,x=scroll.Offset.X,maximum=Math.Max(0,scroll.Extent.Width-view);
        if(view<=0)return;
        _studioRuleManualScroll=true;
        var cards=_studioRulePhrase.Children.OfType<Button>().Where(card=>card.Bounds.Width>0);
        Button? target=next?cards.FirstOrDefault(card=>card.Bounds.Right>x+view+1):
            cards.LastOrDefault(card=>card.Bounds.X<x-1);
        double offset=target is null?(next?maximum:0):target.Bounds.X;
        if(next&&target is {} card)
            offset=card.Bounds.Width<=view?card.Bounds.Right-view:
                card.Bounds.X>x?card.Bounds.X:Math.Min(card.Bounds.Right-view,x+view*.8);
        // Layout rounding can leave a card fractionally clipped without advancing the computed target.
        if(next&&offset<=x+1&&x<maximum-1)offset=Math.Min(maximum,x+Math.Max(2,view*.8));
        if(!next&&offset>=x-1&&x>1)offset=Math.Max(0,x-Math.Max(2,view*.8));
        scroll.Offset=new Vector(Math.Clamp(offset,0,maximum),0);
        RefreshStudioRulePhraseNavigation();
    }

    /// <summary>Role outline and selected-node outline are independent of the graph model.</summary>
    private static IBrush StudioRuleStepBrush(GraphRuleProjection.StepKind kind) => Brush.Parse(kind switch
    {
        GraphRuleProjection.StepKind.Entry => "#A76C7B", GraphRuleProjection.StepKind.Condition => "#9882C4",
        GraphRuleProjection.StepKind.Action => "#65A997", _ => "#646E80"
    });

    /// <summary>Reflect exact graph selection in the one-line overview and reveal its first occurrence.</summary>
    private void RefreshStudioRulePhraseSelection()
    {
        Button? reveal=null;
        foreach(var button in _studioRulePhrase.Children.OfType<Button>())
        {
            if(button.Tag is not Guid id||!_studioRuleStepBrushes.TryGetValue(button,out var roleBrush))continue;
            bool selected=id==_studioRuleSelection;
            button.BorderBrush=selected?StudioRuleSelectedBrush:roleBrush;
            if(button.Content is TextBlock label)label.FontWeight=selected?FontWeight.SemiBold:FontWeight.Normal;
            if(selected)reveal??=button;
        }
        if(!_studioRuleManualScroll&&reveal is {} target)
            Avalonia.Threading.Dispatcher.UIThread.Post(()=>
            {
                if(_studioRuleManualScroll||_studioRulePhraseScroll is not {} scroll||!target.IsEffectivelyVisible||
                    !Equals(target.Tag,_studioRuleSelection)||!_studioRulePhrase.Children.Contains(target)||
                    scroll.Viewport.Width<=0||target.Bounds.Width<=0)return;
                // The phrase may have retained a previous horizontal offset while the Rules view was visible.
                // Reveal the exact card in this scroll surface, without bubbling a request into the graph canvas.
                double left=target.Bounds.X,right=left+target.Bounds.Width,width=scroll.Viewport.Width;
                double x=scroll.Offset.X;
                if(left<x||target.Bounds.Width>width)x=left;
                else if(right>x+width)x=right-width;
                x=Math.Clamp(x,0,Math.Max(0,scroll.Extent.Width-width));
                scroll.Offset=new Vector(x,0);
            },Avalonia.Threading.DispatcherPriority.Background);
    }
}
