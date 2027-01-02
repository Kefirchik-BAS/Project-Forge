using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;
using ProjectForge.GameSdk;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Scene-scoped node editor. A draft can be incomplete, but Save only publishes compiled graphs.</summary>
internal sealed partial class GraphEditorWindow : Window
{
    private double NodeWidth(string type, Guid id = default) => _workspace.Style(type, id).Width;
    private double NodeHeight(string type, Guid id = default)
    {
        var layout = _workspace.Layout(type);
        int rows = Math.Max(layout.Count(p => p.EndsWith(":left", StringComparison.Ordinal)),
            layout.Count(p => p.EndsWith(":right", StringComparison.Ordinal)));
        return Math.Max(_workspace.Style(type, id).Height, 100 + 24 * rows);
    }
    private readonly SceneGraphDraft _draft;
    private readonly GraphDocument _baseline;
    private Action? _refreshFunctionPalette;
    private GraphWorkspacePreferences _workspace = GraphWorkspacePreferences.Load();
    private readonly ForgeProjectManifest _project;
    private readonly ForgeSceneManifest _scene;
    private readonly ForgeSceneManifest[] _targets;
    private readonly string? _digest;
    private KeyOption[]? _audioOptions;
    private readonly Canvas _canvas = new() { Background = BuildStudioGraphGrid() };
    private readonly ScrollViewer _scroll;
    private readonly LayoutTransformControl _canvasLayout;
    private double _zoom=1;
    private Button? _frameSelection;
    private Control? _studioZoomBar;
    private readonly TextBlock _zoomText=new() { Name="GraphZoomValue",Text="100%",VerticalAlignment=VerticalAlignment.Center,
        HorizontalAlignment=HorizontalAlignment.Center,Margin=new Thickness(3,0) };
    private readonly TreeView _outline = new() { Height = 180 };
    private bool _refreshingOutline;
    private readonly StackPanel _inspector = new() { Spacing = 8 };
    private readonly ComboBox _cameraZone = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _insertCameraZone;
    private readonly ComboBox _variablePicker = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBox _variableName = new() { Name="GraphVariableNameField", MaxLength = 80 };
    private readonly TextBox _variableInitial = new() { Name="GraphVariableInitialField", Text = "0" };
    private readonly TextBlock _status = new() { Name="GraphStudioStatus", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
    private readonly TextBox _findText = new() { Name = "FindGraphNodeText", MaxLength = 120 };
    private readonly ComboBox _findResults = new() { Name = "FindGraphNodeResults", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _findNode;
    private Button? _findGroup;
    private string _finderQuery = "";
    private int _finderScope;
    private readonly ComboBox _findScope = new() { Name = "GraphSearchScope", HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _matchCount = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly List<Guid> _backNodes = new(), _forwardNodes = new();
    private Action? _refreshInsertConnection;

    /// <summary>Report the current position even after a filter removes every match.</summary>
    private void UpdateMatchCount()
    {
        _findNode.IsEnabled = _findResults.SelectedItem is Choice;
        _matchCount.Text = $"{_findResults.SelectedIndex + 1} / {_findResults.ItemCount}";
        if (_findGroup is not null)
        {
            _findGroup.IsEnabled = (_finderQuery.Length != 0 || _finderScope > 0) && _findResults.ItemCount > 1;
            _findGroup.Content = EditorLocalization.Format("GraphFindSelectResults", _findResults.ItemCount);
        }
    }

    /// <summary>Show the exact incoming and outgoing endpoints of the selected node without editing the graph.</summary>
    private void BuildConnectedNodeNavigation(GraphNode node)
    {
        var links = _draft.Document.Connections
            .Where(edge => edge.FromNodeId == node.Id || edge.ToNodeId == node.Id)
            .Select(edge =>
            {
                bool outgoing = edge.FromNodeId == node.Id;
                Guid otherId = outgoing ? edge.ToNodeId : edge.FromNodeId;
                var other = _draft.Find(otherId);
                if (other is null) return null;
                string ports = PortLabel(edge.FromPortId) + " → " + PortLabel(edge.ToPortId);
                string direction = T(outgoing ? "GraphLinkOutgoing" : "GraphLinkIncoming");
                return new Choice(otherId, direction + " · " + NodeLabel(other.NodeTypeId) +
                    " · " + ports + " [" + otherId.ToString("D")[..8] + "]");
            }).OfType<Choice>().ToArray();
        if (links.Length == 0) return;
        var picker = new ComboBox { Name = "GraphConnectedNodePicker", ItemsSource = links,
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var go = MakeButton("GraphConnectedNodeGo", () =>
        {
            if (picker.SelectedItem is Choice choice && _draft.Find(choice.Id) is not null &&
                _draft.Document.Connections.Any(edge =>
                    edge.FromNodeId == node.Id && edge.ToNodeId == choice.Id ||
                    edge.ToNodeId == node.Id && edge.FromNodeId == choice.Id))
            { _armed = null; FocusNode(choice.Id); }
        });
        go.Name = "GraphConnectedNodeGo";
        void UpdateSelection()
        {
            go.IsEnabled = picker.SelectedItem is Choice;
            ToolTip.SetTip(picker, picker.SelectedItem is Choice choice
                ? choice.Label + "\n" + choice.Id.ToString("D") : null);
        }
        picker.SelectionChanged += (_, _) => UpdateSelection();
        UpdateSelection();
        var before = MakeButton("GraphSelectUpstream", () => SelectConnectedGroup(node.Id, false));
        before.Name = "GraphSelectUpstreamButton";
        before.IsEnabled = _draft.Document.Connections.Any(edge => edge.ToNodeId == node.Id && edge.FromNodeId != node.Id);
        var after = MakeButton("GraphSelectDownstream", () => SelectConnectedGroup(node.Id, true));
        after.Name = "GraphSelectDownstreamButton";
        after.IsEnabled = _draft.Document.Connections.Any(edge => edge.FromNodeId == node.Id && edge.ToNodeId != node.Id);
        ToolTip.SetTip(before, T("GraphSelectConnectedHelp"));
        ToolTip.SetTip(after, T("GraphSelectConnectedHelp"));
        _inspector.Children.Add(new Expander { Name = "GraphConnectedNodes",
            Header = EditorLocalization.Format("GraphConnectedNodes", links.Length),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Content = new StackPanel { Spacing = 4, Children = { picker, go, before, after } } });
    }

    /// <summary>Choose the current node and every reachable predecessor or successor, following authored edges once.</summary>
    private void SelectConnectedGroup(Guid id, bool downstream)
    {
        if (_selected != id || _groupNodes.Count > 1 || _draft.Find(id) is null) return;
        var live = _draft.Document.Nodes.Select(node => node.Id).ToHashSet();
        var adjacent = _draft.Document.Connections.Where(edge => live.Contains(edge.FromNodeId) && live.Contains(edge.ToNodeId))
            .ToLookup(edge => downstream ? edge.FromNodeId : edge.ToNodeId,
                edge => downstream ? edge.ToNodeId : edge.FromNodeId);
        HashSet<Guid> seen = [id];
        Queue<Guid> pending = new();
        pending.Enqueue(id);
        while (pending.TryDequeue(out Guid current))
            foreach (Guid next in adjacent[current])
                if (seen.Add(next)) pending.Enqueue(next);
        SelectCardGroup(_draft.Document.Nodes.Where(node => seen.Contains(node.Id)).Select(node => node.Id).ToArray(), id);
    }

    /// <summary>Visit the highlighted result first, then wrap in either direction.</summary>
    private void StepMatch(int direction)
    {
        int count = _findResults.ItemCount;
        if (count == 0) return;
        if (_findResults.SelectedItem is Choice current && current.Id == _selected)
            _findResults.SelectedIndex = (_findResults.SelectedIndex + direction + count) % count;
        else if (direction < 0 && _findResults.SelectedIndex == 0)
            _findResults.SelectedIndex = count - 1;
        if (_findResults.SelectedItem is Choice result) { _armed = null; FocusNode(result.Id); }
    }

    /// <summary>Keep only recent destinations in this editor window.</summary>
    private void RememberNode(List<Guid> history)
    {
        if (_selected is not Guid id || _draft.Find(id) is null || (history.Count > 0 && history[^1] == id)) return;
        if (history.Count >= 64) history.RemoveAt(0);
        history.Add(id);
    }

    /// <summary>Ignore deleted destinations and preserve the draft undo stack.</summary>
    private void NavigateHistory(List<Guid> from, List<Guid> to)
    {
        while (from.Count > 0)
        {
            var id = from[^1];
            from.RemoveAt(from.Count - 1);
            if (id == _selected || _draft.Find(id) is null) continue;
            RememberNode(to);
            _armed = null;
            RevealNode(id);
            return;
        }
    }
    private readonly Button _undo, _redo, _delete, _duplicate, _disconnect, _save;
    private readonly Dictionary<Guid, Border> _cards = new();
    private readonly Dictionary<Guid, IBrush> _cardOutlines = new();
    private readonly List<GraphWire> _lines = new();
    private bool _curvedWires = true;
    private bool _readySoundImportBusy;
    private Guid? _selected;
    private (Guid Id, string Port)? _armed;
    private double _originX, _originY;
    private bool _saving;
    private sealed record Choice(Guid Id, string Label) { public override string ToString() => Label; }
    private sealed record KeyOption(string Key, string Label) { public override string ToString() => Label; }

    /// <summary>Localize a registered endpoint independently of its stable stored name.</summary>
    private static string EndpointLabel(string name,GraphIntEndpointDirection direction)
        =>GraphIntEndpointCatalog.Describe(name,direction) is { } endpoint?T(endpoint.LabelKey):T("GraphMissing");

    /// <summary>Show the full entity identity even when several user behaviours share their display name or UUID prefix.</summary>
    private static string BehaviourTargetLabel(ForgeSceneEntity entity) =>
        PortalRepairWindow.Destination.Safe(entity.Name)+" · "+entity.Id.ToString("D");

    /// <summary>Keep full target IDs readable in the inspector and available on hover when the panel is narrow.</summary>
    private static ComboBox BehaviourTargetPicker(string name,IEnumerable<ForgeSceneEntity> entities,GraphNode node)
    {
        var choices=entities.Select(e=>new Choice(e.Id,BehaviourTargetLabel(e))).ToArray();
        var picker=new ComboBox {Name=name,ItemsSource=choices,HorizontalAlignment=HorizontalAlignment.Stretch,
            SelectedIndex=Array.FindIndex(choices,c=>c.Id==SceneGraphDraft.ReadId(node,"entity_id")),
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<Choice>((choice,_)=>
                choice is null?null:new TextBlock{Text=choice.Label,TextWrapping=TextWrapping.Wrap})};
        void UpdateTip()=>ToolTip.SetTip(picker,(picker.SelectedItem as Choice)?.Label);
        picker.SelectionChanged+=(_,_)=>UpdateTip();UpdateTip();return picker;
    }

    /// <summary>Populate only available exact source endpoints; duplicate event subscriptions are not offered.</summary>
    private ComboBox BehaviourEndpointPicker(ComboBox source,GraphNode node,IReadOnlyDictionary<Guid,string> kinds,GraphIntEndpointDirection direction)
    {
        var picker=new ComboBox {Name=direction==GraphIntEndpointDirection.Command?"GraphSignalEndpoint":"GraphBehaviourEventEndpoint",HorizontalAlignment=HorizontalAlignment.Stretch};
        void Refresh(bool initial)
        {
            string? before=initial?SceneGraphDraft.ReadValue(node,"signal"):(picker.SelectedItem as KeyOption)?.Key;
            var options=source.SelectedItem is Choice choice&&kinds.TryGetValue(choice.Id,out var mode)?
                GraphIntEndpointCatalog.ForBehaviour(mode,direction).Where(e=>direction==GraphIntEndpointDirection.Command||
                    !_draft.BehaviourEventUsed(choice.Id,e.Id,node.Id)).Select(e=>new KeyOption(e.Id,T(e.LabelKey))).ToArray():[];
            picker.ItemsSource=options;
            int index=Array.FindIndex(options,o=>o.Key==before);
            picker.SelectedIndex=index>=0?index:!initial&&options.Length>0?0:-1;
            UpdateTip();
        }
        void UpdateTip()=>ToolTip.SetTip(picker,picker.SelectedItem is KeyOption endpoint?endpoint.Label+"\n"+endpoint.Key:null);
        picker.SelectionChanged+=(_,_)=>UpdateTip();Refresh(true);source.SelectionChanged+=(_,_)=>Refresh(false);
        return picker;
    }

    /// <summary>Builds a scrollable canvas and a separate property panel; no disk writes occur during editing.</summary>
    internal GraphEditorWindow(ForgeProjectManifest project, ForgeSceneManifest scene, SceneGraphSource? source, ForgeSceneManifest[]? catalog = null, Guid? attachTrigger = null, int scriptRecipe = 0, Guid? initialNode = null, InteractionScriptSettings? interaction = null, bool allowSceneSwitch = true, GraphSession? session = null, CollectibleScriptSettings? collectible = null, ObjectiveGateSettings? objective = null, QuestTurnInSettings? quest = null, LockedPortalSettings? lockedPortal = null, SharedSwitchSettings? sharedSwitch = null, CompositeGateSettings? compositeGate = null, ProgressZoneSettings? progressZone = null, TimedActivationSettings? timedActivation = null, StagedConversationSettings? stagedConversation = null, BranchConversationSettings? branchConversation = null, ChoicePortalSettings? choicePortal = null,CraftingSettings? crafting=null,StorageTransferSettings? storageTransfer=null)
    {
        _project = project; _scene = scene; _digest = source?.Digest; _clipboardSession = session;
        var colliders = ProjectService.GraphColliderTargets(scene);
        var triggers = colliders.Triggers;
        _targets = (catalog ?? []).Where(level => level.SceneId != scene.SceneId).ToArray();
        var targetIds = ProjectService.GraphSceneTargets(scene, _targets);
        var entities = ProjectService.GraphEntities(scene);
        var hudButtons = ProjectService.GraphButtons(scene);
        var hudElements = ProjectService.GraphHudElements(scene);
        var hudTexts = ProjectService.GraphHudTexts(scene);
        var behaviourKinds = ProjectService.GraphBehaviourKinds(scene);
        var animationTargets = ProjectService.GraphAnimationTargets(scene);
        var animations = animationTargets.Animations;
        var animationClips = animationTargets.Clips;
        var animationMarkers = animationTargets.Markers;
        var dynamicBodies = colliders.Dynamic;
        var solidBodies = colliders.Solid;
        var angularBodies = colliders.Angular;
        var transformTargets = ProjectService.GraphTransformTargets(scene);
        var sceneLights = ProjectService.GraphLights(scene);
        var sceneEmitters = ProjectService.GraphEmitters(scene);
        var sceneObjects3D = ProjectService.GraphObjects3D(scene);
        var dynamicBodies3D = ProjectService.GraphDynamicBodies3D(scene);
        var physicalBodies3D = ProjectService.GraphPhysicalBodies3D(scene);
        var positionTargets3D=ProjectService.GraphPositionTargets3D(scene);
        var restored = session?.Find(scene.SceneId);
        _draft = restored?.Draft ?? (source is null ? SceneGraphDraft.Create(scene.Name, triggers, targetIds, entities, hudButtons, hudElements, animations, animationClips, dynamicBodies, solidBodies, angularBodies, transformTargets, sceneLights, sceneEmitters, sceneObjects3D, dynamicBodies3D, physicalBodies3D, positionTargets3D, animationMarkers, hudTexts, behaviourKinds, explicitEnd:false,nativeSensors:colliders.NativeSensors) : new(source.Document, triggers, targetIds, entities, hudButtons, hudElements, animations, animationClips, dynamicBodies, solidBodies, angularBodies, transformTargets, sceneLights, sceneEmitters, sceneObjects3D, dynamicBodies3D, physicalBodies3D, positionTargets3D, animationMarkers, hudTexts, behaviourKinds,colliders.NativeSensors));
        _draft.SetDestructionTargets(ProjectService.GraphDestructionTargets(scene));
        // An unopened graph starts clean; recipe insertion below is an authored draft change.
        _baseline = restored?.Baseline ?? _draft.Document;
        Title = T("GraphEditor") + " · " + scene.Name;
        Width = 1320; Height = 750; MinWidth = 780; MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        _canvasLayout=new LayoutTransformControl { Child=_canvas,HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top };
        _scroll = new ScrollViewer
        {
            Name="GraphCanvasScroll", Focusable = true,
            Content = _canvasLayout,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto
        };
        InstallGraphGestures();
        var root = new Grid { Margin = new Thickness(8), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 5 };
        var creation = new WrapPanel { Name="StudioCreationBar", IsVisible=_workspace.ShowCreationBar };
        var advanced = new WrapPanel { Name="StudioCanvasBar", IsVisible=_workspace.ShowCanvasBar };
        var toolbar = new WrapPanel { Orientation = Orientation.Horizontal };
        var palette = new WrapPanel { Orientation = Orientation.Horizontal };
        var category = new ComboBox { Name="GraphPaletteCategory", ItemsSource = PaletteCategories.Select(T).ToArray(),
            SelectedIndex = 0, MinWidth=130, Margin=new Thickness(0,0,8,3) };
        var paletteSearch = new TextBox { Name="GraphPaletteSearch", PlaceholderText=T("GraphPaletteSearch"),
            Width=176, MaxLength=100, Margin=new Thickness(0,0,8,3) };
        var choice = new ComboBox { Name="GraphPaletteType", MinWidth=195, MaxWidth=300, Margin=new Thickness(0,0,8,3) };
        ToolTip.SetTip(paletteSearch, T("GraphQuickAddHelp"));
        var add = MakeButton("GraphAddNode", () =>
        {
            if (choice.SelectedItem is PaletteChoice selected)
                TryEdit(() => AddPaletteChoice(selected, _scroll.Offset.X / _zoom - _originX + 30,
                    _scroll.Offset.Y / _zoom - _originY + 30));
        });
        add.Name="GraphPaletteAdd";
        var passport = MakeButton("GraphPalettePassport", async () =>
        {
            if (choice.SelectedItem is PaletteChoice selected) await ShowNodePassportAsync(selected);
        });
        passport.Name = "GraphPalettePassport";
        var insert = MakeButton("GraphInsertConnection", () => TryEdit(() =>
        {
            if (_armed is not { } output || choice.SelectedItem is not PaletteChoice selected ||
                !_draft.CanInsertOnConnection(output.Id, output.Port, selected.Type))
                throw new InvalidOperationException(T("GraphInsertConnectionUnavailable"));
            var edge = _draft.Document.Connections.Single(e => e.FromNodeId == output.Id && e.FromPortId == output.Port);
            var from = _draft.Find(output.Id)!;
            var to = _draft.Find(edge.ToNodeId)!;
            double width = NodeWidth(selected.Type), height = Math.Max(260, NodeHeight(selected.Type));
            if (selected.Function is { } function)
            {
                var preview = new GraphNode { Id = Guid.Empty, NodeTypeId = GraphNodeTypes.CallFunction, NodeVersion = 1,
                    Position = new GraphPosition { X = 0, Y = 0 },
                    Properties = new() { ["function_id"] = System.Text.Json.JsonSerializer.SerializeToElement(function.Id) },
                    Ports = GraphNodeTypes.Ports(GraphNodeTypes.CallFunction) };
                height = MeasureCard(preview, width, height).Height;
            }
            var position = FindFreePosition((from.Position.X + to.Position.X) / 2,
                (from.Position.Y + to.Position.Y) / 2, width, height);
            var id = _draft.InsertOnConnection(output.Id, output.Port, selected.Type,
                position.X, position.Y, selected.Function?.Id);
            _armed = null; Refresh(); FocusNode(id);
            _status.Text = T("GraphInsertConnectionDone");
        }));
        insert.Name = "GraphPaletteInsertConnection";
        ToolTip.SetTip(insert, T("GraphInsertConnectionHint"));
        void RefreshInsert() => insert.IsEnabled = _armed is { } output &&
            choice.SelectedItem is PaletteChoice selected && _draft.CanInsertOnConnection(output.Id, output.Port, selected.Type);
        _refreshInsertConnection = RefreshInsert;
        var paletteCount=new TextBlock { Name="GraphPaletteCount", VerticalAlignment=VerticalAlignment.Center, Margin=new Thickness(0,0,8,3) };
        void RefreshPalette(string? preferred=null,bool newQuery=false)
        {
            var previous=newQuery?null:choice.SelectedItem as PaletteChoice;
            var selected=preferred ?? previous?.Type;
            Guid? selectedFunction=preferred is null?previous?.Function?.Id:null;
            var results = PaletteChoices(category.SelectedIndex, paletteSearch.Text);
            choice.ItemsSource=results;
            var index=Array.FindIndex(results,item=>item.Type==selected&&item.Function?.Id==selectedFunction);
            choice.SelectedIndex=index>=0 ? index : results.Length>0 ? 0 : -1;
            add.IsEnabled=passport.IsEnabled=choice.SelectedItem is PaletteChoice;
            RefreshInsert();
            paletteCount.Text=EditorLocalization.Format("GraphPaletteCount",results.Length);
        }
        _refreshPaletteAfterFavorite=()=>RefreshPalette();
        category.SelectionChanged+=(_,_)=>RefreshPalette();
        paletteSearch.TextChanged+=(_,_)=>RefreshPalette(newQuery:true);
        choice.SelectionChanged+=(_,_)=>{
            add.IsEnabled=passport.IsEnabled=choice.SelectedItem is PaletteChoice;RefreshInsert();
            ToolTip.SetTip(choice,choice.SelectedItem is PaletteChoice selected?
                (selected.Function?.Description??GraphNodePurposeCatalog.Describe(selected.Type))+"\n"+FlowPurpose(selected.Type):null);
        };
        RefreshPalette(SceneGraphDraft.Types[2]);
        var paletteFunctions=_draft.Document.Functions;
        _refreshFunctionPalette=()=>
        {
            if(ReferenceEquals(paletteFunctions,_draft.Document.Functions))return;
            paletteFunctions=_draft.Document.Functions;RefreshPalette();
        };
        add.Classes.Add("primary");
        palette.Children.Add(category); palette.Children.Add(paletteSearch); palette.Children.Add(choice);
        palette.Children.Add(add); palette.Children.Add(passport); palette.Children.Add(insert); palette.Children.Add(paletteCount);
        var paletteSurface=StudioSurface(palette);
        paletteSurface.Name="StudioPaletteBar";
        paletteSurface.IsVisible=_workspace.ShowPaletteBar;
        var paletteToggle=StudioBarToggle("StudioPalette",paletteSurface);
        var creationToggle=StudioBarToggle("StudioCreation",creation);
        var toolsToggle=StudioBarToggle("GraphMoreTools",advanced);
        toolbar.Children.Add(paletteToggle);
        toolbar.Children.Add(creationToggle);
        toolbar.Children.Add(toolsToggle);
        var studioSettings=MakeButton("StudioConfigure", async () =>
        {
            var updated = await EditWorkspaceAsync(paletteSurface.IsVisible,creation.IsVisible,advanced.IsVisible);
            if (updated is null) return;
            try
            {
                updated.Save();
                _workspace = updated;
                paletteToggle.IsChecked=updated.ShowPaletteBar;
                creationToggle.IsChecked=updated.ShowCreationBar;
                toolsToggle.IsChecked=updated.ShowCanvasBar;
                RefreshPalette(); Refresh();
            }
            catch (Exception e) { _status.Text = e.Message; }
        });
        studioSettings.Name="StudioConfigure";
        ToolTip.SetTip(studioSettings,T("GraphWorkspaceSettings"));
        var eventShelf=MakeButton("EventShelf",async()=>await ShowEventShelfAsync());
        eventShelf.Name="UserEventCatalog";toolbar.Children.Add(eventShelf);
        toolbar.Children.Add(MakeButton("DialogueBoard", async () =>
        {
            var original=_draft.Document;
            Guid entry=default;
            var board=new DialogueBoardWindow(plan=>{
                if(!ReferenceEquals(original,_draft.Document))throw new InvalidOperationException(T("GraphVariableDropStale"));
                entry=_draft.InsertDialogue(plan);
            },project:_project);
            if(await board.ShowDialog<DialoguePlan?>(this) is null)return;
            _selected=entry;_groupNodes.Clear();Refresh();FocusNode(entry);
        }));
        creation.Children.Add(MakeButton("GraphRecipes", async () =>
        {
            var recipeSource=_draft.Document;
            var recipe = await SelectRecipeAsync();
            if (recipe is not { } settings) return;
            // Composite authoring also validates source and the actual destination after the modal.
            if(settings.SwitchPuzzle is not null||settings.TimedPuzzle is not null)
            {
                try
                {
                    await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
                    var current=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
                    if(!IsVisible||_saving||current?.Digest!=_digest||!ReferenceEquals(recipeSource,_draft.Document)){_status.Text=T("GraphSwitchPuzzleInvalid");return;}
                    if((settings.SwitchPuzzle?.Destination??settings.TimedPuzzle?.Destination) is Guid target)
                    {
                        var catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
                        if(!IsVisible||_saving||!ReferenceEquals(recipeSource,_draft.Document)||catalog.FirstOrDefault(l=>l.SceneId==target) is not {} latest||
                            _targets.FirstOrDefault(l=>l.SceneId==target) is not {} original||latest.SourceRevision!=original.SourceRevision)
                        {_status.Text=T("GraphSwitchPuzzleInvalid");return;}
                    }
                }
                catch(Exception error){_status.Text=error.Message;return;}
            }
            TryEdit(() =>
            {
                _selected = settings.TimedPuzzle is {} timedPuzzle ? _draft.InsertTimedPuzzle(_scene,timedPuzzle) :
                    settings.SwitchPuzzle is {} puzzle ? _draft.InsertSwitchPuzzle(_scene,puzzle) :
                    settings.DecorativeMotion is {} motion ? _draft.InsertDecorativeMotionRecipe(_scene,motion) :
                    settings.CollectionDelivery is {} delivery ? _draft.InsertCollectionDelivery(_scene,delivery) :
                    settings.CollectionObjective is {} objective ? _draft.InsertCollectionObjective(_scene,objective) :
                    settings.CollectibleGroup is {} group ? _draft.InsertCollectibleGroup(_scene,group) :
                    settings.Indicator is { } indicator ? _draft.InsertStateIndicatorRecipe(_scene,indicator) :
                    settings.ContactSound is { } sound ? _draft.InsertContactSoundRecipe(_scene,_project.Materials,sound) :
                    settings.Mission is { } mission ? _draft.InsertMissionHudRecipe(_scene, mission) :
                    settings.Consumable is { } consumable ? _draft.InsertConsumableRecipe(_scene, consumable) :
                    _draft.InsertRecipe(settings.Index, settings.Message, settings.Variable, settings.Threshold);
                _armed = null; Refresh(); if (_selected is Guid id) FocusNode(id);
            });
        }));
        // Existing mechanics expose contextual editors even with the creation shelf closed.
        AddDialogueTextButton(toolbar,creation);
        var addFunction=MakeButton("GraphAddFunction",()=>TryEdit(()=>AddLocalFunction()));
        addFunction.Name="GraphAddFunction"; creation.Children.Add(addFunction);
        var library=MakeButton("GraphFunctionLibrary",async ()=>await ImportProjectFunctionAsync());
        library.Name="GraphFunctionLibrary";creation.Children.Add(library);
        var hudEventsButton=MakeButton("GraphHudButtons",async ()=>await ShowHudButtonEventsAsync());
        hudEventsButton.Name="GraphHudButtons";ToolTip.SetTip(hudEventsButton,T("GraphHudButtonsHelp"));creation.Children.Add(hudEventsButton);
        var advisor=MakeButton("LocalAiGraphButton",ShowLocalAdvisorAsync);
        advisor.Name="GraphLocalAiButton";
        ToolTip.SetTip(advisor,T("LocalAiGraphHelp"));
        creation.Children.Add(advisor);

        var scripts = MakeButton("GraphScripts", () => { });
        scripts.Name = "GraphScriptsButton";
        var scriptMenu = new ContextMenu();
        Closed += (_, _) => _objectImages?.Dispose();
        var objectScripts = new MenuItem { Name="GraphObjectScriptsMenu", Header = T("ObjScripts") };
        objectScripts.Click += async (_, _) =>
        {
            try { await ObjectScriptsAsync(null); }
            catch (Exception error) { _status.Text = error.Message; }
        };
        scriptMenu.Items.Add(objectScripts);
        var dependencies=new MenuItem{Name="GraphDependenciesMenu",Header=T("GraphDependencies")};
        dependencies.Click+=async (_,_)=>{
            try{await ShowGraphDependenciesAsync();}
            catch(Exception error){_status.Text=error.Message;}
        };
        scriptMenu.Items.Add(dependencies);
        var code = new MenuItem { Header = T("CodeTitle") };
        code.Click += async (_, _) =>
        {
            try { await new ProjectCodeWindow(_project).ShowDialog(this); }
            catch (Exception error) { _status.Text = error.Message; }
        };
        scriptMenu.Items.Add(code);
        var links = new MenuItem { Header = T("GraphBridgeLinks") };
        links.Click += async (_, _) => await ShowBridgeLinksAsync(null);
        scriptMenu.Items.Add(links);
        var sources = new MenuItem { Header = T("GraphSourceFiles") };
        var folder = System.IO.Path.GetDirectoryName(project.ProjectFilePath)!;
        sources.Click += async (_, _) =>
        {
            if (_saving) return;
            try
            {
                var files = await Task.Run(() => ProjectResourceCatalog.Scan(folder).Entries
                    .Where(e => e.Kind == ProjectResourceKind.Code).ToArray());
                if (!IsVisible || _saving) return;
                var picker = new Window { Title = T("GraphSourceFiles"), Width = 440, Height = 410,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner };
                var query = new TextBox { PlaceholderText = T("ResourceSearch") };
                var list = new ListBox { ItemsSource = files.Select(e => e.Name).ToArray() };
                var open = MakeButton("CodeOpen", () => { if (list.SelectedItem is string name) picker.Close(name); });
                open.IsDefault = true;
                var body = new Grid { RowDefinitions = new("Auto,*,Auto"), Margin = new(12), RowSpacing = 6 };
                Grid.SetRow(list,1); Grid.SetRow(open,2);
                body.Children.Add(query); body.Children.Add(list); body.Children.Add(open); picker.Content = body;
                query.TextChanged += (_, _) =>
                {
                    list.ItemsSource = files.Where(e => e.Name.Contains(query.Text ?? "", StringComparison.OrdinalIgnoreCase))
                        .Select(e => e.Name).ToArray();
                    list.SelectedIndex = list.ItemCount > 0 ? 0 : -1;
                };
                picker.Opened += (_, _) => query.Focus();
                if (await picker.ShowDialog<string?>(this) is string file)
                    await new ProjectCodeWindow(_project, file).ShowDialog(this);
            }
            catch (Exception error) { _status.Text = error.Message; }
        };
        scriptMenu.Items.Add(sources);

        foreach (var target in _targets.OrderBy(t => t.Name))
        {
            var item = new MenuItem { Header = new TextBlock { Text = target.Name + " · " +
                System.IO.Path.GetFileName(target.SceneFilePath) } };
            item.Click += async (_, _) =>
            {
                if (_saving || _closePromptPending || !scripts.IsEnabled) return;
                scripts.IsEnabled = false;
                try
                {
                    if (session is not null)
                    {
                        var saved = session.Find(target.SceneId);
                        var file = saved is null ? await ProjectService.ReadSceneGraphSourceAsync(_project, target) : saved.Source;
                        if (IsVisible && !_closePromptPending) SwitchTab(session, target, file);
                        return;
                    }
                    var other = await ProjectService.ReadSceneGraphSourceAsync(_project, target);
                    if (!IsVisible || _closePromptPending) return;
                    var child = new GraphEditorWindow(_project, target, other, _targets.Append(_scene).ToArray(),
                        allowSceneSwitch: false);
                    if (await child.ShowDialog<bool>(this)) _status.Text = T("GraphSaved") + " · " + target.Name;
                }
                catch (Exception error) { _status.Text = error.Message; }
                finally { scripts.IsEnabled = true; }
            };
            if (allowSceneSwitch) scriptMenu.Items.Add(item);
        }
        scripts.ContextMenu = scriptMenu;
        scripts.Click += (_, _) => scriptMenu.Open(scripts);
        toolbar.Children.Add(scripts);
        toolbar.Children.Add(studioSettings);
        _delete = MakeButton("GraphDeleteNode", DeleteSelectedNodes);
        _delete.Name = "GraphDeleteSelectionButton";
        advanced.Children.Add(_delete);
        _duplicate = MakeButton("GraphDuplicateNode", () => TryEdit(DuplicateSelection));
        _duplicate.Name = "GraphDuplicateButton";
        ToolTip.SetTip(_duplicate, T("GraphGroupCopyHelp"));
        advanced.Children.Add(_duplicate);
        BuildVariablePasteTool(advanced);
        _disconnect = MakeButton("GraphDisconnect", () =>
        {
            if (_armed is { } output) { _draft.Disconnect(output.Id, output.Port); _armed = null; Refresh(); }
        });
        advanced.Children.Add(_disconnect);
        _undo = MakeButton("GraphUndo", () => { _draft.Undo(false); _groupNodes.Clear(); _armed = null; Refresh(); });
        _redo = MakeButton("GraphRedo", () => { _draft.Undo(true); _groupNodes.Clear(); _armed = null; Refresh(); });
        _undo.Name="GraphUndoButton";
        toolbar.Children.Insert(0, _redo); toolbar.Children.Insert(0, _undo);
        toolbar.Children.Insert(2, MakeButton("GraphCheck", Validate));
        var connectionAudit = MakeButton("GraphAuditTitle", async () => await ShowConnectionAuditAsync());
        connectionAudit.Name = "GraphConnectionAuditButton";
        ToolTip.SetTip(connectionAudit, T("GraphAuditHint"));
        advanced.Children.Add(connectionAudit);
        advanced.Children.Add(MakeButton("GraphHome", GoToStart));
        var arrange=MakeButton("GraphArrange",()=>TryEdit(()=>
        {
            if (!_draft.Arrange(_nodeLayouts.ToDictionary(p=>p.Key,p=>(p.Value.Width,p.Value.Height)))) { _status.Text=T("GraphAlreadyArranged"); return; }
            _armed=null;
            Refresh();
            GoToStart();
            _status.Text=T("GraphArranged");
        }));
        arrange.Name="GraphArrangeButton";
        ToolTip.SetTip(arrange,T("GraphArrangeHelp"));
        advanced.Children.Add(arrange);
        var zoomOut=MakeButton("GraphZoomOut",()=>SetGraphZoom(_zoom/1.25));
        zoomOut.Name="GraphZoomOutButton"; ToolTip.SetTip(zoomOut,T("GraphZoomOutHint"));
        var zoomIn=MakeButton("GraphZoomIn",()=>SetGraphZoom(_zoom*1.25));
        zoomIn.Name="GraphZoomInButton"; ToolTip.SetTip(zoomIn,T("GraphZoomInHint"));
        var zoomReset=MakeButton("GraphZoomReset",()=>SetGraphZoom(1));
        zoomReset.Name="GraphZoomResetButton";zoomReset.Content=_zoomText;zoomReset.MinWidth=50;
        ToolTip.SetTip(zoomReset,T("GraphZoomResetHint"));
        Avalonia.Automation.AutomationProperties.SetName(zoomReset,T("GraphZoomResetHint"));
        var zoomFit=MakeButton("GraphZoomFit",FitGraph);
        zoomFit.Name="GraphZoomFitButton";ToolTip.SetTip(zoomFit,T("GraphZoomFit"));
        // Frame a selected card at readable scale without opening the advanced tools shelf.
        _frameSelection=MakeButton("GraphFrameSelection", FrameSelectedNodes); _frameSelection.Name="GraphFrameSelectionButton";
        ToolTip.SetTip(_frameSelection,T("GraphFrameSelectionHelp"));
        Avalonia.Automation.AutomationProperties.SetName(_frameSelection,T("GraphFrameSelection"));
        _frameSelection.Content=T("StudioGraphFrameShort");
        // The essentials are always reachable in graph mode, even when the advanced shelf is closed.
        // Reuse the same buttons and zoom value; the footer avoids covering any canvas cards.
        var zoomBar=new StackPanel {Name="GraphStudioZoomBar",Orientation=Orientation.Horizontal,Spacing=3,
            VerticalAlignment=VerticalAlignment.Center,Children={zoomOut,zoomReset,zoomIn,zoomFit,_frameSelection,BuildFlowButton()}};
        foreach(var button in zoomBar.Children.OfType<Button>())
        {button.FontSize=12;button.Padding=new Thickness(6,4);button.Margin=new Thickness(0);}
        _studioZoomBar=zoomBar;
        advanced.Children.Add(CreateSnapToggle());
        var curveToggle = new CheckBox { Name = "GraphCurvedWires", Content = T("GraphCurvedWires"), IsChecked = _curvedWires };
        ToolTip.SetTip(curveToggle, T("GraphCurvedWiresHelp"));
        curveToggle.IsCheckedChanged += (_, _) => { _curvedWires = curveToggle.IsChecked == true; DrawEdges(); };
        advanced.Children.Add(curveToggle);
        var regionsButton = MakeButton("GraphRegions", async () => await ShowCommentRegionsAsync()); regionsButton.Name = "GraphRegionsButton";
        creation.Children.Add(regionsButton);
        var toolArea = new StackPanel { Spacing = 4 };
        if (session is not null)
            toolArea.Children.Add(BuildGraphTabs(session));
        toolArea.Children.Add(BuildStudioModeBar(toolbar));
        var shelves=new StackPanel {Spacing=3, Children={paletteSurface,creation,advanced}};
        toolArea.Children.Add(new ScrollViewer {Content=shelves, MaxHeight=155,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        toolArea.Children.Add(_eventBar);
        root.Children.Add(toolArea);

        var body = new Grid { ColumnDefinitions = new ColumnDefinitions("*,6,280"), ColumnSpacing = 3 };
        body.ColumnDefinitions[0].MinWidth = 240;
        body.ColumnDefinitions[2].MinWidth = 220;
        body.ColumnDefinitions[2].MaxWidth = 500;
        body.Children.Add(BuildRuleWorkspace());
        var divider = new GridSplitter { Name = "GraphStudioInspectorDivider", ResizeDirection = GridResizeDirection.Columns,
            ResizeBehavior = GridResizeBehavior.PreviousAndNext, HorizontalAlignment = HorizontalAlignment.Stretch,
            VerticalAlignment = VerticalAlignment.Stretch, Background = Brush.Parse("#303947") };
        ToolTip.SetTip(divider, T("GraphStudioResizeInspector"));
        Grid.SetColumn(divider, 1); body.Children.Add(divider);
        var side = new StackPanel { Spacing = 6 };
        var navigationPanel = side;
        var miniMap = CreateMiniMap();
        var outlineSection = new Expander { Header = T("GraphOutline"), IsExpanded = true,
            HorizontalAlignment = HorizontalAlignment.Stretch, Content = _outline };
        // Search is the first navigation action, even in a short window.

        _outline.SelectionChanged += (_, _) =>
        {
            if (!_refreshingOutline && _outline.SelectedItem is TreeViewItem { Tag: Guid id })
            { _armed = null; FocusNode(id); }
        };
        side.Children.Add(Label(T("GraphFindNodes"), true));
        _findText.PlaceholderText = T("GraphFindHint");
        side.Children.Add(_findText);
        _findScope.ItemsSource = new[] { "GraphFindAll", "GraphFindEvents", "GraphFindCalls", "GraphFindNotes", "GraphFindLoose" }.Select(T).ToArray();
        _findScope.SelectedIndex = 0;
        side.Children.Add(_findScope);
        side.Children.Add(_findResults);
        _findNode = MakeButton("GraphFindGo", () =>
        {
            if (_findResults.SelectedItem is Choice result) { _armed = null; FocusNode(result.Id); }
        });
        var findActions = new WrapPanel { Children = { _findNode } };
        _findGroup = MakeButton("GraphFindSelectResults", SelectFinderResults);
        _findGroup.Name = "GraphFindSelectResultsButton";
        ToolTip.SetTip(_findGroup, T("GraphFindSelectResultsHelp"));
        findActions.Children.Add(_findGroup);
        side.Children.Add(findActions);
        var tools = new WrapPanel();
        foreach (var (symbol, hint, action) in new (string, string, Action)[] {
            ("←", "GraphFindBack", () => NavigateHistory(_backNodes, _forwardNodes)),
            ("→", "GraphFindForward", () => NavigateHistory(_forwardNodes, _backNodes)),
            ("↑", "GraphFindPrev", () => StepMatch(-1)),
            ("↓", "GraphFindNext", () => StepMatch(1)),
            ("×", "GraphFindClear", () => { _findText.Text = ""; _findScope.SelectedIndex = 0; _findText.Focus(); })
        })
        {
            var button = MakeButton(hint, action);
            button.Content = symbol;
            button.Name = hint;
            ToolTip.SetTip(button, T(hint));
            Avalonia.Automation.AutomationProperties.SetName(button, T(hint));
            tools.Children.Add(button);
        }
        tools.Children.Add(_matchCount);
        side.Children.Add(tools);
        _findScope.SelectionChanged += (_, _) => RefreshNodeFinder();
        _findText.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter) { StepMatch(0); e.Handled = true; }
        };
        _findText.TextChanged += (_, _) => RefreshNodeFinder();
        _findResults.SelectionChanged += (_, _) => UpdateMatchCount();
        navigationPanel.Children.Add(BuildStructureHome());
        navigationPanel.Children.Add(miniMap);
        navigationPanel.Children.Add(outlineSection);
        side = new StackPanel { Spacing = 6 };
        _insertCameraZone = MakeButton("GraphInsertCameraZone", () => TryEdit(() =>
        {
            if (_cameraZone.SelectedItem is not Choice zone) return;
            var zoom = _draft.AddCameraZone(zone.Id);
            _armed = null;
            Refresh();
            FocusNode(zoom);
            // Keep the entry and exit nodes visible next to their commands on a desktop-sized canvas.
            if (_cards.TryGetValue(zoom, out var card))
                _scroll.Offset = new Vector(Math.Max(0, Canvas.GetLeft(card)*_zoom - 256), Math.Max(0, Canvas.GetTop(card)*_zoom - 32));
        }));
        side.Children.Add(Label(T("GraphCameraZone"), true));
        _cameraZone.PlaceholderText = T("GraphZoneUnavailable");
        ToolTip.SetTip(_cameraZone, T("GraphZoneHint"));
        side.Children.Add(_cameraZone);
        side.Children.Add(_insertCameraZone);
        side.Children.Add(new Border { Height = 1, Background = Brushes.DimGray });
        side.Children.Add(BuildObjectSource());
        side.Children.Add(Label(T("GraphVariables"), true));
        var variableSearch = new TextBox { Name="StudioVariableSearch", PlaceholderText=T("StudioFindVariable"), MaxLength=96 };
        variableSearch.KeyDown+=(_,e)=>
        {
            if(e.Key==Key.Escape){ variableSearch.Text=""; e.Handled=true; }
            if(e.Key!=Key.Enter || string.IsNullOrWhiteSpace(variableSearch.Text))return;
            e.Handled=true;
            var choices=_variablePicker.Items.OfType<Choice>().ToArray();
            int start=_variablePicker.SelectedIndex;
            for(int offset=1;offset<=choices.Length;offset++)
            {
                int index=(start+offset)%choices.Length;
                var choice=choices[index];
                if(!ContainsPaletteTerm(choice.ToString()+" "+choice.Id,variableSearch.Text.Trim()))continue;
                _variablePicker.SelectedIndex=index;
                _status.Text=choice.ToString();
                return;
            }
            _status.Text=T("StudioVariableNotFound");
        };
        side.Children.Add(variableSearch);
        side.Children.Add(BuildVariableSource());
        side.Children.Add(BuildVariableFocusPanel());
        side.Children.Add(MakeButton("GraphUses", async () =>
            await ShowVariableUsesAsync((_variablePicker.SelectedItem as Choice)?.Id)));
        var sharedKeys=MakeButton("ProjectSharedKeysTitle",async()=>await ShowSharedKeyUsagesAsync());
        sharedKeys.Name="GraphProjectSharedKeysButton";side.Children.Add(sharedKeys);
        _variableName.PlaceholderText = T("GraphVariableName");
        _variableInitial.PlaceholderText = T("GraphInitial");
        _variablePicker.SelectionChanged += (_, _) =>
        {
            if (_variablePicker.SelectedItem is Choice selected &&
                _draft.Document.Variables.FirstOrDefault(v => v.Id == selected.Id) is { } variable)
            {
                _variableName.Text = variable.Name;
                _variableInitial.Text = variable.DefaultValue?.ToString() ?? "0";
            }
        };
        side.Children.Add(_variableName); side.Children.Add(_variableInitial);
        int InitialValue() => int.TryParse(_variableInitial.Text, out int value) ? value :
            throw new InvalidOperationException(T("GraphIntInvalid"));
        var addVariable=MakeButton("GraphAddVariable", () => TryEdit(() =>
        {
            Guid added=_draft.AddVariable(_variableName.Text ?? "", InitialValue());
            _variableName.Text = ""; _variableInitial.Text = "0"; Refresh();
            RevealCreatedStructureNode(added,"GraphStructureVariables");
        }));
        addVariable.Name="GraphAddVariableButton";
        side.Children.Add(addVariable);
        side.Children.Add(MakeButton("GraphUpdateVariable", () => TryEdit(() =>
        {
            if (_variablePicker.SelectedItem is not Choice selected) throw new InvalidOperationException(T("GraphVariableInvalid"));
            _draft.UpdateVariable(selected.Id, _variableName.Text ?? "", InitialValue()); Refresh();
        })));
        side.Children.Add(MakeButton("GraphDeleteVariable", () => TryEdit(() =>
        {
            if (_variablePicker.SelectedItem is not Choice selected) throw new InvalidOperationException(T("GraphVariableInvalid"));
            var hud = SceneHud.Read(_scene);
            if (hud.Texts.Concat(hud.Meters).Any(t => t.Binding?.VariableId == selected.Id))
                throw new InvalidOperationException(T("GraphVariableUsed"));
            _draft.RemoveVariable(selected.Id); Refresh();
        })));
        side.Children.Add(MakeButton("HelpTitle", () => EditorHelp.Create("GraphEditor").Show(this)));
        var sidebar = BuildGraphSidebar(navigationPanel, side);
        var sidebarSurface = StudioSurface(sidebar);
        Grid.SetColumn(sidebarSurface, 2); body.Children.Add(sidebarSurface);
        var studioBody = BuildStudioStructureDock(body);
        Grid.SetRow(studioBody, 1); root.Children.Add(studioBody);

        // Keep the control overview available without occupying two lines of the normal graph workspace.
        // Real diagnostics and operation results still use the same untruncated status control.
        var footer = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), ColumnSpacing = 6 };
        var help=new ToggleButton {Name="GraphStudioHelpToggle",Content="?",MinWidth=27,Padding=new Thickness(5,3),
            VerticalAlignment=VerticalAlignment.Center};
        help.Classes.Add("studio-mode");
        ToolTip.SetTip(help,T("GraphHelp"));
        Avalonia.Automation.AutomationProperties.SetName(help,T("HelpTitle"));
        help.Click+=(_,_)=>_status.Text=T(help.IsChecked==true?"GraphHelp":"GraphStudioHintShort");
        _status.PropertyChanged+=(_,args)=>{
            if(args.Property!=TextBlock.TextProperty)return;
            bool overview=_status.Text==T("GraphHelp"),idle=_status.Text==T("GraphStudioHintShort");
            help.IsChecked=overview;
            _status.Foreground=overview||idle?Brush.Parse("#B7C7DA"):Brushes.Gold;
            ToolTip.SetTip(_status,idle?T("GraphHelp"):_status.Text);
        };
        _status.VerticalAlignment=VerticalAlignment.Center;
        footer.Children.Add(help);
        Grid.SetColumn(_status,1);footer.Children.Add(_status);
        var viewControls=new StackPanel {Orientation=Orientation.Horizontal,Spacing=4,VerticalAlignment=VerticalAlignment.Center,
            Children={BuildStudioFocusToggle(body,divider,sidebarSurface),zoomBar}};
        Grid.SetColumn(viewControls,2);footer.Children.Add(viewControls);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, VerticalAlignment = VerticalAlignment.Center };
        _save = new Button { Name = "GraphSaveButton", Content = T("SaveNow") };
        ConfigureSceneSave(session?.Pending);
        _save.Classes.Add("primary");
        _save.Click += async (_, _) => await SaveAsync();
        buttons.Children.Add(_save);
        var cancel = new Button { Name = "GraphCloseButton", Content = T("GraphClose"), IsCancel = true };
        ToolTip.SetTip(cancel, T("GraphCloseHelp"));
        cancel.Click += (_, _) => RequestGraphClose();
        buttons.Children.Add(cancel); Grid.SetColumn(buttons, 3); footer.Children.Add(buttons);
        Grid.SetRow(footer, 2); root.Children.Add(footer);
        Closing += OnGraphClosing;
        KeyDown += (_, e) =>
        {
            if (e.Handled) return;
            // Only the focused graph canvas receives these shortcuts, never search or editable fields.
            if (!_saving && !_groupDeletePending && !_groupDisconnectPending && !_variablePastePending && !_canvasPointerBusy && _scroll.IsFocused && ReferenceEquals(e.Source, _scroll))
            {
                if (e.Key == Key.A && e.KeyModifiers == KeyModifiers.Control)
                { SelectAllCanvasNodes(); e.Handled = true; return; }
                if (e.Key == Key.C && e.KeyModifiers == KeyModifiers.Control)
                { CopyCanvasNodes(); e.Handled = true; return; }
                if (e.Key == Key.V && e.KeyModifiers == KeyModifiers.Control)
                { TryEdit(PasteCanvasNodes); e.Handled = true; return; }
                if (e.Key == Key.V && e.KeyModifiers == (KeyModifiers.Control | KeyModifiers.Shift))
                { e.Handled = true; _ = ReviewVariablePasteAsync(); return; }
                if (e.Key == Key.Space && e.KeyModifiers == KeyModifiers.Control)
                {
                    var x = (_scroll.Offset.X + _scroll.Viewport.Width / 2) / _zoom - _originX;
                    var y = (_scroll.Offset.Y + _scroll.Viewport.Height / 2) / _zoom - _originY;
                    e.Handled = true; _ = ShowQuickAddAsync(x, y); return;
                }
                if (e.Key == Key.Delete && e.KeyModifiers == KeyModifiers.None)
                { if (_delete.IsEnabled) DeleteSelectedNodes(); e.Handled = true; return; }
            }
            if (e.Key == Key.T && e.KeyModifiers == KeyModifiers.Control && e.Source is not TextBox && _selected is Guid traceId)
            { e.Handled = true; _ = ShowNodeTraceAsync(traceId); return; }
            if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.None && _frameSelection?.IsEnabled == true &&
                e.Source is Visual visual && visual is not (TextBox or ComboBox) &&
                !visual.GetVisualAncestors().Any(parent => parent is TextBox or ComboBox))
            { FrameSelectedNodes(); e.Handled = true; return; }
            if (e.Key == Key.F && e.KeyModifiers == KeyModifiers.Control)
            {
                if (_rulesPanel?.IsVisible == true) { _ruleFilter.Focus(); _ruleFilter.SelectAll(); }
                else
                {
                    // An explicit search request restores the hidden navigation controls before taking keyboard focus.
                    if (_studioFocusMode) _setStudioFocus?.Invoke(false);
                    if (!_studioFocusMode) ShowGraphSidebar(GraphSidebarSection.Navigation, focusSearch: true);
                }
                e.Handled = true; return;
            }
            if (e.Key == Key.F3 && (e.KeyModifiers == KeyModifiers.None || e.KeyModifiers == KeyModifiers.Shift))
            {
                int direction = e.KeyModifiers == KeyModifiers.Shift ? -1 : 1;
                if (_rulesPanel?.IsVisible == true) MoveRuleMatch(direction);
                else StepMatch(direction);
                e.Handled = true; return;
            }
            if (e.Source is not TextBox && e.KeyModifiers == KeyModifiers.Alt && (e.Key == Key.Left || e.Key == Key.Right))
            {
                if (e.Key == Key.Left) NavigateHistory(_backNodes, _forwardNodes);
                else NavigateHistory(_forwardNodes, _backNodes);
                e.Handled = true; return;
            }
            if (e.Source is TextBox || !e.KeyModifiers.HasFlag(KeyModifiers.Control)) return;
            if (e.Key == Key.D && e.KeyModifiers == KeyModifiers.Control && _duplicate.IsEnabled)
            { TryEdit(DuplicateSelection); e.Handled = true; return; }
            if (e.Key == Key.Z || e.Key == Key.Y)
            {
                _draft.Undo(e.Key == Key.Y || e.KeyModifiers.HasFlag(KeyModifiers.Shift));
                _groupNodes.Clear(); _armed = null; Refresh(); e.Handled = true;
            }
        };
        Content = root;
        Refresh();
        if (restored?.Draft is not null)
        {
            _selected = restored.Selected;
            // Restore the exact previous set, not a silently reduced subset from another graph revision.
            if (restored.Group is { Length: > 1 } group && _selected is Guid lead &&
                group.Contains(lead) && group.Distinct().Count() == group.Length && group.All(id => _draft.Find(id) is not null))
                _groupNodes.UnionWith(group);
            Refresh();
            if (restored.Navigation is { } navigation)
            {
                _backNodes.AddRange(navigation.Back.Where(id => _draft.Find(id) is not null).TakeLast(64));
                _forwardNodes.AddRange(navigation.Forward.Where(id => _draft.Find(id) is not null).TakeLast(64));
                _findScope.SelectedIndex = navigation.Scope is >= 0 and <= 4 ? navigation.Scope : 0;
                _findText.Text = navigation.Query;
                RefreshNodeFinder();
                _findResults.SelectedIndex = Array.FindIndex(_findResults.Items.OfType<Choice>().ToArray(),
                    choice => choice.Id == navigation.Result);
                if (_findResults.SelectedIndex < 0 && _findResults.ItemCount > 0) _findResults.SelectedIndex = 0;
                UpdateMatchCount();
            }
            Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
            {
                if (!IsVisible) return;
                SetGraphZoom(restored.Zoom);
                _scroll.Offset = restored.Offset;
                RestoreGraphSidebar(restored.Sidebar);
            }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
        else if (attachTrigger is Guid trigger)
            TryEdit(() =>
            {
                var entry = scriptRecipe switch
                {
                    4 => _draft.AttachPersistentCollectible(_scene.Entities.Single(e => e.Id == trigger),
                        collectible ?? throw new InvalidOperationException(T("ScriptCollectibleInvalid"))),
                    5 => _draft.AttachObjectiveGate(_scene.Entities.Single(e => e.Id == trigger),
                        objective ?? throw new InvalidOperationException(T("ScriptObjectiveInvalid"))),
                    6 or 8 => _draft.AttachQuestTurnIn(_scene,_scene.Entities.Single(e=>e.Id==trigger),
                        quest??throw new InvalidOperationException(T("ScriptQuestInvalid"))),
                    17 => _draft.AttachStorageTransfer(_scene,_scene.Entities.Single(e=>e.Id==trigger),
                        storageTransfer??throw new InvalidOperationException(T("ScriptStorageInvalid")),ProjectItems.List(_project)),
                    16 => _draft.AttachCrafting(_scene,_scene.Entities.Single(e=>e.Id==trigger),
                        crafting??throw new InvalidOperationException(T("ScriptCraftInvalid"))),
                    15 => _draft.AttachChoicePortal(_scene.Entities.Single(e=>e.Id==trigger),
                        choicePortal??throw new InvalidOperationException(T("ScriptChoicePortalInvalid"))),
                    14 => _draft.AttachBranchConversation(_scene,_scene.Entities.Single(e=>e.Id==trigger),
                        branchConversation??throw new InvalidOperationException(T("ScriptBranchInvalid"))),
                    13 => _draft.AttachStagedConversation(_scene,_scene.Entities.Single(e=>e.Id==trigger),
                        stagedConversation??throw new InvalidOperationException(T("ScriptStagesInvalid"))),
                    12 => _draft.AttachTimedActivation(_scene,_scene.Entities.Single(e=>e.Id==trigger),
                        timedActivation??throw new InvalidOperationException(T("ScriptTimedInvalid"))),
                    11 => _draft.AttachProgressZone(_scene,_scene.Entities.Single(e=>e.Id==trigger),
                        progressZone??throw new InvalidOperationException(T("ScriptProgressInvalid"))),
                    10 => _draft.AttachCompositeGate(_scene.Entities.Single(e=>e.Id==trigger),
                        compositeGate??throw new InvalidOperationException(T("ScriptCompositeInvalid"))),
                    9 => _draft.AttachSharedSwitch(_scene,_scene.Entities.Single(e=>e.Id==trigger),
                        sharedSwitch??throw new InvalidOperationException(T("ScriptSwitchInvalid"))),
                    7 => _draft.AttachLockedPortal(_scene,_scene.Entities.Single(e=>e.Id==trigger),
                        lockedPortal??throw new InvalidOperationException(T("ScriptLockedPortalInvalid"))),
                    _ => _draft.AttachTriggerScript(trigger, scriptRecipe, interaction)
                };
                Refresh(); FocusNode(entry);
                Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (IsVisible && _selected == entry) FocusNode(entry); }, Avalonia.Threading.DispatcherPriority.Loaded);
            });
        else if (initialNode is Guid diagnosed && _draft.Find(diagnosed) is not null)
        {
            FocusNode(diagnosed);
            // The viewport has not been measured in the constructor; repeat the scroll after it is visible.
            Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() => { if (IsVisible && _selected == diagnosed) FocusNode(diagnosed); }, Avalonia.Threading.DispatcherPriority.Loaded);
        }
    }

    /// <summary>Show the local advisor using only the current scene and immutable draft; never save, compile or execute the graph.</summary>
    private async void ShowLocalAdvisorAsync()
    {
        if(_saving)return;
        await new LocalAiWindow(_scene,new LocalAiClient(),graphSnapshot:_draft.Document,selectedGraphNode:_selected,endpointPreferences:LocalAiEndpointPreferenceStore.Default).ShowDialog(this);
    }

    private static string T(string key) => EditorLocalization.Get(key);
    private static TextBlock Label(string label, bool bold = false) => new()
    {
        Text = label, TextWrapping = TextWrapping.Wrap,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal
    };

    private static Button MakeButton(string key, Action action)
    {
        var button = new Button { Content = T(key), Margin = new Thickness(0, 0, 5, 3) };
        button.Click += (_, _) => action();
        return button;
    }

    private sealed record PaletteChoice(string Type,string Label,GraphFunction? Function=null,GraphFunctionPackage? Ready=null,string? ReadyKey=null) { public override string ToString()=>Label; }
    private static readonly string[] PaletteCategories=["GraphPaletteAll","GraphPaletteEvents","GraphPaletteLogic","GraphPalettePhysics",
        "GraphPaletteObjects","GraphPaletteGame","GraphPaletteCamera","GraphPaletteUi","GraphPaletteAudio","GraphFavorites"];

    /// <summary>Group stable type namespaces without altering the supported node catalog or serialization.</summary>
    internal static int PaletteCategory(string type) => type.Split('.')[1] switch
    {
        "event"=>1, "flow" or "variable" or "session" or "function" or "csharp"=>2, "physics2d" or "physics3d"=>3,
        "navigation2d" or "sprite" or "animation" or "transform2d" or "transform3d" or "light2d" or "particle2d" or "material3d"=>4, "game" or "player"=>5,
        "camera"=>6, "ui"=>7, "audio"=>8, _=>0
    };

    /// <summary>Search localized names and permanent identifiers, ignoring case and Russian ё/е variants.</summary>
    private static bool ContainsPaletteTerm(string value,string term)=>
        value.Replace('ё','е').Replace('Ё','Е').Contains(term.Replace('ё','е').Replace('Ё','Е'),StringComparison.OrdinalIgnoreCase);

    /// <summary>Filter local functions by their authored name, declaration ID, description or parameter names.</summary>
    internal static bool FunctionMatchesTerm(GraphFunction function,string term)=>
        ContainsPaletteTerm(function.Name,term)||ContainsPaletteTerm(function.Id.ToString("D"),term)||
        ContainsPaletteTerm(function.Description??"",term)||function.Inputs.Concat(function.Outputs).Any(p=>ContainsPaletteTerm(p.Name,term));

    /// <summary>Localizes a shared value observation direction.</summary>
    private static string SessionWatchDirectionLabel(string direction)=>direction switch { "1"=>"ParamIncreased", "-1"=>"ParamDecreased", "3"=>"ParamAbove", "-3"=>"ParamBelow", _=>"ParamChanged" };

    /// <summary>Localizes the supported node and port labels, preserving the stable type identifiers on disk.</summary>
    internal static string NodeLabel(string type) => T(type switch
    {
        GraphNodeTypes.Start => "GraphStart", GraphNodeTypes.MovementStart => "GraphMovementStart", GraphNodeTypes.MovementStop => "GraphMovementStop", GraphNodeTypes.AnimationCompleted => "GraphAnimationCompleted", GraphNodeTypes.AnimationMarker => "GraphAnimationMarker", GraphNodeTypes.BehaviourIntEvent => "GraphBehaviourIntEvent", GraphNodeTypes.TriggerEnter => "GraphTrigger", GraphNodeTypes.TriggerExit => "GraphTriggerExit", GraphNodeTypes.ContactEnter => "GraphContactEnter", GraphNodeTypes.ContactExit => "GraphContactExit", GraphNodeTypes.ContactEnter3D => "GraphContactEnter3D", GraphNodeTypes.ContactExit3D => "GraphContactExit3D", GraphNodeTypes.SensorEnter3D => "GraphSensorEnter3D", GraphNodeTypes.SensorExit3D => "GraphSensorExit3D", GraphNodeTypes.SensorEnter => "GraphSensorEnter", GraphNodeTypes.SensorExit => "GraphSensorExit", GraphNodeTypes.Timer => "GraphTimer", GraphNodeTypes.SessionIntChanged => "GraphSessionIntChanged", GraphNodeTypes.KeyDown => "GraphKeyDown", GraphNodeTypes.KeyUp => "GraphKeyUp", GraphNodeTypes.UiClick => "GraphUiClick",
        GraphNodeTypes.UserEvent => "GraphUserEvent", GraphNodeTypes.EmitUserEvent => "GraphEmitUserEvent",
        GraphNodeTypes.FunctionEntry => "GraphFunctionEntry", GraphNodeTypes.CallFunction => "GraphCallFunction", GraphNodeTypes.ReturnFunction => "GraphReturnFunction",
        GraphNodeTypes.Message => "GraphMessage", GraphNodeTypes.MessageInt => "GraphMessageInt",
        GraphNodeTypes.ClearMessage => "GraphClearMessage", GraphNodeTypes.SetInt => "GraphSet", GraphNodeTypes.RandomInt => "GraphRandomInt",
        GraphNodeTypes.AddInt => "GraphAdd", GraphNodeTypes.SubtractInt => "GraphSubtract",
        GraphNodeTypes.MultiplyInt => "GraphMultiply", GraphNodeTypes.DivideInt => "GraphDivide", GraphNodeTypes.ModuloInt => "GraphModulo",
        GraphNodeTypes.BranchIntGe => "GraphBranch", GraphNodeTypes.BranchIntGt => "GraphBranchGt",
        GraphNodeTypes.BranchIntLe => "GraphBranchLe", GraphNodeTypes.BranchIntLt => "GraphBranchLt",
        GraphNodeTypes.BranchIntEq => "GraphBranchEq", GraphNodeTypes.BranchIntNe => "GraphBranchNe",
        GraphNodeTypes.BranchTileRoute2D => "GraphTileRouteCondition", GraphNodeTypes.ReadTileRouteLength2D => "GraphTileRouteLength", GraphNodeTypes.BranchDistance2D => "GraphDistanceCondition", GraphNodeTypes.BranchRay2D => "GraphRayCondition", GraphNodeTypes.BranchRay3D => "GraphRay3DCondition", GraphNodeTypes.BranchLastContact3D => "GraphContact3DCondition", GraphNodeTypes.BranchPersistentContact3D => "GraphPersistentContact3DCondition", GraphNodeTypes.BranchSensorContact3D => "GraphSensorContact3DCondition", GraphNodeTypes.BranchGround3D => "GraphGround3DCondition", GraphNodeTypes.BranchSphere3D => "GraphSphere3DCondition", GraphNodeTypes.ReadSphereCount3D => "GraphSphere3DRead", GraphNodeTypes.BranchArea2D => "GraphAreaCondition", GraphNodeTypes.BranchJointLength2D => "GraphJointLengthCondition", GraphNodeTypes.BranchBodySpeed2D => "GraphBodySpeedCondition", GraphNodeTypes.BranchLinearSpeed3D => "GraphLinearSpeed3DCondition", GraphNodeTypes.BranchAngularSpeed3D => "GraphAngularSpeed3DCondition", GraphNodeTypes.BreakJoint2D => "GraphBreakJoint", GraphNodeTypes.CreateJoint2D => "GraphCreateJoint", GraphNodeTypes.End => "GraphEnd", GraphNodeTypes.ChangeHealth => "GraphHealth", GraphNodeTypes.PlayerSpeed => "GraphPlayerSpeed", GraphNodeTypes.ApplyImpulse2D => "GraphImpulse", GraphNodeTypes.SetVelocity2D => "GraphVelocity", GraphNodeTypes.SetAngularVelocity2D => "GraphAngularVelocity", GraphNodeTypes.ApplyAngularImpulse2D => "GraphAngularImpulse",
        GraphNodeTypes.Win => "GraphWin", GraphNodeTypes.Lose => "GraphLose", GraphNodeTypes.ChangeScene => "GraphChangeScene",
        GraphNodeTypes.FollowCamera => "GraphCameraFollow", GraphNodeTypes.ZoomCamera => "GraphCameraZoom",
        GraphNodeTypes.ResetCamera => "GraphCameraReset",
        GraphNodeTypes.SelectAnimation => "GraphAnimationSelect", GraphNodeTypes.BranchAnimationClip => "GraphAnimationBranch", GraphNodeTypes.ReadAnimationState => "GraphAnimationRead", GraphNodeTypes.ControlAnimation => "GraphAnimationControl", GraphNodeTypes.SetVisible => "GraphSetVisible", GraphNodeTypes.SetOpacity => "GraphSetOpacity", GraphNodeTypes.SetMirror => "GraphSetMirror", GraphNodeTypes.SetTint => "GraphSetTint", GraphNodeTypes.SetColor3D => "GraphSetColor3D", GraphNodeTypes.SetVisible3D => "GraphSetVisible3D", GraphNodeTypes.SetVelocity3D => "GraphSetVelocity3D", GraphNodeTypes.SetAngularVelocity3D => "GraphSetAngularVelocity3D", GraphNodeTypes.ApplyImpulse3D => "GraphApplyImpulse3D", GraphNodeTypes.ApplyAngularImpulse3D => "GraphApplyAngularImpulse3D", GraphNodeTypes.ParticleBurst => "GraphParticleBurst", GraphNodeTypes.SetLightIntensity => "GraphSetLightIntensity", GraphNodeTypes.SetLightCone => "GraphSetLightCone", GraphNodeTypes.SetLightRadius => "GraphSetLightRadius", GraphNodeTypes.SetLightColor => "GraphSetLightColor", GraphNodeTypes.SetLightTint => "GraphSetLightTint", GraphNodeTypes.SetAmbientLight => "GraphSetAmbientLight", GraphNodeTypes.SetPosition2D => "GraphSetPosition", GraphNodeTypes.SetRotation2D => "GraphSetRotation", GraphNodeTypes.Translate2D => "GraphTranslate", GraphNodeTypes.Rotate2D => "GraphRotate", GraphNodeTypes.SetScale2D => "GraphSetScale", GraphNodeTypes.SetHudVisible => "GraphSetHudVisible", GraphNodeTypes.SetHudText => "GraphSetHudText", GraphNodeTypes.SetHudButtonText => "GraphSetHudButtonText", GraphNodeTypes.SetHudButtonEnabled => "GraphSetHudButtonEnabled",
        GraphNodeTypes.PlayAudio => "GraphAudioPlay", GraphNodeTypes.PlayMaterialAudio => "GraphMaterialAudio", GraphNodeTypes.StopAudio => "GraphAudioStop", GraphNodeTypes.SetAudioVolume => "GraphAudioGain",
        GraphNodeTypes.ReadGameInt => "GraphReadGame", GraphNodeTypes.ReadTransform2D => "GraphPoseRead", GraphNodeTypes.ReadPosition3D => "GraphPosition3DRead", GraphNodeTypes.ReadPose3D => "GraphPose3DRead", GraphNodeTypes.SetPosition3D => "GraphPosition3DSet", GraphNodeTypes.Translate3D => "GraphTranslate3D", GraphNodeTypes.SetScale3D => "GraphScale3D", GraphNodeTypes.SetRotation3D => "GraphRotation3DSet", GraphNodeTypes.Rotate3D => "GraphRotate3D", GraphNodeTypes.ReadLinearSpeed3D => "GraphReadLinearSpeed3D", GraphNodeTypes.ReadAngularSpeed3D => "GraphReadAngularSpeed3D", GraphNodeTypes.StoreSessionInt => "GraphStoreSession", GraphNodeTypes.LoadSessionInt => "GraphLoadSession", GraphNodeTypes.SendBehaviourInt => "GraphSendBehaviourInt", GraphNodeTypes.CommandSessionInt => "GraphCommandSession", GraphNodeTypes.BranchSessionInt => "GraphCompareSession", _ => type
    });
    /// <summary>Shows localized navigation-key names while preserving stable physical identifiers in source.</summary>
    internal static string KeyLabel(string key) => key switch
    {
        "Space" or "Up" or "Down" or "Left" or "Right" => T("GraphKey_" + key),
        _ => key
    };

    private static string PortLabel(string port) => T(port switch
    {
        "in" => "GraphInput", "out" => "GraphOutput", "true" => "GraphTrue", "false" => "GraphFalse", _ => port
    });

    /// <summary>Only reusable scene triggers can supply both halves of a camera zone.</summary>
    internal static bool IsCameraZone(ForgeSceneEntity entity) => entity.Enabled &&
        SceneBox2D.Read(entity) is { IsTrigger: true, TriggerAction: 0 or 4 or 6 };

    /// <summary>Updates the selection and variable list, and draws a scrollable node layout and edge paths.</summary>
    private void Refresh() => RefreshCore(null);

    /// <summary>Retain the exact already rendered canvas only for a selection-only header click.</summary>
    private bool CanRetainClickCanvas(GraphDocument? document, double originX, double originY, double width, double height)
    {
        if (document is null || !ReferenceEquals(document, _draft.Document) ||
            _originX != originX || _originY != originY || _canvas.Width != width || _canvas.Height != height ||
            _canvas.IsKeyboardFocusWithin || _cards.Count != document.Nodes.Length ||
            _nodeLayouts.Count != _cards.Count || _canvas.Children.Count != _cards.Count + _lines.Count + _regionVisuals.Count)
            return false;
#if FORGE_EDITOR_TEST
        // Benchmark-only control for A/B on the same editor/viewport revision.
        if (Environment.GetEnvironmentVariable("FORGE_DISABLE_RETAIN_GRAPH_CLICK") == "1") return false;
#endif
        foreach (var node in document.Nodes)
        {
            if (!_cards.TryGetValue(node.Id, out var card) || !ReferenceEquals(card.Parent, _canvas) ||
                card.Tag is not Guid id || id != node.Id || card.ContextMenu?.IsOpen == true ||
                !_nodeLayouts.TryGetValue(id, out var layout) || card.Width != layout.Width || card.Height != layout.Height ||
                Canvas.GetLeft(card) != node.Position.X + _originX || Canvas.GetTop(card) != node.Position.Y + _originY ||
                card.Child is not Canvas content || content.Children.Count != GraphNodeTypes.Ports(node.NodeTypeId).Length + 2 ||
                content.Children.Any(child => child is TextBox))
                return false;
        }
        return true;
    }

    /// <summary>Synchronize all side panels, history, scroll and selection; optionally retain an unchanged card canvas.</summary>
    private void RefreshCore(GraphDocument? unchangedClickDocument)
    {
        CancelGraphPortDrag();
        double oldOriginX = _originX, oldOriginY = _originY, oldWidth = _canvas.Width, oldHeight = _canvas.Height;
        _refreshFunctionPalette?.Invoke();
        RefreshDialogueTextButton();
        if (_selected is Guid selected && _draft.Find(selected) is null) _selected = null;
        _groupNodes.RemoveWhere(id => _draft.Find(id) is null);
        if (_selected is not Guid lead || !_groupNodes.Contains(lead)) _groupNodes.Clear();
        _originX = 25 - Math.Min(0, _draft.Document.Nodes.Select(n => n.Position.X).DefaultIfEmpty().Min());
        _originY = 25 - Math.Min(0, _draft.Document.Nodes.Select(n => n.Position.Y).DefaultIfEmpty().Min());
        _canvas.Width = Math.Max(1500, _draft.Document.Nodes.Select(n => n.Position.X + _originX + NodeWidth(n.NodeTypeId, n.Id) + 250).DefaultIfEmpty().Max());
        _canvas.Height = Math.Max(1000, _draft.Document.Nodes.Select(n => n.Position.Y + _originY + NodeHeight(n.NodeTypeId, n.Id) + 250).DefaultIfEmpty().Max());
        if (_eventDocument != null && !ReferenceEquals(_eventDocument,_draft.Document)) DropRecordedEvent();
        bool retainedCanvas = CanRetainClickCanvas(unchangedClickDocument, oldOriginX, oldOriginY, oldWidth, oldHeight);
        if (!retainedCanvas)
        {
            _canvas.Children.Clear(); _cards.Clear(); _cardOutlines.Clear(); _lines.Clear(); _nodeLayouts.Clear(); _regionVisuals.Clear();
            foreach (var node in _draft.Document.Nodes) AddCard(node);
        }
        DrawEdges();
        RefreshInspector();
        RefreshNodeFinder();
        if (!retainedCanvas || !CanRetainDefaultOutline()) RefreshOutline();
        var selectedZone = (_cameraZone.SelectedItem as Choice)?.Id;
        // A pickup disappears before Exit. Terminal actions also cannot guarantee the restore event.
        var zones = _scene.Entities.Where(e => IsCameraZone(e) && _draft.CanAddCameraZone(e.Id))
            .Select(e => new Choice(e.Id, e.Name + " (" + e.Id.ToString("N")[..8] + ")")).ToArray();
        _cameraZone.ItemsSource = zones;
        _cameraZone.SelectedIndex = zones.Length == 0 ? -1 : Math.Max(0, Array.FindIndex(zones, z => z.Id == selectedZone));
        _insertCameraZone.IsEnabled = zones.Length != 0;
        var selectedVariable = (_variablePicker.SelectedItem as Choice)?.Id;
        var variables = _draft.Document.Variables.Select(v => new Choice(v.Id, v.Name + " = " + (v.DefaultValue?.ToString() ?? "0"))).ToArray();
        _variablePicker.ItemsSource = variables;
        _variablePicker.SelectedIndex = Array.FindIndex(variables, v => v.Id == selectedVariable);
        RefreshStructureNavigator();
        RefreshRules();
        // After undoing a template the scroll position can point into an empty row.
        var offset = _scroll.Offset;
        var view = _scroll.Viewport;
        if (view.Width > 0 && view.Height > 0 && _cards.Count > 0 &&
            !_cards.Values.Any(card => new Rect(offset.X, offset.Y, view.Width, view.Height).Contains(
                new Point((Canvas.GetLeft(card) + card.Width / 2)*_zoom, (Canvas.GetTop(card) + card.Height / 2)*_zoom))))
            GoToStart();
        _undo.IsEnabled = _draft.CanUndo; _redo.IsEnabled = _draft.CanRedo;
        RefreshGraphDirtyLabel();
        _status.Text = _armed is { } output
            ? EditorLocalization.Format("GraphArmed", PortLabel(output.Port)) : T("GraphStudioHintShort");
        RefreshSelection();
    }

    /// <summary>List event and function roots in their authored order with current localized labels.</summary>
    private IEnumerable<(Guid EntryNodeId, string Label)> OutlineEntries() =>
        _draft.Document.Events.Select(e => (e.EntryNodeId, Label: NodeLabel(e.EventTypeId)))
            .Concat(_draft.LocalFunctions().Select(f => (f.EntryNodeId, Label: T("GraphFunctionEntry") + " · " + f.Name)));

    private sealed record OutlineLookup(ILookup<Guid,GraphConnection> Outgoing,Dictionary<Guid,GraphNode> Nodes);
#if FORGE_EDITOR_TEST
    private bool _previousOutlineTraversal;
#endif

    /// <summary>Index one synchronous outline pass only; preserve authored connection order and first matching node.</summary>
    private OutlineLookup? BuildOutlineLookup()
    {
        var document=_draft.Document;
        if(document.Connections.Length<32)return null;
#if FORGE_EDITOR_TEST
        if(_previousOutlineTraversal)return null;
#endif
        var nodes=new Dictionary<Guid,GraphNode>(document.Nodes.Length);
        foreach(var node in document.Nodes)nodes.TryAdd(node.Id,node);
        return new(document.Connections.ToLookup(edge=>edge.FromNodeId),nodes);
    }

    /// <summary>Traverse each root's reachable nodes in the exact existing breadth-first connection order.</summary>
    private IEnumerable<(Guid Id, string Label)> OutlineChildren(Guid entry,OutlineLookup? lookup)
    {
        var seen = new HashSet<Guid> { entry };
        var pending = new Queue<Guid>();
        pending.Enqueue(entry);
        while (pending.TryDequeue(out var id))
            foreach (var edge in lookup is null?_draft.Document.Connections.Where(e => e.FromNodeId == id):lookup.Outgoing[id])
            {
                if (!seen.Add(edge.ToNodeId) || (lookup is null?_draft.Find(edge.ToNodeId):lookup.Nodes.GetValueOrDefault(edge.ToNodeId)) is not { } node) continue;
                yield return (node.Id, NoteLabel(node.Id, PortLabel(edge.FromPortId) + " · " + NodeLabel(node.NodeTypeId)));
                pending.Enqueue(node.Id);
            }
    }

    /// <summary>Keep only an exact already-default outline on a selection-only canvas click.</summary>
    private bool CanRetainDefaultOutline()
    {
        // Ordinary refresh intentionally collapses and clears selection. An active tree
        // must still take that original path, including any focused/expanded row.
        if (_outline.SelectedItem is not null || _outline.IsKeyboardFocusWithin) return false;
#if FORGE_EDITOR_TEST
        if (Environment.GetEnvironmentVariable("FORGE_DISABLE_RETAIN_GRAPH_OUTLINE") == "1") return false;
#endif
        static bool Matches(TreeViewItem row, Guid id, string label) =>
            Equals(row.Tag, id) && Equals(row.Header, label) && !row.IsExpanded && !row.IsSelected;
        int rootIndex = 0;
        OutlineLookup? lookup=null;
        foreach (var entry in OutlineEntries())
        {
            if (rootIndex >= _outline.Items.Count || _outline.Items[rootIndex++] is not TreeViewItem root ||
                !Matches(root, entry.EntryNodeId, NoteLabel(entry.EntryNodeId, entry.Label))) return false;
            if(rootIndex==1)lookup=BuildOutlineLookup();
            int childIndex = 0;
            foreach (var child in OutlineChildren(entry.EntryNodeId,lookup))
            {
                if (childIndex >= root.Items.Count || root.Items[childIndex++] is not TreeViewItem row ||
                    row.Items.Count != 0 || !Matches(row, child.Id, child.Label)) return false;
            }
            if (childIndex != root.Items.Count) return false;
        }
        return rootIndex == _outline.Items.Count;
    }

    /// <summary>Group reachable nodes by event for fast navigation through the authored flow.</summary>
    private void RefreshOutline()
    {
        _refreshingOutline = true;
        try
        {
            var roots = new List<TreeViewItem>();
            var lookup=BuildOutlineLookup();
            foreach (var entry in OutlineEntries())
            {
                var root = new TreeViewItem { Header = NoteLabel(entry.EntryNodeId, entry.Label), Tag = entry.EntryNodeId };
                foreach (var child in OutlineChildren(entry.EntryNodeId,lookup))
                    root.Items.Add(new TreeViewItem { Header = child.Label, Tag = child.Id });
                roots.Add(root);
            }
            _outline.ItemsSource = roots;
        }
        finally { _refreshingOutline = false; }
    }

    /// <summary>Find nodes by every search word, including named function scope and parameters.
    /// A complete node UUID always targets that node, not a coincidental mention in a comment.</summary>
    private void RefreshNodeFinder()
    {
#if FORGE_EDITOR_TEST
        long bytes=0,tick=0;
        if(_measureFinderAnimationForSmoke){bytes=GC.GetAllocatedBytesForCurrentThread();tick=System.Diagnostics.Stopwatch.GetTimestamp();}
#endif
        string query = _findText.Text?.Trim() ?? "";
        _finderQuery = query;
        _finderScope = _findScope.SelectedIndex;
        var selected = (_findResults.SelectedItem as Choice)?.Id;
        string[] words = query.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        // Keep private declarations in structural scope; calls also expose their target.
        var functions = _draft.LocalFunctions().ToDictionary(f => f.Id, f =>
            string.Join(" ", new[] { f.Name, f.Description ?? "", f.Id.ToString("D"), f.Id.ToString("N") }
                .Concat(f.Inputs.Select(p => p.Name)).Concat(f.Outputs.Select(p => p.Name))));
        // Preserve document order and resolve complete node UUIDs unambiguously.
        var exactNode = Guid.TryParse(query, out Guid exact) ? _draft.Find(exact) : null;
        var candidates = exactNode is not null ? new[] { exactNode } : _draft.Document.Nodes;
        int scopeIndex = exactNode is null ? _findScope.SelectedIndex : 0;
        var entries = scopeIndex == 1 ? _draft.Document.Events.Select(e => e.EntryNodeId).ToHashSet() : null;
        var connected = scopeIndex == 4 ? _draft.Document.Connections.SelectMany(e => new[] { e.FromNodeId, e.ToNodeId }).ToHashSet() : null;
        // Keep only this synchronous finder's exact target records. Never retain parsed clips between edits.
        Dictionary<ForgeSceneEntity,SceneAnimationLibrary?>? animationReads=null;
        bool reuseAnimations=candidates.Length>=32;
#if FORGE_EDITOR_TEST
        reuseAnimations &= !_previousFinderAnimationForSmoke;
#endif
        if(reuseAnimations)animationReads=new(ReferenceEqualityComparer.Instance);
        var choices = candidates.Where(node => scopeIndex switch
        {
            1 => entries!.Contains(node.Id),
            2 => node.NodeTypeId == GraphNodeTypes.CallFunction,
            3 => !string.IsNullOrWhiteSpace(_draft.NodeNote(node.Id)),
            4 => !connected!.Contains(node.Id),
            _ => true
        }).Select(node =>
        {
            string label = NodeLabel(node.NodeTypeId), summary = Summary(node,animationReads), note = _draft.NodeNote(node.Id) ?? "";
            string id = node.Id.ToString("D");
            var owner = _draft.FunctionScope(node.Id);
            var target = node.NodeTypeId == GraphNodeTypes.CallFunction &&
                SceneGraphDraft.ReadId(node, "function_id") is Guid targetId ? functions.GetValueOrDefault(targetId) : null;
            string detail = summary.Replace('\r', ' ').Replace('\n', ' ');
            if (detail.Length > 90) detail = detail[..90] + "…";
            string scope = owner is not null ? " · " + owner.Name : "";
            string search = words.Length == 0 ? "" : string.Join(" ", label, summary, note, node.NodeTypeId,
                id, node.Id.ToString("N"), owner is null ? null : functions.GetValueOrDefault(owner.Id), target);
            return (Id: node.Id, Search: search,
                Label: label + " · " + detail + scope + (note.Length == 0 ? "" : " · ✎ " + GraphNodeNotes.Preview(note, 40)) + " [" + id[..8] + "]");
        }).Where(node => exactNode is not null || words.All(word => node.Search.Contains(word, StringComparison.OrdinalIgnoreCase)))
          .Select(node => new Choice(node.Id, node.Label)).ToArray();
        _findResults.ItemsSource = choices;
        _findResults.SelectedIndex = choices.Length == 0 ? -1 : Math.Max(0, Array.FindIndex(choices, item => item.Id == selected));
        UpdateMatchCount();
#if FORGE_EDITOR_TEST
        if(_measureFinderAnimationForSmoke)_lastFinderAnimationForSmoke=(_lastFinderAnimationForSmoke.Runs+1,
            GC.GetAllocatedBytesForCurrentThread()-bytes,System.Diagnostics.Stopwatch.GetElapsedTime(tick).TotalMilliseconds);
#endif
    }

    /// <summary>Select the exact visible search-result group for the existing batch actions without modifying the draft.</summary>
    private void SelectFinderResults()
    {
        // A delayed TextChanged/SelectionChanged must never select a newly typed but not yet shown result set.
        if (_finderQuery != (_findText.Text?.Trim() ?? "") || _finderScope != _findScope.SelectedIndex)
        {
            RefreshNodeFinder();
            return;
        }
        if (_finderQuery.Length == 0 && _finderScope <= 0) return;
        var ids = _findResults.Items.OfType<Choice>().Select(choice => choice.Id).Distinct().ToArray();
        if (ids.Length < 2) return;
        Guid lead = _findResults.SelectedItem is Choice choice && ids.Contains(choice.Id) ? choice.Id : ids[0];
        SelectCardGroup(ids, lead);
    }

    /// <summary>Publish a validated presentation-only selection and its existing group inspector.</summary>
    private void SelectCardGroup(Guid[] ids, Guid lead, bool frame = true)
    {
        if (ids.Length < 2 || !ids.Contains(lead) || ids.Any(id => _draft.Find(id) is null || !_cards.ContainsKey(id))) return;
        if (_selected != lead)
        {
            RememberNode(_backNodes);
            _forwardNodes.Clear();
        }
        _groupNodes.Clear();
        _groupNodes.UnionWith(ids);
        _selected = lead;
        _armed = null;
        RefreshSelection();
        RefreshInspector();
        ShowGraphSidebar(GraphSidebarSection.Properties);
        if (frame) FrameSelectedNodes();
        _status.Text = EditorLocalization.Format("GraphGroupSelected", ids.Length);
    }

    /// <summary>Select all authored cards in the current graph without changing the viewport or graph history.</summary>
    private void SelectAllCanvasNodes()
    {
        Guid[] ids = _draft.Document.Nodes.Where(node => _cards.ContainsKey(node.Id)).Select(node => node.Id).ToArray();
        if (ids.Length == 0) return;
        Guid lead = _selected is Guid selected && ids.Contains(selected) ? selected : ids[0];
        if (ids.Length > 1) { SelectCardGroup(ids, lead, frame: false); return; }
        _groupNodes.Clear(); _selected = lead; _armed = null;
        ShowGraphSidebar(GraphSidebarSection.Properties);
        RefreshSelection(); RefreshInspector();
        _status.Text = EditorLocalization.Format("GraphGroupSelected", ids.Length);
    }

    /// <summary>Creates a disconnected copy beside the selected node, looking for a non-overlapping cell.</summary>
    private void DuplicateSelection()
    {
        if (_groupNodes.Count > 1) { DuplicateGroupSelection(); return; }
        if (_selected is not Guid id || _draft.Find(id) is not { } source || !_draft.CanDuplicate(id)) return;
        var style=_workspace.Style(source.NodeTypeId);
        var ports=_workspace.Layout(source.NodeTypeId);
        int horizontal=Math.Max(ports.Count(p=>p.EndsWith(":top",StringComparison.Ordinal)),ports.Count(p=>p.EndsWith(":bottom",StringComparison.Ordinal)));
        double width=Math.Max(style.Width,16+48*horizontal);
        var copyLayout=MeasureCard(source,width,style.Height);
        double sourceWidth=_nodeLayouts.GetValueOrDefault(id)?.Width??NodeWidth(source.NodeTypeId,id);
        double right=source.Position.X+sourceWidth+24;
        double x=right<=100000?right:source.Position.X-copyLayout.Width-24;
        var position=FindFreePosition(x,source.Position.Y,copyLayout.Width,copyLayout.Height);
        Guid copy = _draft.Duplicate(id,position.X,position.Y);
        _selected = copy; _armed = null;
        Refresh();
        FocusNode(copy);
    }

    /// <summary>Copy the selected induced subgraph without duplicating event registrations or outside edges.</summary>
    private void DuplicateGroupSelection()
    {
        if (!_draft.CanDuplicateGroup(_groupNodes)) return;
        var bounds = _draft.Document.Nodes.Where(n => _groupNodes.Contains(n.Id)).Select(n =>
        {
            var layout = _nodeLayouts[n.Id];
            return new Rect(n.Position.X, n.Position.Y, layout.Width, layout.Height);
        }).ToArray();
        double x = bounds.Min(b => b.X), y = bounds.Min(b => b.Y);
        double width = bounds.Max(b => b.Right) - x, height = bounds.Max(b => b.Bottom) - y;
        var position = FindFreePosition(x + width + 24 <= 100000 ? x + width + 24 : x - width - 24, y, width, height);
        var copies = _draft.DuplicateGroup(_groupNodes, position.X - x, position.Y - y);
        _groupNodes.Clear(); _groupNodes.UnionWith(copies); _selected = copies[0]; _armed = null;
        Refresh();
        if (_cards.TryGetValue(copies[0], out var card))
            _scroll.Offset = new Vector(Math.Max(0, Canvas.GetLeft(card) * _zoom - 25), Math.Max(0, Canvas.GetTop(card) * _zoom - 25));
        _status.Text = EditorLocalization.Format("GraphGroupCopied", copies.Length);
    }

    /// <summary>Ctrl-click augments the same selection used by the marquee and group movement.</summary>
    private void ToggleGroupNode(Guid id)
    {
        if (_groupNodes.Count == 0 && _selected is Guid lead) _groupNodes.Add(lead);
        if (!_groupNodes.Remove(id)) _groupNodes.Add(id);
        _selected = _groupNodes.Contains(id) ? id : _draft.Document.Nodes.FirstOrDefault(n => _groupNodes.Contains(n.Id))?.Id;
        _armed = null;
        ShowGraphSidebar(GraphSidebarSection.Properties);
        RefreshSelection(); RefreshInspector();
        _status.Text = EditorLocalization.Format("GraphGroupSelected", _groupNodes.Count);
    }

    /// <summary>Only expose the number editor for a genuine editable literal.</summary>
    private static bool HasEditableNumber(GraphNode node) =>
        !node.Properties.ContainsKey("change_direction") && SceneGraphDraft.TryReadInlineLiteral(node, out _);

    /// <summary>Build a role-coloured card and retain its independent edit and drag targets.</summary>
    private void AddCard(GraphNode node)
    {
        var style = _workspace.Style(node.NodeTypeId, node.Id);
        var portLayout = _workspace.Layout(node.NodeTypeId);
        int horizontal = Math.Max(portLayout.Count(p => p.EndsWith(":top", StringComparison.Ordinal)),
            portLayout.Count(p => p.EndsWith(":bottom", StringComparison.Ordinal)));
        double width = Math.Max(style.Width, 16 + 48 * horizontal);
        var layout = MeasureCard(node, width, style.Height);
        _nodeLayouts[node.Id] = layout;
        double height = layout.Height;
        var card = new Border
        {
            Tag = node.Id, Width = width, Height = height, CornerRadius = new CornerRadius(style.Shape == "rounded" ? 8 : 0), BorderThickness = new Thickness(2),
            Background = new SolidColorBrush(Color.Parse("#232A35")), ClipToBounds = true
        };
        var content = new Canvas { Width = width - 4, Height = height - 4 };
        card.Child = content;
        // Use the actual port contract for branches, including newly registered conditions.
        var cardPorts=GraphNodeTypes.Ports(node.NodeTypeId);
        // OD-011 Studio palette: node roles use distinct colors and visible glyphs; amber remains the selection accent.
        var kind=StudioCardRole(node.NodeTypeId,cardPorts.Any(p=>p.Id=="false"));
        var colors=StudioRoleColors(kind);
        _cardOutlines[node.Id]=kind switch {
            StudioGraphCardRole.Event=>Brushes.Plum,
            StudioGraphCardRole.Condition=>Brushes.CornflowerBlue,
            StudioGraphCardRole.Action=>Brushes.SandyBrown,
            StudioGraphCardRole.Function=>Brushes.MediumAquamarine,
            _=>Brushes.SlateGray };
        var titleGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("20,*,Auto"), Margin = new Thickness(4) };
        var glyph = new TextBlock { Text = StudioCardGlyph(kind), Foreground = Brush.Parse(colors.Item2),
            FontSize = 14, FontWeight = FontWeight.SemiBold };
        var titleLabel = new TextBlock { Text = CardTitle(node), Foreground = Brush.Parse(colors.Item2),
            FontSize = 14, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        titleGrid.Children.Add(glyph);
        Grid.SetColumn(titleLabel, 1); titleGrid.Children.Add(titleLabel);
        var header = new Border { Background = Brush.Parse(colors.Item1), Child = titleGrid, CornerRadius = new CornerRadius(style.Shape=="rounded"?5:0) };
        Avalonia.Automation.AutomationProperties.SetName(header,T("StudioGraphCard"+kind)+" · "+CardTitle(node));
        PlaceControl(header, layout.Title);
        content.Children.Add(header);
        var summary = new TextBlock { FontSize = 11, Text = CardSummary(node), TextWrapping = TextWrapping.Wrap };
        if(SceneGraphDraft.IsInteger(node.NodeTypeId))summary.Name="GraphIntegerBindingCaption";
        var scope=_draft.FunctionScope(node.Id);
        var note=_draft.NodeNote(node.Id);
        var cardTip=scope is not null?EditorLocalization.Format("GraphFunctionOwner",scope.Name)+
            (string.IsNullOrEmpty(note)?"":"\n"+note):note;
        if((node.NodeTypeId is GraphNodeTypes.SendBehaviourInt or GraphNodeTypes.BehaviourIntEvent)&&
            SceneGraphDraft.ReadId(node,"entity_id") is Guid target)
        {
            var entity=_scene.Entities.FirstOrDefault(e=>e.Id==target);
            string targetTip=(entity is null?T("GraphMissing")+" · "+target.ToString("D"):BehaviourTargetLabel(entity))+"\n"+SceneGraphDraft.ReadValue(node,"signal");
            cardTip=string.IsNullOrEmpty(cardTip)?targetTip:cardTip+"\n"+targetTip;
        }
        if(GraphObjectContextIndex.HasPrimary2D(node.NodeTypeId))
        {
            var identity=ObjectTargetIdentity(node);
            if(identity.Length>0)cardTip=string.IsNullOrEmpty(cardTip)?identity:cardTip+"\n"+identity;
        }
        // Keep authored names and values legible when the canvas is zoomed out.
        var overview = CardTitle(node);
        if (!string.IsNullOrWhiteSpace(summary.Text)) overview += "\n" + summary.Text;
        if (!string.IsNullOrEmpty(cardTip) && !overview.Contains(cardTip,StringComparison.Ordinal)) overview += "\n" + cardTip;
        ToolTip.SetTip(card, overview);
        PlaceControl(summary, layout.Summary);
        content.Children.Add(summary);
        foreach (var port in cardPorts)
        {
            bool outgoing = port.Direction == "output";
            var button = new Button
            {
                Tag = new GraphPortButton(node.Id, port.Id, outgoing),
                Content = new TextBlock { Text = CardPortLabel(node,port.Id), FontSize = 11, TextWrapping = TextWrapping.Wrap,
                    TextAlignment = TextAlignment.Center },
                Padding = new Thickness(3), MinWidth = 0, MinHeight = 0,
                HorizontalContentAlignment = HorizontalAlignment.Center,
                Background = Brush.Parse(port.Id switch { "false"=>"#592F3A", "true"=>"#20483E", _=>outgoing?"#253F48":"#303947" }),
                BorderBrush = port.Id switch { "false"=>Brushes.Salmon, "true"=>Brushes.MediumAquamarine,
                    _=>outgoing?Brushes.LightSteelBlue:Brushes.SlateGray }
            };
            ToolTip.SetTip(button, CardPortLabel(node,port.Id,true) + " · " + T(outgoing ? "GraphPortDragHelp" : "GraphPortReverseDragHelp"));
            var portControl=outgoing&&port.DataType=="Flow"?InstallOutputMenu(button,node,port.Id,card):button;
            PlacePortControl(portControl,layout.Ports[port.Id]);
            button.Click += (_, _) =>
            {
                _groupNodes.Clear(); _selected = node.Id;
                if (outgoing) { _armed = (node.Id, port.Id); RefreshSelection(); RefreshInspector(); _status.Text = EditorLocalization.Format("GraphArmed", PortLabel(port.Id)); }
                else if (_armed is { } source) TryEdit(() => { _draft.Connect(source.Id, source.Port, node.Id); _armed = null; Refresh(); });
                else { RefreshSelection(); RefreshInspector(); _status.Text = T("GraphChooseOutput"); }
            };
            content.Children.Add(portControl);
        }
        Canvas.SetLeft(card, node.Position.X + _originX); Canvas.SetTop(card, node.Position.Y + _originY);
        ApplyOverviewTitle(content,layout);
        _canvas.Children.Add(card); _cards.Add(node.Id, card);
        var menu = new ContextMenu();
        void Item(string key, Action action, bool enabled = true)
        {
            var item = new MenuItem { Header = T(key), IsEnabled = enabled };
            item.Click += (_, _) => { _groupNodes.Clear(); _selected = node.Id; action(); };
            menu.Items.Add(item);
        }
        InstallCardVisualActions(node, summary, menu);
        bool nodeLiteral = HasEditableNumber(node);
        // Shared initial value remains distinct from this node's runtime operand.
        if (SceneGraphDraft.ReadId(node, "variable_id") is Guid variableId &&
            _draft.Document.Variables.FirstOrDefault(v => v.Id == variableId) is { } variable)
        {
            void EditDefault()
            {
                EditCardInteger(content,width,height,"InlineVariableDefault",variable.DefaultValue?.ToString()??"0",
                    T("ForgeInitial")+" · "+variable.Name,value=>_draft.UpdateVariable(variable.Id,variable.Name,value));
            }
            ToolTip.SetTip(summary, T("ForgeInitial") + " · " + variable.Name + " = " + (variable.DefaultValue?.ToString() ?? "0"));
            if (!nodeLiteral) summary.DoubleTapped += (_, e) => { EditDefault(); e.Handled = true; };
            Item("ForgeInitial", () => Avalonia.Threading.Dispatcher.UIThread.Post(EditDefault));
        }
        // Prefer the visible node operand over a shared variable default on double-click.
        // Keep one entry point for editable fields without changing the draggable header.
        void AddPencil(string name,string label,Action edit)
        {
            var pencil = new Button { Name=name, Content="✎", FontSize=14,
                MinWidth=0, MinHeight=0, Width=24, Height=20, Padding=new Thickness(0),
                HorizontalContentAlignment=HorizontalAlignment.Center, VerticalContentAlignment=VerticalAlignment.Center,
                Margin=new Thickness(2,0,0,0) };
            ToolTip.SetTip(pencil,T(label));
            Avalonia.Automation.AutomationProperties.SetName(pencil,T(label)+" · "+CardTitle(node));
            pencil.Click+=(_,e)=>{
                _groupNodes.Clear(); _selected=node.Id; RefreshSelection(); RefreshInspector();
                edit(); e.Handled=true;
            };
            Grid.SetColumn(pencil,2);titleGrid.Children.Add(pencil);
            ApplyOverviewTitle(content,layout);
        }
        if (HasInlineText(node))
        {
            bool message=node.NodeTypeId==GraphNodeTypes.Message;
            AddPencil(message?"GraphEditMessage":"GraphEditKey",message?"GraphEditMessageHint":"GraphKeyPhysical",
                ()=>EditCardText(content,node));
        }
        else if (nodeLiteral)
        {
            void EditLiteral()
            {
                if(content.Children.OfType<TextBox>().Any()||_draft.Find(node.Id) is not { } current||
                    !SceneGraphDraft.TryReadInlineLiteral(current,out int currentLiteral))return;
                string name=GraphNodeTypes.IsSessionDirect(node.NodeTypeId)||node.NodeTypeId==GraphNodeTypes.SendBehaviourInt
                    ?"InlineSessionLiteral":"InlineNodeLiteral";
                EditCardInteger(content,content.Width+4,content.Height+4,name,currentLiteral.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    T("GraphSessionLiteralEdit"),value=>_draft.SetInlineLiteral(current,value));
            }
            AddPencil("GraphEditNumber","GraphSessionLiteralEdit",EditLiteral);
            ToolTip.SetTip(summary,T("GraphSessionLiteralEdit"));
            summary.DoubleTapped+=(_,e)=>{_selected=node.Id;EditLiteral();e.Handled=true;};
            Item("GraphSessionLiteralEdit",()=>Avalonia.Threading.Dispatcher.UIThread.Post(EditLiteral));
        }
        if(node.NodeTypeId==GraphNodeTypes.CallFunction)
        {
            InstallInlineCallInputs(node,content,summary,menu,width,height);
            if(_draft.LocalFunctions().FirstOrDefault(f=>f.Id==SceneGraphDraft.ReadId(node,"function_id")) is { } definition)
                Item("GraphFunctionGoDefinition",()=>FocusNode(definition.EntryNodeId));
        }
        if(node.NodeTypeId==GraphNodeTypes.UserEvent) Item("GraphUserEventMakeEmitter",()=>TryEdit(()=>InsertLocalSignal(node.Id)));
        if(node.NodeTypeId==GraphNodeTypes.EmitUserEvent&&SceneGraphDraft.ReadId(node,"event_id") is Guid receiver&&_draft.Find(receiver) is not null)Item("GraphUserEventGoReceiver",()=>FocusNode(receiver));
        if (node.NodeTypeId is GraphNodeTypes.SendBehaviourInt or GraphNodeTypes.BehaviourIntEvent &&
            SceneGraphDraft.ReadId(node,"entity_id") is Guid endpoint)
        {
            Item("GraphBridgeLinks", async () => await ShowBridgeLinksAsync(endpoint));
            if (BridgeBinding(endpoint) is not null)
                Item("GraphBridgeOpen", async () => await OpenBridgeSourceAsync(endpoint));
        }
        if (SceneGraphDraft.VariableReferences(node).Any(pair => _draft.Document.Variables.Any(v => v.Id == pair.Id)))
            Item("GraphUses", async () => await ShowVariableUsesAsync(SceneGraphDraft.VariableReferences(node)
                .First(pair => _draft.Document.Variables.Any(v => v.Id == pair.Id)).Id));
        if(SceneGraphDraft.SupportsVariableDrop(node.NodeTypeId))
        {
            var bind=new MenuItem{Header=T("GraphVariableDropTitle"),Name="GraphVariableBindCard"};
            bind.Click+=async(_,_)=>await ShowVariableBindingAsync(node.Id);menu.Items.Add(bind);
        }
        if (SceneGraphDraft.IsInteger(node.NodeTypeId) && node.Properties.ContainsKey("operand_variable_id") &&
            !node.Properties.ContainsKey("value"))
            Item("GraphIntToConstant", () => EditCardInteger(content, width, height, "InlineUnbindInt", "0",
                T("GraphIntToConstant"), value => _draft.ReplaceIntegerOperand(node, value)));
        if(SceneGraphDraft.SupportsObjectTargetDrop(node.NodeTypeId))
        {
            var bindObject=new MenuItem{Header=T("GraphObjectDropBind"),Name="GraphObjectBindCard"};
            bindObject.Click+=async(_,_)=>await ShowObjectBindingAsync(node.Id);menu.Items.Add(bindObject);
        }
        InstallEventCommands(node,card,summary,menu);
        InstallInventorySlotsEditMenu(node,menu);
        Item("GraphTrace", async () => await ShowNodeTraceAsync(node.Id));
        Item("GraphNodeAppearance", () => EditNodeAppearance(node.NodeTypeId));
        Item("GraphDuplicateNode", () => TryEdit(DuplicateSelection), _draft.CanDuplicate(node.Id));
        Item("GraphBypassNode", () => TryEdit(() =>
        {
            var next = _draft.BypassNode(node.Id);
            _selected = next; _armed = null; Refresh(); FocusNode(next);
            _status.Text = T("GraphBypassDone");
        }), _draft.CanBypassNode(node.Id));
        Item("GraphDeleteNode", () => { _draft.Remove(node.Id); _selected = null; _armed = null; Refresh(); }, _draft.CanRemove(node.Id));
        card.ContextMenu = menu;
        InstallNodeResize(card, content, node);
        Point start = default; bool dragging = false, previewMoved = false;
        GraphDocument? pressDocument = null;
        GraphNode[] moving = [];
        GraphSnapSession? snapSession = null;
        header.PointerPressed += (_, e) =>
        {
            if (e.Source is Visual hit && (hit is Button || hit.GetVisualAncestors().Any(v=>v is Button))) return;
            if (_canvasPointerBusy || !e.GetCurrentPoint(header).Properties.IsLeftButtonPressed) return;
            _scroll.Focus();
            if (_zoom < .7 && e.ClickCount == 2 && e.KeyModifiers == KeyModifiers.None)
            {
                _groupNodes.Clear();
                _selected=node.Id;
                RefreshSelection();
                RefreshInspector();
                FrameCardSet(new[]{ node.Id });
                e.Handled=true;
                return;
            }
            if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) { ToggleGroupNode(node.Id); e.Handled = true; return; }
            ShowGraphSidebar(GraphSidebarSection.Properties);
            _selected = node.Id; RefreshSelection(); RefreshInspector();
            pressDocument = _draft.Document;
            previewMoved = false;
            moving = pressDocument.Nodes.Where(n => n.Id == node.Id || _groupNodes.Contains(n.Id)).ToArray();
            snapSession = _magnetAlignment ? CaptureSnapGeometry(moving) : null;
            start = e.GetPosition(_canvas); dragging = true; _canvasPointerBusy = true; e.Pointer.Capture(header); e.Handled = true;
        };
        header.PointerMoved += (_, e) =>
        {
            if (!dragging) return;
            previewMoved = true;
            var delta = e.GetPosition(_canvas) - start;
            GraphSnapSession.Result? snap = _magnetAlignment && snapSession is not null &&
                !e.KeyModifiers.HasFlag(KeyModifiers.Alt) && (Math.Abs(delta.X) + Math.Abs(delta.Y)) * _zoom >= 2
                ? snapSession.Align(delta, Math.Min(32, 8 / _zoom)) : null;
            var requested = snap?.Offset ?? delta;
            double dx = Math.Clamp(requested.X, 4 - _originX - moving.Min(n => n.Position.X), 100000 - moving.Max(n => n.Position.X));
            double dy = Math.Clamp(requested.Y, 4 - _originY - moving.Min(n => n.Position.Y), 100000 - moving.Max(n => n.Position.Y));
            foreach (var n in moving)
            {
                Canvas.SetLeft(_cards[n.Id], n.Position.X + _originX + dx);
                Canvas.SetTop(_cards[n.Id], n.Position.Y + _originY + dy);
            }
            DrawEdges();
            if (snap is { } aligned && snapSession is not null)
            {
                ShowSnapGuide(_snapVerticalGuide, snapSession, aligned.Horizontal, new Vector(dx, dy), true);
                ShowSnapGuide(_snapHorizontalGuide, snapSession, aligned.Vertical, new Vector(dx, dy), false);
            }
            else ClearSnapGuides();
        };
        header.PointerReleased += (_, e) =>
        {
            if (!dragging) return;
            dragging = false; _canvasPointerBusy = false; e.Pointer.Capture(null); ClearSnapGuides(); snapSession = null;
            var x = Canvas.GetLeft(card) - _originX; var y = Canvas.GetTop(card) - _originY;
            _draft.MoveGroup(moving.Select(n => n.Id).ToHashSet(), x - node.Position.X, y - node.Position.Y);
            // A plain click does not change authoring or geometry. Refresh all selection and
            // side-panel state as usual, but do not detach the card the user just selected.
            RefreshCore(!previewMoved && ReferenceEquals(pressDocument, _draft.Document) ? pressDocument : null);
            pressDocument = null;
            e.Handled = true;
        };
        header.PointerCaptureLost += (_, _) =>
        {
            if (!dragging) return;
            dragging = false; _canvasPointerBusy = false; ClearSnapGuides(); snapSession = null; pressDocument = null;
            foreach (var n in moving)
            {
                Canvas.SetLeft(_cards[n.Id], n.Position.X + _originX);
                Canvas.SetTop(_cards[n.Id], n.Position.Y + _originY);
            }
            DrawEdges();
        };
    }

    /// <summary>Provides a concise value preview while details remain editable in the inspector.</summary>
    /// <summary>Localized labels for the three allowed gameplay snapshot counters.</summary>
    private static string GameCounterLabel(string source) => T(source switch
    {
        "health" => "GraphGameHealth", "collected" => "GraphGameCollected", "goal" => "GraphGameGoal", "speed_percent" => "GraphGameSpeedPercent", "player_moving" => "GraphGameMoving", _ => "GraphMissing"
    });

    /// <summary>Show a constant or its named graph variable in compact transform node cards.</summary>
    private string TransformOperandLabel(GraphNode node,string valueKey,string variableKey) =>
        SceneGraphDraft.ReadId(node,variableKey) is Guid id
            ? "$"+(_draft.VariableNameForNode(node.Id, id) ?? T("GraphMissing"))
            : SceneGraphDraft.ReadValue(node,valueKey);

    /// <summary>Compact symbols distinguish assignment from equality and are the same in both UI languages.</summary>
    private static string SessionOperationLabel(string type,string operation)=>operation switch
    {
        "set"=>"=", "add"=>"+=", "subtract"=>"-=", "eq"=>"==", "ne"=>"≠",
        "lt"=>"<", "le"=>"≤", "gt"=>">", "ge"=>"≥", _=>T("GraphMissing")
    };

    /// <summary>Localize the fixed set of pose fields and their units.</summary>
    private static string PoseFieldLabel(string source)=>T(source switch
    {
        "position_x"=>"GraphPoseX","position_y"=>"GraphPoseY","rotation_degrees"=>"GraphPoseAngle",
        "scale_x_percent"=>"GraphPoseScaleX","scale_y_percent"=>"GraphPoseScaleY",_=>"GraphMissing"
    });

    /// <summary>Localize the seven supported committed animation state fields.</summary>
    private static string AnimationFieldLabel(string source)=>T(source switch
    {
        "frame"=>"GraphAnimationFrame","sequence"=>"GraphAnimationSequence","progress_percent"=>"GraphAnimationProgress",
        "paused"=>"GraphAnimationPaused","finished"=>"GraphAnimationFinished","frame_count"=>"GraphAnimationFrameCount",
        "sequence_length"=>"GraphAnimationSequenceLength",_=>"GraphMissing"
    });

    /// <summary>Localize 3D position, angle and scale fields with their units.</summary>
    private static string Position3DFieldLabel(string source)=>T(source switch
    {
        "position_x"=>"GraphPosition3DX","position_y"=>"GraphPosition3DY","position_z"=>"GraphPosition3DZ",
        "rotation_x_degrees"=>"GraphPose3DRotationX","rotation_y_degrees"=>"GraphPose3DRotationY","rotation_z_degrees"=>"GraphPose3DRotationZ",
        "scale_x_percent"=>"GraphPose3DScaleX","scale_y_percent"=>"GraphPose3DScaleY","scale_z_percent"=>"GraphPose3DScaleZ",_=>"GraphMissing"
    });

    private enum StudioGraphCardRole { Event, Condition, Action, Function, End }

    /// <summary>Classify existing node contracts; neither the colors nor glyphs alter the actual port or runtime semantics.</summary>
    private static StudioGraphCardRole StudioCardRole(string type,bool branch)=>type switch
    {
        GraphNodeTypes.FunctionEntry or GraphNodeTypes.CallFunction or GraphNodeTypes.ReturnFunction => StudioGraphCardRole.Function,
        GraphNodeTypes.End=>StudioGraphCardRole.End,
        _ when SceneGraphDraft.IsEvent(type)=>StudioGraphCardRole.Event,
        _ when branch=>StudioGraphCardRole.Condition,
        _=>StudioGraphCardRole.Action
    };

    /// <summary>Share the exact graph-role palette between the canvas and selected-node inspector.</summary>
    private static (string Background,string Foreground) StudioRoleColors(StudioGraphCardRole kind) => kind switch
    {
        StudioGraphCardRole.Event => ("#592D72","#F1D2FF"),
        StudioGraphCardRole.Condition => ("#1D4773","#D1EDFF"),
        StudioGraphCardRole.Action => ("#67461D","#FFE3A5"),
        StudioGraphCardRole.Function => ("#25473F","#B1F5E0"),
        _ => ("#343D49","#D7DEE8")
    };

    /// <summary>Keep the semantic node label separate from its decorative role glyph.</summary>
    private string CardTitle(GraphNode node) =>
        node.NodeTypeId==GraphNodeTypes.CallFunction&&
            _draft.LocalFunctions().FirstOrDefault(f=>f.Id==SceneGraphDraft.ReadId(node,"function_id")) is { } function
            ? function.Name : NodeLabel(node.NodeTypeId);

    private static string StudioCardGlyph(StudioGraphCardRole kind) => kind switch
    {
        StudioGraphCardRole.Event => "⚡", StudioGraphCardRole.Condition => "◇",
        StudioGraphCardRole.Action => "▶", StudioGraphCardRole.Function => "ƒ", _ => "■"
    };

    /// <summary>Give named calls a concise signature; the inspector keeps exact editable bindings.</summary>
    private string CardDetails(GraphNode node)
    {
        if(node.NodeTypeId!=GraphNodeTypes.CallFunction||_draft.LocalFunctions().FirstOrDefault(f=>f.Id==SceneGraphDraft.ReadId(node,"function_id")) is not { } function)return Summary(node);
        var variables=_draft.VariablesForNode(node.Id);
        string Value(GraphFunctionParameter p)
        {
            var binding=SceneGraphDraft.ReadCallBinding(node,"inputs",p.Id);
            if(binding.ValueKind==System.Text.Json.JsonValueKind.Undefined)return p.DefaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if(binding.ValueKind==System.Text.Json.JsonValueKind.Number)return binding.GetRawText();
            if(binding.ValueKind==System.Text.Json.JsonValueKind.String&&binding.TryGetGuid(out var id))return variables.FirstOrDefault(v=>v.Id==id)?.Name??T("GraphMissing");
            return T("GraphMissing");
        }
        var signature=EditorLocalization.Format("GraphNamedCallSignature",function.Inputs.Length,function.Outputs.Length);
        return signature+string.Concat(function.Inputs.Select(p=>"\n↘ "+p.Name+" = "+Value(p)))+
            string.Concat(function.Outputs.Select(p=>{
                var binding=SceneGraphDraft.ReadCallBinding(node,"outputs",p.Id);
                string target=binding.ValueKind==System.Text.Json.JsonValueKind.Undefined?T("GraphFunctionDiscard"):
                    binding.ValueKind==System.Text.Json.JsonValueKind.String&&binding.TryGetGuid(out var id)?
                    variables.FirstOrDefault(v=>v.Id==id)?.Name??T("GraphMissing"):T("GraphMissing");
                return "\n↗ "+p.Name+" → "+target;
            }));
    }

    /// <summary>Show a short annotated preview without replacing the node's functional summary.</summary>
    private string CardSummary(GraphNode node) => _draft.NodeNote(node.Id) is { } note
        ? CardDetails(node)+"\n✎ "+GraphNodeNotes.Preview(note) : CardDetails(node);

    /// <summary>Marked outline entries remain linked to the same stable node identity.</summary>
    private string NoteLabel(Guid id,string label) => _draft.NodeNote(id) is null?label:"✎ "+label;

    /// <summary>Independent note authoring for every node, including events and nodes without runtime fields.</summary>
    private void BuildNodeNoteEditor(GraphNode node)
    {
        var note=_draft.NodeNote(node.Id);
        var content=new StackPanel {Spacing=5};
        var input=new TextBox {Name="GraphNodeNoteInput",Text=note??"",MaxLength=GraphNodeNotes.MaxLength,
            AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=65,IsEnabled=_draft.NotesEditable};
        content.Children.Add(input);
        content.Children.Add(Label(T(_draft.NotesEditable?"GraphNoteHelp":"GraphNoteInvalid")));
        var apply=MakeButton("GraphNoteApply",()=>TryEdit(()=>{_draft.SetNodeNote(node.Id,input.Text??"");Refresh();}));
        apply.Name="GraphNodeNoteApply";
        apply.IsEnabled=_draft.NotesEditable;
        content.Children.Add(apply);
        _inspector.Children.Add(new Expander {Name="GraphNodeNoteExpander",Header=T("GraphNodeNote"),
            IsExpanded=note is not null,HorizontalAlignment=HorizontalAlignment.Stretch,Content=content});
    }

#if FORGE_EDITOR_TEST
    private bool _previousSummaryEntityLookup;
#endif

    /// <summary>Decode the 2D entity UUID once per label, retaining the first authored record without caching scene data.</summary>
    private ForgeSceneEntity? SummaryEntity(GraphNode node, string key)
    {
#if FORGE_EDITOR_TEST
        if (_previousSummaryEntityLookup)
            return _scene.Entities.FirstOrDefault(e => e.Id == SceneGraphDraft.ReadId(node, key));
#endif
        if (SceneGraphDraft.ReadId(node, key) is not Guid id) return null;
        foreach (var entity in _scene.Entities)
            if (entity.Id == id) return entity;
        return null;
    }

    private enum HudLabelKind { Text, Button, Any }
    private sealed record HudLabelProjection(System.Text.Json.JsonElement Revision,
        Dictionary<Guid, string> Texts, Dictionary<Guid, string> Buttons, Dictionary<Guid, string> All);
    private HudLabelProjection? _hudLabelProjection;
#if FORGE_EDITOR_TEST
    private bool _previousHudLabelProjection;
#endif

    /// <summary>Resolve only immutable authored HUD captions; never share mutable HUD records with editing or runtime.</summary>
    private string? HudSummaryLabel(GraphNode node, string key, HudLabelKind kind)
    {
#if FORGE_EDITOR_TEST
        if (_previousHudLabelProjection)
        {
            IEnumerable<HudText> previous = kind switch
            {
                HudLabelKind.Button => SceneHud.Read(_scene).Buttons,
                HudLabelKind.Text => SceneHud.Read(_scene).Texts,
                _ => SceneHud.Elements(_scene)
            };
            return previous.FirstOrDefault(item => item.Id == SceneGraphDraft.ReadId(node, key))?.Text;
        }
#endif
        if (!SceneHud.TryGetLabelRevision(_scene, out var revision))
        {
            _hudLabelProjection = null;
            // Keep the authoritative reader's missing/invalid distinction and strict diagnostic.
            _ = SceneHud.Read(_scene);
            return null;
        }
        if (_hudLabelProjection is not { } projection || !projection.Revision.Equals(revision))
        {
            _hudLabelProjection = null;
            var hud = SceneHud.Read(_scene);
            projection = new(revision, hud.Texts.ToDictionary(t => t.Id, t => t.Text),
                hud.Buttons.ToDictionary(t => t.Id, t => t.Text),
                hud.Texts.Concat(hud.Images).Concat(hud.Meters).Concat(hud.Buttons).ToDictionary(t => t.Id, t => t.Text));
            _hudLabelProjection = projection;
        }
        if (SceneGraphDraft.ReadId(node, key) is not Guid id) return null;
        return (kind switch
        {
            HudLabelKind.Button => projection.Buttons,
            HudLabelKind.Text => projection.Texts,
            _ => projection.All
        }).GetValueOrDefault(id);
    }

    /// <summary>Render the existing Int32 bindings without changing properties, edges or defaults. Card, finder and rules share this caption.</summary>
    internal string IntegerBindingSummary(GraphNode node)
    {
        string Variable(string field)
        {
            if (!node.Properties.TryGetValue(field,out var raw)) return "⚠ "+T("GraphMissing");
            if (raw.ValueKind!=System.Text.Json.JsonValueKind.String || !raw.TryGetGuid(out var id) || id==Guid.Empty)
                return "⚠ "+T("GraphIntInvalidReference");
            var name=_draft.VariableNameForNode(node.Id,id);
            return name is null?"⚠ "+T("GraphMissing")+" ["+id.ToString("N")[..8]+"]":FormulaName(name);
        }
        string Operand()
        {
            if(node.Properties.ContainsKey("operand_variable_id"))
                return node.Properties.ContainsKey("value")?"⚠ "+T("GraphIntConflictingSources"):Variable("operand_variable_id");
            if(!node.Properties.TryGetValue("value",out var raw)||raw.ValueKind!=System.Text.Json.JsonValueKind.Number||!raw.TryGetInt32(out int value))
                return "⚠ "+T("GraphIntInvalidValue");
            if(value==0&&GraphNodeTypes.RequiresNonZero(node.NodeTypeId))return "⚠ "+T("GraphDivisorInvalid");
            return value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        string target=Variable("variable_id"), operand=Operand();
        return IntegerExpression(node.NodeTypeId,target,operand);
    }

    /// <summary>Keep literal numbers distinct from names that look like values or expressions.</summary>
    private static string FormulaName(string name) =>
        name.Length>0 && !char.IsDigit(name[0]) && name.All(c=>char.IsLetterOrDigit(c)||c is '_' or ' ' or '.')
            ? name : "«"+name+"»";

    /// <summary>Use the same expression for the card, rule, search and uncommitted inspector fields.</summary>
    private static string IntegerExpression(string type,string target,string operand)
    {
        string operation=type switch
        {
            GraphNodeTypes.AddInt=>"+",GraphNodeTypes.SubtractInt=>"−",GraphNodeTypes.MultiplyInt=>"×",
            GraphNodeTypes.DivideInt=>"÷",GraphNodeTypes.ModuloInt=>"%",
            GraphNodeTypes.BranchIntGe=>"≥",GraphNodeTypes.BranchIntGt=>">",GraphNodeTypes.BranchIntLe=>"≤",
            GraphNodeTypes.BranchIntLt=>"<",GraphNodeTypes.BranchIntEq=>"=",GraphNodeTypes.BranchIntNe=>"≠",_=>""
        };
        return type==GraphNodeTypes.SetInt?target+" ← "+operand:
            GraphNodeTypes.IsBranch(type)?target+" "+operation+" "+operand:
            target+" ← "+target+" "+operation+" "+operand;
    }

    private string Summary(GraphNode node) => Summary(node,null);

#if FORGE_EDITOR_TEST
    private bool _previousFinderAnimationForSmoke,_measureFinderAnimationForSmoke;
    private (int Runs,long Bytes,double Milliseconds) _lastFinderAnimationForSmoke;
#endif

    /// <summary>Strictly parse an animation target once per synchronous finder pass, or use the ordinary reader.</summary>
    private static SceneAnimationLibrary? FinderAnimationLibrary(ForgeSceneEntity entity,Dictionary<ForgeSceneEntity,SceneAnimationLibrary?>? reads)
    {
        if(reads is null)return SceneAnimationLibrary.Read(entity);
        if(!reads.TryGetValue(entity,out var library))reads.Add(entity,library=SceneAnimationLibrary.Read(entity));
        return library;
    }

    /// <summary>Resolve the exact authored node label; optional animation facts are scoped to one finder pass.</summary>
    private string Summary(GraphNode node,Dictionary<ForgeSceneEntity,SceneAnimationLibrary?>? animationReads)
    {
        if(node.NodeTypeId==GraphNodeTypes.UserEvent)return _draft.UserEvents().FirstOrDefault(e=>e.EntryNodeId==node.Id)?.Name??T("GraphMissing");
        if(node.NodeTypeId==GraphNodeTypes.EmitUserEvent)return _draft.UserEvents().FirstOrDefault(e=>e.EntryNodeId==SceneGraphDraft.ReadId(node,"event_id"))?.Name??("⚠ "+T("GraphMissing"));
        if(node.NodeTypeId==GraphNodeTypes.FunctionEntry) return _draft.LocalFunctions().FirstOrDefault(f=>f.EntryNodeId==node.Id)?.Name??T("GraphMissing");
        if(node.NodeTypeId==GraphNodeTypes.CallFunction) return _draft.LocalFunctions().FirstOrDefault(f=>f.Id==SceneGraphDraft.ReadId(node,"function_id"))?.Name??T("GraphMissing");
        if (node.NodeTypeId == GraphNodeTypes.Message) return SceneGraphDraft.ReadValue(node, "text");
        if (node.NodeTypeId == GraphNodeTypes.PlayMaterialAudio)
        {
            var e = SummaryEntity(node, "entity_id");
            if (e is null) return ObjectTargetCaption(node,"entity_id");
            var material = _project.Materials.FirstOrDefault(m => m.Id == SceneMaterials.Read(e));
            return ObjectTargetCaption(node,"entity_id") + " · " + (material?.Sound is { } sound ? System.IO.Path.GetFileName(sound.AssetPath) : T("MaterialSoundNone"));
        }
        if (node.NodeTypeId is GraphNodeTypes.PlayAudio or GraphNodeTypes.StopAudio or GraphNodeTypes.SetAudioVolume)
        {
            var asset = SceneGraphDraft.ReadValue(node, "asset_path");
            string label = string.IsNullOrEmpty(asset) ? T("GraphMissing") : System.IO.Path.GetFileName(asset);
            if (node.NodeTypeId != GraphNodeTypes.StopAudio) label += " · " + SceneGraphDraft.ReadValue(node, "volume") + "%";
            if (node.NodeTypeId == GraphNodeTypes.PlayAudio && node.Properties.TryGetValue("loop", out var loop) &&
                loop.ValueKind == System.Text.Json.JsonValueKind.True) label += " · " + T("GraphAudioLoop");
            return label;
        }
        if (GraphNodeTypes.IsSpeedRead3D(node.NodeTypeId))
            return (ScenePrimitives3D.Read(_scene).FirstOrDefault(e=>e.Id==SceneGraphDraft.ReadId(node,"object_3d_id")).Name ?? T("GraphMissing"))
                + " → " + (_draft.VariableNameForNode(node.Id, SceneGraphDraft.ReadId(node,"variable_id")) ?? T("GraphMissing"));
        if(node.NodeTypeId is GraphNodeTypes.ReadPosition3D or GraphNodeTypes.ReadPose3D)
            return (ScenePrimitives3D.Read(_scene).FirstOrDefault(e=>e.Id==SceneGraphDraft.ReadId(node,"object_3d_id")).Name??T("GraphMissing"))+
                " · "+Position3DFieldLabel(SceneGraphDraft.ReadValue(node,"source"))+" → "+
                (_draft.VariableNameForNode(node.Id, SceneGraphDraft.ReadId(node,"variable_id"))??T("GraphMissing"));
        if (node.NodeTypeId == GraphNodeTypes.ReadTransform2D)
            return (ObjectTargetCaption(node,"entity_id")) +
                " · " + PoseFieldLabel(SceneGraphDraft.ReadValue(node,"source")) + " → " +
                (_draft.VariableNameForNode(node.Id, SceneGraphDraft.ReadId(node,"variable_id")) ?? T("GraphMissing"));
        if (node.NodeTypeId == GraphNodeTypes.ReadAnimationState)
            return (ObjectTargetCaption(node,"entity_id")) +
                " · " + AnimationFieldLabel(SceneGraphDraft.ReadValue(node,"source")) + " → " +
                (_draft.VariableNameForNode(node.Id, SceneGraphDraft.ReadId(node,"variable_id")) ?? T("GraphMissing"));
        if (node.NodeTypeId == GraphNodeTypes.ReadGameInt)
            return GameCounterLabel(SceneGraphDraft.ReadValue(node, "source")) + " · " +
                (_draft.VariableNameForNode(node.Id, SceneGraphDraft.ReadId(node, "variable_id")) ?? T("GraphMissing"));
        if(node.NodeTypeId==GraphNodeTypes.BehaviourIntEvent)
            return (ObjectTargetCaption(node,"entity_id"))+" · "+
                EndpointLabel(SceneGraphDraft.ReadValue(node,"signal"),GraphIntEndpointDirection.Event)+" → "+
                (_draft.VariableNameForNode(node.Id, SceneGraphDraft.ReadId(node,"variable_id"))??T("GraphMissing"));
        if(node.NodeTypeId==GraphNodeTypes.SendBehaviourInt)
            return (ObjectTargetCaption(node,"entity_id"))+
                " · "+EndpointLabel(SceneGraphDraft.ReadValue(node,"signal"),GraphIntEndpointDirection.Command)+" ("+TransformOperandLabel(node,"value","operand_variable_id")+")";
        if (GraphNodeTypes.IsSessionDirect(node.NodeTypeId))
            return SceneGraphDraft.ReadValue(node,"key")+" "+SessionOperationLabel(node.NodeTypeId,SceneGraphDraft.ReadValue(node,"operation"))+" "+
                TransformOperandLabel(node,"value","operand_variable_id");
        if (GraphNodeTypes.IsSession(node.NodeTypeId))
            return SceneGraphDraft.ReadValue(node, "key") + " · " +
                (_draft.VariableNameForNode(node.Id, SceneGraphDraft.ReadId(node, "variable_id")) ?? T("GraphMissing"));
        if (node.NodeTypeId == GraphNodeTypes.MessageInt)
            return SceneGraphDraft.ReadValue(node, "text") + "[" +
                (_draft.VariableNameForNode(node.Id, SceneGraphDraft.ReadId(node, "variable_id")) ?? T("GraphMissing")) + "]";
        if (GraphNodeTypes.IsMotion3D(node.NodeTypeId)||GraphNodeTypes.IsFreeTransform3DCommand(node.NodeTypeId))
        {
            bool scale=node.NodeTypeId==GraphNodeTypes.SetScale3D;
            bool rotation=GraphNodeTypes.IsRotation3DCommand(node.NodeTypeId);
            return (ScenePrimitives3D.Read(_scene).FirstOrDefault(e=>e.Id==SceneGraphDraft.ReadId(node,"object_3d_id")).Name ?? T("GraphMissing"))
                + $" · ({TransformOperandLabel(node,scale?"x_percent":"x_tenths","operand_variable_id")}, {TransformOperandLabel(node,scale?"y_percent":"y_tenths","secondary_operand_variable_id")}, {TransformOperandLabel(node,scale?"z_percent":"z_tenths","tertiary_operand_variable_id")})"+(scale?"%":rotation?" ×0.1°":" ×0.1");
        }
        if (node.NodeTypeId is GraphNodeTypes.ApplyImpulse2D or GraphNodeTypes.SetVelocity2D)
            return (ObjectTargetCaption(node,"entity_id")) +
                $" · ({TransformOperandLabel(node,"x_tenths","operand_variable_id")}, {TransformOperandLabel(node,"y_tenths","secondary_operand_variable_id")})";
        if(node.NodeTypeId is GraphNodeTypes.SetAngularVelocity2D or GraphNodeTypes.ApplyAngularImpulse2D)
            return (ObjectTargetCaption(node,"entity_id"))
                + " · " + TransformOperandLabel(node,"angular_units","operand_variable_id");
        if (GraphNodeTypes.IsTransformCommand(node.NodeTypeId))
            return (ObjectTargetCaption(node,"entity_id")) +
                (GraphNodeTypes.IsPairTransformCommand(node.NodeTypeId)
                    ? $" · ({TransformOperandLabel(node,"x","operand_variable_id")}, {TransformOperandLabel(node,"y","secondary_operand_variable_id")})" + (node.NodeTypeId == GraphNodeTypes.Translate2D ? " ×0.1" : node.NodeTypeId == GraphNodeTypes.SetScale2D ? "%" : "")
                    : $" · {TransformOperandLabel(node,"degrees","operand_variable_id")}" + (node.NodeTypeId == GraphNodeTypes.Rotate2D ? " ×0.1°" : "°"));
        if (node.NodeTypeId is GraphNodeTypes.ZoomCamera or GraphNodeTypes.PlayerSpeed) return SceneGraphDraft.ReadValue(node, "percent") + "%";
        if(node.NodeTypeId==GraphNodeTypes.BranchDistance2D)
            return ObjectTargetCaption(node,"entity_id")+" ↔ "+ObjectTargetCaption(node,"other_entity_id")+
                " · ≤ "+SceneGraphDraft.ReadValue(node,"radius");
        if (node.NodeTypeId==GraphNodeTypes.BranchRay2D||GraphNodeTypes.IsTileRoute2D(node.NodeTypeId))
            return (ObjectTargetCaption(node,"entity_id"))
                + " → " + (ObjectTargetCaption(node,"other_entity_id"))
                +(node.NodeTypeId==GraphNodeTypes.ReadTileRouteLength2D?" → "+(_draft.VariableNameForNode(node.Id, SceneGraphDraft.ReadId(node,"variable_id"))??T("GraphMissing")):"");
        if (node.NodeTypeId is GraphNodeTypes.BranchRay3D or GraphNodeTypes.BranchLastContact3D or GraphNodeTypes.BranchPersistentContact3D or GraphNodeTypes.BranchSensorContact3D || GraphNodeTypes.IsContactEvent3D(node.NodeTypeId))
        {
            var objects = ScenePrimitives3D.Read(_scene);
            return (objects.FirstOrDefault(e => e.Id == SceneGraphDraft.ReadId(node, "from_3d_id")).Name ?? T("GraphMissing"))
                + " → " + (objects.FirstOrDefault(e => e.Id == SceneGraphDraft.ReadId(node, "to_3d_id")).Name ?? T("GraphMissing"))
                + (node.NodeTypeId is GraphNodeTypes.BranchPersistentContact3D or GraphNodeTypes.BranchSensorContact3D ? " · "+T(SceneGraphDraft.ReadValue(node,"contact_set") switch
                    {"0"=>"GraphPersistentContactActive","1"=>"GraphPersistentContactBegan","2"=>"GraphPersistentContactEnded",_=>"GraphMissing"}) : "");
        }
        if (node.NodeTypeId==GraphNodeTypes.BranchGround3D)
            return (ScenePrimitives3D.Read(_scene).FirstOrDefault(e=>e.Id==SceneGraphDraft.ReadId(node,"object_3d_id")).Name??T("GraphMissing"))
                + " · ≤ "+SceneGraphDraft.ReadValue(node,"distance_mm")+" mm · Ny ≥ "+SceneGraphDraft.ReadValue(node,"normal_percent")+"%";
        if (GraphNodeTypes.IsSphere3D(node.NodeTypeId))
        {
            string label=(ScenePrimitives3D.Read(_scene).FirstOrDefault(e=>e.Id==SceneGraphDraft.ReadId(node,"object_3d_id")).Name??T("GraphMissing"))
                + " · r=" + SceneGraphDraft.ReadValue(node,"radius_tenths") + " × 0.1";
            return node.NodeTypeId==GraphNodeTypes.ReadSphereCount3D
                ? label+" → "+(_draft.VariableNameForNode(node.Id, SceneGraphDraft.ReadId(node,"variable_id"))??T("GraphMissing"))
                : label;
        }
        if (node.NodeTypeId == GraphNodeTypes.BranchArea2D)
            return (ObjectTargetCaption(node,"entity_id"))
                + " · ½ " + SceneGraphDraft.ReadValue(node, "half_width") + " × " + SceneGraphDraft.ReadValue(node, "half_height");
        if (node.NodeTypeId == GraphNodeTypes.CreateJoint2D)
            return (ObjectTargetCaption(node,"entity_id"))
                + " → " + (ObjectTargetCaption(node,"other_entity_id"))
                + " · " + SceneGraphDraft.ReadValue(node,"length");
        if (GraphNodeTypes.IsSpeed3D(node.NodeTypeId))
            return (ScenePrimitives3D.Read(_scene).FirstOrDefault(e=>e.Id==SceneGraphDraft.ReadId(node,"object_3d_id")).Name ?? T("GraphMissing"))
                + " ≥ " + SceneGraphDraft.ReadValue(node,"speed_tenths") + " × 0.1 " +
                T(node.NodeTypeId==GraphNodeTypes.BranchAngularSpeed3D?"GraphAngularSpeed3DUnit":"GraphLinearSpeed3DUnit");
        if (node.NodeTypeId == GraphNodeTypes.BranchBodySpeed2D)
            return (ObjectTargetCaption(node,"entity_id"))
                + " ≥ " + SceneGraphDraft.ReadValue(node,"speed_tenths") + " × 0.1 m/s";
        if (node.NodeTypeId is GraphNodeTypes.BranchJointLength2D or GraphNodeTypes.BreakJoint2D)
            return (ObjectTargetCaption(node,"entity_id"))
                + (node.NodeTypeId == GraphNodeTypes.BranchJointLength2D ? " ≥ " + SceneGraphDraft.ReadValue(node, "length") : "");
        if (SceneGraphDraft.IsContactEvent(node.NodeTypeId))
            return (ObjectTargetCaption(node,"entity_id"))
                + " ↔ " + (ObjectTargetCaption(node,"other_entity_id"));
        if (SceneGraphDraft.IsTrigger(node.NodeTypeId) || node.NodeTypeId == GraphNodeTypes.FollowCamera)
            return ObjectTargetCaption(node,"entity_id");
        if (node.NodeTypeId == GraphNodeTypes.UiClick) return HudSummaryLabel(node, "button_id", HudLabelKind.Button) ?? T("GraphMissing");
        if (SceneGraphDraft.IsKeyEvent(node.NodeTypeId)) return KeyLabel(SceneGraphDraft.ReadValue(node, "key"));
        if (node.NodeTypeId == GraphNodeTypes.SetHudButtonEnabled)
            return (HudSummaryLabel(node, "button_id", HudLabelKind.Button) ?? T("GraphMissing"))
                + " · " + T(node.Properties.TryGetValue("enabled", out var enabledFlag) && enabledFlag.ValueKind == System.Text.Json.JsonValueKind.True
                    ? "GraphHudButtonEnabled" : "GraphHudButtonDisabled");
        if (node.NodeTypeId is GraphNodeTypes.SetHudText or GraphNodeTypes.SetHudButtonText)
        {
            bool button = node.NodeTypeId == GraphNodeTypes.SetHudButtonText;
            return (HudSummaryLabel(node, button ? "button_id" : "element_id", button ? HudLabelKind.Button : HudLabelKind.Text) ?? T("GraphMissing"))
                + " · " + SceneGraphDraft.ReadValue(node, "text");
        }
        if (node.NodeTypeId == GraphNodeTypes.SetHudVisible)
            return (HudSummaryLabel(node, "element_id", HudLabelKind.Any) ?? T("GraphMissing"))
                + " · " + T(node.Properties.TryGetValue("visible", out var hudFlag) && hudFlag.ValueKind == System.Text.Json.JsonValueKind.True
                    ? "GraphVisible" : "GraphInvisible");
        if (node.NodeTypeId is GraphNodeTypes.SelectAnimation or GraphNodeTypes.AnimationCompleted or GraphNodeTypes.BranchAnimationClip)
        {
            var target = SummaryEntity(node, "entity_id");
            var clip = target is null ? null : FinderAnimationLibrary(target,animationReads)?.Find(SceneGraphDraft.ReadId(node, "clip_id"));
            return ObjectTargetCaption(node,"entity_id") + " · " + (clip?.Name ?? T("GraphMissing"));
        }
        if (node.NodeTypeId == GraphNodeTypes.AnimationMarker)
        {
            var target=SummaryEntity(node, "entity_id");
            var marker=target is null?null:FinderAnimationLibrary(target,animationReads)?.Clips.SelectMany(c=>c.Clip.Markers??[])
                .OfType<AnimationFrameMarker>().FirstOrDefault(m=>m.Id==SceneGraphDraft.ReadId(node,"marker_id"));
            return ObjectTargetCaption(node,"entity_id")+" · ◆ "+(marker?.Name??T("GraphMissing"));
        }
        if (node.NodeTypeId == GraphNodeTypes.ControlAnimation)
            return (ObjectTargetCaption(node,"entity_id"))
                + " · " + AnimationActionLabel(SceneGraphDraft.ReadValue(node, "action"));
        if (node.NodeTypeId == GraphNodeTypes.SetVisible3D)
            return (ScenePrimitives3D.Read(_scene).FirstOrDefault(e=>e.Id==SceneGraphDraft.ReadId(node,"object_3d_id")).Name ?? T("GraphMissing"))
                + " · " + T(node.Properties.TryGetValue("visible",out var flag3D) && flag3D.ValueKind == System.Text.Json.JsonValueKind.True
                    ? "GraphVisible" : "GraphInvisible");
        if (node.NodeTypeId == GraphNodeTypes.SetColor3D)
            return (ScenePrimitives3D.Read(_scene).FirstOrDefault(e=>e.Id==SceneGraphDraft.ReadId(node,"object_3d_id")).Name ?? T("GraphMissing"))
                + " · " + (SceneGraphDraft.ReadId(node,"operand_variable_id") is Guid colorVariable
                    ? _draft.VariableNameForNode(node.Id, colorVariable) ?? T("GraphMissing") : "#"+TintHex(node));
        if (node.NodeTypeId is GraphNodeTypes.SetOpacity or GraphNodeTypes.SetMirror or GraphNodeTypes.SetTint or GraphNodeTypes.ParticleBurst or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint or GraphNodeTypes.SetAmbientLight)
            return (node.NodeTypeId == GraphNodeTypes.SetAmbientLight ? "" :
                (ObjectTargetCaption(node,"entity_id")) + " · ") + (SceneGraphDraft.ReadId(node, "operand_variable_id") is Guid variable
                    ? _draft.VariableNameForNode(node.Id, variable) ?? T("GraphMissing")
                    : node.NodeTypeId == GraphNodeTypes.SetMirror ? SceneGraphDraft.ReadValue(node, "mode") : node.NodeTypeId is GraphNodeTypes.SetTint or GraphNodeTypes.SetLightColor ? "#" + TintHex(node) : node.NodeTypeId == GraphNodeTypes.ParticleBurst ? SceneGraphDraft.ReadValue(node, "count") : node.NodeTypeId == GraphNodeTypes.SetLightCone ? SceneGraphDraft.ReadValue(node, "degrees") + "°" : node.NodeTypeId == GraphNodeTypes.SetLightRadius ? SceneGraphDraft.ReadValue(node, "radius") : SceneGraphDraft.ReadValue(node, "percent") + "%");
        if (node.NodeTypeId == GraphNodeTypes.SetVisible)
            return (ObjectTargetCaption(node,"entity_id"))
                + " · " + T(node.Properties.TryGetValue("visible", out var flag) && flag.ValueKind == System.Text.Json.JsonValueKind.True
                    ? "GraphVisible" : "GraphInvisible");
        if (node.NodeTypeId == GraphNodeTypes.ChangeScene)
            return _targets.FirstOrDefault(level => level.SceneId == SceneGraphDraft.ReadId(node, "scene_id"))?.Name ?? T("GraphMissing");
        if(node.NodeTypeId==GraphNodeTypes.SessionIntChanged)
            return GraphNodeTypes.IsDestructionEventKey(SceneGraphDraft.ReadValue(node,"key"))
                ? (SceneSessionKeyCatalog.DestructionEvents(_scene).FirstOrDefault(u=>u.Key==SceneGraphDraft.ReadValue(node,"key"))?.Caption??
                    ProjectItems.L("Разрушен · отсутствующий объект","Destroyed · missing object"))
                : SceneGraphDraft.ReadValue(node,"key")+" · "+T(SessionWatchDirectionLabel(SceneGraphDraft.ReadValue(node,"change_direction")))+
                (node.Properties.ContainsKey("watch_threshold")?" "+SceneGraphDraft.ReadValue(node,"watch_threshold"):"");
        if(node.NodeTypeId==GraphNodeTypes.Timer && SceneGraphDraft.ReadId(node,"variable_id") is Guid watchedVariable)
        {
            var label=_draft.Document.Variables.FirstOrDefault(v=>v.Id==watchedVariable)?.Name;
            return label+" · "+T(SceneGraphDraft.ReadValue(node,"change_direction") switch {
                "1"=>"ParamIncreased","-1"=>"ParamDecreased","2"=>"ParamMax","-2"=>"ParamMin",
                "3"=>"ParamAbove","-3"=>"ParamBelow",_=>"ParamChanged"})+
                (node.Properties.ContainsKey("watch_threshold")?" "+SceneGraphDraft.ReadValue(node,"watch_threshold"):"");
        }
        if (node.NodeTypeId == GraphNodeTypes.Timer)
            return EditorLocalization.Format("GraphTimerSummary", SceneGraphDraft.ReadValue(node, "interval_ticks"),
                T(node.Properties.TryGetValue("repeat", out var repeat) && repeat.ValueKind == System.Text.Json.JsonValueKind.True ? "GraphTimerRepeat" : "GraphTimerOnce"));
        if (node.NodeTypeId == GraphNodeTypes.ChangeHealth) return SceneGraphDraft.ReadValue(node, "value");
        if(node.NodeTypeId==GraphNodeTypes.RandomInt)
        {
            return T("GraphRandomInt")+" [0, "+SceneGraphDraft.ReadValue(node,"value")+") → "+
                (_draft.VariableNameForNode(node.Id,SceneGraphDraft.ReadId(node,"variable_id"))??T("GraphMissing"));
        }
        if (SceneGraphDraft.IsInteger(node.NodeTypeId)) return IntegerBindingSummary(node);
        return "";
    }



    /// <summary>Resolve the current canvas endpoints using the same port layout for both new and retained edge visuals.</summary>
    private bool TryGetEdgePoints(GraphConnection edge, GraphDocument document, HashSet<Guid>? nodeIds, out Point a, out Point b)
    {
        a = b = default;
        if (!_cards.TryGetValue(edge.FromNodeId, out var from) || !_cards.TryGetValue(edge.ToNodeId, out var to) ||
            !HasEdgeNode(edge.FromNodeId, document, nodeIds) || !HasEdgeNode(edge.ToNodeId, document, nodeIds)) return false;
        var sa = PortAnchor(edge.FromNodeId, edge.FromPortId, from);
        var ta = PortAnchor(edge.ToNodeId, edge.ToPortId, to);
        a = new Point(Canvas.GetLeft(from) + sa.X, Canvas.GetTop(from) + sa.Y);
        b = new Point(Canvas.GetLeft(to) + ta.X, Canvas.GetTop(to) + ta.Y);
        return true;
    }

    /// <summary>Check membership in this redraw's graph revision without creating a predicate per endpoint.</summary>
    private bool HasEdgeNode(Guid id, GraphDocument document, HashSet<Guid>? nodeIds)
    {
        if (!ReferenceEquals(document, _draft.Document)) return _draft.Find(id) is not null;
        if (nodeIds is not null) return nodeIds.Contains(id);
        foreach (var node in document.Nodes)
            if (node.Id == id) return true;
        return false;
    }

    /// <summary>Retain lines during position/size preview only while exact connections and their reverse insertion order still match.</summary>
    private bool TryUpdateEdgeGeometry(GraphDocument document, HashSet<Guid>? nodeIds)
    {
        if (_lines.Count == 0 || _canvas.Children.Count < _lines.Count) return false;
        int index = 0;
        foreach (var edge in _draft.Document.Connections)
        {
            if (!TryGetEdgePoints(edge, document, nodeIds, out var a, out var b)) continue;
            if (index >= _lines.Count) return false;
            var line = _lines[index];
            if (!ReferenceEquals(line.Tag, edge) || !ReferenceEquals(line.Parent, _canvas) ||
                !ReferenceEquals(_canvas.Children[_lines.Count - 1 - index], line)) return false;
            UpdateWire(line, edge, a, b);
            index++;
        }
        // An appended/removed/reordered connection (even with the same count) or stale card layout
        // takes the original full redraw path. No new cache or reference to old graph revisions.
        return index == _lines.Count;
    }

    /// <summary>Route the retained wire along the current outward directions of both ports.</summary>
    private void UpdateWire(GraphWire wire, GraphConnection edge, Point a, Point b)
    {
        var from = _cards[edge.FromNodeId]; var to = _cards[edge.ToNodeId];
        var sa = new Point(a.X - Canvas.GetLeft(from), a.Y - Canvas.GetTop(from));
        var ta = new Point(b.X - Canvas.GetLeft(to), b.Y - Canvas.GetTop(to));
        wire.Update(a, b, GraphWire.Outward(sa, from.Width, from.Height),
            GraphWire.Outward(ta, to.Width, to.Height), new Size(_canvas.Width, _canvas.Height), _curvedWires);
    }

    /// <summary>Redraws flow arrows behind cards and uses different colors for branch outputs.</summary>
    private void DrawEdges()
    {
        _miniMap?.InvalidateVisual();
        RefreshCommentRegionVisuals();
        var document = _draft.Document;
        // A redraw-local lookup only: small graphs avoid a collection; larger graphs avoid
        // repeated scans of the same node array. Nothing survives this DrawEdges call.
        HashSet<Guid>? nodeIds = null;
        if (document.Connections.Length >= 32)
        {
            nodeIds = new HashSet<Guid>(document.Nodes.Length);
            foreach (var node in document.Nodes) nodeIds.Add(node.Id);
        }
        if (TryUpdateEdgeGeometry(document, nodeIds)) return;
        foreach (var line in _lines) _canvas.Children.Remove(line);
        _lines.Clear();
        foreach (var edge in _draft.Document.Connections)
        {
            if (!TryGetEdgePoints(edge, document, nodeIds, out var a, out var b)) continue;
            var line = new GraphWire(edge.FromPortId switch { "false"=>Brushes.Salmon, "true"=>Brushes.MediumAquamarine, _=>Brushes.LightSteelBlue })
                { IsHitTestVisible = false, Tag = edge };
            UpdateWire(line, edge, a, b);
            _canvas.Children.Insert(0, line); _lines.Add(line);
        }
        RefreshWireFocus();
    }

    /// <summary>Emphasize adjacent connections without rebuilding geometry or changing branch colours.</summary>
    private void RefreshWireFocus()
    {
        SyncFlowPath();
        bool Selected(Guid id) => _selected == id || (_selected is Guid lead && _groupNodes.Contains(lead) && _groupNodes.Contains(id));
        foreach (var line in _lines)
        {
            if (line.Tag is not GraphConnection edge) continue;
            bool adjacent = Selected(edge.FromNodeId) || Selected(edge.ToNodeId);
            bool traced = _flowPath?.Edges.Contains(edge.Id) == true;
            line.Opacity = _flowPath is null ? (_selected is null || adjacent ? 1 : 0.42) : traced ? 1 : 0.16;
            line.StrokeThickness = traced ? 4 : adjacent ? 3.5 : 2.5;
        }
        RefreshVariableFocus();
    }

    /// <summary>Shows which node and output are selected without recreating the card being dragged.</summary>
    private void RefreshSelection()
    {
        if (_selected is not Guid lead || !_groupNodes.Contains(lead)) _groupNodes.Clear();
        _groupNodes.RemoveWhere(id => !_cards.ContainsKey(id));
        RefreshWireFocus();
        _miniMap?.InvalidateVisual();
        Guid? scope=_selected is Guid chosen?_draft.FunctionScope(chosen)?.Id:null;
        foreach (var (id, card) in _cards)
            card.BorderBrush = _armed?.Id == id ? Brushes.MediumAquamarine : (_selected == id || _groupNodes.Contains(id)) ? Brushes.Gold :
                scope is Guid owner&&_draft.FunctionScope(id)?.Id==owner?Brushes.MediumPurple:_cardOutlines[id];
        bool group = _groupNodes.Count > 1;
        _delete.Content = T(group ? "GraphGroupDeleteTitle" : "GraphDeleteNode");
        _delete.IsEnabled = group ? _draft.CanDeleteGroup(_groupNodes) : _selected is Guid removable && _draft.CanRemove(removable);
        ToolTip.SetTip(_delete,T(group && !_delete.IsEnabled ? "GraphGroupDeleteUnavailable" : group ? "GraphGroupDeleteHint" : "GraphDeleteNode"));
        _duplicate.Content = T(group ? "GraphDuplicateGroup" : "GraphDuplicateNode");
        _duplicate.IsEnabled = group ? _draft.CanDuplicateGroup(_groupNodes) : _selected is Guid selectedId && _draft.CanDuplicate(selectedId);
        ToolTip.SetTip(_duplicate, T(group && !_duplicate.IsEnabled ? "GraphGroupUnavailable" : "GraphGroupCopyHelp"));
        _disconnect.IsEnabled = _armed.HasValue;
        if (_frameSelection is not null) _frameSelection.IsEnabled = _selected is Guid framed && _cards.ContainsKey(framed);
        _refreshInsertConnection?.Invoke();
        RefreshStudioRuleStrip();
    }

    /// <summary>Translate stable animation action identifiers without changing their serialized form.</summary>
    private static string AnimationActionLabel(string action) => T(action switch
    {
        "pause" => "GraphAnimationPause", "resume" => "GraphAnimationResume",
        "restart" => "GraphAnimationRestart", _ => "GraphMissing"
    });

    /// <summary>Builds the typed inspector for the selected node, applying properties as one undoable edit.</summary>
    private void RefreshInspector()
    {
        ResetPropertiesScrollForSelection();
        ValidateReadySoundSelection();
        _inspector.Children.Clear();
        if (_groupNodes.Count > 1)
        {
            _inspector.Children.Add(Label(EditorLocalization.Format("GraphGroupSelected", _groupNodes.Count), true));
            var remove = MakeButton("GraphGroupDeleteTitle", DeleteSelectedNodes);
            remove.Name = "GraphGroupDeleteInspectorButton";
            remove.IsEnabled = _draft.CanDeleteGroup(_groupNodes);
            ToolTip.SetTip(remove, T(remove.IsEnabled ? "GraphGroupDeleteHint" : "GraphGroupDeleteUnavailable"));
            _inspector.Children.Add(remove);
            var disconnect = MakeButton("GraphGroupDisconnectTitle", ReviewGroupDisconnect);
            disconnect.Name = "GraphGroupDisconnectInspectorButton";
            disconnect.IsEnabled = _draft.CanDisconnectGroup(_groupNodes);
            ToolTip.SetTip(disconnect, T(disconnect.IsEnabled ? "GraphGroupDisconnectHint" : "GraphGroupDisconnectUnavailable"));
            _inspector.Children.Add(disconnect);
            BuildGroupLayoutTools();
            BuildGroupValueTools();
            _inspector.Children.Add(Label(T("GraphGroupCopyHelp")));
            BuildPortableSelectionTool();
            if (!_draft.CanDuplicateGroup(_groupNodes)) _inspector.Children.Add(Label(T("GraphGroupUnavailable")));
            return;
        }
        if (_selected is not Guid id || _draft.Find(id) is not { } node)
        {
            _inspector.Children.Add(Label(T("GraphSelectHelp"))); return;
        }
        _inspector.Children.Add(BuildStudioInspectorHeading(node));
        AddRecordedValues(id);
        bool integer=SceneGraphDraft.IsInteger(node.NodeTypeId);
        if(!integer)AddVariableLinks(node);
        // Keep typed target fields and their Apply action above the longer reference review.
        bool editableObject=GraphObjectContextIndex.HasPrimary2D(node.NodeTypeId);
        if(!editableObject&&!integer)BuildLinkedObjectCards(node);
        var owner = _draft.FunctionScope(id);
        if(owner is not null && owner.EntryNodeId!=id)
        {
            var scope=Label(EditorLocalization.Format("GraphFunctionOwner",owner.Name));scope.Name="GraphFunctionOwner";
            _inspector.Children.Add(scope);
            var go=MakeButton("GraphFunctionGoOwner",()=>FocusNode(owner.EntryNodeId));go.Name="GraphFunctionGoOwner";
            _inspector.Children.Add(go);
        }
        // An ambiguous function entry still gets a disabled action explaining why no partial body is selected.
        var declared = owner ?? (node.NodeTypeId == GraphNodeTypes.FunctionEntry
            ? _draft.LocalFunctions().FirstOrDefault(function => function.EntryNodeId == id) : null);
        if (declared is not null) BuildFunctionBodyAction(node, declared, target: false);
        // Primary editable properties first: notes, connections and extraction are supporting tools.
        // Build the selected node's complete typed panel before appending them, even for special node kinds.
        BuildNodeProperties(node,id);
        if(integer)AddVariableLinks(node);
        if(editableObject||integer)BuildLinkedObjectCards(node);
        BuildConnectedNodeNavigation(node);
        BuildNodeNoteEditor(node);
        BuildExtractFunctionTools(node);
    }

    /// <summary>Render the selected node's actual editable parameters and apply action before supporting tools.</summary>
    private void BuildNodeProperties(GraphNode node,Guid id)
    {
        if(node.NodeTypeId is GraphNodeTypes.UserEvent or GraphNodeTypes.EmitUserEvent){BuildUserEventInspector(node);return;}
        if(node.NodeTypeId is GraphNodeTypes.FunctionEntry or GraphNodeTypes.CallFunction or GraphNodeTypes.ReturnFunction)
        { BuildFunctionInspector(node); return; }
        Control? comparisonTrial=null;
        TextBox? text = null, number = null, secondaryNumber = null, tertiaryNumber = null, areaWidthInput = null, areaHeightInput = null, jointHertzInput = null, jointDampingInput = null; ComboBox? reference = null, keyChoice = null, operandChoice = null, secondaryOperandChoice = null, tertiaryOperandChoice = null, clipChoice = null, markerChoice = null, otherChoice = null, ray3DMaskChoice = null, contactSetChoice = null, sessionOperationChoice = null; CheckBox? repeatTimer = null, visualFlag = null, loopAudio = null, jointCollideFlag = null;
        if (node.NodeTypeId == GraphNodeTypes.Message)
        {
            _inspector.Children.Add(Label(T("GraphMessage")));
            text = new TextBox { Name = "GraphMessageText", Text = SceneGraphDraft.ReadValue(node, "text"), MaxLength = 300,
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 70 };
            _inspector.Children.Add(text);
        }
        else if (node.NodeTypeId == GraphNodeTypes.PlayMaterialAudio)
        {
            var choices = _scene.Entities.Where(e => e.Enabled)
                .Select(e =>
                {
                    var material = _project.Materials.FirstOrDefault(m => m.Id == SceneMaterials.Read(e));
                    return new Choice(e.Id, e.Name + " · " + (material?.Sound is { } sound ? System.IO.Path.GetFileName(sound.AssetPath) : T("MaterialSoundNone")) +
                        " (" + e.Id.ToString("N")[..8] + ")");
                }).ToArray();
            reference = new ComboBox { Name = "MaterialAudioTargetInput", ItemsSource = choices,
                SelectedIndex = Array.FindIndex(choices, c => c.Id == SceneGraphDraft.ReadId(node, "entity_id")), HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphVisualTarget")));
            _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphMaterialAudioHelp")));
        }
        else if (node.NodeTypeId is GraphNodeTypes.PlayAudio or GraphNodeTypes.StopAudio or GraphNodeTypes.SetAudioVolume)
        {
            var directory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_project.ProjectFilePath))!;
            if (_audioOptions is null)
            {
                try
                {
                    _audioOptions = ProjectAudioAssets.List(directory).Where(a => a.Clip is not null &&
                        GraphCompiler.IsAudioAssetPath(a.RelativePath)).Select(a => new KeyOption(a.RelativePath,
                        System.IO.Path.GetFileName(a.RelativePath))).ToArray();
                }
                catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException)
                {
                    _audioOptions = [];
                    _status.Text = error.Message;
                }
            }
            var clips = _audioOptions;
            keyChoice = new ComboBox { Name="GraphAudioClipInput",ItemsSource = clips, SelectedIndex = Array.FindIndex(clips, a =>
                a.Key == ReadySoundInspectorPath(node)), HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphAudioClip")));
            _inspector.Children.Add(keyChoice);
            // The import is explicit; choosing a ready sound only changes the local picker until Apply.
            if(node.NodeTypeId==GraphNodeTypes.PlayAudio)
            {
                var ready=new Button{Name="GraphReadySound",Content=T("ReadySoundTitle"),IsEnabled=!_readySoundImportBusy};
                ToolTip.SetTip(ready,T("ReadySoundGraphHint"));
                var picker=keyChoice;
                TrackReadySoundSelection(id,picker);
                ready.Click+=async(_,_)=>await ImportReadyGraphSoundAsync(id,directory,picker,ready);
                _inspector.Children.Add(ready);
            }
            if (node.NodeTypeId is GraphNodeTypes.PlayAudio or GraphNodeTypes.SetAudioVolume)
            {
                _inspector.Children.Add(Label(T("GraphAudioVolume")));
                number = new TextBox { Text = SceneGraphDraft.ReadValue(node, "volume"), MaxLength = 3 };
                _inspector.Children.Add(number);
            }
            if (node.NodeTypeId == GraphNodeTypes.PlayAudio)
            {
                loopAudio = new CheckBox { Content = T("GraphAudioLoop"),
                    IsChecked = node.Properties.TryGetValue("loop", out var loopFlag) && loopFlag.ValueKind == System.Text.Json.JsonValueKind.True };
                _inspector.Children.Add(loopAudio);
            }
            _inspector.Children.Add(Label(T("GraphAudioHelp")));
        }
        else if (GraphNodeTypes.IsSpeedRead3D(node.NodeTypeId))
        {
            var ids=ProjectService.GraphDynamicBodies3D(_scene);
            var choices=ScenePrimitives3D.Read(_scene).Where(p=>ids.Contains(p.Id))
                .Select(p=>new Choice(p.Id,p.Name+" ("+p.Id.ToString("N")[..8]+")")).ToArray();
            reference=new ComboBox {Name="ReadSpeed3DTargetInput",ItemsSource=choices,
                SelectedIndex=Array.FindIndex(choices,c=>c.Id==SceneGraphDraft.ReadId(node,"object_3d_id")),HorizontalAlignment=HorizontalAlignment.Stretch};
            var variables=_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name)).ToArray();
            otherChoice=new ComboBox {Name="ReadSpeed3DVariableInput",ItemsSource=variables,
                SelectedIndex=Array.FindIndex(variables,c=>c.Id==SceneGraphDraft.ReadId(node,"variable_id")),HorizontalAlignment=HorizontalAlignment.Stretch};
            _inspector.Children.Add(Label(T("GraphMotion3DTargetInvalid")));_inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphVariableName")));_inspector.Children.Add(otherChoice);
            _inspector.Children.Add(Label(T(node.NodeTypeId==GraphNodeTypes.ReadAngularSpeed3D?"GraphReadAngularSpeed3DHelp":"GraphReadLinearSpeed3DHelp")));
        }
        else if(node.NodeTypeId is GraphNodeTypes.ReadPosition3D or GraphNodeTypes.ReadPose3D)
        {
            var choices=ScenePrimitives3D.Read(_scene).Where(p=>p.Enabled)
                .Select(p=>new Choice(p.Id,p.Name+" ("+p.Id.ToString("N")[..8]+")")).ToArray();
            reference=new ComboBox{Name="ReadPosition3DTargetInput",ItemsSource=choices,
                SelectedIndex=Array.FindIndex(choices,c=>c.Id==SceneGraphDraft.ReadId(node,"object_3d_id")),HorizontalAlignment=HorizontalAlignment.Stretch};
            var variables=_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name)).ToArray();
            otherChoice=new ComboBox{Name="ReadPosition3DVariableInput",ItemsSource=variables,
                SelectedIndex=Array.FindIndex(variables,c=>c.Id==SceneGraphDraft.ReadId(node,"variable_id")),HorizontalAlignment=HorizontalAlignment.Stretch};
            var axes=(node.NodeTypeId==GraphNodeTypes.ReadPose3D
                ?new[]{"rotation_x_degrees","rotation_y_degrees","rotation_z_degrees","scale_x_percent","scale_y_percent","scale_z_percent"}
                :new[]{"position_x","position_y","position_z"}).Select(axis=>new KeyOption(axis,Position3DFieldLabel(axis))).ToArray();
            keyChoice=new ComboBox{Name="ReadPosition3DAxisInput",ItemsSource=axes,
                SelectedIndex=Array.FindIndex(axes,c=>c.Key==SceneGraphDraft.ReadValue(node,"source")),HorizontalAlignment=HorizontalAlignment.Stretch};
            _inspector.Children.Add(Label(T("GraphPosition3DTarget")));_inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphPoseField")));_inspector.Children.Add(keyChoice);
            _inspector.Children.Add(Label(T("GraphVariableName")));_inspector.Children.Add(otherChoice);
            _inspector.Children.Add(Label(T(node.NodeTypeId==GraphNodeTypes.ReadPose3D?"GraphPose3DHelp":"GraphPosition3DHelp")));
        }
        else if (node.NodeTypeId == GraphNodeTypes.ReadAnimationState)
        {
            var ids=ProjectService.GraphAnimations(_scene);
            var targets=_scene.Entities.Where(e=>ids.Contains(e.Id)).Select(e=>new Choice(e.Id,e.Name)).ToArray();
            reference=new ComboBox { Name="ReadAnimationTargetInput",ItemsSource=targets,
                SelectedIndex=Array.FindIndex(targets,c=>c.Id==SceneGraphDraft.ReadId(node,"entity_id")),HorizontalAlignment=HorizontalAlignment.Stretch };
            var variables=_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name)).ToArray();
            otherChoice=new ComboBox { Name="ReadAnimationVariableInput",ItemsSource=variables,
                SelectedIndex=Array.FindIndex(variables,c=>c.Id==SceneGraphDraft.ReadId(node,"variable_id")),HorizontalAlignment=HorizontalAlignment.Stretch };
            var fields=new[]{"frame","sequence","progress_percent","paused","finished","frame_count","sequence_length"}.Select(field=>new KeyOption(field,AnimationFieldLabel(field))).ToArray();
            keyChoice=new ComboBox { Name="ReadAnimationFieldInput",ItemsSource=fields,
                SelectedIndex=Array.FindIndex(fields,c=>c.Key==SceneGraphDraft.ReadValue(node,"source")),HorizontalAlignment=HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphPoseTarget")));
            _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphAnimationField")));
            _inspector.Children.Add(keyChoice);
            _inspector.Children.Add(Label(T("GraphVariableName")));
            _inspector.Children.Add(otherChoice);
            _inspector.Children.Add(Label(T("GraphAnimationReadHelp")));
        }
        else if (node.NodeTypeId == GraphNodeTypes.ReadTransform2D)
        {
            var ids=ProjectService.GraphEntities(_scene);
            var targets=_scene.Entities.Where(e=>ids.Contains(e.Id)).Select(e=>new Choice(e.Id,e.Name)).ToArray();
            reference=new ComboBox { Name="ReadPoseTargetInput",ItemsSource=targets,
                SelectedIndex=Array.FindIndex(targets,c=>c.Id==SceneGraphDraft.ReadId(node,"entity_id")),HorizontalAlignment=HorizontalAlignment.Stretch };
            var variables=_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name)).ToArray();
            otherChoice=new ComboBox { Name="ReadPoseVariableInput",ItemsSource=variables,
                SelectedIndex=Array.FindIndex(variables,c=>c.Id==SceneGraphDraft.ReadId(node,"variable_id")),HorizontalAlignment=HorizontalAlignment.Stretch };
            var fields=new[]{"position_x","position_y","rotation_degrees","scale_x_percent","scale_y_percent"}.Select(field=>new KeyOption(field,PoseFieldLabel(field))).ToArray();
            keyChoice=new ComboBox { Name="ReadPoseFieldInput",ItemsSource=fields,
                SelectedIndex=Array.FindIndex(fields,c=>c.Key==SceneGraphDraft.ReadValue(node,"source")),HorizontalAlignment=HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphPoseTarget")));
            _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphPoseField")));
            _inspector.Children.Add(keyChoice);
            _inspector.Children.Add(Label(T("GraphVariableName")));
            _inspector.Children.Add(otherChoice);
            _inspector.Children.Add(Label(T("GraphPoseReadHelp")));
        }
        else if (node.NodeTypeId == GraphNodeTypes.ReadGameInt)
        {
            var choices = _draft.VariablesForNode(node.Id).Select(v => new Choice(v.Id, v.Name)).ToArray();
            var active = SceneGraphDraft.ReadId(node, "variable_id");
            reference = new ComboBox { ItemsSource = choices, SelectedIndex = Array.FindIndex(choices, c => c.Id == active),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphVariableName")));
            _inspector.Children.Add(reference);
            var sources = new[] { "health", "collected", "goal", "speed_percent", "player_moving" }.Select(source => new KeyOption(source, GameCounterLabel(source))).ToArray();
            keyChoice = new ComboBox { ItemsSource = sources, SelectedIndex = Array.FindIndex(sources, item => item.Key == SceneGraphDraft.ReadValue(node, "source")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphGameSource")));
            _inspector.Children.Add(keyChoice);
            _inspector.Children.Add(Label(T("GraphGameReadHelp")));
        }
        else if(node.NodeTypeId==GraphNodeTypes.BehaviourIntEvent)
        {
            var eligible=ProjectService.GraphBehaviourKinds(_scene);
            var targets=_scene.Entities.Where(e=>eligible.TryGetValue(e.Id,out var mode)&&GraphIntEndpointCatalog.ForBehaviour(mode,GraphIntEndpointDirection.Event)
                .Any(endpoint=>!_draft.BehaviourEventUsed(e.Id,endpoint.Id,node.Id)));
            reference=BehaviourTargetPicker("GraphBehaviourEventSource",targets,node);
            AddBridgeNavigation(reference);
            var variables=_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name)).ToArray();
            otherChoice=new ComboBox {Name="GraphBehaviourEventVariable",ItemsSource=variables,SelectedIndex=Array.FindIndex(variables,c=>c.Id==SceneGraphDraft.ReadId(node,"variable_id")),HorizontalAlignment=HorizontalAlignment.Stretch};
            _inspector.Children.Add(Label(T("GraphSignalTarget")));_inspector.Children.Add(reference);
            keyChoice=BehaviourEndpointPicker(reference,node,eligible,GraphIntEndpointDirection.Event);
            _inspector.Children.Add(Label(T("GraphBehaviourEventEndpoint")));_inspector.Children.Add(keyChoice);
            _inspector.Children.Add(Label(T("GraphVariableName")));_inspector.Children.Add(otherChoice);
            _inspector.Children.Add(Label(T("GraphBehaviourIntEventHelp")));
        }
        else if(node.NodeTypeId==GraphNodeTypes.SendBehaviourInt)
        {
            var eligible=ProjectService.GraphBehaviourKinds(_scene);
            var targets=_scene.Entities.Where(e=>eligible.TryGetValue(e.Id,out var mode)&&GraphIntEndpointCatalog.ForBehaviour(mode,GraphIntEndpointDirection.Command).Length>0);
            reference=BehaviourTargetPicker("GraphSignalTarget",targets,node);
            AddBridgeNavigation(reference);
            _inspector.Children.Add(Label(T("GraphSignalTarget")));_inspector.Children.Add(reference);
            keyChoice=BehaviourEndpointPicker(reference,node,eligible,GraphIntEndpointDirection.Command);
            _inspector.Children.Add(Label(T("GraphSignalEndpoint")));_inspector.Children.Add(keyChoice);
            var operands=new[]{new Choice(Guid.Empty,T("GraphOperandConstant"))}.Concat(_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name))).ToArray();
            var active=SceneGraphDraft.ReadId(node,"operand_variable_id")??Guid.Empty;
            operandChoice=new ComboBox {Name="GraphSignalOperand",ItemsSource=operands,SelectedIndex=Array.FindIndex(operands,o=>o.Id==active),
                HorizontalAlignment=HorizontalAlignment.Stretch};
            var valueInput=new TextBox {Name="GraphSignalLiteral",Text=SceneGraphDraft.ReadValue(node,"value"),IsEnabled=active==Guid.Empty,MaxLength=11};
            if(valueInput.Text?.Length==0)valueInput.Text="0";
            operandChoice.SelectionChanged+=(sender,_)=>valueInput.IsEnabled=(sender as ComboBox)?.SelectedItem is Choice {Id:var selected}&&selected==Guid.Empty;
            _inspector.Children.Add(Label(T("GraphOperand")));_inspector.Children.Add(operandChoice);
            _inspector.Children.Add(Label(T("GraphValue")));_inspector.Children.Add(valueInput);number=valueInput;
            _inspector.Children.Add(Label(T("GraphSignalHelp")));
        }
        else if (node.NodeTypeId==GraphNodeTypes.SessionIntChanged)
        {
            _inspector.Children.Add(Label(T("GraphSessionKey")));
            var watchKey=new TextBox {Name="GraphSessionKeyInput",Text=SceneGraphDraft.ReadValue(node,"key"),MaxLength=GraphSessionState.MaxKeyLength};
            text=watchKey;
            _inspector.Children.Add(watchKey);
            var suggestions=new SessionKeyPicker("GraphSessionKeySuggestions",watchKey);
            suggestions.RefreshKeys(SceneSessionKeyCatalog.WithDefaults(SceneSessionKeyCatalog.Collect(_draft.Document,SceneHud.Read(_scene),_scene.Entities),_project.SessionDefaults,ProjectItems.List(_project)).Where(k=>GraphNodeTypes.IsSessionWatchKey(k.Key))
                .Concat(SceneSessionKeyCatalog.DestructionEvents(_scene)).ToArray());
            _inspector.Children.Add(suggestions);
            string[] directions=["0","1","-1","3","-3"];
            var options=directions.Select(d=>new KeyOption(d,T(SessionWatchDirectionLabel(d)))).ToArray();
            var directionChoice=new ComboBox {Name="GraphSessionWatchDirection",ItemsSource=options,SelectedIndex=Array.FindIndex(options,o=>o.Key==SceneGraphDraft.ReadValue(node,"change_direction")),HorizontalAlignment=HorizontalAlignment.Stretch};
            sessionOperationChoice=directionChoice;
            _inspector.Children.Add(Label(T("GraphSessionWatchDirection")));_inspector.Children.Add(directionChoice);
            var threshold=new TextBox {Name="GraphSessionWatchThreshold",Text=SceneGraphDraft.ReadValue(node,"watch_threshold"),MaxLength=11};
            if(string.IsNullOrEmpty(threshold.Text))threshold.Text="0";
            var thresholdLabel=Label(T("GraphSessionWatchThreshold"));
            void UpdateThreshold() { bool crossing=(directionChoice.SelectedItem as KeyOption)?.Key is "3" or "-3";threshold.IsVisible=thresholdLabel.IsVisible=crossing; }
            void UpdateDestructionMode()
            {
                bool destruction=GraphNodeTypes.IsDestructionEventKey(watchKey.Text);
                if(destruction){directionChoice.SelectedItem=options.Single(o=>o.Key=="3");threshold.Text="1";}
                directionChoice.IsEnabled=!destruction;threshold.IsReadOnly=destruction;UpdateThreshold();
            }
            directionChoice.SelectionChanged+=(_,_)=>UpdateThreshold();
            watchKey.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty)UpdateDestructionMode();};
            UpdateDestructionMode();
            _inspector.Children.Add(thresholdLabel);_inspector.Children.Add(threshold);number=threshold;
            _inspector.Children.Add(Label(T("GraphSessionWatchHelp"),true));
        }
        else if (GraphNodeTypes.IsSessionDirect(node.NodeTypeId))
        {
            _inspector.Children.Add(Label(T("GraphSessionKey")));
            text = new TextBox { Name="GraphSessionKeyInput",Text=SceneGraphDraft.ReadValue(node,"key"),MaxLength=GraphSessionState.MaxKeyLength };
            _inspector.Children.Add(text);
            var suggestions=new SessionKeyPicker("GraphSessionKeySuggestions",text);
            suggestions.RefreshKeys(SceneSessionKeyCatalog.WithDefaults(SceneSessionKeyCatalog.Collect(_draft.Document,SceneHud.Read(_scene),_scene.Entities),_project.SessionDefaults,ProjectItems.List(_project)));
            _inspector.Children.Add(suggestions);
            string[] operations=node.NodeTypeId==GraphNodeTypes.CommandSessionInt ? ["set","add","subtract"] : ["eq","ne","lt","le","gt","ge"];
            var options=operations.Select(op=>new KeyOption(op,SessionOperationLabel(node.NodeTypeId,op))).ToArray();
            sessionOperationChoice=new ComboBox { Name="GraphSessionOperation",ItemsSource=options,
                SelectedIndex=Array.FindIndex(options,o=>o.Key==SceneGraphDraft.ReadValue(node,"operation")),HorizontalAlignment=HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphSessionOperation")));_inspector.Children.Add(sessionOperationChoice);
            var choices=new[]{new Choice(Guid.Empty,T("GraphOperandConstant"))}.Concat(_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name))).ToArray();
            var active=SceneGraphDraft.ReadId(node,"operand_variable_id")??Guid.Empty;
            operandChoice=new ComboBox {Name="GraphSessionOperand",ItemsSource=choices,SelectedIndex=Array.FindIndex(choices,c=>c.Id==active),
                HorizontalAlignment=HorizontalAlignment.Stretch};
            var valueInput=new TextBox {Name="GraphSessionLiteral",Text=SceneGraphDraft.ReadValue(node,"value"),IsEnabled=active==Guid.Empty,MaxLength=11};
            if(valueInput.Text?.Length==0)valueInput.Text="0";
            operandChoice.SelectionChanged+=(sender,_)=>valueInput.IsEnabled=(sender as ComboBox)?.SelectedItem is Choice {Id:var selected}&&selected==Guid.Empty;
            _inspector.Children.Add(Label(T("GraphOperand")));_inspector.Children.Add(operandChoice);
            _inspector.Children.Add(Label(T("GraphValue")));_inspector.Children.Add(valueInput);number=valueInput;
            _inspector.Children.Add(Label(T(node.NodeTypeId==GraphNodeTypes.CommandSessionInt?"GraphSessionCommandHelp":"GraphSessionCompareHelp")));
        }
        else if (GraphNodeTypes.IsSession(node.NodeTypeId))
        {
            var choices = _draft.VariablesForNode(node.Id).Select(v => new Choice(v.Id, v.Name)).ToArray();
            var active = SceneGraphDraft.ReadId(node, "variable_id");
            reference = new ComboBox { ItemsSource = choices, SelectedIndex = Array.FindIndex(choices, c => c.Id == active),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphVariableName")));
            _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphSessionKey")));
            text = new TextBox { Name = "GraphSessionKeyInput", Text = SceneGraphDraft.ReadValue(node, "key"), MaxLength = GraphSessionState.MaxKeyLength };
            _inspector.Children.Add(text);
            var suggestions=new SessionKeyPicker("GraphSessionKeySuggestions",text);
            suggestions.RefreshKeys(SceneSessionKeyCatalog.WithDefaults(SceneSessionKeyCatalog.Collect(_draft.Document,SceneHud.Read(_scene),_scene.Entities),_project.SessionDefaults,ProjectItems.List(_project)));
            _inspector.Children.Add(suggestions);
            _inspector.Children.Add(Label(T("GraphSessionHelp")));
        }
        else if (node.NodeTypeId == GraphNodeTypes.MessageInt)
        {
            var choices = _draft.VariablesForNode(node.Id).Select(v => new Choice(v.Id, v.Name)).ToArray();
            var active = SceneGraphDraft.ReadId(node, "variable_id");
            reference = new ComboBox { ItemsSource = choices, SelectedIndex = Array.FindIndex(choices, c => c.Id == active),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphVariableName")));
            _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphMessagePrefix")));
            text = new TextBox { Text = SceneGraphDraft.ReadValue(node, "text"), MaxLength = 280,
                AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 70 };
            _inspector.Children.Add(text);
        }
        else if (node.NodeTypeId is GraphNodeTypes.BranchDistance2D or GraphNodeTypes.BranchRay2D||GraphNodeTypes.IsTileRoute2D(node.NodeTypeId))
        {
            var ids = ProjectService.GraphEntities(_scene);
            var choices = _scene.Entities.Where(e => ids.Contains(e.Id))
                .Select(e => new Choice(e.Id, e.Name + " (" + e.Id.ToString("N")[..8] + ")")).ToArray();
            var targets = choices.Where(c => c.Id != SceneGraphDraft.ReadId(node, "entity_id")).ToArray();
            reference = new ComboBox { Name = "RayFromInput", ItemsSource = choices,
                SelectedIndex = Array.FindIndex(choices, c => c.Id == SceneGraphDraft.ReadId(node, "entity_id")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            var other = new ComboBox { Name = "RayToInput", ItemsSource = targets,
                SelectedIndex = Array.FindIndex(targets, c => c.Id == SceneGraphDraft.ReadId(node, "other_entity_id")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            otherChoice = other;
            reference.SelectionChanged += (sender, _) =>
            {
                var old = (other.SelectedItem as Choice)?.Id;
                var selected = ((sender as ComboBox)?.SelectedItem as Choice)?.Id;
                var valid = choices.Where(c => c.Id != selected).ToArray();
                other.ItemsSource = valid;
                other.SelectedIndex = Array.FindIndex(valid, c => c.Id == old);
            };
            if(node.NodeTypeId==GraphNodeTypes.BranchDistance2D)
            {
                number=new TextBox{Name="DistanceRadiusInput",Text=SceneGraphDraft.ReadValue(node,"radius"),MaxLength=3};
                _inspector.Children.Add(Label(T("GraphDistanceFirst")));_inspector.Children.Add(reference);
                _inspector.Children.Add(Label(T("GraphDistanceSecond")));_inspector.Children.Add(other);
                _inspector.Children.Add(Label(T("GraphDistanceRadius")));_inspector.Children.Add(number);
                _inspector.Children.Add(Label(T("GraphDistanceHelp")));
            }
            else if(GraphNodeTypes.IsTileRoute2D(node.NodeTypeId))
            {
                number=new TextBox{Name="TileRoutePaddingInput",Text=SceneGraphDraft.ReadValue(node,"padding_cells"),MaxLength=2};
                _inspector.Children.Add(Label(T("GraphRayFrom")));_inspector.Children.Add(reference);
                _inspector.Children.Add(Label(T("GraphRayTo")));_inspector.Children.Add(other);
                _inspector.Children.Add(Label(T("GraphTileRoutePadding")));_inspector.Children.Add(number);
                if(node.NodeTypeId==GraphNodeTypes.ReadTileRouteLength2D)
                {
                    var choicesVar=_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name)).ToArray();
                    secondaryOperandChoice=new ComboBox{Name="TileRouteVariableInput",ItemsSource=choicesVar,
                        SelectedIndex=Array.FindIndex(choicesVar,c=>c.Id==SceneGraphDraft.ReadId(node,"variable_id"))};
                    _inspector.Children.Add(Label(T("GraphVariableName")));_inspector.Children.Add(secondaryOperandChoice);
                    _inspector.Children.Add(Label(T("GraphTileRouteLengthHelp")));
                }
                else _inspector.Children.Add(Label(T("GraphTileRouteHelp")));
            }
            else
            {
                number = new TextBox { Name = "RayLayerInput", Text = SceneGraphDraft.ReadValue(node, "layer"), MaxLength = 1 };
                secondaryNumber = new TextBox { Name = "RayMaskInput", Text = SceneGraphDraft.ReadValue(node, "mask"), MaxLength = 3 };
                visualFlag = new CheckBox { Name = "RaySensorsInput", Content = T("GraphRaySensors"),
                    IsChecked = node.Properties.TryGetValue("include_sensors", out var flag) && flag.ValueKind == System.Text.Json.JsonValueKind.True };
                _inspector.Children.Add(Label(T("GraphRayFrom"))); _inspector.Children.Add(reference);
                _inspector.Children.Add(Label(T("GraphRayTo"))); _inspector.Children.Add(other);
                _inspector.Children.Add(Label(T("GraphRayLayer"))); _inspector.Children.Add(number);
                _inspector.Children.Add(Label(T("GraphRayMask"))); _inspector.Children.Add(secondaryNumber);
                _inspector.Children.Add(CreateLayerMaskPicker(secondaryNumber));
                if(node.Properties.ContainsKey("coincident_clear"))
                {
                    reference.IsEnabled=false; other.IsEnabled=false;visualFlag.IsEnabled=false;
                    _inspector.Children.Add(Label(ProjectItems.L("Проверка преград контакта: слой и маска должны совпадать с параметрами игрока; зоны не учитываются.","Contact obstacle check: layer and mask must match the player's collision filter; no sensors.")));
                    if(ScenePlayer.Read(_scene).Id is Guid actor&&EncounterContactSettings.ObstacleFilter(_scene,actor) is {} filter)
                    {
                        var layerField=number;var maskField=secondaryNumber;
                        var sync=new Button{Name="NpcContactRayUsePlayerFilter",Content=ProjectItems.L("Взять слой и маску игрока","Use player layer and mask")};
                        sync.Click+=(_,_)=>{layerField.Text=filter.Layer.ToString(System.Globalization.CultureInfo.InvariantCulture);maskField.Text=filter.CollidesWith.ToString(System.Globalization.CultureInfo.InvariantCulture);};
                        _inspector.Children.Add(sync);
                    }
                }
                _inspector.Children.Add(visualFlag);
                _inspector.Children.Add(Label(T("GraphRayHelp")));
                var preview = new Canvas { Name = "RayGeometryPreview", Width = 225, Height = 150,
                    ClipToBounds = true, IsHitTestVisible = false, Background = new SolidColorBrush(Color.Parse("#191D27")) };
                var fromInput = reference;
                void UpdatePreview() => RenderSegmentGeometry(preview, (fromInput.SelectedItem as Choice)?.Id, (other.SelectedItem as Choice)?.Id);
                fromInput.SelectionChanged += (_, _) => UpdatePreview();
                other.SelectionChanged += (_, _) => UpdatePreview();
                _inspector.Children.Add(Label(T("GraphSegmentGeometry")));
                _inspector.Children.Add(preview);
                UpdatePreview();
            }
        }
        else if (node.NodeTypeId is GraphNodeTypes.BranchRay3D or GraphNodeTypes.BranchLastContact3D or GraphNodeTypes.BranchPersistentContact3D or GraphNodeTypes.BranchSensorContact3D || GraphNodeTypes.IsContactEvent3D(node.NodeTypeId))
        {
            bool sensor=node.NodeTypeId==GraphNodeTypes.BranchSensorContact3D;
            bool sensorEvent=GraphNodeTypes.IsSensorEvent3D(node.NodeTypeId);
            bool persistent=sensor||node.NodeTypeId==GraphNodeTypes.BranchPersistentContact3D;
            bool contactEvent=GraphNodeTypes.IsContactEvent3D(node.NodeTypeId);
            bool contact=persistent||contactEvent||node.NodeTypeId==GraphNodeTypes.BranchLastContact3D;
            var choices = ScenePrimitives3D.Read(_scene).Where(e => e.Enabled&&(!contact||e.Body.HasValue))
                .Select(e => new Choice(e.Id, e.Name + ((sensor||sensorEvent)&&e.Body is {Sensor:true}?" · "+T("Scene3DBodySensorShort"):"") + " (" + e.Id.ToString("N")[..8] + ")")).ToArray();
            var targets = choices.Where(c => c.Id != SceneGraphDraft.ReadId(node, "from_3d_id")).ToArray();
            reference = new ComboBox { Name = contact?"Contact3DFromInput":"Ray3DFromInput", ItemsSource = choices,
                SelectedIndex = Array.FindIndex(choices, c => c.Id == SceneGraphDraft.ReadId(node, "from_3d_id")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            var other = new ComboBox { Name = contact?"Contact3DToInput":"Ray3DToInput", ItemsSource = targets,
                SelectedIndex = Array.FindIndex(targets, c => c.Id == SceneGraphDraft.ReadId(node, "to_3d_id")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            otherChoice = other;
            reference.SelectionChanged += (sender, _) =>
            {
                var old = (other.SelectedItem as Choice)?.Id;
                var selected = ((sender as ComboBox)?.SelectedItem as Choice)?.Id;
                var valid = choices.Where(c => c.Id != selected).ToArray();
                other.ItemsSource = valid;
                other.SelectedIndex = Array.FindIndex(valid, c => c.Id == old);
            };
            _inspector.Children.Add(Label(T(contact?"GraphContact3DFrom":"GraphRay3DFrom"))); _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T(contact?"GraphContact3DTo":"GraphRay3DTo"))); _inspector.Children.Add(other);
            if(!contact)
            {
            ray3DMaskChoice = new ComboBox { Name = "Ray3DMaskInput",
                ItemsSource = new[] { T("GraphRay3DMaskStatic"), T("GraphRay3DMaskDynamic"), T("GraphRay3DMaskBoth") },
                SelectedIndex = int.TryParse(SceneGraphDraft.ReadValue(node, "mask"), out int mask) && GraphNodeTypes.ValidRay3DMask(mask) ? mask-1 : -1,
                HorizontalAlignment = HorizontalAlignment.Stretch };
                _inspector.Children.Add(Label(T("GraphRay3DMask"))); _inspector.Children.Add(ray3DMaskChoice);
            }
            if(persistent)
            {
                contactSetChoice=new ComboBox{Name="PersistentContact3DSetInput",
                    ItemsSource=new[]{T("GraphPersistentContactActive"),T("GraphPersistentContactBegan"),T("GraphPersistentContactEnded")},
                    SelectedIndex=int.TryParse(SceneGraphDraft.ReadValue(node,"contact_set"),out int set)&&GraphNodeTypes.ValidPersistentContactSet(set)?set:-1,
                    HorizontalAlignment=HorizontalAlignment.Stretch};
                _inspector.Children.Add(Label(T("GraphPersistentContactSet")));_inspector.Children.Add(contactSetChoice);
            }
            _inspector.Children.Add(Label(T(sensorEvent?"GraphSensorEvent3DHelp":contactEvent?"GraphContactEvent3DHelp":sensor?"GraphSensorContact3DHelp":persistent?"GraphPersistentContact3DHelp":contact?"GraphContact3DHelp":"GraphRay3DHelp")));
        }
        else if (node.NodeTypeId==GraphNodeTypes.BranchGround3D)
        {
            var choices=ScenePrimitives3D.Read(_scene).Where(e=>e.Enabled&&e.Body.HasValue)
                .Select(e=>new Choice(e.Id,e.Name+" ("+e.Id.ToString("N")[..8]+")")).ToArray();
            reference=new ComboBox{Name="Ground3DSourceInput",ItemsSource=choices,
                SelectedIndex=Array.FindIndex(choices,c=>c.Id==SceneGraphDraft.ReadId(node,"object_3d_id")),HorizontalAlignment=HorizontalAlignment.Stretch};
            secondaryNumber=new TextBox{Name="Ground3DDistanceInput",Text=SceneGraphDraft.ReadValue(node,"distance_mm")};
            tertiaryNumber=new TextBox{Name="Ground3DNormalInput",Text=SceneGraphDraft.ReadValue(node,"normal_percent")};
            ray3DMaskChoice=new ComboBox{Name="Ground3DMaskInput",
                ItemsSource=new[]{T("GraphRay3DMaskStatic"),T("GraphRay3DMaskDynamic"),T("GraphRay3DMaskBoth")},
                SelectedIndex=int.TryParse(SceneGraphDraft.ReadValue(node,"mask"),out int mask)&&GraphNodeTypes.ValidRay3DMask(mask)?mask-1:-1};
            _inspector.Children.Add(Label(T("GraphGround3DSource")));_inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphGround3DDistance")));_inspector.Children.Add(secondaryNumber);
            _inspector.Children.Add(Label(T("GraphGround3DNormal")));_inspector.Children.Add(tertiaryNumber);
            _inspector.Children.Add(Label(T("GraphRay3DMask")));_inspector.Children.Add(ray3DMaskChoice);
            _inspector.Children.Add(Label(T("GraphGround3DHelp")));
        }
        else if (GraphNodeTypes.IsSphere3D(node.NodeTypeId))
        {
            var choices=ScenePrimitives3D.Read(_scene).Where(e=>e.Enabled)
                .Select(e=>new Choice(e.Id,e.Name+" ("+e.Id.ToString("N")[..8]+")")).ToArray();
            reference=new ComboBox {Name="Sphere3DCenterInput",ItemsSource=choices,
                SelectedIndex=Array.FindIndex(choices,c=>c.Id==SceneGraphDraft.ReadId(node,"object_3d_id")),HorizontalAlignment=HorizontalAlignment.Stretch};
            secondaryNumber=new TextBox {Name="Sphere3DRadiusInput",Text=SceneGraphDraft.ReadValue(node,"radius_tenths")};
            ray3DMaskChoice=new ComboBox {Name="Sphere3DMaskInput",
                ItemsSource=new[]{T("GraphRay3DMaskStatic"),T("GraphRay3DMaskDynamic"),T("GraphRay3DMaskBoth")},
                SelectedIndex=int.TryParse(SceneGraphDraft.ReadValue(node,"mask"),out int mask)&&GraphNodeTypes.ValidRay3DMask(mask)?mask-1:-1};
            _inspector.Children.Add(Label(T("GraphSphere3DCenter")));_inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphSphere3DRadius")));_inspector.Children.Add(secondaryNumber);
            _inspector.Children.Add(Label(T("GraphRay3DMask")));_inspector.Children.Add(ray3DMaskChoice);
            if(node.NodeTypeId==GraphNodeTypes.ReadSphereCount3D)
            {
                var variables=_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name)).ToArray();
                otherChoice=new ComboBox {Name="Sphere3DVariableInput",ItemsSource=variables,
                    SelectedIndex=Array.FindIndex(variables,c=>c.Id==SceneGraphDraft.ReadId(node,"variable_id")),HorizontalAlignment=HorizontalAlignment.Stretch};
                _inspector.Children.Add(Label(T("GraphVariableName")));_inspector.Children.Add(otherChoice);
            }
            _inspector.Children.Add(Label(T("GraphSphere3DHelp")));
            var preview=new Canvas{Name="SphereGeometryPreview",Width=225,Height=112,ClipToBounds=true,IsHitTestVisible=false,
                Background=new SolidColorBrush(Color.Parse("#191D27"))};
            var centerInput=reference;var radiusInput=secondaryNumber;var filterInput=ray3DMaskChoice;
            void UpdatePreview()=>RenderSphereGeometry(preview,(centerInput.SelectedItem as Choice)?.Id,radiusInput.Text,filterInput.SelectedIndex+1);
            centerInput.SelectionChanged+=(_,_)=>UpdatePreview();
            radiusInput.TextChanged+=(_,_)=>UpdatePreview();
            filterInput.SelectionChanged+=(_,_)=>UpdatePreview();
            _inspector.Children.Add(Label(T("GraphSphereGeometry")));
            _inspector.Children.Add(preview);
            UpdatePreview();
        }
        else if (node.NodeTypeId == GraphNodeTypes.BranchArea2D)
        {
            var ids = ProjectService.GraphEntities(_scene);
            var choices = _scene.Entities.Where(e => ids.Contains(e.Id))
                .Select(e => new Choice(e.Id, e.Name + " (" + e.Id.ToString("N")[..8] + ")")).ToArray();
            reference = new ComboBox { Name = "AreaCenterInput", ItemsSource = choices,
                SelectedIndex = Array.FindIndex(choices, c => c.Id == SceneGraphDraft.ReadId(node, "entity_id")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            areaWidthInput = new TextBox { Name = "AreaWidthInput", Text = SceneGraphDraft.ReadValue(node, "half_width"), MaxLength = 5 };
            areaHeightInput = new TextBox { Name = "AreaHeightInput", Text = SceneGraphDraft.ReadValue(node, "half_height"), MaxLength = 5 };
            number = new TextBox { Name = "AreaLayerInput", Text = SceneGraphDraft.ReadValue(node, "layer"), MaxLength = 1 };
            secondaryNumber = new TextBox { Name = "AreaMaskInput", Text = SceneGraphDraft.ReadValue(node, "mask"), MaxLength = 3 };
            visualFlag = new CheckBox { Name = "AreaSensorsInput", Content = T("GraphRaySensors"),
                IsChecked = node.Properties.TryGetValue("include_sensors", out var flag) && flag.ValueKind == System.Text.Json.JsonValueKind.True };
            _inspector.Children.Add(Label(T("GraphAreaCenter"))); _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphAreaHalfWidth"))); _inspector.Children.Add(areaWidthInput);
            _inspector.Children.Add(Label(T("GraphAreaHalfHeight"))); _inspector.Children.Add(areaHeightInput);
            _inspector.Children.Add(Label(T("GraphRayLayer"))); _inspector.Children.Add(number);
            _inspector.Children.Add(Label(T("GraphRayMask"))); _inspector.Children.Add(secondaryNumber);
            _inspector.Children.Add(CreateLayerMaskPicker(secondaryNumber));
            _inspector.Children.Add(visualFlag);
            _inspector.Children.Add(Label(T("GraphAreaHelp")));
            var preview = new Canvas { Name = "AreaGeometryPreview", Width = 225, Height = 150,
                ClipToBounds = true, IsHitTestVisible = false, Background = new SolidColorBrush(Color.Parse("#191D27")) };
            var centerInput = reference; var widthInput = areaWidthInput; var heightInput = areaHeightInput;
            void UpdatePreview() => RenderAreaGeometry(preview, (centerInput.SelectedItem as Choice)?.Id, widthInput.Text, heightInput.Text);
            centerInput.SelectionChanged += (_, _) => UpdatePreview();
            widthInput.TextChanged += (_, _) => UpdatePreview();
            heightInput.TextChanged += (_, _) => UpdatePreview();
            _inspector.Children.Add(Label(T("GraphAreaGeometry")));
            _inspector.Children.Add(preview);
            UpdatePreview();
        }
        else if (SceneGraphDraft.IsContactEvent(node.NodeTypeId))
        {
            var dynamicBodies = ProjectService.GraphDynamicBodies(_scene);
            var solids = ProjectService.GraphSolidBodies(_scene);
            Choice[] SelectChoices(HashSet<Guid> ids) => _scene.Entities.Where(e => ids.Contains(e.Id))
                .Select(e => new Choice(e.Id, e.Name + " (" + e.Id.ToString("N")[..8] + ")")).ToArray();
            bool sensor = GraphNodeTypes.IsSensorEvent(node.NodeTypeId);
            var first = SelectChoices(sensor ? ProjectService.GraphTriggers(_scene).Intersect(ProjectService.GraphEntities(_scene)).ToHashSet() : dynamicBodies);
            var second = SelectChoices(sensor ? dynamicBodies : solids);
            var targetChoices = second.Where(c => c.Id != SceneGraphDraft.ReadId(node, "entity_id")).ToArray();
            reference = new ComboBox { Name = "ContactBodyInput", ItemsSource = first,
                SelectedIndex = Array.FindIndex(first, c => c.Id == SceneGraphDraft.ReadId(node, "entity_id")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            var otherBox = new ComboBox { Name = "ContactOtherInput", ItemsSource = targetChoices,
                SelectedIndex = Array.FindIndex(targetChoices, c => c.Id == SceneGraphDraft.ReadId(node, "other_entity_id")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            otherChoice = otherBox;
            reference.SelectionChanged += (sender, _) =>
            {
                var old = (otherBox.SelectedItem as Choice)?.Id;
                var selected = ((sender as ComboBox)?.SelectedItem as Choice)?.Id;
                var valid = second.Where(c => c.Id != selected).ToArray();
                otherBox.ItemsSource = valid;
                otherBox.SelectedIndex = Array.FindIndex(valid, c => c.Id == old);
            };
            _inspector.Children.Add(Label(T(sensor ? "GraphSensorBody" : "GraphContactBody")));
            _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T(sensor ? "GraphSensorVisitor" : "GraphContactOther")));
            _inspector.Children.Add(otherChoice);
            _inspector.Children.Add(Label(T(sensor ? "GraphSensorHelp" : "GraphContactHelp")));
        }
        else if(node.NodeTypeId==GraphNodeTypes.RandomInt)
        {
            var choices=_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name)).ToArray();
            reference=new ComboBox{ItemsSource=choices,SelectedIndex=Array.FindIndex(choices,c=>c.Id==SceneGraphDraft.ReadId(node,"variable_id")),
                HorizontalAlignment=HorizontalAlignment.Stretch};
            number=new TextBox{Name="GraphRandomBound",Text=SceneGraphDraft.ReadValue(node,"value")};
            _inspector.Children.Add(Label(T("GraphIntTarget")));_inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphRandomBound")));_inspector.Children.Add(number);
        }
        else if (SceneGraphDraft.IsTrigger(node.NodeTypeId) || SceneGraphDraft.IsInteger(node.NodeTypeId))
        {
            var trigger = SceneGraphDraft.IsTrigger(node.NodeTypeId);
            var sceneTriggers = ProjectService.GraphTriggers(_scene);
            var choices = trigger
                ? _scene.Entities.Where(e => sceneTriggers.Contains(e.Id)).Select(e => new Choice(e.Id, e.Name)).ToArray()
                : _draft.VariablesForNode(node.Id).Select(v => new Choice(v.Id, v.Name)).ToArray();
            var active = SceneGraphDraft.ReadId(node, trigger ? "entity_id" : "variable_id");
            reference = new ComboBox { ItemsSource = choices, SelectedIndex = Array.FindIndex(choices, c => c.Id == active),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            bool compare=GraphNodeTypes.IsBranch(node.NodeTypeId);
            _inspector.Children.Add(Label(T(trigger?"GraphTriggerObject":compare?"GraphIntCompareLeft":node.NodeTypeId==GraphNodeTypes.SetInt?"GraphIntTarget":"GraphIntUpdateTarget")));
            _inspector.Children.Add(reference);
            if (!trigger)
            {
                var operandChoices = new[] { new Choice(Guid.Empty, T("GraphNumberChoice")) }.Concat(choices).ToArray();
                bool hasOperand=node.Properties.ContainsKey("operand_variable_id");
                Guid? operandId=hasOperand?SceneGraphDraft.ReadId(node,"operand_variable_id"):Guid.Empty;
                var valueText = SceneGraphDraft.ReadValue(node, "value");
                var valueInput = new TextBox { Name="GraphIntegerLiteral",Text = valueText, IsEnabled = !hasOperand };
                operandChoice = new ComboBox { ItemsSource = operandChoices,
                    SelectedIndex = hasOperand&&(!operandId.HasValue||operandId==Guid.Empty)?-1:Array.FindIndex(operandChoices, item => item.Id == operandId),
                    HorizontalAlignment = HorizontalAlignment.Stretch };
                number=valueInput;
                comparisonTrial=BuildIntegerFields(node,reference,operandChoice,valueInput,compare);
            }
        }
        else if (SceneGraphDraft.IsMovementEvent(node.NodeTypeId))
            _inspector.Children.Add(Label(T("GraphMovementHelp")));
        else if (node.NodeTypeId == GraphNodeTypes.UiClick)
        {
            var choices = SceneHud.Read(_scene).Buttons.Select(b => new Choice(b.Id, b.Text + " (" + b.Id.ToString("N")[..8] + ")")).ToArray();
            var active = SceneGraphDraft.ReadId(node, "button_id");
            reference = new ComboBox { ItemsSource = choices, SelectedIndex = Array.FindIndex(choices, c => c.Id == active),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphUiButton")));
            _inspector.Children.Add(reference);
        }
        else if (SceneGraphDraft.IsKeyEvent(node.NodeTypeId))
        {
            var keys = GraphInputKeys.All.Select(key => new KeyOption(key, KeyLabel(key))).ToArray();
            keyChoice = new ComboBox { ItemsSource = keys, SelectedIndex = Array.FindIndex(keys, option => option.Key == SceneGraphDraft.ReadValue(node, "key")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphKeyPhysical")));
            _inspector.Children.Add(keyChoice);
        }
        else if (node.NodeTypeId == GraphNodeTypes.SetHudButtonEnabled)
        {
            var choices = SceneHud.Read(_scene).Buttons.Select(b => new Choice(b.Id, b.Text + " (" + b.Id.ToString("N")[..8] + ")")).ToArray();
            reference = new ComboBox { Name = "GraphHudButtonEnabledTarget", ItemsSource = choices,
                SelectedIndex = Array.FindIndex(choices, c => c.Id == SceneGraphDraft.ReadId(node, "button_id")), HorizontalAlignment = HorizontalAlignment.Stretch };
            visualFlag = new CheckBox { Name = "GraphHudButtonEnabledFlag", Content = T("GraphHudButtonEnabled"),
                IsChecked = node.Properties.TryGetValue("enabled", out var enabledFlag) && enabledFlag.ValueKind == System.Text.Json.JsonValueKind.True };
            _inspector.Children.Add(Label(T("GraphUiButton"))); _inspector.Children.Add(reference); _inspector.Children.Add(visualFlag);
        }
        else if (node.NodeTypeId is GraphNodeTypes.SetHudText or GraphNodeTypes.SetHudButtonText)
        {
            bool button = node.NodeTypeId == GraphNodeTypes.SetHudButtonText;
            var hud = SceneHud.Read(_scene);
            IEnumerable<HudText> targets = button ? hud.Buttons : hud.Texts.Where(item => item.Binding is null);
            var choices = targets.Select(item => new Choice(item.Id, item.Text + " (" + item.Id.ToString("N")[..8] + ")")).ToArray();
            reference = new ComboBox { Name = "GraphHudTextTargetInput", ItemsSource = choices, SelectedIndex = Array.FindIndex(choices, c => c.Id == SceneGraphDraft.ReadId(node, button ? "button_id" : "element_id")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            text = new TextBox { Name = "GraphHudTextInput", Text = SceneGraphDraft.ReadValue(node, "text"), MaxLength = 300, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, MinHeight = 75 };
            _inspector.Children.Add(Label(T("GraphHudTarget"))); _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T(button ? "GraphSetHudButtonText" : "GraphSetHudText"))); _inspector.Children.Add(text);
        }
        else if (node.NodeTypeId == GraphNodeTypes.SetHudVisible)
        {
            var choices = SceneHud.Elements(_scene).Select(item => new Choice(item.Id, item.Text + " (" + item.Id.ToString("N")[..8] + ")")).ToArray();
            var active = SceneGraphDraft.ReadId(node, "element_id");
            reference = new ComboBox { ItemsSource = choices, SelectedIndex = Array.FindIndex(choices, c => c.Id == active),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphHudTarget")));
            _inspector.Children.Add(reference);
            visualFlag = new CheckBox { Content = T("GraphVisible"),
                IsChecked = node.Properties.TryGetValue("visible", out var hudFlag) && hudFlag.ValueKind == System.Text.Json.JsonValueKind.True };
            _inspector.Children.Add(visualFlag);
        }
        else if (node.NodeTypeId is GraphNodeTypes.SelectAnimation or GraphNodeTypes.AnimationCompleted or GraphNodeTypes.BranchAnimationClip)
        {
            var choices = _scene.Entities.Where(e => e.Enabled && SceneAnimationLibrary.Read(e) is not null)
                .Select(e => new Choice(e.Id, e.Name + " (" + e.Id.ToString("N")[..8] + ")")).ToArray();
            Guid? active = SceneGraphDraft.ReadId(node, "entity_id");
            var targetBox = new ComboBox { Name = "GraphAnimationTargetInput", ItemsSource = choices, SelectedIndex = Array.FindIndex(choices, c => c.Id == active),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            var clipBox = new ComboBox { Name = "GraphAnimationClipInput", HorizontalAlignment = HorizontalAlignment.Stretch };
            reference = targetBox; clipChoice = clipBox;
            void UpdateClips(bool initial)
            {
                var target = _scene.Entities.FirstOrDefault(e => e.Id == (targetBox.SelectedItem as Choice)?.Id);
                var library = target is null ? null : SceneAnimationLibrary.Read(target);
                var options = library?.Clips.Select(clip => new Choice(clip.Id, clip.Name + (clip.Id == library.DefaultId ? " ★" : ""))).ToArray() ?? [];
                Guid? requested = initial ? SceneGraphDraft.ReadId(node, "clip_id") : library?.DefaultId;
                clipBox.ItemsSource = options;
                clipBox.SelectedIndex = Array.FindIndex(options, option => option.Id == requested);
            }
            UpdateClips(true);
            targetBox.SelectionChanged += (_, _) => UpdateClips(false);
            _inspector.Children.Add(Label(T("GraphAnimationTarget")));
            _inspector.Children.Add(targetBox);
            _inspector.Children.Add(Label(T("GraphAnimationClip")));
            _inspector.Children.Add(clipBox);
            _inspector.Children.Add(Label(T(node.NodeTypeId == GraphNodeTypes.AnimationCompleted ? "GraphAnimationCompletedHelp" : node.NodeTypeId == GraphNodeTypes.BranchAnimationClip ? "GraphAnimationBranchHelp" : "GraphAnimationSelectHelp")));
        }
        else if (node.NodeTypeId == GraphNodeTypes.AnimationMarker)
        {
            var choices=_scene.Entities.Where(e=>e.Enabled && SceneAnimationLibrary.Read(e)?.Clips.Any(c=>c.Clip.HasMarkers)==true)
                .Select(e=>new Choice(e.Id,e.Name+" ("+e.Id.ToString("N")[..8]+")")).ToArray();
            Guid? active=SceneGraphDraft.ReadId(node,"entity_id");
            var targetBox=new ComboBox {Name="GraphMarkerTargetInput",ItemsSource=choices,SelectedIndex=Array.FindIndex(choices,c=>c.Id==active),
                HorizontalAlignment=HorizontalAlignment.Stretch};
            var markerBox=new ComboBox {Name="GraphMarkerInput",HorizontalAlignment=HorizontalAlignment.Stretch};
            reference=targetBox; markerChoice=markerBox;
            void UpdateMarkers(bool initial)
            {
                var target=_scene.Entities.FirstOrDefault(e=>e.Id==(targetBox.SelectedItem as Choice)?.Id);
                var library=target is null?null:SceneAnimationLibrary.Read(target);
                var options=library?.Clips.SelectMany(c=>c.Clip.MarkerValues().Select((m,index)=>(Marker:m,Index:index,Clip:c.Name)))
                    .Where(item=>item.Marker is not null).Select(item=>new Choice(item.Marker!.Id,$"{item.Clip} · {item.Index+1} ◆ {item.Marker.Name}")).ToArray()??[];
                Guid? requested=initial?SceneGraphDraft.ReadId(node,"marker_id"):options.FirstOrDefault()?.Id;
                markerBox.ItemsSource=options; markerBox.SelectedIndex=Array.FindIndex(options,option=>option.Id==requested);
            }
            UpdateMarkers(true);
            targetBox.SelectionChanged+=(_,_)=>UpdateMarkers(false);
            _inspector.Children.Add(Label(T("GraphAnimationTarget"))); _inspector.Children.Add(targetBox);
            _inspector.Children.Add(Label(T("GraphAnimationMarker"))); _inspector.Children.Add(markerBox);
            _inspector.Children.Add(Label(T("GraphAnimationMarkerHelp")));
        }
        else if (node.NodeTypeId == GraphNodeTypes.ControlAnimation)
        {
            var choices = _scene.Entities.Where(e => e.Enabled && SceneSpriteAnimation.Read(e) is not null)
                .Select(e => new Choice(e.Id, e.Name + " (" + e.Id.ToString("N")[..8] + ")")).ToArray();
            var active = SceneGraphDraft.ReadId(node, "entity_id");
            reference = new ComboBox { ItemsSource = choices, SelectedIndex = Array.FindIndex(choices, c => c.Id == active),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            var actions = new[] { "pause", "resume", "restart" }.Select(action => new KeyOption(action, AnimationActionLabel(action))).ToArray();
            keyChoice = new ComboBox { ItemsSource = actions,
                SelectedIndex = Array.FindIndex(actions, option => option.Key == SceneGraphDraft.ReadValue(node, "action")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphAnimationTarget")));
            _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphAnimationAction")));
            _inspector.Children.Add(keyChoice);
            _inspector.Children.Add(Label(T("GraphAnimationHelp")));
        }
        else if (node.NodeTypeId == GraphNodeTypes.SetVisible3D)
        {
            var targets=ScenePrimitives3D.Read(_scene).Where(p=>p.Enabled)
                .Select(p=>new Choice(p.Id,p.Name+" ("+p.Id.ToString("N")[..8]+")")).ToArray();
            reference=new ComboBox {Name="Visible3DTargetInput",ItemsSource=targets,
                SelectedIndex=Array.FindIndex(targets,c=>c.Id==SceneGraphDraft.ReadId(node,"object_3d_id")),
                HorizontalAlignment=HorizontalAlignment.Stretch};
            visualFlag=new CheckBox {Name="Visible3DFlagInput",Content=T("GraphVisible"),
                IsChecked=node.Properties.TryGetValue("visible",out var flag3D)&&flag3D.ValueKind==System.Text.Json.JsonValueKind.True};
            _inspector.Children.Add(Label(T("GraphColor3DTarget")));_inspector.Children.Add(reference);
            _inspector.Children.Add(visualFlag);_inspector.Children.Add(Label(T("GraphVisible3DHelp")));
        }
        else if (node.NodeTypeId == GraphNodeTypes.SetColor3D)
        {
            var targets = ScenePrimitives3D.Read(_scene).Where(p=>p.Enabled)
                .Select(p=>new Choice(p.Id,p.Name+" ("+p.Id.ToString("N")[..8]+")")).ToArray();
            reference = new ComboBox { Name="Color3DTargetInput", ItemsSource=targets,
                SelectedIndex=Array.FindIndex(targets,c=>c.Id==SceneGraphDraft.ReadId(node,"object_3d_id")),
                HorizontalAlignment=HorizontalAlignment.Stretch };
            var operands=new[]{new Choice(Guid.Empty,T("GraphOperandConstant"))}
                .Concat(_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name))).ToArray();
            var variable=SceneGraphDraft.ReadId(node,"operand_variable_id")??Guid.Empty;
            var input=new TextBox { Name="Color3DRgbInput", Text=TintHex(node), MaxLength=7, IsEnabled=variable==Guid.Empty };
            number=input;
            operandChoice=new ComboBox {Name="Color3DOperandInput",ItemsSource=operands,
                SelectedIndex=Array.FindIndex(operands,v=>v.Id==variable),HorizontalAlignment=HorizontalAlignment.Stretch};
            operandChoice.SelectionChanged+= (sender,_)=>input.IsEnabled=(sender as ComboBox)?.SelectedItem is Choice {Id:var selected}&&selected==Guid.Empty;
            _inspector.Children.Add(Label(T("GraphColor3DTarget")));_inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphTintSource")));_inspector.Children.Add(operandChoice);
            _inspector.Children.Add(Label(T("GraphColor3DHelp")));_inspector.Children.Add(input);
            _inspector.Children.Add(ForgeColorPicker.Swatch(this,input));
        }
        else if (node.NodeTypeId is GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetMirror or GraphNodeTypes.SetTint or GraphNodeTypes.ParticleBurst or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint or GraphNodeTypes.SetAmbientLight or GraphNodeTypes.FollowCamera)
        {
            if (node.NodeTypeId != GraphNodeTypes.SetAmbientLight)
            {
                reference = VisualTargetChoices(node);
                _inspector.Children.Add(Label(T(node.NodeTypeId == GraphNodeTypes.FollowCamera ? "GraphCameraTarget" :
                    node.NodeTypeId is GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint ? "GraphLightTarget" : node.NodeTypeId == GraphNodeTypes.ParticleBurst ? "GraphParticleTarget" : "GraphVisualTarget")));
                _inspector.Children.Add(reference);
            }
            if (node.NodeTypeId == GraphNodeTypes.SetVisible)
            {
                visualFlag = new CheckBox { Content = T("GraphVisible"),
                    IsChecked = node.Properties.TryGetValue("visible", out var flag) && flag.ValueKind == System.Text.Json.JsonValueKind.True };
                _inspector.Children.Add(visualFlag);
                _inspector.Children.Add(Label(T("GraphVisualOnly")));
            }
            else if (node.NodeTypeId is GraphNodeTypes.SetOpacity or GraphNodeTypes.SetMirror or GraphNodeTypes.SetTint or GraphNodeTypes.ParticleBurst or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint or GraphNodeTypes.SetAmbientLight)
            {
                var operands = new[] { new Choice(Guid.Empty, T("GraphOperandConstant")) }
                    .Concat(_draft.VariablesForNode(node.Id).Select(v => new Choice(v.Id, v.Name))).ToArray();
                var variable = SceneGraphDraft.ReadId(node, "operand_variable_id") ?? Guid.Empty;
                bool mirror = node.NodeTypeId == GraphNodeTypes.SetMirror;
                bool tint = node.NodeTypeId is GraphNodeTypes.SetTint or GraphNodeTypes.SetLightColor;
                bool burst = node.NodeTypeId == GraphNodeTypes.ParticleBurst;
                bool cone = node.NodeTypeId == GraphNodeTypes.SetLightCone;
                bool radius = node.NodeTypeId == GraphNodeTypes.SetLightRadius;
                bool color = node.NodeTypeId == GraphNodeTypes.SetLightColor;
                bool lightTint = node.NodeTypeId == GraphNodeTypes.SetLightTint;
                var percent = tint ? TintHex(node) : SceneGraphDraft.ReadValue(node, mirror ? "mode" : burst ? "count" : cone ? "degrees" : radius ? "radius" : "percent");
                var input = new TextBox { Name = mirror ? "MirrorModeInput" : color ? "LightColorInput" : tint ? "TintRgbInput" : burst ? "ParticleCountInput" : cone ? "LightConeDegreesInput" : radius ? "LightRadiusInput" : lightTint ? "LightTintInput" : node.NodeTypeId == GraphNodeTypes.SetOpacity ? "OpacityPercentInput" : "LightPercentInput", Text = percent.Length == 0 ? (mirror ? "0" : burst ? "24" : cone ? "360" : radius ? "180" : tint ? "FFFFFF" : "100") : percent,
                    IsEnabled = variable == Guid.Empty };
                operandChoice = new ComboBox { Name = mirror ? "MirrorOperandInput" : color ? "LightColorOperandInput" : tint ? "TintOperandInput" : burst ? "ParticleOperandInput" : cone ? "LightConeOperandInput" : radius ? "LightRadiusOperandInput" : lightTint ? "LightTintOperandInput" : node.NodeTypeId == GraphNodeTypes.SetOpacity ? "OpacityOperandInput" : "LightOperandInput", ItemsSource = operands,
                    SelectedIndex = Array.FindIndex(operands, item => item.Id == variable), HorizontalAlignment = HorizontalAlignment.Stretch };
                operandChoice.SelectionChanged += (sender, _) =>
                    input.IsEnabled = (sender as ComboBox)?.SelectedItem is Choice { Id: var selected } && selected == Guid.Empty;
                _inspector.Children.Add(Label(T(mirror ? "GraphMirrorSource" : tint ? "GraphTintSource" : burst ? "GraphParticleBurstSource" : node.NodeTypeId == GraphNodeTypes.SetOpacity ? "GraphOpacitySource" : "GraphLightPercentSource")));
                _inspector.Children.Add(operandChoice);
                _inspector.Children.Add(Label(T(mirror ? "GraphMirrorHelp" : color ? "GraphLightColorHelp" : tint ? "GraphTintHelp" : burst ? "GraphParticleBurstHelp" : cone ? "GraphLightConeHelp" : radius ? "GraphLightRadiusHelp" : lightTint ? "GraphLightTintHelp" : node.NodeTypeId == GraphNodeTypes.SetOpacity ? "GraphOpacityHelp" : "GraphLightPercentHelp")));
                number = input;
                _inspector.Children.Add(input);
                if (color || tint) _inspector.Children.Add(ForgeColorPicker.Swatch(this,input));
            }
        }
        else if (node.NodeTypeId == GraphNodeTypes.ChangeScene)
        {
            var choices = _targets.Select(level => new Choice(level.SceneId, level.Name + " (" + System.IO.Path.GetFileName(level.SceneFilePath) + ")")).ToArray();
            var active = SceneGraphDraft.ReadId(node, "scene_id");
            reference = new ComboBox { ItemsSource = choices, SelectedIndex = Array.FindIndex(choices, c => c.Id == active),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphSceneTarget")));
            _inspector.Children.Add(reference);
        }
        else if (node.NodeTypeId == GraphNodeTypes.Timer)
        {
            _inspector.Children.Add(Label(T("GraphTimerTicks")));
            number = new TextBox { Text = SceneGraphDraft.ReadValue(node, "interval_ticks") };
            _inspector.Children.Add(number);
            repeatTimer = new CheckBox { Content = T("GraphTimerRepeat"),
                IsChecked = node.Properties.TryGetValue("repeat", out var repeat) && repeat.ValueKind == System.Text.Json.JsonValueKind.True };
            _inspector.Children.Add(repeatTimer);
            if(node.Properties.ContainsKey("change_direction"))
            {
                number.IsEnabled=repeatTimer.IsEnabled=false;
                _inspector.Children.Add(Label(Summary(node),true));
                _inspector.Children.Add(Label(T("ParamTick")));
            }
        }
        else if (node.NodeTypeId == GraphNodeTypes.ZoomCamera)
        {
            _inspector.Children.Add(Label(T("GraphZoomRange")));
            number = new TextBox { Text = SceneGraphDraft.ReadValue(node, "percent") };
            _inspector.Children.Add(number);
        }
        else if (node.NodeTypeId == GraphNodeTypes.CreateJoint2D)
        {
            var ids = ProjectService.GraphSolidBodies(_scene);
            var choices = _scene.Entities.Where(e=>ids.Contains(e.Id))
                .Select(e=>new Choice(e.Id,e.Name + " (" + e.Id.ToString("N")[..8] + ")")).ToArray();
            ComboBox ChoiceInput(string name,string key) => new() { Name=name, ItemsSource=choices,
                SelectedIndex=Array.FindIndex(choices,c=>c.Id==SceneGraphDraft.ReadId(node,key)),HorizontalAlignment=HorizontalAlignment.Stretch };
            bool Flag(string key)=>node.Properties.TryGetValue(key,out var v)&&v.ValueKind==System.Text.Json.JsonValueKind.True;
            reference=ChoiceInput("JointCreateOwnerInput","entity_id"); otherChoice=ChoiceInput("JointCreateTargetInput","other_entity_id");
            number=new TextBox { Name="JointCreateLengthInput",Text=SceneGraphDraft.ReadValue(node,"length"),MaxLength=5 };
            visualFlag=new CheckBox { Content=T("JointSpring"),IsChecked=Flag("spring") };
            jointHertzInput=new TextBox { Name="JointCreateHertzInput",Text=SceneGraphDraft.ReadValue(node,"hertz_tenths"),MaxLength=3 };
            jointDampingInput=new TextBox { Name="JointCreateDampingInput",Text=SceneGraphDraft.ReadValue(node,"damping_percent"),MaxLength=3 };
            jointCollideFlag=new CheckBox { Content=T("JointCollide"),IsChecked=Flag("collide_connected") };
            foreach(var pair in new (string Label,Control Input)[] {
                ("GraphJointOwner",reference),("JointTargetLabel",otherChoice),("JointLengthLabel",number),
                ("GraphJointHertz",jointHertzInput),("GraphJointDamping",jointDampingInput) })
            { _inspector.Children.Add(Label(T(pair.Label))); _inspector.Children.Add(pair.Input); }
            _inspector.Children.Add(visualFlag); _inspector.Children.Add(jointCollideFlag);
            _inspector.Children.Add(Label(T("GraphCreateJointHelp")));
        }
        else if (GraphNodeTypes.IsSpeed3D(node.NodeTypeId))
        {
            var ids=ProjectService.GraphDynamicBodies3D(_scene);
            var choices=ScenePrimitives3D.Read(_scene).Where(p=>ids.Contains(p.Id))
                .Select(p=>new Choice(p.Id,p.Name+" ("+p.Id.ToString("N")[..8]+")")).ToArray();
            reference=new ComboBox {Name="Speed3DTargetInput",ItemsSource=choices,
                SelectedIndex=Array.FindIndex(choices,c=>c.Id==SceneGraphDraft.ReadId(node,"object_3d_id")),
                HorizontalAlignment=HorizontalAlignment.Stretch};
            _inspector.Children.Add(Label(T("GraphMotion3DTargetInvalid")));_inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T(node.NodeTypeId==GraphNodeTypes.BranchAngularSpeed3D?"GraphAngularSpeed3DHelp":"GraphLinearSpeed3DHelp")));
            number=new TextBox {Name="Speed3DThresholdInput",Text=SceneGraphDraft.ReadValue(node,"speed_tenths"),MaxLength=4};
            _inspector.Children.Add(number);
        }
        else if (node.NodeTypeId == GraphNodeTypes.BranchBodySpeed2D)
        {
            var ids=ProjectService.GraphDynamicBodies(_scene);
            var choices=_scene.Entities.Where(e=>ids.Contains(e.Id)).Select(e=>new Choice(e.Id,e.Name)).ToArray();
            var active=SceneGraphDraft.ReadId(node,"entity_id");
            reference=new ComboBox { Name="BodySpeedTargetInput",ItemsSource=choices,SelectedIndex=Array.FindIndex(choices,c=>c.Id==active),
                HorizontalAlignment=HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphImpulseTarget")));
            _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphBodySpeedHelp")));
            _inspector.Children.Add(Label(T("GraphBodySpeedThreshold")));
            number=new TextBox { Name="BodySpeedThresholdInput",Text=SceneGraphDraft.ReadValue(node,"speed_tenths") };
            _inspector.Children.Add(number);
        }
        else if (node.NodeTypeId is GraphNodeTypes.BranchJointLength2D or GraphNodeTypes.BreakJoint2D)
        {
            var ids = ProjectService.GraphSolidBodies(_scene);
            var choices = _scene.Entities.Where(e => ids.Contains(e.Id))
                .Select(e => new Choice(e.Id, e.Name + " (" + e.Id.ToString("N")[..8] + ")")).ToArray();
            reference = new ComboBox { Name = "JointOwnerInput", ItemsSource = choices,
                SelectedIndex = Array.FindIndex(choices, c => c.Id == SceneGraphDraft.ReadId(node, "entity_id")),
                HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphJointOwner")));
            _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T("GraphJointHelp")));
            if (node.NodeTypeId == GraphNodeTypes.BranchJointLength2D)
            {
                _inspector.Children.Add(Label(T("GraphJointThreshold")));
                number = new TextBox { Name = "JointThresholdInput", Text = SceneGraphDraft.ReadValue(node, "length"), MaxLength = 5 };
                _inspector.Children.Add(number);
            }
        }
        else if (GraphNodeTypes.IsMotion3D(node.NodeTypeId)||GraphNodeTypes.IsFreeTransform3DCommand(node.NodeTypeId))
        {
            bool position=GraphNodeTypes.IsFreeTransform3DCommand(node.NodeTypeId);
            bool scale=node.NodeTypeId==GraphNodeTypes.SetScale3D;
            bool rotation=GraphNodeTypes.IsRotation3DCommand(node.NodeTypeId);
            var ids = position?ProjectService.GraphPositionTargets3D(_scene):ProjectService.GraphDynamicBodies3D(_scene);
            var choices = ScenePrimitives3D.Read(_scene).Where(p=>ids.Contains(p.Id))
                .Select(p=>new Choice(p.Id,p.Name+" ("+p.Id.ToString("N")[..8]+")")).ToArray();
            reference = new ComboBox { Name=position?"Position3DTargetInput":"Motion3DTargetInput", ItemsSource=choices,
                SelectedIndex=Array.FindIndex(choices,c=>c.Id==SceneGraphDraft.ReadId(node,"object_3d_id")),
                HorizontalAlignment=HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T(position?"GraphPosition3DTargetInvalid":"GraphMotion3DTargetInvalid"))); _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T(node.NodeTypeId switch {
                GraphNodeTypes.SetPosition3D => "GraphPosition3DSetHelp",
                GraphNodeTypes.Translate3D => "GraphTranslate3DHelp",
                GraphNodeTypes.SetScale3D => "GraphScale3DHelp",
                GraphNodeTypes.SetRotation3D => "GraphRotation3DSetHelp",
                GraphNodeTypes.Rotate3D => "GraphRotate3DHelp",
                GraphNodeTypes.SetVelocity3D => "GraphVelocity3DHelp",
                GraphNodeTypes.SetAngularVelocity3D => "GraphAngularVelocity3DHelp",
                GraphNodeTypes.ApplyImpulse3D => "GraphImpulse3DHelp",
                _ => "GraphAngularImpulse3DHelp" })));
            (TextBox Input,ComboBox? Source) Axis(string axis,string key,string variableKey)
            {
                string raw=SceneGraphDraft.ReadValue(node,key);
                var input=new TextBox {Name=(position?"Position3D":"Motion3D")+axis+"Input",Text=raw.Length==0?(scale?"100":"0"):raw,MaxLength=7};
                _inspector.Children.Add(Label(axis+(scale?" %":rotation?" ×0.1°":" ×0.1")));
                ComboBox? source=null;
                var variable=SceneGraphDraft.ReadId(node,variableKey)??Guid.Empty;
                if(position&&(_draft.VariablesForNode(node.Id).Length>0||variable!=Guid.Empty))
                {
                    var operands=new[]{new Choice(Guid.Empty,T("GraphOperandConstant"))}
                        .Concat(_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name))).ToArray();
                    source=new ComboBox{Name="Position3D"+axis+"OperandInput",ItemsSource=operands,
                        SelectedIndex=Array.FindIndex(operands,c=>c.Id==variable),HorizontalAlignment=HorizontalAlignment.Stretch};
                    input.IsEnabled=source.SelectedItem is Choice{Id:var selected}&&selected==Guid.Empty;
                    source.SelectionChanged+=(sender,_)=>input.IsEnabled=(sender as ComboBox)?.SelectedItem is Choice{Id:var picked}&&picked==Guid.Empty;
                    _inspector.Children.Add(source);
                }
                _inspector.Children.Add(input);return(input,source);
            }
            if(position&&_draft.VariablesForNode(node.Id).Length>0)_inspector.Children.Add(Label(T(scale?"GraphScale3DVariableHelp":rotation?"GraphRotation3DVariableHelp":"GraphPosition3DVariableHelp")));
            (number,operandChoice)=Axis("X",scale?"x_percent":"x_tenths","operand_variable_id");
            (secondaryNumber,secondaryOperandChoice)=Axis("Y",scale?"y_percent":"y_tenths","secondary_operand_variable_id");
            (tertiaryNumber,tertiaryOperandChoice)=Axis("Z",scale?"z_percent":"z_tenths","tertiary_operand_variable_id");
        }
        else if(GraphNodeTypes.IsPhysics2DCommand(node.NodeTypeId))
        {
            bool pair=GraphNodeTypes.IsPairPhysics2DCommand(node.NodeTypeId);
            bool velocity=node.NodeTypeId==GraphNodeTypes.SetVelocity2D;
            bool rate=node.NodeTypeId==GraphNodeTypes.SetAngularVelocity2D;
            var ids=pair?ProjectService.GraphDynamicBodies(_scene):ProjectService.GraphAngularBodies(_scene);
            var choices=_scene.Entities.Where(e=>ids.Contains(e.Id)).Select(e=>new Choice(e.Id,e.Name)).ToArray();
            var active=SceneGraphDraft.ReadId(node,"entity_id");
            reference=new ComboBox {Name=pair?(velocity?"VelocityTargetInput":"ImpulseTargetInput"):"AngularTargetInput",
                ItemsSource=choices,SelectedIndex=Array.FindIndex(choices,c=>c.Id==active),HorizontalAlignment=HorizontalAlignment.Stretch};
            _inspector.Children.Add(Label(T(pair?"GraphImpulseTarget":"GraphAngularTargetInvalid")));
            _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T(pair?(velocity?"GraphVelocityHelp":"GraphImpulseHelp"):(rate?"GraphAngularVelocityHelp":"GraphAngularImpulseHelp"))));
            var variables=_draft.VariablesForNode(node.Id);
            if(variables.Length>0)_inspector.Children.Add(Label(T("GraphPhysicsVariableHelp")));
            (TextBox Input,ComboBox? Source) Axis(string label,string valueKey,string variableKey,string inputName,string sourceName,string fallback)
            {
                _inspector.Children.Add(Label(label));
                string raw=SceneGraphDraft.ReadValue(node,valueKey);
                var input=new TextBox{Name=inputName,Text=raw.Length==0?fallback:raw,MaxLength=6};
                Guid selected=SceneGraphDraft.ReadId(node,variableKey)??Guid.Empty;
                ComboBox? source=null;
                if(variables.Length>0||selected!=Guid.Empty)
                {
                    var operands=new[]{new Choice(Guid.Empty,T("GraphOperandConstant"))}.Concat(variables.Select(v=>new Choice(v.Id,v.Name))).ToArray();
                    source=new ComboBox{Name=sourceName,ItemsSource=operands,SelectedIndex=Array.FindIndex(operands,c=>c.Id==selected),HorizontalAlignment=HorizontalAlignment.Stretch};
                    input.IsEnabled=source.SelectedItem is Choice{Id:var current}&&current==Guid.Empty;
                    source.SelectionChanged+=(sender,_)=>input.IsEnabled=(sender as ComboBox)?.SelectedItem is Choice{Id:var chosen}&&chosen==Guid.Empty;
                    _inspector.Children.Add(source);
                }
                _inspector.Children.Add(input);return(input,source);
            }
            (number,operandChoice)=Axis(T(pair?(velocity?"GraphVelocityX":"GraphImpulseX"):"RuleAngularValue"),
                pair?"x_tenths":"angular_units","operand_variable_id",pair?(velocity?"VelocityXInput":"ImpulseXInput"):"AngularUnitsInput",
                "PhysicsOperandInput",velocity||rate?"0":"10");
            if(pair)(secondaryNumber,secondaryOperandChoice)=Axis(T(velocity?"GraphVelocityY":"GraphImpulseY"),"y_tenths",
                "secondary_operand_variable_id",velocity?"VelocityYInput":"ImpulseYInput","PhysicsYOperandInput","0");
        }
        else if (GraphNodeTypes.IsTransformCommand(node.NodeTypeId))
        {
            bool pair = GraphNodeTypes.IsPairTransformCommand(node.NodeTypeId);
            bool scale = node.NodeTypeId == GraphNodeTypes.SetScale2D;
            bool relative = node.NodeTypeId is GraphNodeTypes.Translate2D or GraphNodeTypes.Rotate2D;
            var ids = ProjectService.GraphTransformTargets(_scene);
            var choices = _scene.Entities.Where(e => ids.Contains(e.Id)).Select(e => new Choice(e.Id, e.Name)).ToArray();
            var active = SceneGraphDraft.ReadId(node, "entity_id");
            reference = new ComboBox { Name = "TransformTargetInput", ItemsSource = choices,
                SelectedIndex = Array.FindIndex(choices, c => c.Id == active), HorizontalAlignment = HorizontalAlignment.Stretch };
            _inspector.Children.Add(Label(T("GraphTransformTargetInvalid")));
            _inspector.Children.Add(reference);
            _inspector.Children.Add(Label(T(scale ? "GraphScaleHelp" : pair ? (relative ? "GraphTranslateHelp" : "GraphPositionHelp") : (relative ? "GraphRotateHelp" : "GraphRotationHelp"))));
            string PrimaryLabel()=>scale ? "X %" : pair ? (relative ? "ΔX ×0.1" : "X") : (relative ? "Δ° ×0.1" : "°");
            (TextBox Input, ComboBox? Source) Axis(string label,string valueKey,string variableKey,string inputName,string sourceName,string fallback)
            {
                _inspector.Children.Add(Label(label));
                var raw = SceneGraphDraft.ReadValue(node,valueKey);
                var input = new TextBox { Name=inputName, Text=raw.Length==0 ? fallback : raw, MaxLength=6 };
                var variable = SceneGraphDraft.ReadId(node,variableKey) ?? Guid.Empty;
                ComboBox? source = null;
                if (_draft.VariablesForNode(node.Id).Length>0 || variable!=Guid.Empty)
                {
                    var operands = new[] { new Choice(Guid.Empty,T("GraphOperandConstant")) }
                        .Concat(_draft.VariablesForNode(node.Id).Select(v=>new Choice(v.Id,v.Name))).ToArray();
                    source = new ComboBox { Name=sourceName,ItemsSource=operands,
                        SelectedIndex=Array.FindIndex(operands,choice=>choice.Id==variable),HorizontalAlignment=HorizontalAlignment.Stretch };
                    input.IsEnabled=source.SelectedItem is Choice { Id:var selected } && selected==Guid.Empty;
                    source.SelectionChanged+= (sender,_)=>input.IsEnabled=(sender as ComboBox)?.SelectedItem is Choice { Id:var choice } && choice==Guid.Empty;
                    _inspector.Children.Add(source);
                }
                _inspector.Children.Add(input);
                return (input,source);
            }
            if (_draft.VariablesForNode(node.Id).Length>0)
                _inspector.Children.Add(Label(T("GraphTransformVariableHelp")));
            (number,operandChoice)=Axis(PrimaryLabel(),pair ? "x" : "degrees","operand_variable_id",
                "TransformValueInput","TransformOperandInput",scale ? "100" : relative ? "10" : "0");
            if (pair)
                (secondaryNumber,secondaryOperandChoice)=Axis(scale ? "Y %" : relative ? "ΔY ×0.1" : "Y",
                    "y","secondary_operand_variable_id","TransformYInput","TransformYOperandInput",scale ? "100" : "0");
        }
        else if (node.NodeTypeId == GraphNodeTypes.PlayerSpeed)
        {
            _inspector.Children.Add(Label(T("GraphPlayerSpeedHelp")));
            number = new TextBox { Text = SceneGraphDraft.ReadValue(node, "percent") };
            _inspector.Children.Add(number);
        }
        else if (node.NodeTypeId == GraphNodeTypes.ChangeHealth)
        {
            _inspector.Children.Add(Label(T("GraphHealthRange")));
            number = new TextBox { Text = SceneGraphDraft.ReadValue(node, "value") };
            _inspector.Children.Add(number);
        }
        if (text is null && reference is null && number is null && keyChoice is null) return;
        AddObjectTargetPicker(node,reference,otherChoice);
        var apply=MakeButton("GraphApply", () => TryEdit(() =>
        {
            int value = 0, secondaryValue = 0, tertiaryValue = 0, areaWidth = 0, areaHeight = 0, jointHertz = 40, jointDamping = 70;
            Guid? operand = (operandChoice?.SelectedItem as Choice)?.Id;
            if (operandChoice is not null && operand is null)
                throw new InvalidOperationException(T("GraphVariableInvalid"));
            operand = operand == Guid.Empty ? null : operand;
            Guid? secondaryOperand = (secondaryOperandChoice?.SelectedItem as Choice)?.Id;
            if (secondaryOperandChoice is not null && secondaryOperand is null)
                throw new InvalidOperationException(T("GraphVariableInvalid"));
            secondaryOperand = secondaryOperand == Guid.Empty ? null : secondaryOperand;
            Guid? tertiaryOperand=(tertiaryOperandChoice?.SelectedItem as Choice)?.Id;
            if(tertiaryOperandChoice is not null&&tertiaryOperand is null)
                throw new InvalidOperationException(T("GraphVariableInvalid"));
            tertiaryOperand=tertiaryOperand==Guid.Empty?null:tertiaryOperand;
            if (number is not null && operand is null && (node.NodeTypeId!=GraphNodeTypes.SessionIntChanged || (sessionOperationChoice?.SelectedItem as KeyOption)?.Key is "3" or "-3"))
            {
                bool tint = node.NodeTypeId is GraphNodeTypes.SetTint or GraphNodeTypes.SetColor3D or GraphNodeTypes.SetLightColor;
                if (!(tint ? SceneSpritePresentation.TryParseTint(number.Text, out value) : int.TryParse(number.Text, out value)))
                    throw new InvalidOperationException(T(tint ? "GraphTintInvalid" : "GraphIntInvalid"));
            }
            if (ray3DMaskChoice is not null) value = ray3DMaskChoice.SelectedIndex + 1;
            if(contactSetChoice is not null)value=contactSetChoice.SelectedIndex;
            if (secondaryNumber is not null && secondaryOperand is null && !int.TryParse(secondaryNumber.Text, out secondaryValue))
                throw new InvalidOperationException(T("GraphIntInvalid"));
            if (tertiaryNumber is not null && tertiaryOperand is null && !int.TryParse(tertiaryNumber.Text, out tertiaryValue))
                throw new InvalidOperationException(T("GraphIntInvalid"));
            if (areaWidthInput is not null && (!int.TryParse(areaWidthInput.Text, out areaWidth) ||
                !int.TryParse(areaHeightInput?.Text, out areaHeight)))
                throw new InvalidOperationException(T("GraphIntInvalid"));
            if (jointHertzInput is not null && (!int.TryParse(jointHertzInput.Text,out jointHertz) ||
                !int.TryParse(jointDampingInput?.Text,out jointDamping)))
                throw new InvalidOperationException(T("GraphIntInvalid"));
            _draft.SetProperties(id, (keyChoice?.SelectedItem as KeyOption)?.Key ?? text?.Text ?? "", (reference?.SelectedItem as Choice)?.Id, value, repeatTimer?.IsChecked == true, operand, visualFlag?.IsChecked == true, loopAudio?.IsChecked == true, animationClipId: (clipChoice?.SelectedItem as Choice)?.Id, secondaryValue: secondaryValue, otherEntity: (otherChoice?.SelectedItem as Choice)?.Id, areaHalfWidth: areaWidth, areaHalfHeight: areaHeight, jointHertzTenths: jointHertz, jointDampingPercent: jointDamping, jointCollideConnected: jointCollideFlag?.IsChecked == true, secondaryOperandVariable:secondaryOperand, tertiaryValue:tertiaryValue, tertiaryOperandVariable:tertiaryOperand, animationMarkerId:(markerChoice?.SelectedItem as Choice)?.Id, sessionOperation:(sessionOperationChoice?.SelectedItem as KeyOption)?.Key);
            Refresh();
        }));
        apply.Name="GraphApplyProperties";_inspector.Children.Add(apply);
        if(comparisonTrial is not null)_inspector.Children.Add(comparisonTrial);
    }

    /// <summary>Shows validation failure and selects its source node; does not execute or save the graph.</summary>
    private void Validate()
    {
        TryEdit(() =>
        {
            EncounterContactSettings.ValidateObstacleGuards(_scene,_draft.Document);
            var compiled = _draft.Compile();
            ProjectAudioAssets.ValidateGraphClips(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_project.ProjectFilePath))!, compiled,
                SceneMaterials.AudioVoices(_scene.Entities, _project.Materials, compiled).Values.Select(v => v.AssetPath));
            _status.Text = T("GraphValid");
        });
    }

    /// <summary>Scale the scrollable layout, keeping the previous canvas center visible. Never edit graph data.</summary>
    private void SetGraphZoom(double requested)
    {
        double next=Math.Clamp(requested,0.005,2);
        if (Math.Abs(next-_zoom)<1e-8) return;
        var view=_scroll.Viewport;
        var previousCenter=(_scroll.Offset+new Vector(view.Width/2,view.Height/2))/_zoom;
        _zoom=next;
        foreach(var (id,card) in _cards)
            if(card.Child is Canvas content && _nodeLayouts.TryGetValue(id,out var layout))
                ApplyOverviewTitle(content,layout);
        _canvasLayout.LayoutTransform=new ScaleTransform(_zoom,_zoom);
        _zoomText.Text=(_zoom*100).ToString("0.#",System.Globalization.CultureInfo.InvariantCulture)+"%";
        // Apply the new extent before setting offset so ScrollViewer clamps against the new scale.
        UpdateLayout();
        view=_scroll.Viewport;
        _scroll.Offset=new Vector(Math.Max(0,previousCenter.X*_zoom-view.Width/2),Math.Max(0,previousCenter.Y*_zoom-view.Height/2));
        _miniMap?.InvalidateVisual();
    }

    /// <summary>Fit all occupied card bounds rather than the canvas's large empty margins.</summary>
    private void FitGraph()
    {
        var view=_scroll.Viewport;
        if (_cards.Count==0 || view.Width<=48 || view.Height<=48) return;
        double left=_cards.Values.Min(Canvas.GetLeft),top=_cards.Values.Min(Canvas.GetTop);
        double width=_cards.Values.Max(c => Canvas.GetLeft(c) + c.Width)-left;
        double height=_cards.Values.Max(c => Canvas.GetTop(c) + c.Height)-top;
        SetGraphZoom(Math.Min(1,Math.Min((view.Width-40)/width,(view.Height-40)/height)));
        _scroll.Offset=new Vector(Math.Max(0,left*_zoom-20),Math.Max(0,top*_zoom-20));
    }

    /// <summary>Center and fit only selected card bounds (including resized nodes) without altering selection or authored data.</summary>
    private void FrameSelectedNodes()
    {
        FrameCardSet(_groupNodes.Count > 1 ? _groupNodes.ToArray() : _selected is Guid id ? new[] { id } : []);
    }

    /// <summary>Frame the supplied visible cards, preserving selection and all authored positions.</summary>
    private void FrameCardSet(IEnumerable<Guid> ids)
    {
        var selected = ids.Where(_cards.ContainsKey).Select(id => _cards[id]).ToArray();
        var view = _scroll.Viewport;
        if (selected.Length == 0 || view.Width <= 56 || view.Height <= 56) return;
        double left = selected.Min(Canvas.GetLeft), top = selected.Min(Canvas.GetTop);
        double right = selected.Max(card => Canvas.GetLeft(card) + card.Width);
        double bottom = selected.Max(card => Canvas.GetTop(card) + card.Height);
        if (right <= left || bottom <= top) return;
        SetGraphZoom(Math.Min(1, Math.Min((view.Width - 48) / (right - left), (view.Height - 48) / (bottom - top))));
        view = _scroll.Viewport;
        _scroll.Offset = new Vector(Math.Max(0, (left + right) * _zoom / 2 - view.Width / 2),
            Math.Max(0, (top + bottom) * _zoom / 2 - view.Height / 2));
        _miniMap?.InvalidateVisual();
    }

    /// <summary>Return to the first event without changing the selection, edges or undo stack.</summary>
    private void GoToStart()
    {
        var entry = _draft.Document.Nodes.FirstOrDefault(n => n.NodeTypeId == GraphNodeTypes.Start)
            ?? _draft.Document.Nodes.FirstOrDefault();
        if (entry != null && _cards.TryGetValue(entry.Id, out var card))
            _scroll.Offset = new Vector(Math.Max(0, Canvas.GetLeft(card)*_zoom - 20), Math.Max(0, Canvas.GetTop(card)*_zoom - 24));
    }

    /// <summary>Highlights the invalid node and scrolls it into view.</summary>
    private void FocusNode(Guid id)
    {
        if (_selected != id)
        {
            RememberNode(_backNodes);
            _forwardNodes.Clear();
        }
        RevealNode(id);
    }

    /// <summary>Move the viewport without recording a second navigation during history replay.</summary>
    private void RevealNode(Guid id)
    {
        _groupNodes.Clear(); _selected = id; RefreshSelection(); RefreshInspector();
        FocusRuleNode(id);
        if (_cards.TryGetValue(id, out var card))
            _scroll.Offset = new Vector(Math.Max(0, Canvas.GetLeft(card)*_zoom - 25), Math.Max(0, Canvas.GetTop(card)*_zoom - 25));
    }

    /// <summary>Shows stored Int32 RGB as familiar six-digit hex; variables retain their separate selector.</summary>
    private static string TintHex(GraphNode node) =>
        int.TryParse(SceneGraphDraft.ReadValue(node, "rgb"), out int rgb) && rgb is >= 0 and <= GraphNodeTypes.MaxSpriteTint
            ? rgb.ToString("X6", System.Globalization.CultureInfo.InvariantCulture) : "FFFFFF";

    /// <summary>Drag the selected UUID, or use the adjacent keyboard-accessible button at viewport center.</summary>
    private Control BuildVariableSource()
    {
        _variablePicker.Name="GraphVariableSource";
        var grip=new Border{Name="GraphVariableGrip",Padding=new Thickness(5),Background=Brush.Parse("#353B47"),
            Cursor=new Cursor(StandardCursorType.SizeAll),Child=new TextBlock{Text="⠿",VerticalAlignment=VerticalAlignment.Center}};
        var add=new Button{Name="GraphVariableOperation",Content="+",MinWidth=28,Padding=new Thickness(5)};
        ToolTip.SetTip(grip,T("GraphVariableDropGrip"));
        ToolTip.SetTip(add,T("GraphAddNode"));
        Avalonia.Automation.AutomationProperties.SetName(add,T("GraphAddNode"));
        void Update()=>grip.IsEnabled=add.IsEnabled=_variablePicker.SelectedItem is Choice;
        _variablePicker.SelectionChanged+=(_,_)=>Update();
        Update();
        add.Click+=async (_,_)=>{
            if(_variablePicker.SelectedItem is Choice choice)
                await ShowVariableOperationAsync(choice.Id,(_scroll.Offset.X+_scroll.Viewport.Width/2)/_zoom-_originX,
                    (_scroll.Offset.Y+_scroll.Viewport.Height/2)/_zoom-_originY);
        };
        (IPointer Pointer,Guid Id,GraphDocument Source)? drag=null;
        grip.PointerPressed+=(_,e)=>{
            if(_saving||drag.HasValue||!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed||
                _variablePicker.SelectedItem is not Choice choice)return;
            drag=(e.Pointer,choice.Id,_draft.Document);
            e.Pointer.Capture(grip);e.Handled=true;
        };
        grip.PointerCaptureLost+=(_,_)=>{drag=null;ClearIntegerHover();};
        grip.PointerMoved+=(_,e)=>{
            if(drag is not {} pending||pending.Pointer!=e.Pointer)return;
            if(!ReferenceEquals(pending.Source,_draft.Document)||!new Rect(_scroll.Bounds.Size).Contains(e.GetPosition(_scroll)))
            {ClearIntegerHover();return;}
            PreviewIntegerDrop(e.GetPosition(_canvas),pending.Id);
        };
        grip.PointerReleased+=async (_,e)=>{
            if(drag is not {} pending||pending.Pointer!=e.Pointer)return;
            var point=e.GetPosition(_canvas);
            var view=e.GetPosition(_scroll);
            var hover=_integerHover;
            ClearIntegerHover();
            drag=null;e.Pointer.Capture(null);e.Handled=true;
            if(!ReferenceEquals(pending.Source,_draft.Document)||!new Rect(_scroll.Bounds.Size).Contains(view)||
                !new Rect(_canvas.Bounds.Size).Contains(point)||!_canvas.IsEffectivelyVisible)return;
            if(VariableDropTarget(point) is Guid target)
            {
                if(hover is not {} hit||hit.Node!=target||!_cards.TryGetValue(target,out var card)||
                    IntegerDropField(point.Y-Canvas.GetTop(card),card.Height)!=hit.Field)
                {await ShowVariableBindingAsync(target,pending.Id);return;}
                if(hit.Slot is not {} slot){_status.Text=hit.Hint;return;}
                TryEdit(()=>{
                    bool changed=_draft.BindVariableDrop(pending.Source,target,pending.Id,slot);
                    if(changed){_selected=target;_groupNodes.Clear();_armed=null;Refresh();}
                    _status.Text=T(changed?"GraphVariableDropDone":"GraphVariableDropUnchanged");
                });
            }
            else await ShowVariableOperationAsync(pending.Id,point.X-_originX,point.Y-_originY);
        };
        var row=new Grid{ColumnDefinitions=new("Auto,*,Auto"),ColumnSpacing=4};
        Grid.SetColumn(_variablePicker,1);Grid.SetColumn(add,2);
        row.Children.Add(grip);row.Children.Add(_variablePicker);row.Children.Add(add);
        return row;
    }

    /// <summary>Offer reads, writes and comparisons using the same node types as the inspector.</summary>
    private async Task ShowVariableOperationAsync(Guid id,double x,double y)
    {
        var source=_draft.Document;
        if(_saving||_quickAddPending||source.Variables.FirstOrDefault(v=>v.Id==id) is not {} variable)return;
        var output=_armed;
        var dialog=new Window{Name="GraphVariableOperationWindow",Title=T("GraphAddNode")+" · "+variable.Name,
            Width=420,Height=410,MinWidth=340,MinHeight=300,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        string[] types=[GraphNodeTypes.MessageInt,GraphNodeTypes.SetInt,GraphNodeTypes.AddInt,GraphNodeTypes.SubtractInt,
            GraphNodeTypes.MultiplyInt,GraphNodeTypes.DivideInt,GraphNodeTypes.ModuloInt,GraphNodeTypes.BranchIntEq,
            GraphNodeTypes.BranchIntNe,GraphNodeTypes.BranchIntGe,GraphNodeTypes.BranchIntGt,GraphNodeTypes.BranchIntLe,GraphNodeTypes.BranchIntLt];
        var operation=new ComboBox{Name="VariableOperationType",ItemsSource=types.Select(type=>NodeLabel(type)).ToArray(),
            SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var operand=new ComboBox{Name="VariableOperationOperand",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=new[]{new Choice(Guid.Empty,T("GraphOperandConstant"))}.Concat(source.Variables.Select(v=>new Choice(v.Id,v.Name))).ToArray(),SelectedIndex=0};
        var literal=new TextBox{Name="VariableOperationValue",Text="1",MaxLength=11};
        var fields=new StackPanel{Spacing=5,Children={Label(T("GraphOperand")),operand,literal}};
        var hint=Label("",false);hint.TextWrapping=TextWrapping.Wrap;
        bool linked=output is {} origin&&source.Connections.Any(e=>e.FromNodeId==origin.Id&&e.FromPortId==origin.Port);
        var connect=new CheckBox{Name="VariableOperationConnect",IsVisible=output.HasValue,IsChecked=output.HasValue,
            Content=output is {} route?T(linked?"GraphQuickInsertLinked":"GraphQuickConnectFree")+" · "+PortLabel(route.Port):""};
        var apply=new Button{Name="VariableOperationApply",Content=T("GraphAddNode"),IsDefault=true};
        apply.Classes.Add("primary");
        var cancel=new Button{Name="VariableOperationCancel",Content=T("Cancel"),IsCancel=true};
        cancel.Click+=(_,_)=>dialog.Close(false);
        (string Type,int Value,Guid? Operand)? Review()
        {
            apply.IsEnabled=false;
            if(operation.SelectedIndex<0||operand.SelectedItem is not Choice rhs)return null;
            var type=types[operation.SelectedIndex];
            fields.IsVisible=type!=GraphNodeTypes.MessageInt;
            Guid? other=fields.IsVisible&&rhs.Id!=Guid.Empty?rhs.Id:null;
            literal.IsVisible=other is null;
            int value=0;
            hint.Text=GraphNodePurposeCatalog.Describe(type);
            if(fields.IsVisible&&other is null)
            {
                if(!int.TryParse(literal.Text,out value)){hint.Text=T("GraphOperandConstant");return null;}
                if(value==0&&GraphNodeTypes.RequiresNonZero(type)){hint.Text=T("GraphDivisorInvalid");return null;}
            }
            if(connect.IsChecked==true&&output is {} from&&!(linked?_draft.CanInsertOnConnection(from.Id,from.Port,type):
                _draft.CanAppendOnOutput(from.Id,from.Port,type))){hint.Text=T("GraphConnectionInvalid");return null;}
            apply.IsEnabled=true;
            return (type,value,other);
        }
        operation.SelectionChanged+=(_,_)=>Review();operand.SelectionChanged+=(_,_)=>Review();
        literal.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Review();};
        connect.IsCheckedChanged+=(_,_)=>Review();
        apply.Click+=(_,_)=>{if(Review().HasValue)dialog.Close(true);};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};
        dialog.Content=new ScrollViewer{Content=new StackPanel{Margin=new Thickness(14),Spacing=9,Children={
            Label(variable.Name+" · Int32",true),operation,fields,connect,hint,actions}}};
        Review();
        if(!await dialog.ShowDialog<bool>(this))return;
        if(!ReferenceEquals(source,_draft.Document)||_saving||_armed!=output){_status.Text=T("GraphQuickConnectStale");return;}
        if(Review() is not {} edit)return;
        TryEdit(()=>{
            var position=FindFreePosition(x,y,NodeWidth(edit.Type),Math.Max(260,NodeHeight(edit.Type)));
            var added=_draft.AddVariableOperation(id,edit.Type,edit.Value,edit.Operand,position,connect.IsChecked==true?output:null);
            _armed=null;_groupNodes.Clear();_selected=added;Refresh();FocusNode(added);
        });
    }

    /// <summary>Both surfaces use the same component eligibility rules and exact entity IDs.</summary>
    private ComboBox VisualTargetChoices(GraphNode node)
    {
        var choices = _scene.Entities.Where(e => e.Enabled &&
            (node.NodeTypeId is not (GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint) || SceneLighting2D.Read(e).HasValue) &&
            (node.NodeTypeId != GraphNodeTypes.ParticleBurst || SceneParticleEmitter.Read(e).HasValue))
            .Select(e => new Choice(e.Id, e.Name + " (" + e.Id.ToString("N")[..8] + ")")).ToArray();
        var active = SceneGraphDraft.ReadId(node, "entity_id");
        return new ComboBox { ItemsSource = choices, SelectedIndex = Array.FindIndex(choices, c => c.Id == active),
            HorizontalAlignment = HorizontalAlignment.Stretch };
    }

    /// <summary>Only edit a literal when it exists. Retargeting keeps a bound variable intact.</summary>
    private void InstallCardVisualActions(GraphNode node, TextBlock summary, ContextMenu menu)
    {
        var type=node.NodeTypeId;
        bool timer=type==GraphNodeTypes.Timer&&!node.Properties.ContainsKey("change_direction");
        if(!timer && type is not (GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetMirror
            or GraphNodeTypes.SetTint or GraphNodeTypes.ParticleBurst or GraphNodeTypes.SetLightIntensity
            or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor
            or GraphNodeTypes.SetLightTint or GraphNodeTypes.FollowCamera))return;
        var target=SceneGraphDraft.ReadId(node,"entity_id");
        var operand=SceneGraphDraft.ReadId(node,"operand_variable_id");
        bool Flag(string key)=>node.Properties.TryGetValue(key,out var value)&&value.ValueKind==System.Text.Json.JsonValueKind.True;
        bool visible=Flag("visible"),repeat=Flag("repeat");
        string property=type switch
        {
            GraphNodeTypes.Timer=>"interval_ticks",GraphNodeTypes.SetTint or GraphNodeTypes.SetLightColor=>"rgb",
            GraphNodeTypes.SetMirror=>"mode",GraphNodeTypes.ParticleBurst=>"count",GraphNodeTypes.SetLightCone=>"degrees",
            GraphNodeTypes.SetLightRadius=>"radius",_=>"percent"
        };
        bool numeric=int.TryParse(SceneGraphDraft.ReadValue(node,property),out int current);
        if(!numeric && operand is null && type is not (GraphNodeTypes.SetVisible or GraphNodeTypes.FollowCamera))return;

        void Apply(Guid? id,int number,bool show,bool loop)
        {
            if(!ReferenceEquals(_draft.Find(node.Id),node)||_saving)return;
            TryEdit(()=>{
                _draft.SetProperties(node.Id,"",id,number,repeat:loop,operandVariable:operand,visible:show);
                _groupNodes.Clear();_selected=node.Id;Refresh();
            });
        }
        void Command(string name,string title,Func<Task> run,bool direct)
        {
            async Task Invoke()
            {
                if(_saving||!ReferenceEquals(_draft.Find(node.Id),node))return;
                try{await run();}
                catch(Exception error){_status.Text=error.Message;}
            }
            var item=new MenuItem{Name=name,Header=title};
            item.Click+=async (_,_)=>await Invoke();
            menu.Items.Add(item);
            if(!direct)return;
            ToolTip.SetTip(summary,title+" · ×2");
            summary.DoubleTapped+=async (_,e)=>{e.Handled=true;await Invoke();};
        }
        if(timer||type==GraphNodeTypes.SetVisible)
        {
            string label=timer?T(repeat?"GraphTimerOnce":"GraphTimerRepeat"):T(visible?"GraphInvisible":"GraphVisible");
            Command("CardToggleFlag","↔  "+label,()=>{
                Apply(target,current,timer?visible:!visible,timer?!repeat:repeat);
                return Task.CompletedTask;
            },!timer);
        }
        if(timer)return;
        bool palette=property=="rgb"&&operand is null&&numeric;
        if(palette)
            Command("CardChooseColor",T("ForgePalette")+" · #"+TintHex(node),async ()=>{
                var source=_draft.Document;
                var result=await ForgeColorPicker.Build(current).ShowDialog<string?>(this);
                if(result is not null&&ReferenceEquals(source,_draft.Document)&&
                    SceneSpritePresentation.TryParseTint(result,out int rgb)&&rgb!=current)
                    Apply(target,rgb,visible,repeat);
            },true);
        Command("CardChooseTarget",T("GraphTargetSearch"),async ()=>{
            var source=_draft.Document;
            var choices=VisualTargetChoices(node);
            if(choices.Items.Count==0){_status.Text=T("GraphTargetNoSelection");return;}
            if(await PickGraphTargetAsync(choices,"GraphInspectorLinkPrimary") is Guid id&&id!=target&&
                ReferenceEquals(source,_draft.Document)&&choices.Items.OfType<Choice>().Any(c=>c.Id==id))
                Apply(id,current,visible,repeat);
        },!palette&&type!=GraphNodeTypes.SetVisible);
    }

    /// <summary>Stage integer changes on the card. Only Enter commits the draft, in one undo step.</summary>
    private void EditCardInteger(Canvas content,double width,double height,string name,string initial,string label,Action<int> commit)
    {
        if(content.Children.OfType<TextBox>().Any() || TopLevel.GetTopLevel(content) is null)return;
        var source=_draft.Document;
        var culture=System.Globalization.CultureInfo.InvariantCulture;
        double span=Math.Clamp(width-12,96,220),left=(width-span)/2,top=Math.Max(0,(height-32)/2);
        var field=new TextBox{Name=name,Text=initial,Width=span-60,Height=32,MinWidth=0,MaxLength=11,
            Padding=new Thickness(4,2),VerticalContentAlignment=VerticalAlignment.Center};
        var normal=field.BorderBrush;
        string help=label+"\n↑ ↓  ±1   ·   Shift  ±10   ·   Ctrl  ±100\nEnter — "+T("WorkspaceProfileApply")+"   ·   Esc — "+T("Cancel");
        ToolTip.SetTip(field,help);
        Avalonia.Automation.AutomationProperties.SetName(field,label);
        bool Read(out int value)=>int.TryParse(field.Text,System.Globalization.NumberStyles.Integer,culture,out value);
        void Step(int delta)
        {
            if(!Read(out int value)){field.BorderBrush=Brushes.OrangeRed;return;}
            field.Text=Math.Clamp((long)value+delta,int.MinValue,int.MaxValue).ToString(culture);
            field.SelectAll();
        }
        Button Adjust(int direction)
        {
            var button=new Button{Name=name+(direction<0?"Minus":"Plus"),Content=direction<0?"−":"+",
                Width=28,Height=32,MinWidth=0,Padding=new Thickness(0),Focusable=false,
                HorizontalContentAlignment=HorizontalAlignment.Center};
            string caption=T(direction<0?"BuiltinScriptDecrement":"BuiltinScriptIncrement");
            Avalonia.Automation.AutomationProperties.SetName(button,caption);
            ToolTip.SetTip(button,caption+" · "+label);
            button.Click+=(_,_)=>Step(direction);
            return button;
        }
        var minus=Adjust(-1);var plus=Adjust(1);
        void Place(Control control,double x)
        {
            Canvas.SetLeft(control,x);Canvas.SetTop(control,top);content.Children.Add(control);
        }
        void Dismiss()
        {
            content.Children.Remove(minus);content.Children.Remove(plus);content.Children.Remove(field);
        }
        field.TextChanged+=(_,_)=>field.BorderBrush=Read(out _)?normal:Brushes.OrangeRed;
        field.AddHandler(InputElement.KeyDownEvent,(_,e)=>
        {
            if(e.Key==Key.Escape)Dismiss();
            else if(e.Key==Key.Enter)
            {
                if(!ReferenceEquals(source,_draft.Document)){Dismiss();e.Handled=true;return;}
                if(Read(out int value))TryEdit(()=>{commit(value);Refresh();});
                else field.BorderBrush=Brushes.OrangeRed;
            }
            else if((e.Key is Key.Up or Key.Down)&&!e.KeyModifiers.HasFlag(KeyModifiers.Alt))
            {
                int step=e.KeyModifiers.HasFlag(KeyModifiers.Control)?100:e.KeyModifiers.HasFlag(KeyModifiers.Shift)?10:1;
                Step(e.Key==Key.Up?step:-step);
            }
            else return;
            e.Handled=true;
        },Avalonia.Interactivity.RoutingStrategies.Tunnel);
        field.LostFocus+=(_,_)=>Dismiss();
        Place(minus,left);Place(field,left+30);Place(plus,left+span-28);
        field.Focus();field.SelectAll();
    }

    private void TryEdit(Action action)
    {
        try { action(); }
        catch (GraphDiagnosticException error)
        {
            if (error.NodeId is Guid id && _draft.Find(id) is not null)
            { FocusNode(id); }
            _status.Text = DiagnosticText(error);
        }
        catch (Exception error) { _status.Text = error.Message; }
    }

    /// <summary>Translates stable compiler diagnostic categories while preserving exact source diagnostics.</summary>
    private static string DiagnosticText(GraphDiagnosticException error) =>
        T("GraphDiagnostic_" + error.Code) + " · " + error.Message;

    /// <summary>Performs an optimistic atomic write and leaves the draft visible when validation fails.</summary>
    /// <summary>Keep the acquired revision across tab switches and retries after a partial write.</summary>
    internal sealed class PendingSceneSave(ForgeSceneManifest scene, Func<Task<ForgeSceneManifest>> save)
    {
        internal ForgeSceneManifest Scene = scene;
        internal readonly Func<Task<ForgeSceneManifest>> Save = save;
        // Compound authoring tools may require the new HUD's graph events even after a partial save.
        internal Action<GraphDocument>? ValidateBeforeSave { get; init; }
        internal bool Written;
    }

    private PendingSceneSave? _pendingScene;

    /// <summary>Only the originating tab may persist the active scene.</summary>
    internal void ConfigureSceneSave(PendingSceneSave? pending)
    {
        if (pending is null || pending.Scene.SceneId != _scene.SceneId) return;
        _pendingScene = pending;
        if (!pending.Written) _save.Content = T("GraphSaveTogether");
    }

    private async Task SaveAsync()
    {
        if (_saving || _closePromptPending) return;
        try
        {
            _draft.Compile();
            _saving = true; IsEnabled = false;
            var document = _draft.Document;
            _pendingScene?.ValidateBeforeSave?.Invoke(document);
            if (_pendingScene is { Written: false } pending)
            {
                await ProjectService.PrepareGraphWriteAsync(_project, pending.Scene, document, _digest);
                pending.Scene = await pending.Save();
                pending.Written = true;
                _save.Content = T("SaveNow");
            }
            await ProjectService.SaveAuthoredSceneGraphAsync(_project, _pendingScene?.Scene ?? _scene, document, _digest);
            _saving = false; Close(true);
        }
        catch (GraphDiagnosticException error)
        {
            _status.Text = DiagnosticText(error);
            if (error.NodeId is Guid id && _draft.Find(id) is not null)
            { FocusNode(id); }
        }
        catch (Exception error)
        {
            _status.Text = (_pendingScene?.Written == true ? T("GraphSceneWritten") + " " : "") + error.Message;
        }
        finally { _saving = false; IsEnabled = true; }
    }
}

public partial class MainWindow
{
    /// <summary>Capture the edit snapshot without writing it. Save only after the user accepts a valid graph.</summary>
    private GraphEditorWindow.PendingSceneSave? PendingGraphScene(ForgeProjectManifest project,
        ForgeSceneManifest scene, ForgeSceneManifest graphScene)
    {
        if (!HasChanges) return null;
        return new(graphScene, async () =>
        {
            if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene) ||
                graphScene.SourceRevision != _savedSceneRevision)
                throw new InvalidOperationException(EditorLocalization.Get("GraphSaveSceneChanged"));
            if (!await SaveCurrentAsync() || !ReferenceEquals(scene, _currentScene) || !ReferenceEquals(project, _currentProject))
                throw new InvalidOperationException(EditorLocalization.Get("GraphSceneWriteFailed"));
            return graphScene with { SourceRevision = _savedSceneRevision };
        });
    }

    /// <summary>Open the active scene snapshot, including unsaved objects.</summary>
    private async void OnSceneGraphClick(object? sender, Avalonia.Interactivity.RoutedEventArgs args) => await ShowSceneGraphAsync();

    /// <summary>Open a normal graph draft, optionally focusing a diagnosed node only if the inspected source bytes still match.</summary>
    private async Task ShowSceneGraphAsync(Guid? initialNode = null, string? expectedDigest = null, Guid? initialObject = null, Guid? initialParameter = null,
        GraphEditorWindow.ObjectScriptStart initialObjectStart=GraphEditorWindow.ObjectScriptStart.Browse, LogicDebugSnapshot? recordedEvent=null,bool initialBreakableEvent=false,GuidedWorldEditRoute? initialWorldEdit=null)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _dragEntityId.HasValue ||
            _switching || _confirming || _saving) return;
        _confirming = true;
        try
        {
            // The editor's saved revision advances on Ctrl+S; the immutable scene/history record
            // deliberately keeps its original revision. Give the graph its actual acquired saved snapshot.
            var graphScene = scene with { SourceRevision = _savedSceneRevision };
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project, graphScene);
            var source = await ProjectService.ReadSceneGraphSourceAsync(project, graphScene);
            var catalog = await _projectService.LoadSceneCatalogAsync(project, graphScene);
            // Recheck the source after the catalog load so an inspection never opens an older revision.
            if (initialNode.HasValue) source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
            if (!ReferenceEquals(scene, _currentScene) || !ReferenceEquals(project, _currentProject) || graphScene.SourceRevision != _savedSceneRevision) return;
            if (initialNode is Guid node && (source is null || expectedDigest is null || source.Digest != expectedDigest ||
                source.Document.Nodes?.Count(candidate => candidate?.Id == node) != 1))
            { SetStatus(EditorLocalization.Get("InspectGraphSourceChanged")); return; }
            if (initialObject is Guid owner && (_selectedEntityId != owner || _groupSelection.Length > 1 ||
                graphScene.Entities.Count(e => e.Id == owner) != 1)) return;
            if (await GraphEditorWindow.RunSessionAsync(this, project, graphScene, source, catalog, initialNode, initialObject,initialParameter,initialObjectStart,recordedEvent,
                PendingGraphScene(project, scene, graphScene),initialBreakableEvent,initialWorldEdit))
                SetStatus(EditorLocalization.Get("GraphSaved"));
            RefreshOwnedParameters();
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("GraphEditor"), error); }
        finally { _confirming = false; }
    }
}
