using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private readonly ToggleButton _rulesToggle = new() { Name = "GraphRulesToggle" };
    private readonly ToggleButton _graphToggle = new() { Name = "GraphStudioGraphToggle" };
    private sealed record RuleOwnerOption(Guid? Owner,bool Unowned,string Title)
    {
        public override string ToString()=>Title;
    }
    private readonly ComboBox _ruleOwnerFilter=new(){Name="GraphRuleOwnerFilter",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly TextBlock _ruleContext=new(){Name="GraphRuleOwnerContext",TextWrapping=TextWrapping.Wrap,Opacity=.85,VerticalAlignment=VerticalAlignment.Center};
    private readonly Image _ruleOwnerPreview=new(){Name="GraphRuleOwnerPreview",Width=44,Height=44,Stretch=Stretch.Uniform,IsVisible=false};
    private Guid? _rulePreviewOwner;
    private readonly Button _ruleRecipeShortcut=new(){Name="OpenRuleRecipes",IsEnabled=false};
    private readonly Button _ruleMechanicShortcut=new(){Name="OpenRuleMechanics",IsEnabled=false};
    private GraphDocument? _ruleCatalogDocument;
    private Guid? _ruleCatalogOwner;
    private readonly ComboBox _ruleRoot = new() { Name = "GraphRuleRoot", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _ruleFilter = new() { Name = "GraphRuleFilter", MaxLength = 120 };
    private readonly TextBlock _rulePosition = new() { Name="RuleMatchPosition", VerticalAlignment=VerticalAlignment.Center };
    private readonly Button _previousRuleMatch = new() { Name="PreviousRuleMatch", Content="↑" };
    private readonly Button _nextRuleMatch = new() { Name="NextRuleMatch", Content="↓" };
    private readonly ListBox _ruleRows = new() { Name = "GraphRuleRows" };
    private readonly WrapPanel _ruleActions = new() { Name = "GraphRuleActions" };
    private Grid? _rulesPanel;
    private GraphDocument? _ruleDocument;
    private Guid _ruleEntry;
    private Guid? _ruleOwnerId;
    private bool _ruleUnowned;
    private string? _ruleQuery;
    private int _shownStepFilter;
    private Guid? _shownTarget;
    private bool _refreshingRules;

    /// <summary>Switch the main workspace without changing the graph, selected object or undo history.</summary>
    private Control BuildRuleWorkspace()
    {
        var host = new Grid();
        host.Children.Add(BuildStudioGraphWithRule());
        _ruleFilter.PlaceholderText = T("RuleFind");
        var ownerContext=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=6};
        ownerContext.Children.Add(_ruleOwnerPreview);Grid.SetColumn(_ruleContext,1);ownerContext.Children.Add(_ruleContext);
        var selectors = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 6 };
        var ownerField = new StackPanel { Spacing = 3, Children = { Label(T("GraphDependencyKindOwner"), true), _ruleOwnerFilter } };
        var eventField = new StackPanel { Spacing = 3, Children = { Label(T("GraphStudioEntry"), true), _ruleRoot } };
        selectors.Children.Add(ownerField); Grid.SetColumn(eventField, 1); selectors.Children.Add(eventField);
        var searchBar = new Grid { ColumnDefinitions=new("*,Auto,Auto,Auto,Auto,Auto"), ColumnSpacing=4 };
        BuildStepFilters(searchBar);
        searchBar.Children.Add(_ruleFilter);
        Grid.SetColumn(_rulePosition,3); searchBar.Children.Add(_rulePosition);
        Grid.SetColumn(_previousRuleMatch,4); searchBar.Children.Add(_previousRuleMatch);
        Grid.SetColumn(_nextRuleMatch,5); searchBar.Children.Add(_nextRuleMatch);
        ToolTip.SetTip(_ruleFilter,T("RuleFilterKeys"));
        ToolTip.SetTip(_previousRuleMatch,T("PreviousRuleMatch"));
        ToolTip.SetTip(_nextRuleMatch,T("NextRuleMatch"));
        _previousRuleMatch.Click+=(_,_)=>MoveRuleMatch(-1);
        _nextRuleMatch.Click+=(_,_)=>MoveRuleMatch(1);
        _ruleFilter.KeyDown+=(_,e)=>{
            if(e.Key==Key.Escape && HasRuleFilters)
            { ResetStepFilters(); e.Handled=true; }
            else if(e.Key==Key.Enter && e.KeyModifiers is KeyModifiers.None or KeyModifiers.Shift)
            { MoveRuleMatch(e.KeyModifiers==KeyModifiers.Shift?-1:1); e.Handled=true; }
        };
        var header = new StackPanel { Spacing = 5, Children = { selectors, ownerContext, searchBar, _targetChip } };
        ToolTip.SetTip(selectors, T("RuleViewHelp"));
        ToolTip.SetTip(_ruleOwnerFilter,T("RuleOwnerFilterHelp"));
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
        var scripts=MakeButton("ObjScripts",async()=>
        {
            try
            {
                await ObjectScriptsAsync(CurrentRuleOwner());
            }
            catch(Exception error){_status.Text=error.Message;}
        });
        scripts.Name="OpenRuleObjectScripts";actions.Children.Add(scripts);
        _ruleRecipeShortcut.Content=T("RuleRecipes");
        _ruleMechanicShortcut.Content=T("MechanicRecipes");
        _ruleRecipeShortcut.Click+=async(_,_)=>await OpenRuleCatalogAsync(ObjectScriptStart.Recipes);
        _ruleMechanicShortcut.Click+=async(_,_)=>await OpenRuleCatalogAsync(ObjectScriptStart.Mechanics);
        actions.Children.Add(_ruleRecipeShortcut);actions.Children.Add(_ruleMechanicShortcut);
        header.Children.Add(actions);
        header.Children.Add(_ruleActions);
        _rulesPanel = new Grid { Name = "GraphRulesPanel", IsVisible = false,
            RowDefinitions = new RowDefinitions("Auto,*"), RowSpacing = 8, Margin = new Thickness(6) };
        _rulesPanel.Children.Add(StudioSurface(header));
        Grid.SetRow(_ruleRows, 1); _rulesPanel.Children.Add(_ruleRows);
        host.Children.Add(_rulesPanel);
        _ruleOwnerFilter.SelectionChanged += (_, _) => RefreshRules();
        _ruleRoot.SelectionChanged += (_, _) => RefreshRules();
        _ruleFilter.TextChanged += (_, _) => RefreshRules();
        _ruleRows.SelectionChanged += (_, _) =>
        {
            UpdateRulePosition();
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

    /// <summary>Ignore the empty-state placeholder and count only navigable steps.</summary>
    private void UpdateRulePosition()
    {
        int count=0, position=0;
        foreach(var item in _ruleRows.Items.OfType<ListBoxItem>())
        {
            if(!item.IsEnabled || item.Tag is not GraphRuleProjection.Step)continue;
            count++;
            if(item==_ruleRows.SelectedItem)position=count;
        }
        _rulePosition.Text=position+" / "+count;
        _previousRuleMatch.IsEnabled=_nextRuleMatch.IsEnabled=count>0;
    }

    /// <summary>Wrap in display order and let the existing selection handler update the shared inspector.</summary>
    private void MoveRuleMatch(int direction)
    {
        if(_refreshingRules || !ReferenceEquals(_ruleDocument,_draft.Document))return;
        var rows=_ruleRows.Items.OfType<ListBoxItem>()
            .Where(item=>item.IsEnabled && item.Tag is GraphRuleProjection.Step).ToArray();
        if(rows.Length==0)return;
        int i=Array.FindIndex(rows,item=>item==_ruleRows.SelectedItem);
        int next=i<0?(direction>0?0:rows.Length-1):(i+direction+rows.Length)%rows.Length;
        _ruleRows.SelectedItem=rows[next];
        if(_ruleRows.SelectedIndex>=0)_ruleRows.ScrollIntoView(_ruleRows.SelectedIndex);
        UpdateRulePosition();
    }

    /// <summary>Both modes use the same draft and typed inspector; selecting a row edits the original node.</summary>
    private void ShowRules(bool visible)
    {
        if (_rulesPanel is null) return;
        bool changed = _rulesPanel.IsVisible != visible;
        _rulesToggle.IsChecked = visible;
        _graphToggle.IsChecked = !visible;
        if (!changed) return;
        _rulesPanel.IsVisible = visible;
        _scroll.IsVisible = !visible;
        if (_studioGraphWithRule is not null) _studioGraphWithRule.IsVisible = !visible;
        if (_studioZoomBar is not null) _studioZoomBar.IsVisible = !visible;
        if (!visible)
        {
            RefreshStudioRuleStrip();
            // The authored selection can be unchanged while the hidden phrase still retains an older scroll offset.
            RefreshStudioRulePhraseSelection();
        }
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
            if(match is null&&_ruleOwnerFilter.SelectedItem is RuleOwnerOption scope&&(scope.Owner.HasValue||scope.Unowned)&&
                OutlineEntries().Any(e=>GraphRuleProjection.Read(_draft.Document,e.EntryNodeId).Any(s=>s.Node==id)))
            {
                // A global lookup or dependency jump is explicit: reveal the exact node even outside the current owner filter.
                _ruleOwnerFilter.SelectedIndex=0;RefreshRules();
                match=_ruleRoot.Items.OfType<Choice>().FirstOrDefault(c=>GraphRuleProjection.Read(_draft.Document,c.Id).Any(s=>s.Node==id));
            }
            if (match is null) return;
            _ruleRoot.SelectedItem = match;
        }
        _refreshingRules = true;
        try
        {
            // The same node can be the end of both branches. Keep the chosen occurrence,
            // not the first matching node in the list (which may belong to the opposite path).
            if (_ruleRows.SelectedItem is not ListBoxItem { Tag: GraphRuleProjection.Step chosen } || chosen.Node != id)
                _ruleRows.SelectedItem = _ruleRows.Items.OfType<ListBoxItem>().FirstOrDefault(r =>
                    r.Tag is GraphRuleProjection.Step step && step.Node == id);
        }
        finally { _refreshingRules = false; RefreshRuleActions(); }
    }

    /// <summary>Select the actual event, including one outside the previous owner's filter.</summary>
    private bool RevealRuleRoot(Guid entry, bool scopeToOwner = false)
    {
        if (_draft.Find(entry) is null || !OutlineEntries().Any(e => e.EntryNodeId == entry)) return false;
        ShowRules(true);
        var owners = SceneGraphDraft.ObjectRuleOwners(_draft.Document);
        Guid? owner = owners.TryGetValue(entry, out var exact) ? exact : null;
        if (scopeToOwner || !_ruleRoot.Items.OfType<Choice>().Any(c => c.Id == entry))
            _ruleOwnerFilter.SelectedItem = _ruleOwnerFilter.Items.OfType<RuleOwnerOption>()
                .FirstOrDefault(c => owner.HasValue ? c.Owner == owner : c.Unowned) ?? _ruleOwnerFilter.Items.OfType<RuleOwnerOption>().FirstOrDefault();
        ResetStepFilters();
        var root = _ruleRoot.Items.OfType<Choice>().FirstOrDefault(c => c.Id == entry);
        if (root is null) return false;
        _ruleRoot.SelectedItem = root;
        RefreshRules();
        return true;
    }

    /// <summary>Describe the actual first destination of each authored output, including an intentionally empty output.</summary>
    private (string Port, Guid? Target, string Caption)[] RuleOutcomes(GraphDocument document, GraphNode condition,
        Dictionary<ForgeSceneEntity, SceneAnimationLibrary?> animationReads)
    {
        return new[] { "true", "false" }.Select(port =>
        {
            var links = document.Connections.Where(edge => edge.FromNodeId == condition.Id && edge.FromPortId == port).ToArray();
            string title = (port == "true" ? ProjectItems.L("Да", "Yes") : ProjectItems.L("Нет", "No")) + " → ";
            if (links.Length == 0) return (port, (Guid?)null, title + ProjectItems.L("Нет дальнейшего действия", "No further action"));
            if (links.Length != 1) return (port, (Guid?)null, title + ProjectItems.L("Несколько связей — проверьте граф", "Multiple connections — check the graph"));
            Guid target = links[0].ToNodeId;
            var node = _draft.Find(target);
            return node is null ? (port, (Guid?)null, title + T("RuleMissing")) :
                (port, (Guid?)target, title + RuleCaption(node, animationReads));
        }).ToArray();
    }

    /// <summary>Use the existing rule list and inspector to follow a chosen outcome. The link never modifies the graph.</summary>
    private Control BuildRuleOutcomeLinks(GraphDocument document, GraphNode condition,
        Dictionary<ForgeSceneEntity, SceneAnimationLibrary?> animationReads)
    {
        var panel = new StackPanel { Spacing = 2 };
        foreach (var outcome in RuleOutcomes(document, condition, animationReads))
        {
            var label = Label(outcome.Caption);
            label.FontSize = 11;
            label.MaxLines = 2; label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.Foreground = Brush.Parse(outcome.Port == "true" ? "#A2D8C6" : "#E3A7AD");
            if (outcome.Target is not Guid target)
            {
                label.Name = "RuleOutcomeEmpty"; panel.Children.Add(label); continue;
            }
            var link = new Button { Name = "RuleOutcomeLink", Tag = target, Content = label,
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Left,
                Padding = new Thickness(5, 3), MinHeight = 24 };
            ToolTip.SetTip(link, outcome.Caption + "\n" + ProjectItems.L("Показать этот шаг в правиле и его параметры", "Show this step in the rule and its properties"));
            link.Click += (_, args) =>
            {
                args.Handled = true;
                if (!ReferenceEquals(document, _draft.Document) || _draft.Find(target) is null) return;
                // The user explicitly navigated: remove filters that might hide this exact occurrence.
                ResetStepFilters();
                var row = _ruleRows.Items.OfType<ListBoxItem>().FirstOrDefault(item =>
                    item.Tag is GraphRuleProjection.Step step && step.Parent == condition.Id &&
                    step.Port == outcome.Port && step.Node == target);
                if (row is null) return;
                _ruleRows.SelectedItem = row;
                if (_ruleRows.SelectedIndex >= 0) _ruleRows.ScrollIntoView(_ruleRows.SelectedIndex);
            };
            panel.Children.Add(link);
        }
        return panel;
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

    /// <summary>Show the exact owner's authored sprite (or atlas frame) without creating temporary assets.</summary>
    private void RefreshRuleOwnerPreview(Guid? owner)
    {
        if(owner==_rulePreviewOwner)return;
        _rulePreviewOwner=owner;_ruleOwnerPreview.Source=null;_ruleOwnerPreview.IsVisible=false;
        if(owner is not Guid id||_scene.Entities.FirstOrDefault(e=>e.Id==id) is not {} entity||
            ForgeSceneSprite2D.ReadAssetPath(entity) is not string path)return;
        try
        {
            _objectImages??=new ProjectBitmapCache(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_project.ProjectFilePath))!,33554432);
            if(_objectImages.Get(path) is not {} bitmap)return;
            var region=SceneSpriteRegion.Displayed(entity);
            if(SceneSpriteRegion.Pixels(bitmap,region) is null)return;
            _ruleOwnerPreview.Source=SceneSpriteRegion.Image(bitmap,region);_ruleOwnerPreview.IsVisible=true;
        }
        catch(Exception error){ToolTip.SetTip(_ruleOwnerPreview,error.Message);}
    }

    /// <summary>Use an explicit event owner or an exact selected object, never an arbitrary first object.</summary>
    private Guid? CurrentRuleOwner()
    {
        var owners=SceneGraphDraft.ObjectRuleOwners(_draft.Document);
        Guid? owner=(_ruleRoot.SelectedItem is Choice root&&owners.TryGetValue(root.Id,out var id))?id:
            (_ruleOwnerFilter.SelectedItem as RuleOwnerOption)?.Owner;
        return owner is Guid exact&&_scene.Entities.Any(e=>e.Id==exact)?exact:null;
    }

    /// <summary>Open the same validated creation flow with the current exact object and requested catalogue.</summary>
    private async Task OpenRuleCatalogAsync(ObjectScriptStart start)
    {
        try
        {
            if(CurrentRuleOwner() is Guid owner)await ObjectScriptsAsync(owner,start);
        }
        catch(Exception error){_status.Text=error.Message;}
    }

    /// <summary>Count compatible templates once for the current graph revision and exact owner.</summary>
    private void RefreshRuleCatalogShortcuts(Guid? owner,GraphDocument document)
    {
        if(ReferenceEquals(document,_ruleCatalogDocument)&&owner==_ruleCatalogOwner)return;
        _ruleCatalogDocument=document;_ruleCatalogOwner=owner;
        int rules=0,mechanics=0;
        if(owner is Guid exact)
        {
            // A malformed draft must remain browsable even if a catalogue cannot inspect it.
            try{rules=GraphRuleRecipeCatalog.Compatible(_draft,exact,allowNewParameter:true).Length;}
            catch(Exception error){_status.Text=error.Message;}
            try{mechanics=GraphMechanicRecipeCatalog.Compatible(_draft,exact).Length;}
            catch(Exception error){_status.Text=error.Message;}
        }
        _ruleRecipeShortcut.Content=T("RuleRecipes")+" ("+rules+")";
        _ruleMechanicShortcut.Content=T("MechanicRecipes")+" ("+mechanics+")";
        _ruleRecipeShortcut.IsEnabled=rules>0;
        _ruleMechanicShortcut.IsEnabled=mechanics>0;
        ToolTip.SetTip(_ruleRecipeShortcut,T(owner is null?"RuleCatalogSelectOwner":rules==0?"RuleCatalogNoCompatible":"RuleCatalogReady"));
        ToolTip.SetTip(_ruleMechanicShortcut,T(owner is null?"RuleCatalogSelectOwner":mechanics==0?"RuleCatalogNoCompatible":"RuleCatalogReady"));
    }

    private void RefreshRules()
    {
        if (_rulesPanel?.IsVisible != true || _refreshingRules) return;
        var document = _draft.Document;
        string query = _ruleFilter.Text?.Trim() ?? "";
        var selectedRoot = (_ruleRoot.SelectedItem as Choice)?.Id ?? Guid.Empty;
        var previousStep = (_ruleRows.SelectedItem as ListBoxItem)?.Tag as GraphRuleProjection.Step;
        var previousEntry = _ruleEntry;
        var scope=_ruleOwnerFilter.SelectedItem as RuleOwnerOption;
        Guid? selectedOwner=scope?.Owner;bool unowned=scope?.Unowned==true;
        bool changedDocument=!ReferenceEquals(document,_ruleDocument);
        if(_shownStepFilter==_stepFilter.SelectedIndex && _shownTarget==_targetFilter && !changedDocument&&selectedRoot==_ruleEntry&&query==_ruleQuery&&selectedOwner==_ruleOwnerId&&unowned==_ruleUnowned)return;
        _refreshingRules = true;
        try
        {
            var animationReads = new Dictionary<ForgeSceneEntity, SceneAnimationLibrary?>();
            var ruleOwners=SceneGraphDraft.ObjectRuleOwners(document);
            var entities=_scene.Entities.ToDictionary(e=>e.Id);
            string OwnerName(Guid id,bool full)=> (entities.TryGetValue(id,out var entity)?entity.Name:T("GraphMissing"))+
                " ["+(full?id.ToString("D"):id.ToString("N")[..8])+"]"+
                (entities.TryGetValue(id,out var present)&&!present.Enabled?" · "+T("GraphDependencyStatusDisabled"):"");
            if(changedDocument)
            {
                var ownerCounts=ruleOwners.Values.GroupBy(id=>id).ToDictionary(group=>group.Key,group=>group.Count());
                var choices=new[]{new RuleOwnerOption(null,false,T("RuleOwnerAll")),new RuleOwnerOption(null,true,T("RuleOwnerUnowned"))}
                    .Concat(entities.Keys.Concat(ruleOwners.Values).Distinct().OrderBy(id=>entities.GetValueOrDefault(id)?.Name??"",StringComparer.CurrentCultureIgnoreCase).ThenBy(id=>id)
                    .Select(id=>new RuleOwnerOption(id,false,OwnerName(id,true)+" · "+ownerCounts.GetValueOrDefault(id)))).ToArray();
                _ruleOwnerFilter.ItemsSource=choices;
                _ruleOwnerFilter.SelectedItem=choices.FirstOrDefault(c=>c.Owner==selectedOwner&&c.Unowned==unowned)??choices[0];
                scope=_ruleOwnerFilter.SelectedItem as RuleOwnerOption;selectedOwner=scope?.Owner;unowned=scope?.Unowned==true;
            }
            if(changedDocument||selectedOwner!=_ruleOwnerId||unowned!=_ruleUnowned)
            {
                var roots=OutlineEntries().Where(e=>_draft.Find(e.EntryNodeId) is not null&&
                    (unowned?!ruleOwners.ContainsKey(e.EntryNodeId):selectedOwner is not Guid owner||ruleOwners.TryGetValue(e.EntryNodeId,out var own)&&own==owner))
                    .Select(e=>new Choice(e.EntryNodeId,(ruleOwners.TryGetValue(e.EntryNodeId,out var rootOwner)?OwnerName(rootOwner,false)+" · ":"")+
                        RuleCaption(_draft.Find(e.EntryNodeId)!,animationReads)+" ["+e.EntryNodeId.ToString("N")[..8]+"]")).ToArray();
                _ruleRoot.ItemsSource = roots;
                int previous = Array.FindIndex(roots, r => r.Id == selectedRoot);
                if (previous < 0 && _selected is Guid id)
                    previous = Array.FindIndex(roots, r => GraphRuleProjection.Read(document, r.Id).Any(s => s.Node == id));
                _ruleRoot.SelectedIndex = roots.Length == 0 ? -1 : Math.Max(0, previous);
                selectedRoot = (_ruleRoot.SelectedItem as Choice)?.Id ?? Guid.Empty;
            }
            var words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            _resetSteps.IsVisible = HasRuleFilters;
            _targetChip.IsVisible = _targetFilter.HasValue;
            if (_targetFilter is Guid currentTarget)
                _targetChip.Content = "×  " + OwnerName(currentTarget,false);
            var rows = new List<ListBoxItem>();
            var owners = SceneGraphDraft.ParameterOwners(document);
            Guid? contextOwner=selectedRoot!=Guid.Empty&&ruleOwners.TryGetValue(selectedRoot,out var explicitOwner)?explicitOwner:null;
            _ruleContext.Text=contextOwner is Guid contextId?T("GraphDependencyKindOwner")+": "+OwnerName(contextId,true)
                :selectedOwner is Guid selectedId?T("RuleOwnerNoRules")+": "+OwnerName(selectedId,true)
                :selectedRoot!=Guid.Empty?T("RuleOwnerUnowned"):T("RuleNone");
            RefreshRuleOwnerPreview(contextOwner??selectedOwner);
            RefreshRuleCatalogShortcuts((contextOwner??selectedOwner) is Guid catalogOwner&&entities.ContainsKey(catalogOwner)?catalogOwner:null,document);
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
                    var variables = node is null ? Array.Empty<Guid>() : SceneGraphDraft.VariableReferences(node).Select(v=>v.Id).Distinct().ToArray();
                    Guid[] targets = node is null ? [] : LinkedEntities(node).Concat(ruleOwners.TryGetValue(node.Id,out var ownerId)?new[]{ownerId}:Array.Empty<Guid>()).Concat(variables
                        .Where(owners.ContainsKey).Select(v => owners[v].Entity)).Distinct().ToArray();
                    if (!StepMatchesFilter(step,targets,variables,entities)) continue;
                    string targetNames = string.Join(", ",targets.Select(id=>OwnerName(id,false)));
                    string identities = step.Node.ToString("D") + " " + string.Join(" ", targets.Concat(variables).Select(id => id.ToString("D")));
                    if (words.Length > 0)
                    {
                        string names = string.Join(" ",variables.Select(v=>_draft.VariableNameForNode(step.Node,v)));
                        string corpus = caption+" "+targetNames+" "+identities+" "+names+" "+node?.NodeTypeId;
                        if (!words.All(w => ContainsPaletteTerm(corpus,w))) continue;
                    }
                    var heading = route + T(kind);
                    var tone = step.Kind is GraphRuleProjection.StepKind.Entry or GraphRuleProjection.StepKind.Condition ? "#FFC070" :
                        step.Port == "false" ? "#E3A7AD" : step.Port == "true" ? "#A2D8C6" : "#BAC5D6";
                    var headingText = Label(heading, true);
                    headingText.FontSize = 11; headingText.Foreground = Brush.Parse(tone);
                    var detail = Label(caption.Length > heading.Length ? caption[(heading.Length + 3)..] : "");
                    detail.IsVisible = detail.Text?.Length > 0;
                    var content = new StackPanel { Spacing = 3, Children = { headingText, detail } };
                    if (targets.Length > 0)
                        content.Children.Add(BuildRuleTargetLinks(targets, id => OwnerName(id,false), entities));
                    if (step.Kind == GraphRuleProjection.StepKind.Condition && node is not null)
                        content.Children.Add(BuildRuleOutcomeLinks(document, node, animationReads));
                    var body = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 4 };
                    body.Children.Add(content);
                    if (node is not null)
                    {
                        var jump = BuildStepJump(step.Node, document);
                        Grid.SetColumn(jump,1);
                        body.Children.Add(jump);
                    }
                    var card = new Border { Child = body, Background = Brush.Parse("#232A35"),
                        BorderBrush = Brush.Parse(tone), BorderThickness = new Thickness(2,0,0,0),
                        CornerRadius = new CornerRadius(4), Padding = new Thickness(8,5),
                        Margin = new Thickness(Math.Min(6, step.Depth) * 14, 2, 4, 2) };
                    var row = new ListBoxItem { Content = card, Tag = step, IsEnabled = node is not null,
                        HorizontalContentAlignment = HorizontalAlignment.Stretch };
                    ToolTip.SetTip(row, caption + " " + targetNames + "\n" + identities);
                    rows.Add(row);
                }
            if (rows.Count == 0) rows.Add(new ListBoxItem { Content = Label(T("RuleNone")), IsEnabled = false });
            _shownStepFilter = _stepFilter.SelectedIndex; _shownTarget = _targetFilter;
            _ruleDocument = document; _ruleEntry = selectedRoot; _ruleQuery = query;
            _ruleOwnerId=selectedOwner;_ruleUnowned=unowned;
            _ruleRows.ItemsSource = rows;
            UpdateRulePosition();
            _ruleRows.SelectedItem = previousEntry == selectedRoot && previousStep?.Node == _selected
                ? rows.FirstOrDefault(r => Equals(r.Tag, previousStep)) ?? rows.FirstOrDefault(r => r.Tag is GraphRuleProjection.Step s && s.Node == _selected)
                : rows.FirstOrDefault(r => r.Tag is GraphRuleProjection.Step s && s.Node == _selected);
        }
        finally { _refreshingRules = false; RefreshRuleActions(); }
    }
}
