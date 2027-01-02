using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>A duplicate caption cannot route an event to the wrong HUD button; creation is one reversible edit.</summary>
    private static void VerifyHudButtonEventTools()
    {
        Guid a=Guid.Parse("00000000-0000-0000-0000-000000000001"),b=Guid.Parse("00000000-0000-0000-0000-000000000002");
        var draft=SceneGraphDraft.Create("HUD events",[],sceneButtons:[a,b]);
        var before=draft.Document;
        if(!draft.CanCreateHudButtonEvent(a)||!draft.CanCreateHudButtonEvent(b)||draft.CanCreateHudButtonEvent(Guid.NewGuid()))
            throw new Exception("HUD button availability differs from saved identities");
        var entry=draft.CreateHudButtonEvent(b,40,400,300);
        var added=draft.Document;
        if(draft.HudButtonEvent(b)!=entry||draft.HudButtonEvent(a)!=null||draft.CanCreateHudButtonEvent(b)||
            added.Nodes.Length!=before.Nodes.Length+2||added.Connections.Length!=before.Connections.Length+1||
            !before.Nodes.All(n=>added.Nodes.Contains(n))||!before.Connections.All(c=>added.Connections.Contains(c)))
            throw new Exception("HUD event creation changed unrelated nodes or targeted wrong button");
        draft.Compile();
        draft.Undo(false);
        if(!ReferenceEquals(draft.Document,before)||draft.CanUndo)throw new Exception("HUD event requires more than one Undo");
        draft.Undo(true);
        if(!ReferenceEquals(draft.Document,added))throw new Exception("HUD event redo changed authored identities");
        foreach(var action in Enum.GetValues<HudButtonAction>().Where(v=>v!=HudButtonAction.Empty))
        {
            var scene=Guid.NewGuid();var element=Guid.NewGuid();
            var recipe=SceneGraphDraft.Create("HUD recipe",[],sceneTargets:[scene],sceneButtons:[a,b],hudElements:[a,b,element]);
            var baseline=recipe.Document;
            Guid? target=action switch
            {
                HudButtonAction.ShowElement or HudButtonAction.HideElement=>element,
                HudButtonAction.EnableButton or HudButtonAction.DisableButton=>a,
                HudButtonAction.ChangeScene=>scene,
                _=>null
            };
            var id=recipe.CreateHudButtonEvent(b,40,400,700,action,target,"Message",350);
            var node=recipe.Document.Nodes.Single(n=>!baseline.Nodes.Contains(n)&&n.Id!=id&&n.NodeTypeId!=GraphNodeTypes.End);
            if(node.NodeTypeId!=SceneGraphDraft.HudButtonActionNode(action)||recipe.HudButtonEvent(a)!=null||
                recipe.Document.Connections.Length!=baseline.Connections.Length+2)
                throw new Exception("HUD ready action did not create an exact ordinary event branch");
            recipe.Compile();recipe.Undo(false);
            if(!ReferenceEquals(recipe.Document,baseline)||recipe.CanUndo)throw new Exception("HUD ready action did not undo atomically");
        }
    }

    /// <summary>Multiple explicit UI targets dispatch in the selected order, with no silent truncation or duplicate nodes.</summary>
    private static void VerifyHudButtonTargetGroups()
    {
        Guid first=Guid.NewGuid(),second=Guid.NewGuid(),button=Guid.NewGuid(),other=Guid.NewGuid();
        var all=Enumerable.Range(0,17).Select(_=>Guid.NewGuid()).ToArray();
        var draft=SceneGraphDraft.Create("HUD groups",[],sceneButtons:[button,other],hudElements:[first,second,button,other,..all]);
        var before=draft.Document;
        if(draft.CanCreateHudButtonEventForTargets(button,HudButtonAction.ShowElement,[],"")||
            draft.CanCreateHudButtonEventForTargets(button,HudButtonAction.ShowElement,[first,first],"")||
            draft.CanCreateHudButtonEventForTargets(button,HudButtonAction.ShowElement,all,"")||
            draft.CanCreateHudButtonEventForTargets(button,HudButtonAction.EnableButton,[first,other],"")||
            !ReferenceEquals(before,draft.Document))
            throw new Exception("HUD target group allowed missing, duplicate, incompatible or excessive targets");
        var entry=draft.CreateHudButtonEventForTargets(button,40,400,1000,HudButtonAction.HideElement,[second,first],"",[350,680]);
        var runtime=draft.Compile().Instantiate();runtime.Start();
        var result=runtime.ClickUi(button,GraphCompiler.MaxNodes);
        if(draft.HudButtonEvent(button)!=entry||draft.Document.Nodes.Length!=before.Nodes.Length+4||
            !result.Commands.Select(c=>c.HudElementId).SequenceEqual(new Guid?[]{second,first})||
            result.Commands.Any(c=>c.Kind!=GraphGameCommandKind.SetHudVisible||c.Visible)||
            runtime.ClickUi(other,GraphCompiler.MaxNodes).Commands.Length!=0)
            throw new Exception("HUD grouped action dispatched wrong target, order or visibility");
        draft.Undo(false);
        if(!ReferenceEquals(draft.Document,before)||draft.CanUndo)throw new Exception("HUD group was not one Undo");
    }

    /// <summary>Actual F5 world starts with authored gates and later accepts ordinary graph changes.</summary>
    private static void VerifyHudInitialWorld(string directory)
    {
        Guid open=Guid.NewGuid(),hidden=Guid.NewGuid(),disabled=Guid.NewGuid(),close=Guid.NewGuid();
        var primary=new HudButton{Id=open,Text="Open",Anchor=HudAnchor.TopLeft,OffsetX=10,OffsetY=10,Width=100,Height=40,FontSize=18,Color="#FFFFFF",Background="#345678"};
        var hud=HudDocument.Empty with {Buttons=[primary,primary with {Id=hidden,Text="Hidden",OffsetY=60,HiddenAtStart=true},
            primary with {Id=disabled,Text="Disabled",OffsetY=110,DisabledAtStart=true},primary with {Id=close,Text="Close",OffsetY=160}]};
        var draft=SceneGraphDraft.Create("Initial HUD",[],sceneButtons:[open,hidden,disabled,close],hudElements:[open,hidden,disabled,close]);
        var entry=draft.CreateHudButtonEvent(open,40,400,900,HudButtonAction.ShowElement,hidden,"",300);
        var branch=draft.Document.Connections.Single(e=>e.FromNodeId==entry).ToNodeId;
        var end=draft.Document.Connections.Single(e=>e.FromNodeId==branch).ToNodeId;
        var enable=draft.AddNode(GraphNodeTypes.SetHudButtonEnabled,600,400);
        draft.SetProperties(enable,"",disabled,0,visible:true);
        draft.Connect(branch,"out",enable);draft.Connect(enable,"out",end);
        draft.CreateHudButtonEvent(hidden,40,700,700,HudButtonAction.ShowElement,hidden,"",350);
        draft.CreateHudButtonEvent(disabled,40,900,400);
        draft.CreateHudButtonEvent(close,40,1100,700,HudButtonAction.HideElement,hidden,"",350);
        using var world=EngineRuntimeService.StartScene(directory,[],null,1,SceneMovementKeys.Default,graph:draft.Compile(),hud:hud);
        world.SetPreviewFocus(true);world.SetPaused(true);
        if(world.IsHudVisible(hidden)||world.IsHudButtonEnabled(disabled)||!world.IsHudVisible(disabled)||
            !world.IsHudButtonEnabled(hidden)||world.QueueHudClick(hidden)||world.QueueHudClick(disabled)||!world.QueueHudClick(open))
            throw new Exception("Initial HUD gates did not match authored state");
        world.Step();
        if(!world.IsHudVisible(hidden)||!world.IsHudButtonEnabled(disabled)||!world.QueueHudClick(hidden)||!world.QueueHudClick(disabled)||
            !hud.Buttons[1].HiddenAtStart||!hud.Buttons[2].DisabledAtStart)
            throw new Exception("Ordinary graph actions failed to open HUD gates without changing authored defaults");
        world.Step();
        if(!world.QueueHudClick(close)||!world.QueueHudClick(hidden))throw new Exception("Visible HUD input was not queued");
        world.Step();
        if(world.IsHudVisible(hidden)||world.QueueHudClick(hidden))throw new Exception("A queued button fired after a preceding event hid it.");

        world.Dispose();
        // Conditional screens use the same presentation gate, even for trusted session writes
        // without graph visibility commands. Their authored and saved values stay untouched.
        var conditioned=HudDocument.Empty with {Buttons=[
            primary with {Screen="Alpha",FocusPolicy=HudFocusPolicy.ModalPanelMember,ShowKey="UI.A",ShowValue=1},
            primary with {Id=hidden,Screen="Beta",FocusPolicy=HudFocusPolicy.ModalPanelMember,ShowKey="UI.B",ShowValue=1},
            primary with {Id=disabled,FocusPolicy=HudFocusPolicy.HideWhileModal},
            primary with {Id=close}]};
        using var focused=EngineRuntimeService.StartScene(directory,[],null,1,SceneMovementKeys.Default,hud:conditioned);
        if(focused.IsHudVisible(open)||focused.IsHudVisible(hidden)||!focused.IsHudVisible(disabled)||!focused.IsHudVisible(close))
            throw new Exception("Conditional modal panels were visible at startup.");
        if(!focused.SessionState.TryWrite("UI.A",1)||!focused.IsHudVisible(open)||focused.IsHudVisible(disabled)||!focused.IsHudVisible(close))
            throw new Exception("Conditional panel did not hide interaction prompt.");
        if(!focused.SessionState.TryWrite("UI.B",1)||!focused.IsHudVisible(hidden)||focused.IsHudVisible(open))
            throw new Exception("New conditional panel did not obtain focus.");
        if(!focused.SessionState.TryWrite("UI.B",0)||!focused.IsHudVisible(open)||focused.IsHudVisible(hidden)||
            focused.SessionState.Read("UI.A")!=1)
            throw new Exception("Closing conditional panel lost previous open state.");
        if(!focused.SessionState.TryWrite("UI.A",0)||!focused.IsHudVisible(disabled)||!focused.IsHudVisible(close))
            throw new Exception("Closing final panel did not restore independent prompts.");
    }

    /// <summary>Real native fixed steps execute a shared-value observation in the scene host and update the HUD.</summary>
    private static void VerifySharedSessionWatchWorld(string directory)
    {
        Guid button=Guid.NewGuid();
        var control=new HudButton{Id=button,Text="Continue",Anchor=HudAnchor.TopLeft,OffsetX=10,OffsetY=10,
            Width=150,Height=40,FontSize=18,Color="#FFFFFF",Background="#345678",HiddenAtStart=true};
        var hud=HudDocument.Empty with {Buttons=[control]};
        var draft=SceneGraphDraft.Create("Shared state reaction",[],sceneButtons:[button],hudElements:[button]);
        var watch=draft.AddNode(GraphNodeTypes.SessionIntChanged,40,400);
        draft.SetProperties(watch,"Space",null,7,sessionOperation:"3");
        var show=draft.AddNode(GraphNodeTypes.SetHudVisible,340,400);
        draft.SetProperties(show,"",button,0,visible:true);
        draft.Connect(watch,"out",show);
        draft.Connect(show,"out",draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id);
        var seed=GraphSessionState.FromValues([new("Space",6)]);
        using var world=EngineRuntimeService.StartScene(directory,[],null,1,SceneMovementKeys.Default,
            graph:draft.Compile(),hud:hud,session:seed);
        world.SetPaused(true);
        var before=world.LogicRevision;
        world.Step();
        if(world.IsHudVisible(button)||world.LogicRevision!=before)
            throw new Exception("Initial shared value unexpectedly fired a native scene event.");
        if(!world.SessionState.TryWrite("Space",7)||world.IsHudVisible(button))
            throw new Exception("Shared-value reaction fired before a fixed step or fixture could not write.");
        world.Step();
        var observed=world.InspectLogic();
        if(!world.IsHudVisible(button)||observed is not {EventType:"GraphSessionIntChanged",Key:"Space"})
            throw new Exception("Actual fixed step did not dispatch the exact shared-key event or HUD action.");
        var after=world.LogicRevision;
        if(!world.SessionState.TryWrite("Space",7))throw new Exception("Unchanged fixture write failed.");
        world.Step();
        if(world.LogicRevision!=after||!world.IsHudVisible(button))
            throw new Exception("Unchanged shared value fired again in the actual game host.");
    }

    /// <summary>Capture actual integer writes/comparisons, verify the bound and read live and retained events through F5 controls.</summary>
    private async Task VerifyGraphNodeValuesAsync(DirectoryInfo root)
    {
        VerifyHudButtonEventTools();
        VerifyHudButtonTargetGroups();
        VerifyObjectEventBranches();
        VerifyRuleProjection();
        VerifyObjectBranchUpdates();
        VerifyTrackedScriptUpdates();
        if(Environment.GetEnvironmentVariable("FORGE_TEST_BACKEND_PROFILE")!="1")
        {
            VerifyInterfaceFunctionRecipes();
            VerifyCharacterFunctionRecipes();
            VerifyCommerceFunctionRecipes();
            VerifyDecisionsFunctionRecipes();
            VerifySpatialFunctionRecipes();
            VerifyTimingFunctionRecipes();
            VerifyNumberFunctionRecipes();
            VerifyBuiltInObjectScriptCatalog();
        }
        await VerifyObjectScriptPackageUiAsync(root);
        await VerifyObjectPairRuleUiAsync(root);
        await VerifyParameterRuleRecipeUiAsync(root);
        await VerifyFocusedGraphNodeValuesAsync(root,includeHud:true);
    }

    /// <summary>Focused F5 value debugger scenario, without unrelated recipe or catalog windows.</summary>
    private async Task VerifyFocusedGraphNodeValuesAsync(DirectoryInfo root,bool includeHud=false)
    {
        var dense = SceneGraphDraft.Create("Bounded node values", []);
        var variable = dense.AddVariable("Accumulated", 0);
        var previous = dense.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var finish = dense.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        for (int i = 0; i < 70; i++)
        {
            var next = dense.AddNode(GraphNodeTypes.AddInt, 200 + i * 10, 300);
            dense.SetProperties(next, "", variable, 1);
            dense.Connect(previous, "out", next); previous = next;
        }
        dense.Connect(previous, "out", finish);
        var compiled = GraphCompiler.Compile(dense.Document);
        var without = compiled.Instantiate(); var with = compiled.Instantiate(); with.CaptureNodeValues = true;
        var baseline = without.Start(); var bounded = with.Start();
        if (baseline.NodeValues.Length != 0 || !baseline.Trace.SequenceEqual(bounded.Trace) ||
            !baseline.Commands.SequenceEqual(bounded.Commands) || without.ReadInt(variable) != 70 || with.ReadInt(variable) != 70 ||
            bounded.NodeValues.Length != GraphInstance.MaxNodeValueTrace || bounded.OmittedNodeValues != 6 ||
            bounded.NodeValues[0].Before != 0 || bounded.NodeValues[63].After != 64 ||
            bounded.NodeValues.Any(v => v.VariableId != variable || v.Operand != 1 || v.After != v.Before + 1))
            throw new Exception("Bounded node value capture changed execution, order or observation identity");

        // A function parameter is not a public graph variable, but its own observed identity must remain exact.
        var functionDraft = SceneGraphDraft.Create("Function node values", []);
        Guid entry = functionDraft.AddFunction("Increment", 40, 450, 900);
        var function = functionDraft.LocalFunctions().Single();
        Guid input = functionDraft.AddFunctionParameter(function.Id, false, "Argument", 0);
        Guid output = functionDraft.AddFunctionParameter(function.Id, true, "Result", 1);
        Guid exit = functionDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.ReturnFunction).Id;
        Guid body = functionDraft.AddNode(GraphNodeTypes.AddInt, 350, 450);
        functionDraft.Connect(entry, "out", body); functionDraft.Connect(body, "out", exit);
        functionDraft.SetProperties(body, "", output, 0, operandVariable: input);
        // Adding an integer node to an empty graph creates a default public counter.
        // It is now unreferenced; remove it so this fixture only contains function parameters.
        functionDraft.RemoveVariable(functionDraft.Document.Variables.Single().Id);
        Guid call = functionDraft.AddNode(GraphNodeTypes.CallFunction, 350, 250);
        functionDraft.Connect(functionDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id, "out", call);
        functionDraft.Connect(call, "out", functionDraft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id);
        functionDraft.SetFunctionCall(call, function.Id,
            new Dictionary<Guid, System.Text.Json.JsonElement> { { input, System.Text.Json.JsonSerializer.SerializeToElement(4) } }, new Dictionary<Guid, Guid>());
        var functionInstance = GraphCompiler.Compile(functionDraft.Document).Instantiate(); functionInstance.CaptureNodeValues = true;
        var functionValue = functionInstance.Start().NodeValues.Single();
        if (functionValue.NodeId != body || functionValue.VariableId != output || functionValue.Subject != "Result" ||
            functionValue.Before != 1 || functionValue.Operand != 4 || functionValue.After != 5 ||
            !functionValue.OperandFromVariable || functionValue.OperandVariableId!=input || functionValue.OperandVariableName!="Argument" ||
            functionValue.EventEntryId!=functionDraft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id ||
            functionValue.EventOwnerId.HasValue || functionInstance.InspectVariables().Length != 0)
            throw new Exception($"Function parameter observation or public variable isolation failed: {functionValue}, expected node {body}, variable {output}, public count {functionInstance.InspectVariables().Length}");

        // The same physical key can invoke two distinct authored owners in one transaction.
        // Zero is a real observed operand, not lack of an observation.
        var ownerA=Guid.NewGuid();var ownerB=Guid.NewGuid();
        var owned=SceneGraphDraft.Create("Owned observations",[],sceneEntities:[ownerA,ownerB]);
        var zero=owned.AddVariable("Zero",0);
        var ownedA=owned.CreateObjectBranch(ownerA,"First",GraphNodeTypes.KeyDown,"K",GraphNodeTypes.SetVisible,0,true,zero,GraphNodeTypes.BranchIntGe,0,null);
        var ownedB=owned.CreateObjectBranch(ownerB,"Second",GraphNodeTypes.KeyDown,"K",GraphNodeTypes.SetVisible,0,true,zero,GraphNodeTypes.BranchIntGe,0,null);
        var ownedInstance=owned.Compile().Instantiate();ownedInstance.CaptureNodeValues=true;ownedInstance.Start();
        var actualOwned=ownedInstance.KeyChanged("K",true,GraphCompiler.MaxNodes).NodeValues;
        if(actualOwned.Length!=2||!actualOwned.Any(v=>v.EventEntryId==ownedA&&v.EventOwnerId==ownerA)||
            !actualOwned.Any(v=>v.EventEntryId==ownedB&&v.EventOwnerId==ownerB)||
            actualOwned.Any(v=>v.Operand!=0||v.Before!=0||v.OperandFromVariable||v.Condition!=true||!v.EventOwnershipKnown))
            throw new Exception("Captured values lost the actual listener owner or confused zero with missing data");

        var project = await _projectService.CreateAsync(root.FullName, "Graph node values");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        if(includeHud)VerifyHudInitialWorld(directory);
        VerifySharedSessionWatchWorld(directory);
        var draft = SceneGraphDraft.Create("F5 values", []);
        var count = draft.AddVariable("Counter", 0);
        var timer = draft.AddNode(GraphNodeTypes.Timer, 0, 250); draft.SetProperties(timer, "", null, 1, repeat: true);
        var add = draft.AddNode(GraphNodeTypes.AddInt, 260, 250); draft.SetProperties(add, "", count, 1);
        var store = draft.AddNode(GraphNodeTypes.StoreSessionInt, 520, 250); draft.SetProperties(store, "Energy", count, 0);
        var test = draft.AddNode(GraphNodeTypes.BranchIntGe, 760, 250); draft.SetProperties(test, "", count, 3);
        var yes = draft.AddNode(GraphNodeTypes.Message, 1020, 200); draft.SetProperties(yes, "yes", null, 0);
        var no = draft.AddNode(GraphNodeTypes.Message, 1020, 500); draft.SetProperties(no, "no", null, 0);
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        draft.Connect(timer, "out", add); draft.Connect(add, "out", store); draft.Connect(store, "out", test);
        draft.Connect(test, "true", yes); draft.Connect(test, "false", no); draft.Connect(yes, "out", end); draft.Connect(no, "out", end);
        var key = draft.AddNode(GraphNodeTypes.KeyDown, 0, 600); draft.SetProperties(key, "A", null, 0); draft.Connect(key, "out", end);
        var graph = await ProjectService.SaveSceneGraphAsync(project, scene, draft.Document, null);
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1, SceneMovementKeys.Default, graph: graph.Compiled);
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(100); world.SetPaused(true);
            world.Step(); preview.Render(world.CaptureSnapshot());
            if (world.InspectLogic()!.NodeValues.Length != 0 || world.LogicNodeValueTraceEnabled)
                throw new Exception("Node values capture enabled by default");
            preview.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() ==
                EditorLocalization.Get("GraphDebugShow")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            T Find<T>(string name) where T : Control => preview.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
            var toggle = Find<CheckBox>("GraphNodeValueRecord"); var history = Find<CheckBox>("GraphHistoryRecord");
            var report = Find<TextBlock>("GraphNodeValueReport"); var picker = Find<ComboBox>("GraphNodeValuePicker");
            var valuesTab = Find<ToggleButton>("GraphDebuggerTabValues");
            var sessionTab = Find<ToggleButton>("GraphDebuggerTabSession");
            var eventsTab = Find<ToggleButton>("GraphDebuggerTabEvents");
            var pointsTab = Find<ToggleButton>("GraphDebuggerTabBreakpoints");
            var exchangeTab = Find<ToggleButton>("GraphDebuggerTabExchange");
            var overviewTab = Find<ToggleButton>("GraphDebuggerTabOverview");
            var scroll = Find<ScrollViewer>("GraphDebuggerScroll");
            void Select(ToggleButton tab) => tab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Select(valuesTab);
            if (valuesTab.IsChecked != true || overviewTab.IsChecked == true || !toggle.IsEffectivelyVisible ||
                !history.IsEffectivelyVisible || Find<TextBlock>("GraphSessionReport").IsEffectivelyVisible ||
                Find<TextBlock>("GraphDebugReport").IsEffectivelyVisible || !Find<TextBlock>("GraphNodeValueHelp").IsEffectivelyVisible ||
                world.LogicNodeValueTraceEnabled)
                throw new Exception("Focused values section did not preserve opt-in and shared event toolbar");
            world.SetPreviewFocus(true);
            if (!world.SetGraphKey("A", true)) throw new Exception("Focus fixture could not hold game input");
            // Use the real focus route; on a host without native focus, raise its same routed event deterministically.
            bool alreadyFocused = toggle.IsFocused; toggle.Focus();
            if (alreadyFocused || !toggle.IsFocused) toggle.RaiseEvent(new FocusChangedEventArgs(InputElement.GotFocusEvent) { NewFocusedElement = toggle });
            if (world.SetGraphKey("A", false)) throw new Exception("Recording checkbox did not clear game input focus");
            world.SetPreviewFocus(true);
            toggle.IsChecked = true; history.IsChecked = true;
            if (world.InspectLogic()!.NodeValues.Length != 0 || !world.LogicNodeValueTraceEnabled || valuesTab.IsChecked != true ||
                Find<TextBlock>("GraphNodeValueHelp").IsEffectivelyVisible)
                throw new Exception("Node values fabricated before recording");
            var latestMode=Find<CheckBox>("GraphNodeValueLatestMode");
            latestMode.IsChecked=true;
            picker.SelectedItem=picker.ItemsSource!.Cast<object>().Single(x=>x.ToString()!.Contains(add.ToString("D")));
            if(world.InspectLatestLogicNodeValues().Length!=0||!(report.Text??"").Contains(EditorLocalization.Get("GraphNodeValueNotObserved")))
                throw new Exception("Unexecuted input appeared as a zero");
            latestMode.IsChecked=false;picker.SelectedIndex=0;
            world.Step(); preview.Render(world.CaptureSnapshot());
            var first = world.InspectLogic()!.NodeValues;
            if (first.Length != 3 || first[0].NodeId != add || first[0].Before != 1 || first[0].After != 2 ||
                first[0].VariableId != count || first[0].Operand != 1 || first[1].NodeId != store || !first[1].IsSession ||
                first[1].Subject != "Energy" || first[1].Before != 1 || first[1].After != 2 || first[2].NodeId != test ||
                first[2].Condition != false || first[2].Operand != 3 || !(report.Text ?? "").Contains("1 → 2") ||
                !(report.Text ?? "").Contains(EditorLocalization.Get("GraphNodeValueFalse")))
                throw new Exception("Actual F5 false branch and integer capture inconsistent");
            picker.SelectedItem = picker.ItemsSource!.Cast<object>().Single(x => x.ToString()!.Contains(add.ToString("D")));
            if (!(report.Text ?? "").Contains("Counter") || (report.Text ?? "").Contains("Energy"))
                throw new Exception("Node UUID filter did not focus value observation");
            world.Step(); preview.Render(world.CaptureSnapshot());
            var live = world.InspectLogic()!.NodeValues;
            if (live[0].Before != 2 || live[0].After != 3 || live[2].Condition != true || first[0].After != 2 ||
                !(report.Text ?? "").Contains("2 → 3")) throw new Exception("Live focused observation or snapshot independence failed");
            var retained = world.InspectLogicHistory();
            if (retained.Length != 2 || retained[0].Revision >= retained[1].Revision ||
                !retained[0].Snapshot.NodeValues.SequenceEqual(first) || !retained[1].Snapshot.NodeValues.SequenceEqual(live))
                throw new Exception("History did not retain the two exact timer observations");
            var historyPicker = Find<ComboBox>("GraphHistoryEvent"); historyPicker.SelectedIndex = 2;
            if (!(report.Text ?? "").Contains("1 → 2") || (report.Text ?? "").Contains("2 → 3"))
                throw new Exception("History showed current rather than captured node values");
            var selectedEvent = historyPicker.SelectedItem;
            var selectedValue = picker.SelectedItem!.ToString();
            Select(sessionTab);
            if (sessionTab.IsChecked != true || !Find<TextBlock>("GraphSessionReport").IsEffectivelyVisible ||
                report.IsEffectivelyVisible || !(Find<TextBlock>("GraphSessionReport").Text ?? "").Contains("Energy = 2") ||
                !historyPicker.IsEffectivelyVisible || !ReferenceEquals(selectedEvent, historyPicker.SelectedItem) &&
                    selectedEvent?.ToString() != historyPicker.SelectedItem?.ToString())
                throw new Exception("Session navigation switched the historical event or exposed other sections");
            Select(eventsTab);
            if (!Find<TextBlock>("GraphDebugReport").IsEffectivelyVisible || report.IsEffectivelyVisible ||
                !(Find<TextBlock>("GraphDebugReport").Text ?? "").Contains("Counter = 2"))
                throw new Exception("Event section did not share the selected history");
            Select(pointsTab);
            if (!Find<TextBlock>("GraphBreakpointStatus").IsEffectivelyVisible || report.IsEffectivelyVisible)
                throw new Exception("Breakpoint controls not reachable independently");
            Select(exchangeTab);
            if (!Find<TextBlock>("GraphCSharpExchangeReport").IsEffectivelyVisible || report.IsEffectivelyVisible)
                throw new Exception("C# exchange controls not reachable independently");
            world.SetPreviewFocus(true);
            // Focused navigation keys must not queue a gameplay key, even if a host restored world focus.
            exchangeTab.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyDownEvent, Key = Key.A });
            exchangeTab.RaiseEvent(new KeyEventArgs { RoutedEvent = KeyUpEvent, Key = Key.A });
            Select(overviewTab);
            if (!report.IsEffectivelyVisible || !Find<TextBlock>("GraphDebugReport").IsEffectivelyVisible)
                throw new Exception("Overview no longer exposes the complete debugger");
            Select(valuesTab);
            if (picker.SelectedItem?.ToString() != selectedValue || !world.LogicHistoryEnabled || !world.LogicNodeValueTraceEnabled ||
                world.InspectLogicHistory().Length != 2 || world.InspectLogic()!.Variables.Single(v => v.Id == count).Value != 3)
                throw new Exception("Switching debugger views changed capture, selected node or world");
            picker.SelectedIndex = 0;
            // Wait for real geometry; the captured value row and fixed history must be visible above the fold.
            bool visible = false;
            for (int attempt = 0; attempt < 100; attempt++)
            {
                await Task.Delay(20);
                if (report.Bounds.Height > 0 && report.TranslatePoint(new Point(0,0), scroll) is Point top &&
                    top.Y >= -1 && scroll.Viewport.Height > top.Y + Math.Min(report.Bounds.Height, 18) &&
                    scroll.Offset.Y < 1 && historyPicker.IsEffectivelyVisible && valuesTab.IsEffectivelyVisible)
                { visible = true; break; }
            }
            if (!visible) throw new Exception($"Visible value report not reachable without scrolling: offset={scroll.Offset}, viewport={scroll.Viewport}, report={report.Bounds}");
            CaptureTestWindow(preview, "graph-node-values-focused");
            toggle.IsChecked = false;
            if (world.InspectLogic()!.NodeValues.Length != 0 || world.InspectLatestLogicNodeValues().Length!=0 || !(report.Text ?? "").Contains("1 → 2"))
                throw new Exception("Disabling capture retained live values or destroyed history");
            historyPicker.SelectedIndex = 0;
            world.Step(); preview.Render(world.CaptureSnapshot());
            if (world.InspectLogic()!.NodeValues.Length != 0 || world.InspectLogic()!.Variables.Single(v => v.Id == count).Value != 4 ||
                world.InspectLogicHistory().Length != 3 || world.InspectLogicHistory().Last().Snapshot.EventType != "GraphTimer")
                throw new Exception("Stopping capture or debugger navigation changed graph execution");
            // Latest mode retains an actual earlier value while a non-numeric event is executed later.
            toggle.IsChecked=true;latestMode.IsChecked=true;
            if(world.InspectLatestLogicNodeValues().Length!=0)throw new Exception("Old observations survived re-enabling capture");
            world.Step();preview.Render(world.CaptureSnapshot());
            var last=world.InspectLatestLogicNodeValues().Single(v=>v.Value.NodeId==add);
            picker.SelectedItem=picker.ItemsSource!.Cast<object>().Single(x=>x.ToString()!.Contains(add.ToString("D")));
            if(last.Value.Operand!=1||last.Value.EventEntryId!=timer||last.Value.EventOwnerId.HasValue||
                !(report.Text??"").Contains(EditorLocalization.Get("GraphNodeValueOwnerScene")))
                throw new Exception("Latest input or scene owner not shown");
            CaptureTestWindow(preview,"graph-node-values-latest");
            // Key A contains no observed integer nodes; it must not discard the timer's actual value.
            world.SetPreviewFocus(true);
            if(!world.SetGraphKey("A",true))throw new Exception("Latest-value fixture could not queue key");
            world.Step();preview.Render(world.CaptureSnapshot());
            if(!world.InspectLatestLogicNodeValues().Any(v=>v.Value.NodeId==add&&v.Value.After>=last.Value.After))
                throw new Exception("Latest value disappeared after unrelated event");
            toggle.IsChecked=false;
            if(world.InspectLatestLogicNodeValues().Length!=0)throw new Exception("Latest cache survived disabling capture");
        }
        finally { preview.Close(); }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != graph.Digest)
            throw new Exception("Node debugger changed graph source");
    }

    /// <summary>Inspect real typed links, dangling targets and exact duplicate-name navigation without changing the source.</summary>
    private async Task VerifyGraphDependenciesAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Graph dependency map");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var a=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Same object"},new ForgeTransform2D(0,0,0,1,1));
        var b=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Same object"},new ForgeTransform2D(100,0,0,1,1));
        var directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        a=ForgeSceneSprite2D.Write(a,PrototypeShapeAsset.Create(directory,PrototypeShape.Circle));
        b=ForgeSceneSprite2D.Write(b,PrototypeShapeAsset.Create(directory,PrototypeShape.Diamond));
        scene=scene with{Entities=[a,b]};await _projectService.SaveSceneAsync(project,scene);
        scene=await _projectService.LoadMainSceneAsync(project);
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:[a.Id,b.Id]);
        var value=draft.AddVariable("Counter",3);
        draft.AddFunction("Independent function",180,1700,2400);
        var function=draft.LocalFunctions().Single();
        var entry=draft.CreateObjectBranch(a.Id,"Cross object event",GraphNodeTypes.KeyDown,"K",GraphNodeTypes.SetVisible,0,true,value,GraphNodeTypes.BranchIntGe,2,function.Id);
        var action=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetVisible);
        draft.SetProperties(action.Id,"",b.Id,0,visible:true);
        var baseline=draft.Document;
        var rows=GraphDependencyIndex.Read(draft,scene);
        var link=rows.Single(r=>r.Node==action.Id&&r.Kind==GraphDependencyIndex.TargetKind.Object2D);
        if(link.Owner!=a.Id||link.Target!=b.Id||link.Root!=entry||link.Status!=GraphDependencyIndex.LinkStatus.Present||
            !rows.Any(r=>r.Kind==GraphDependencyIndex.TargetKind.Variable&&r.Target==value)||
            !rows.Any(r=>r.Kind==GraphDependencyIndex.TargetKind.Function&&r.Target==function.Id)||
            rows.Any(r=>r.Kind==GraphDependencyIndex.TargetKind.Object2D&&r.Target==value))
            throw new Exception("Typed dependency identity, owner or variable/function reference differs.");
        var missing=GraphDependencyIndex.Read(draft,scene with{Entities=[a]});
        var disabled=GraphDependencyIndex.Read(draft,scene with{Entities=[a,b with{Enabled=false}]});
        if(missing.Single(r=>r.Node==action.Id).Status!=GraphDependencyIndex.LinkStatus.Missing||
            disabled.Single(r=>r.Node==action.Id).Status!=GraphDependencyIndex.LinkStatus.Disabled||
            !ReferenceEquals(draft.Document,baseline))throw new Exception("Dependency diagnostics missed missing or disabled object.");
        // A missing direct reference can be repaired even while the source graph is not yet compilable.
        var repairDraft=new SceneGraphDraft(baseline,[],sceneEntities:[a.Id]);
        var oldAction=repairDraft.Find(action.Id)!;
        if(!repairDraft.CanRepairDependencyTarget(oldAction,"entity_id",b.Id,a.Id)||
            repairDraft.CanRepairDependencyTarget(oldAction,"variable_id",b.Id,a.Id)||
            repairDraft.CanRepairDependencyTarget(oldAction,"entity_id",b.Id,Guid.NewGuid()))
            throw new Exception("Dependency repair candidate validation failed.");
        repairDraft.RepairDependencyTarget(oldAction,"entity_id",b.Id,a.Id);
        if(SceneGraphDraft.ReadId(repairDraft.Find(action.Id)!,"entity_id")!=a.Id||
            !ReferenceEquals(repairDraft.Document.Connections,baseline.Connections)||
            !ReferenceEquals(repairDraft.Document.Variables,baseline.Variables)||
            repairDraft.Find(action.Id)!.Properties["visible"].GetBoolean()!=oldAction.Properties["visible"].GetBoolean()||
            repairDraft.CanRepairDependencyTarget(oldAction,"entity_id",b.Id,a.Id))
            throw new Exception("Dependency repair changed other data or accepted a stale source.");
        repairDraft.Compile();
        repairDraft.Undo(false);
        if(!ReferenceEquals(repairDraft.Document,baseline))throw new Exception("Dependency repair was not one Undo.");
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,baseline,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var editor=new GraphEditorWindow(project,scene,source,initialNode:entry);
        var opened=editor.ShowDialog<bool>(this);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window w,string name)where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}throw new Exception(error);}
        try
        {
            var original=editor.ObjectScriptDocumentForSmoke;
            var toggle=Find<ToggleButton>(editor,"GraphRulesToggle");toggle.IsChecked=true;Click(toggle);
            await Until(()=>Find<Button>(editor,"OpenGraphDependencies").IsEffectivelyVisible,"Dependencies button unavailable.");
            var filterOwner=Find<ComboBox>(editor,"GraphRuleOwnerFilter");var rootPicker=Find<ComboBox>(editor,"GraphRuleRoot");
            var ownerContext=Find<TextBlock>(editor,"GraphRuleOwnerContext");var ownerPreview=Find<Image>(editor,"GraphRuleOwnerPreview");
            object Owner(Guid id)=>filterOwner.Items.Cast<object>().Single(o=>o.ToString()!.Contains(id.ToString("D"),StringComparison.Ordinal));
            filterOwner.SelectedItem=Owner(b.Id);
            await Until(()=>rootPicker.Items.Count==0&&ownerContext.Text!.Contains(b.Id.ToString("D"))&&ownerPreview.Source is not null&&ownerPreview.IsEffectivelyVisible,
                "Empty owned-rule scope did not distinguish duplicate names or preview the object.");
            var emptyOwnerImage=ownerPreview.Source;
            Click(Find<Button>(editor,"OpenRuleObjectScripts"));
            await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow"),"Object scripts shortcut unavailable.");
            var objectScripts=editor.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow");
            await Until(()=>Find<ListBox>(objectScripts,"ObjectScriptsObjects").SelectedItem?.ToString()?.Contains(b.Id.ToString("N")[..8],StringComparison.Ordinal)==true,
                "Empty owner scope did not open the exact selected object.");
            objectScripts.Close();await Until(()=>!objectScripts.IsVisible,"Object scripts shortcut did not close.");
            // Both direct catalogues use the exact object even when it has no authored events.
            var readyRules=Find<Button>(editor,"OpenRuleRecipes");var readyMechanics=Find<Button>(editor,"OpenRuleMechanics");
            await Until(()=>readyRules.IsEnabled&&readyMechanics.IsEnabled,"Compatible template shortcuts unavailable for empty owner.");
            async Task CheckCatalogue(Button button,string name)
            {
                Click(button);
                await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow"),"Direct catalogue owner form unavailable.");
                var form=editor.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow");
                await Until(()=>form.OwnedWindows.Any(w=>w.IsVisible&&w.Name==name),"Direct catalogue did not open.");
                if(Find<ListBox>(form,"ObjectScriptsObjects").SelectedItem?.ToString()?.Contains(b.Id.ToString("N")[..8],StringComparison.Ordinal)!=true)
                    throw new Exception("Direct catalogue selected the wrong same-name object.");
                var catalogue=form.OwnedWindows.Single(w=>w.IsVisible&&w.Name==name);
                catalogue.Close();await Until(()=>!catalogue.IsVisible,"Catalogue cancellation failed.");
                form.Close();await Until(()=>!form.IsVisible,"Catalogue owner form did not close.");
                if(!ReferenceEquals(original,editor.ObjectScriptDocumentForSmoke))throw new Exception("Catalogue navigation changed the graph.");
            }
            await CheckCatalogue(readyRules,"RuleRecipesWindow");
            await CheckCatalogue(readyMechanics,"MechanicRecipesWindow");
            filterOwner.SelectedItem=Owner(a.Id);
            await Until(()=>rootPicker.Items.Count==1&&rootPicker.SelectedItem?.ToString()?.Contains(entry.ToString("N")[..8],StringComparison.Ordinal)==true&&
                ownerContext.Text!.Contains(a.Id.ToString("D"))&&ownerPreview.Source is not null&&!ReferenceEquals(ownerPreview.Source,emptyOwnerImage),
                "Exact owner filter did not reveal its one authored event and preview.");
            filterOwner.SelectedIndex=1;
            await Until(()=>rootPicker.Items.Count>=2&&!ownerPreview.IsVisible&&ownerPreview.Source is null&&!rootPicker.Items.Cast<object>().Any(o=>o.ToString()!.Contains(entry.ToString("N")[..8],StringComparison.Ordinal)),
                "Unowned scope included an object-owned rule.");
            if(readyRules.IsEnabled||readyMechanics.IsEnabled)throw new Exception("Shared rule context offered an arbitrary object's catalogue.");
            filterOwner.SelectedIndex=0;
            await Until(()=>rootPicker.Items.Cast<object>().Any(o=>o.ToString()!.Contains(entry.ToString("N")[..8],StringComparison.Ordinal)),"All-owner scope did not restore event.");
            if(!ReferenceEquals(original,editor.ObjectScriptDocumentForSmoke))throw new Exception("Owner scope changed graph.");
            Click(Find<Button>(editor,"OpenGraphDependencies"));
            await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="GraphDependenciesWindow"),"Dependency map unavailable.");
            var dialog=editor.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GraphDependenciesWindow");
            var list=Find<ListBox>(dialog,"GraphDependencyRows");var cross=Find<CheckBox>(dialog,"GraphDependencyCross");
            var search=Find<TextBox>(dialog,"GraphDependencySearch");var warnings=Find<CheckBox>(dialog,"GraphDependencyWarnings");
            var fromBox=Find<ComboBox>(dialog,"GraphDependencyFrom");
            var toBox=Find<ComboBox>(dialog,"GraphDependencyTo");
            fromBox.SelectedItem=fromBox.Items.OfType<string>().Single(x=>x.EndsWith("["+a.Id.ToString("N")[..8]+"]"));
            toBox.SelectedItem=toBox.Items.OfType<string>().Single(x=>x.EndsWith("["+b.Id.ToString("N")[..8]+"]"));
            await Until(()=>list.Items.Count==1,"Forward dependency missing");
            var reverse=Find<Button>(dialog,"GraphDependencyReverse");
            Click(reverse);
            await Until(()=>list.Items.Count==0,"Reverse dependency was invented");
            Click(reverse);
            await Until(()=>list.Items.Count==1,"Route reversal lost target");
            fromBox.SelectedIndex=toBox.SelectedIndex=0;
            cross.IsChecked=true;search.Text=b.Id.ToString();
            await Until(()=>list.Items.Count==1&&Find<Button>(dialog,"GraphDependencyOpen").IsEnabled,"Cross-object exact UUID search failed.");
            warnings.IsChecked=true;
            await Until(()=>list.Items.Count==0&&!Find<Button>(dialog,"GraphDependencyOpen").IsEnabled,"Warning-only filter did not exclude valid dependency.");
            warnings.IsChecked=false;
            await Until(()=>list.Items.Count==1&&Find<Button>(dialog,"GraphDependencyOpen").IsEnabled,"Dependency filter reset failed.");
            Click(Find<Button>(dialog,"GraphDependencyOpen"));
            await Until(()=>!dialog.IsVisible&&editor.StructureSelectedNodeForSmoke==action.Id,"Dependency map selected wrong node.");
            if(!ReferenceEquals(original,editor.ObjectScriptDocumentForSmoke))throw new Exception("Dependency navigation changed graph.");
        }
        finally{editor.Close();await opened;}
        var disabledEditor=new GraphEditorWindow(project,scene with{Entities=[a,b with{Enabled=false}]},source,initialNode:entry);
        var disabledOpened=disabledEditor.ShowDialog<bool>(this);
        try
        {
            var beforeRepair=disabledEditor.ObjectScriptDocumentForSmoke;
            var toggle=Find<ToggleButton>(disabledEditor,"GraphRulesToggle");toggle.IsChecked=true;Click(toggle);
            await Until(()=>Find<Button>(disabledEditor,"OpenGraphDependencies").IsEffectivelyVisible,"Repair map button unavailable.");
            Click(Find<Button>(disabledEditor,"OpenGraphDependencies"));
            await Until(()=>disabledEditor.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="GraphDependenciesWindow"),"Repair map missing.");
            var dialog=disabledEditor.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GraphDependenciesWindow");
            Find<CheckBox>(dialog,"GraphDependencyWarnings").IsChecked=true;
            Find<TextBox>(dialog,"GraphDependencySearch").Text=b.Id.ToString("D");
            await Until(()=>dialog.GetVisualDescendants().OfType<ListBox>().Any(list=>list.Name=="GraphDependencyRepairTargets"&&list.Items.Count==1),
                "Disabled reference did not offer just the active compatible target.");
            var targets=Find<ListBox>(dialog,"GraphDependencyRepairTargets");var repair=Find<Button>(dialog,"GraphDependencyRepair");
            if(repair.IsEnabled||!ReferenceEquals(beforeRepair,disabledEditor.ObjectScriptDocumentForSmoke))
                throw new Exception("Repair selected a replacement without explicit consent.");
            targets.SelectedItem=targets.Items.Cast<object>().Single(item=>item.ToString()!.Contains(a.Id.ToString("D"),StringComparison.Ordinal));
            await Until(()=>repair.IsEnabled,"Compatible exact repair unavailable.");
            Click(repair);
            await Until(()=>!dialog.IsVisible&&!ReferenceEquals(beforeRepair,disabledEditor.ObjectScriptDocumentForSmoke),"Repair did not update draft.");
            if(SceneGraphDraft.ReadId(disabledEditor.ObjectScriptDocumentForSmoke.Nodes.Single(n=>n.Id==action.Id),"entity_id")!=a.Id)
                throw new Exception("Repair selected wrong duplicate-name target.");
            Click(disabledEditor.GetVisualDescendants().OfType<Button>().Single(btn=>Equals(btn.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(beforeRepair,disabledEditor.ObjectScriptDocumentForSmoke),"Repair did not undo in one step.");
        }
        finally{disabledEditor.Close();await disabledOpened;}
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=asset.Digest)
            throw new Exception("Dependency map changed saved graph.");
    }

    /// <summary>Use the actual structural sidebar; searching/selecting declarations must never edit the graph.</summary>
    private async Task VerifyGraphStructureNavigatorAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Graph structure UI");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var a=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Same object"},new ForgeTransform2D(0,0,0,1,1));
        var b=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Same object"},new ForgeTransform2D(100,0,0,1,1));
        scene=scene with{Entities=[a,b]};await _projectService.SaveSceneAsync(project,scene);
        scene=await _projectService.LoadMainSceneAsync(project);
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:[a.Id,b.Id]);
        var value=draft.AddVariable("Counter",3);
        var first=draft.CreateObjectBranch(a.Id,"First event",GraphNodeTypes.KeyDown,"K",GraphNodeTypes.SetVisible,0,false,value,GraphNodeTypes.BranchIntGe,2,null);
        var second=draft.CreateObjectBranch(b.Id,"Second event",GraphNodeTypes.KeyDown,"J",GraphNodeTypes.SetVisible,0,true,null,"",0,null);
        var functionEntry=draft.AddFunction("Independent function",180,1700,2400);
        var functionId=draft.LocalFunctions().Single().Id;
        var sourceAsset=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var editor=new GraphEditorWindow(project,scene,source,initialNode:first);
        var opened=editor.ShowDialog<bool>(this);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        T Find<T>(string name) where T:Control=>editor.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}throw new Exception(error);}
        try
        {
            await Task.Delay(120);
            var baseline=editor.ObjectScriptDocumentForSmoke;
            // Exercise the same frozen-event controls as F5, including a repeated visit.
            var startNode=baseline.Nodes.Single(node=>node.Id==first);
            var tracedCondition=baseline.Nodes.Single(node=>node.NodeTypeId==GraphNodeTypes.BranchIntGe);
            var recorded=new LogicDebugSnapshot("GraphHistoryLive",null,
                [new(first,startNode.NodeTypeId),new(tracedCondition.Id,tracedCondition.NodeTypeId),new(first,startNode.NodeTypeId)],
                [],null,null) { NodeValues=[new(2,tracedCondition.Id,null,"Count",false,4,3,4,true)] };
            editor.AttachRecordedEvent(recorded,first);
            Click(Find<Button>("StudioEventNext"));
            await Until(()=>editor.StructureSelectedNodeForSmoke==tracedCondition.Id &&
                editor.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.Name=="StudioRecordedValue" &&
                    label.Text?.Contains("4 → 4")==true),"Recorded condition was not shown");
            Click(Find<Button>("StudioEventNext"));
            if(Find<Button>("StudioEventNext").IsEnabled || editor.StructureSelectedNodeForSmoke!=first)
                throw new Exception("Repeated occurrence lost its order");
            Click(Find<Button>("StudioEventPrevious"));
            Click(Find<Button>("StudioEventPrevious"));
            Click(Find<Button>("StudioEventClose"));
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke) || Find<Grid>("StudioEventBar").IsVisible)
                throw new Exception("Event inspection mutated the draft or failed to close");
            // The alternate workspace must navigate the exact same draft, not create a second graph.
            var savedLook=new GraphWorkspacePreferences.NodeAppearance(340,210,"rounded");
            var prefs=new GraphWorkspacePreferences();
            prefs.NodeOverrides[first]=savedLook;
            prefs.NodeStyles[GraphNodeTypes.KeyDown]=savedLook;
            var revised=prefs.WithPalette(false,true,true,[],[],new());
            if(revised.NodeOverrides[first]!=savedLook||revised.NodeStyles[GraphNodeTypes.KeyDown]!=savedLook||
                revised.ShowPaletteBar||!revised.ShowCreationBar||!revised.ShowCanvasBar||!prefs.ShowPaletteBar)
                throw new Exception("Palette settings lost the node appearance or mutated defaults");
            foreach(var pair in new[]{("StudioPaletteToggle","StudioPaletteBar"),("StudioCreationToggle","StudioCreationBar"),("GraphMoreToolsToggle","StudioCanvasBar")})
            {
                var toggle=Find<ToggleButton>(pair.Item1);
                var group=Find<Control>(pair.Item2);
                bool original=group.IsVisible;
                toggle.IsChecked=!original;
                if(group.IsVisible==original)throw new Exception("Studio panel did not toggle");
                toggle.IsChecked=original;
                if(group.IsVisible!=original||!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))
                    throw new Exception("Studio panel toggle changed the graph");
            }
            // The direction marker must follow both reversed and vertical paths, and disappear on short links.
            var directionWire=new GraphWire(Avalonia.Media.Brushes.Salmon);
            directionWire.Update(new(180,100),new(60,100),new(-1,0),new(1,0),new(300,300),false);
            if(directionWire.Arrow is not {} reverseArrow||reverseArrow.Tip.X>=reverseArrow.Left.X)
                throw new Exception("Reversed wire points forward");
            directionWire.Update(new(90,30),new(90,220),new(0,1),new(0,-1),new(300,300),true);
            if(directionWire.Arrow is not {} downArrow||downArrow.Tip.Y<=downArrow.Left.Y)
                throw new Exception("Vertical wire direction missing");
            directionWire.Update(new(90,30),new(95,30),new(1,0),new(-1,0),new(300,300),true);
            if(directionWire.Arrow!=null)throw new Exception("Short wire kept stale direction");
            var graphMode=Find<ToggleButton>("GraphStudioGraphToggle");
            var rules=Find<ToggleButton>("GraphRulesToggle");
            var graphScroll=Find<ScrollViewer>("GraphCanvasScroll");
            var divider=Find<GridSplitter>("GraphStudioInspectorDivider");
            if(graphMode.IsChecked!=true||rules.IsChecked==true||!graphScroll.IsEffectivelyVisible||
                !divider.IsEffectivelyVisible||!graphMode.IsEffectivelyVisible||!rules.IsEffectivelyVisible)
                throw new Exception("Studio view selector or resizable inspector is missing.");
            rules.IsChecked=true;Click(rules);
            await Until(()=>{editor.UpdateLayout();return editor.GetVisualDescendants().OfType<ListBox>()
                .Any(c=>c.Name=="GraphRuleRows"&&c.IsEffectivelyVisible&&c.Items.Count==5);},"Rule workspace did not show the selected event.");
            var ruleRows=Find<ListBox>("GraphRuleRows");
            if(graphMode.IsChecked==true||rules.IsChecked!=true||graphScroll.IsEffectivelyVisible||
                ruleRows.Items.OfType<ListBoxItem>().Any(item=>item.Tag is GraphRuleProjection.Step&&item.Content is not Border))
                throw new Exception("Studio rule cards or shared view state are incorrect.");
            Click(graphMode);
            await Until(()=>graphScroll.IsEffectivelyVisible&&graphMode.IsChecked==true&&rules.IsChecked!=true,
                "Graph mode failed to return from rules.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))
                throw new Exception("Switching Studio views changed the draft.");
            rules.IsChecked=true;Click(rules);
            await Until(()=>ruleRows.IsEffectivelyVisible&&ruleRows.Items.Count==5,"Rules did not restore the event.");
            var ruleFilter=Find<TextBox>("GraphRuleFilter");
            var condition=baseline.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchIntGe);
            var stepScope=Find<ComboBox>("StudioStepFilter");
            stepScope.SelectedIndex=2;
            await Until(()=>ruleRows.Items.Count==1 && ruleRows.Items[0] is ListBoxItem { Tag:GraphRuleProjection.Step step } && step.Node==condition.Id,
                "Condition filter lost the original node");
            ruleFilter.Text=Guid.NewGuid().ToString();
            await Until(()=>ruleRows.Items[0] is ListBoxItem {IsEnabled:false},"Step filter ignored search");
            Click(Find<Button>("StudioResetSteps"));
            await Until(()=>ruleRows.Items.Count==5 && stepScope.SelectedIndex==0 && string.IsNullOrEmpty(ruleFilter.Text),
                "Reset did not restore the full rule");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Step filters mutated the draft");
            async Task NavigateRule(Guid targetNode)
            {
                Click(Find<Button>("OpenRuleLookup"));
                await Until(()=>editor.OwnedWindows.Any(w=>w.Name=="RuleLookup"&&w.IsVisible),"Missing rule lookup");
                var lookupWindow=editor.OwnedWindows.Single(w=>w.Name=="RuleLookup"&&w.IsVisible);
                var input=lookupWindow.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="RuleLookupText");
                var choices=lookupWindow.GetVisualDescendants().OfType<ListBox>().Single(t=>t.Name=="RuleLookupResults");
                input.Text=targetNode.ToString();
                await Until(()=>choices.ItemCount==1 && choices.SelectedIndex==0,"Exact rule lookup failed");
                var usage=lookupWindow.GetVisualDescendants().OfType<ComboBox>().Single(box=>box.Name=="RuleLookupLink");
                usage.SelectedItem=usage.Items.OfType<string>().Single(label=>label.Contains("Counter"));
                await Until(()=>choices.ItemCount==(targetNode==second?0:1),"Variable usage filter mismatch");
                input.Text="";
                usage.SelectedItem=usage.Items.OfType<string>().Single(label=>label.Contains("Independent function"));
                await Until(()=>choices.ItemCount==1,"Function filter must isolate its definition");
                usage.SelectedIndex=0;
                input.Text=targetNode.ToString();
                await Until(()=>choices.ItemCount==1 && choices.SelectedIndex==0,"Reset link filter failed");
                var objectScope=lookupWindow.GetVisualDescendants().OfType<ComboBox>().Single(box=>box.Name=="RuleLookupObject");
                var otherId=targetNode==second?a.Id:b.Id;
                objectScope.SelectedItem=objectScope.Items.OfType<string>().Single(label=>label.EndsWith("["+otherId.ToString("N")[..8]+"]"));
                await Until(()=>choices.ItemCount==0,"Lookup ignored object identity");
                objectScope.SelectedIndex=0;
                await Until(()=>choices.ItemCount==1,"Object filter did not reset");
                var localScope=lookupWindow.GetVisualDescendants().OfType<CheckBox>().Single(b=>b.Name=="RuleLookupLocal");
                localScope.IsChecked=true;
                await Until(()=>choices.ItemCount==0 && choices.SelectedIndex==-1,"Current rule leaked a different event");
                localScope.IsChecked=false;
                await Until(()=>choices.ItemCount==1 && choices.SelectedIndex==0,"Clearing scope lost the match");
                Click(lookupWindow.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="OpenFoundRule"));
                await Until(()=>editor.StructureSelectedNodeForSmoke==targetNode,"Lookup did not navigate");
                if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Lookup mutated the graph");
            }
            await NavigateRule(second);
            await NavigateRule(condition.Id);
            ruleFilter.Text=condition.Id.ToString("D");
            await Until(()=>ruleRows.Items.Count==1 && ruleRows.Items[0] is ListBoxItem {Tag:GraphRuleProjection.Step},"Rule search did not find exact condition.");
            var nextRule=Find<Button>("NextRuleMatch");
            var previousRule=Find<Button>("PreviousRuleMatch");
            var matchPosition=Find<TextBlock>("RuleMatchPosition");
            Click(nextRule);
            await Until(()=>matchPosition.Text=="1 / 1","Single rule navigation failed");
            ruleFilter.Text=Guid.NewGuid().ToString();
            await Until(()=>!nextRule.IsEnabled&&!previousRule.IsEnabled&&matchPosition.Text=="0 / 0",
                "Empty search enabled rule navigation");
            ruleFilter.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent, Key=Key.Escape });
            await Until(()=>ruleRows.Items.Count==5&&ruleRows.SelectedIndex>=0,"Escape did not restore the selection");
            int originalIndex=ruleRows.SelectedIndex;
            Click(previousRule);
            await Until(()=>ruleRows.SelectedIndex==(originalIndex+4)%5,"Previous rule mismatch");
            Click(nextRule);
            await Until(()=>editor.StructureSelectedNodeForSmoke==condition.Id,"Rule selection did not reach shared inspector.");
            ruleFilter.Text="";
            await Until(()=>ruleRows.Items.Count==5,"Rule search clear failed.");
            // The same palette is locked to the exact false output, including insertion before its existing End.
            ruleRows.SelectedItem=ruleRows.Items.OfType<ListBoxItem>().Single(r=>r.Tag is GraphRuleProjection.Step step&&step.Node==condition.Id);
            await Until(()=>editor.GetVisualDescendants().OfType<Button>().Any(b=>b.Name=="GraphRuleInsertFalse"&&b.IsEffectivelyVisible),"Rule branch insertion unavailable.");
            Click(Find<Button>("GraphRuleInsertFalse"));
            Window? palette=null;
            await Until(()=>{palette=editor.OwnedWindows.SingleOrDefault(w=>w.Name=="GraphQuickAddWindow");return palette is not null;},"Rule palette did not open.");
            T P<T>(string name) where T:Control=>palette!.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            await Until(()=>palette!.GetVisualDescendants().OfType<CheckBox>().Any(c=>c.Name=="GraphQuickAddConnect"),"Rule palette layout missing.");
            var connect=P<CheckBox>("GraphQuickAddConnect");
            if(connect.IsEnabled||connect.IsChecked!=true)throw new Exception("Rule palette allowed detached insertion.");
            // The description is searchable in ordinary language even if the exact technical type is unknown.
            if(SceneGraphDraft.Types.Any(t=>GraphNodePurposeCatalog.Key(t)=="GraphPurposeUnknown"||
                string.IsNullOrWhiteSpace(GraphNodePurposeCatalog.Describe(t))||GraphNodePurposeCatalog.Describe(t)==GraphNodePurposeCatalog.Key(t)))
                throw new Exception("A supported graph node has no localized purpose.");
            P<TextBox>("GraphQuickAddSearch").Text=GraphNodePurposeCatalog.Describe(GraphNodeTypes.Message);
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==1&&
                P<TextBlock>("GraphQuickAddDetails").Text?.Contains(GraphNodePurposeCatalog.Describe(GraphNodeTypes.Message))==true&&
                P<TextBlock>("GraphQuickAddDetails").Text?.Contains(EditorLocalization.Get("GraphPassportOutput"))==true,
                "Plain-language node search or exact flow preview unavailable.");
            var oldResults=P<ListBox>("GraphQuickAddResults").ItemsSource;
            P<TextBox>("GraphQuickAddSearch").Text=GraphNodeTypes.Message;
            await Until(()=>!ReferenceEquals(oldResults,P<ListBox>("GraphQuickAddResults").ItemsSource)&&
                P<ListBox>("GraphQuickAddResults").Items.Count is >0 and <=3&&P<Button>("GraphQuickAddConfirm").IsEnabled,"Rule action search unavailable.");
            // Select exact Message (not MessageInt or ClearMessage) by the catalogue's detail/type.
            var results=P<ListBox>("GraphQuickAddResults");
            foreach(var item in results.Items){results.SelectedItem=item;if(P<TextBlock>("GraphQuickAddDetails").Text?.EndsWith(" · "+GraphNodeTypes.Message,StringComparison.Ordinal)==true)break;}
            if(P<TextBlock>("GraphQuickAddDetails").Text?.EndsWith(" · "+GraphNodeTypes.Message,StringComparison.Ordinal)!=true)throw new Exception("Exact rule action unavailable.");
            Click(P<Button>("GraphQuickAddConfirm"));
            await Until(()=>editor.ObjectScriptDocumentForSmoke.Nodes.Length==baseline.Nodes.Length+1,"Rule action was not inserted.");
            var inserted=editor.ObjectScriptDocumentForSmoke.Nodes.Single(n=>!baseline.Nodes.Any(b=>b.Id==n.Id));
            var oldFalse=baseline.Connections.Single(e=>e.FromNodeId==condition.Id&&e.FromPortId=="false");
            var edited=editor.ObjectScriptDocumentForSmoke;
            if(!edited.Connections.Any(e=>e.Id==oldFalse.Id&&e.ToNodeId==inserted.Id)||
                !edited.Connections.Any(e=>e.FromNodeId==inserted.Id&&e.ToNodeId==oldFalse.ToNodeId)||
                !baseline.Connections.Where(e=>e.Id!=oldFalse.Id).All(e=>edited.Connections.Contains(e)))
                throw new Exception("Rule insertion changed another route.");
            await Until(()=>editor.StructureSelectedNodeForSmoke==inserted.Id&&editor.GetVisualDescendants().OfType<Button>().Any(b=>b.Name=="GraphRuleRemove"&&b.IsEffectivelyVisible),"Inserted step not selected or removable.");
            Click(Find<Button>("GraphRuleRemove"));
            await Until(()=>editor.ObjectScriptDocumentForSmoke.Nodes.Length==baseline.Nodes.Length,"Rule removal did not bypass the node.");
            if(!editor.ObjectScriptDocumentForSmoke.Connections.SequenceEqual(baseline.Connections))throw new Exception("Rule removal changed original links.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            if(!ReferenceEquals(edited,editor.ObjectScriptDocumentForSmoke))throw new Exception("Rule removal was not one undo.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ruleRows.Items.Count==5,"Rule insertion undo did not restore projection.");
            // Ready function from the same exact rule output, with variable input and new result binding.
            ruleRows.SelectedItem=ruleRows.Items.OfType<ListBoxItem>().Single(r=>r.Tag is GraphRuleProjection.Step step&&step.Node==condition.Id);
            await Until(()=>editor.GetVisualDescendants().OfType<Button>().Any(b=>b.Name=="GraphRuleInsertFalse"&&b.IsEffectivelyVisible),"Ready-function insertion unavailable.");
            Click(Find<Button>("GraphRuleInsertFalse"));
            await Until(()=>{palette=editor.OwnedWindows.SingleOrDefault(w=>w.Name=="GraphQuickAddWindow"&&w.IsVisible);return palette is not null;},"Ready palette did not open.");
            var category=P<ComboBox>("GraphQuickAddCategory");
            category.SelectedIndex=category.Items.Count-1;
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphRecipeSpend");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==1&&P<Button>("GraphQuickAddConfirm").IsEnabled,"Ready spend function missing.");
            Click(P<Button>("GraphQuickAddConfirm"));
            Window? settings=null;
            await Until(()=>{settings=editor.OwnedWindows.SingleOrDefault(w=>w.Name=="GraphReadyFunctionWindow"&&w.IsVisible);return settings is not null;},"Ready function settings missing.");
            T R<T>(string name) where T:Control=>settings!.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Ready function preview mutated draft.");
            R<ComboBox>("GraphReadyInputMode0").SelectedIndex=1;
            R<TextBox>("GraphReadyInputValue1").Text="bad";
            await Until(()=>!R<Button>("GraphReadyApply").IsEnabled,"Invalid ready literal enabled insertion.");
            R<TextBox>("GraphReadyInputValue1").Text="2";
            R<ComboBox>("GraphReadyOutputMode0").SelectedIndex=2;
            R<ComboBox>("GraphReadyOutputMode1").SelectedIndex=1;
            R<TextBox>("GraphReadyOutputName1").Text="Paid flag";
            await Until(()=>R<Button>("GraphReadyApply").IsEnabled,"Valid ready bindings unavailable.");
            Click(R<Button>("GraphReadyApply"));
            await Until(()=>editor.ObjectScriptDocumentForSmoke.Functions.Length==baseline.Functions.Length+1,"Ready function not imported.");
            var readyGraph=editor.ObjectScriptDocumentForSmoke;
            var readyDefinition=new SceneGraphDraft(readyGraph,[]).LocalFunctions().Single(f=>f.Name==EditorLocalization.Get("GraphRecipeSpend"));
            var readyCall=readyGraph.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(n,"function_id")==readyDefinition.Id);
            var outputVariable=readyGraph.Variables.Single(v=>v.Name=="Paid flag");
            if(!readyGraph.Connections.Any(e=>e.Id==oldFalse.Id&&e.ToNodeId==readyCall.Id)||!readyGraph.Connections.Any(e=>e.FromNodeId==readyCall.Id&&e.ToNodeId==oldFalse.ToNodeId)||
                !baseline.Connections.Where(e=>e.Id!=oldFalse.Id).All(e=>readyGraph.Connections.Contains(e))||
                !SceneGraphDraft.ReadCallBinding(readyCall,"inputs",readyDefinition.Inputs[0].Id).TryGetGuid(out var inputId)||inputId!=value||
                SceneGraphDraft.ReadCallBinding(readyCall,"inputs",readyDefinition.Inputs[1].Id).GetInt32()!=2||
                SceneGraphDraft.ReadCallBinding(readyCall,"outputs",readyDefinition.Outputs[0].Id).GetGuid()!=value||
                SceneGraphDraft.ReadCallBinding(readyCall,"outputs",readyDefinition.Outputs[1].Id).GetGuid()!=outputVariable.Id)
                throw new Exception("Ready rule insert lost exact route or bindings.");
            // Reuse the imported definition with different bindings. Cancel first, then confirm one call.
            ruleRows.SelectedItem=ruleRows.Items.OfType<ListBoxItem>().Single(r=>r.Tag is GraphRuleProjection.Step step&&step.Node==condition.Id);
            async Task OpenExisting()
            {
                Click(Find<Button>("GraphRuleInsertFalse"));
                await Until(()=>{palette=editor.OwnedWindows.SingleOrDefault(w=>w.Name=="GraphQuickAddWindow"&&w.IsVisible);return palette is not null;},"Existing function palette missing.");
                string named=EditorLocalization.Format("GraphNamedCall",readyDefinition.Name);
                P<TextBox>("GraphQuickAddSearch").Text=named;
                await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Cast<object>().Any(row=>row.ToString()!.Contains(named,StringComparison.Ordinal)),"Existing named function missing.");
                P<ListBox>("GraphQuickAddResults").SelectedItem=P<ListBox>("GraphQuickAddResults").Items.Cast<object>().Single(row=>row.ToString()!.Contains(named,StringComparison.Ordinal));
                await Until(()=>P<Button>("GraphQuickAddConfirm").IsEnabled&&Equals(P<Button>("GraphQuickAddConfirm").Content,EditorLocalization.Get("GraphReadyConfigure")),"Existing function confirmation unavailable.");
                Click(P<Button>("GraphQuickAddConfirm"));
                try { await Until(()=>{settings=editor.OwnedWindows.SingleOrDefault(w=>w.Name=="GraphReadyFunctionWindow"&&w.IsVisible);return settings is not null;},"Existing function settings missing."); }
                catch(Exception error){throw new Exception(error.Message+" / "+string.Join(" | ",editor.GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text).Where(t=>!string.IsNullOrEmpty(t)).TakeLast(12))+" / palette visible="+palette!.IsVisible,error);}
            }
            await OpenExisting();
            Click(R<Button>("GraphReadyCancel"));
            await Until(()=>!settings!.IsVisible,"Existing function cancel did not close settings.");
            if(!ReferenceEquals(readyGraph,editor.ObjectScriptDocumentForSmoke))throw new Exception("Existing function cancel changed draft.");
            await Task.Delay(50);
            await OpenExisting();
            R<ComboBox>("GraphReadyInputMode0").SelectedIndex=1;
            R<TextBox>("GraphReadyInputValue1").Text="3";
            R<ComboBox>("GraphReadyOutputMode0").SelectedIndex=2;
            await Until(()=>R<Button>("GraphReadyApply").IsEnabled,"Existing function bindings unavailable.");
            Click(R<Button>("GraphReadyApply"));
            await Until(()=>editor.ObjectScriptDocumentForSmoke.Nodes.Length==readyGraph.Nodes.Length+1,"Existing function not called.");
            var reused=editor.ObjectScriptDocumentForSmoke;
            var secondCall=reused.Nodes.Single(n=>!readyGraph.Nodes.Any(old=>old.Id==n.Id));
            if(!reused.Functions.SequenceEqual(readyGraph.Functions)||SceneGraphDraft.ReadId(secondCall,"function_id")!=readyDefinition.Id||
                SceneGraphDraft.ReadCallBinding(secondCall,"inputs",readyDefinition.Inputs[1].Id).GetInt32()!=3||
                !reused.Connections.Any(e=>e.Id==oldFalse.Id&&e.ToNodeId==secondCall.Id)||
                !reused.Connections.Any(e=>e.FromNodeId==secondCall.Id&&e.ToNodeId==readyCall.Id))
                throw new Exception("Existing function duplicated or lost exact route.");
            // Edit the exact newly inserted call without creating another function or changing the route.
            ruleRows.SelectedItem=ruleRows.Items.OfType<ListBoxItem>().Single(r=>r.Tag is GraphRuleProjection.Step step&&step.Node==secondCall.Id);
            async Task OpenCallSettings()
            {
                await Until(()=>editor.GetVisualDescendants().OfType<Button>().Any(b=>b.Name=="GraphRuleConfigureFunction"&&b.IsEffectivelyVisible),"Existing call configuration unavailable.");
                Click(Find<Button>("GraphRuleConfigureFunction"));
                await Until(()=>{settings=editor.OwnedWindows.SingleOrDefault(w=>w.Name=="GraphReadyFunctionWindow"&&w.IsVisible);return settings is not null;},"Call configuration missing.");
            }
            await OpenCallSettings();
            if(R<ComboBox>("GraphReadyInputMode0").SelectedIndex!=2||R<ComboBox>("GraphReadyInputMode1").SelectedIndex!=1||
                R<TextBox>("GraphReadyInputValue1").Text!="3"||R<ComboBox>("GraphReadyOutputMode0").SelectedIndex!=2||R<ComboBox>("GraphReadyOutputMode1").SelectedIndex!=0)
                throw new Exception("Existing literal, variable or discarded output was not prefilled.");
            Click(R<Button>("GraphReadyApply"));await Until(()=>!settings!.IsVisible,"Unchanged configuration did not close.");
            await Task.Delay(50);
            if(!ReferenceEquals(reused,editor.ObjectScriptDocumentForSmoke))throw new Exception("Unchanged call created an undo step.");
            await OpenCallSettings();
            R<TextBox>("GraphReadyInputValue1").Text="4";
            R<ComboBox>("GraphReadyOutputMode1").SelectedIndex=1;
            R<TextBox>("GraphReadyOutputName1").Text="Second paid";
            await Until(()=>R<Button>("GraphReadyApply").IsEnabled,"Updated call cannot apply.");Click(R<Button>("GraphReadyApply"));
            await Until(()=>editor.ObjectScriptDocumentForSmoke.Variables.Any(v=>v.Name=="Second paid"),"Updated call result missing.");
            var configured=editor.ObjectScriptDocumentForSmoke;
            var configuredNode=configured.Nodes.Single(n=>n.Id==secondCall.Id);
            if(!configured.Functions.SequenceEqual(reused.Functions)||!configured.Connections.SequenceEqual(reused.Connections)||
                !configured.Nodes.Where(n=>n.Id!=secondCall.Id).SequenceEqual(reused.Nodes.Where(n=>n.Id!=secondCall.Id))||configuredNode.Position!=secondCall.Position||
                SceneGraphDraft.ReadCallBinding(configuredNode,"inputs",readyDefinition.Inputs[1].Id).GetInt32()!=4||
                SceneGraphDraft.ReadCallBinding(configuredNode,"outputs",readyDefinition.Outputs[1].Id).GetGuid()!=configured.Variables.Single(v=>v.Name=="Second paid").Id)
                throw new Exception("Call configuration changed unrelated structure or lost bindings.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(reused,editor.ObjectScriptDocumentForSmoke),"Call configuration was not one undo.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(readyGraph,editor.ObjectScriptDocumentForSmoke),"Existing function call was not one undo.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke)&&ruleRows.Items.Count==5,"Ready import+call+bindings was not one undo.");
            // The new group is directly discoverable with the same rule palette.
            ruleRows.SelectedItem=ruleRows.Items.OfType<ListBoxItem>().Single(r=>r.Tag is GraphRuleProjection.Step step&&step.Node==condition.Id);
            Click(Find<Button>("GraphRuleInsertFalse"));
            await Until(()=>{palette=editor.OwnedWindows.SingleOrDefault(w=>w.Name=="GraphQuickAddWindow"&&w.IsVisible);return palette is not null;},"Gameplay group palette missing.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphFunctionLibraryGameplay");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==6,"Gameplay group did not expose six functions.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphRecipeExchange");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==1&&P<Button>("GraphQuickAddConfirm").IsEnabled,"Gameplay exchange not found.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphFunctionLibraryStates");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==6,"State group did not expose six functions.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphRecipeHysteresis");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==1&&P<Button>("GraphQuickAddConfirm").IsEnabled,"Threshold switch not found.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphFunctionLibraryMotion");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==6,"Motion group did not expose six functions.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphRecipeApproach");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==1&&P<Button>("GraphQuickAddConfirm").IsEnabled,"Approach step not found.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphFunctionLibraryProgression");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==6,"Progression group did not expose six functions.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphRecipeBatchCraft");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==1&&P<Button>("GraphQuickAddConfirm").IsEnabled,"Batch crafting not found.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphFunctionLibraryInterface");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==6,"Interface group did not expose six functions.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphRecipePageRange");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==1&&P<Button>("GraphQuickAddConfirm").IsEnabled,"Page range function not found.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphFunctionLibraryCharacter");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==6,"Character group did not expose six functions.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphRecipeShieldDamage");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==1&&P<Button>("GraphQuickAddConfirm").IsEnabled,"Shield damage function not found.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphFunctionLibraryCommerce");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==6,"Commerce group did not expose six functions.");
            P<TextBox>("GraphQuickAddSearch").Text=EditorLocalization.Get("GraphRecipePurchase");
            await Until(()=>P<ListBox>("GraphQuickAddResults").Items.Count==1&&P<Button>("GraphQuickAddConfirm").IsEnabled,"Purchase function not found.");
            Click(P<Button>("GraphQuickAddCancel"));await Until(()=>!palette!.IsVisible,"Gameplay palette cancel failed.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Gameplay browsing changed draft.");
            await Task.Delay(50);
            ruleRows.SelectedItem=ruleRows.Items.OfType<ListBoxItem>().Single(r=>r.Tag is GraphRuleProjection.Step step&&step.Node==first);
            rules.IsChecked=false;Click(rules);
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke)||editor.StructureSelectedNodeForSmoke!=first)
                throw new Exception("Rule workspace altered draft or graph selection.");
            // The same pack is available as a separate library source, without loading a saved scene.
            Click(Find<Button>("GraphFunctionLibrary"));
            Window? library=null;
            await Until(()=>{library=editor.OwnedWindows.SingleOrDefault(w=>w.Name=="GraphFunctionLibraryDialog"&&w.IsVisible);return library is not null;},"Function library missing.");
            T L<T>(string name) where T:Control=>library!.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            void SelectLibrary(string key)
            {
                var picker=L<ComboBox>("GraphFunctionLibrarySource");
                picker.SelectedItem=picker.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get(key));
            }
            SelectLibrary("GraphFunctionLibraryAllReady");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==GraphFunctionRecipeCatalog.TotalReadyFunctionCount,"Combined ready function catalog missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text=EditorLocalization.Get("GraphRecipeCellAt");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==1&&
                L<TextBlock>("GraphFunctionLibraryInfo").Text!.Contains(EditorLocalization.Get("GraphRecipeCellOffset"))&&
                L<Button>("GraphFunctionLibraryImport").IsEnabled,"Combined library spatial function preview missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text="unmatched-ready-fixture-573";
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==0&&
                !L<Button>("GraphFunctionLibraryImport").IsEnabled,"Combined library retained a stale selection.");
            L<TextBox>("GraphFunctionLibrarySearch").Text="";
            SelectLibrary("GraphFunctionLibraryNumbers");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==6,"Numeric distribution library selection missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text=EditorLocalization.Get("GraphRecipePercentOf");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==1&&
                L<Button>("GraphFunctionLibraryImport").IsEnabled,"Numeric function preview missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text="";
            SelectLibrary("GraphFunctionLibraryTiming");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==6,"Timing library selection missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text=EditorLocalization.Get("GraphRecipeClockParts");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==1&&
                L<TextBlock>("GraphFunctionLibraryInfo").Text!.Contains(EditorLocalization.Get("GraphRecipeMinutes"))&&
                L<Button>("GraphFunctionLibraryImport").IsEnabled,"Timing library did not display exact function outputs.");
            L<TextBox>("GraphFunctionLibrarySearch").Text="";
            SelectLibrary("GraphFunctionLibraryGameplay");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==6,"Gameplay library selection missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text=EditorLocalization.Get("GraphRecipeExchange");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==1&&
                L<TextBlock>("GraphFunctionLibraryInfo").Text!.Contains(EditorLocalization.Get("GraphRecipeCapacity")),"Gameplay library preview missing.");
            var functionFlow=L<StackPanel>("GraphFunctionLibraryFlow");
            var functionRows=functionFlow.Children.OfType<Border>().SelectMany(card=>((StackPanel)card.Child!).Children.OfType<TextBlock>()).Select(c=>c.Text??"").ToArray();
            if(!functionFlow.IsVisible||!functionRows.Any(x=>x.StartsWith(EditorLocalization.Get("RuleThen")) )||
                !functionRows.Any(x=>x.StartsWith(EditorLocalization.Get("RuleElse")) )||
                !functionRows.Any(x=>x.Contains(EditorLocalization.Get("GraphRecipeCapacity"))))
                throw new Exception("Function library preview lost actual branches or parameter names.");
            L<TextBox>("GraphFunctionLibrarySearch").Text="";
            SelectLibrary("GraphFunctionLibraryStates");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==6,"State library selection missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text=EditorLocalization.Get("GraphRecipeCooldown");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==1&&
                L<TextBlock>("GraphFunctionLibraryInfo").Text!.Contains(EditorLocalization.Get("GraphRecipeElapsed")),"State library preview missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text="";
            SelectLibrary("GraphFunctionLibraryMotion");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==6,"Motion library selection missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text=EditorLocalization.Get("GraphRecipePingPong");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==1&&
                L<TextBlock>("GraphFunctionLibraryInfo").Text!.Contains(EditorLocalization.Get("GraphRecipeNextDirection")),"Motion library preview missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text="";
            SelectLibrary("GraphFunctionLibraryProgression");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==6,"Progression library selection missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text=EditorLocalization.Get("GraphRecipePriceDiscount");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==1&&
                L<TextBlock>("GraphFunctionLibraryInfo").Text!.Contains(EditorLocalization.Get("GraphRecipeFinalPrice")),"Progression library preview missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text="";
            SelectLibrary("GraphFunctionLibraryInterface");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==6,"Interface library selection missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text=EditorLocalization.Get("GraphRecipePageRange");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==1&&
                L<TextBlock>("GraphFunctionLibraryInfo").Text!.Contains(EditorLocalization.Get("GraphRecipeEndIndex")),"Interface function preview missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text="";
            SelectLibrary("GraphFunctionLibraryCharacter");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==6,"Character library selection missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text=EditorLocalization.Get("GraphRecipeShieldDamage");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==1&&
                L<TextBlock>("GraphFunctionLibraryInfo").Text!.Contains(EditorLocalization.Get("GraphRecipeShieldLeft")),"Character status function preview missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text="";
            SelectLibrary("GraphFunctionLibraryCommerce");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==6,"Commerce library selection missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text=EditorLocalization.Get("GraphRecipePurchase");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==1&&
                L<TextBlock>("GraphFunctionLibraryInfo").Text!.Contains(EditorLocalization.Get("GraphRecipeWalletAfter"))&&
                L<TextBlock>("GraphFunctionLibraryInfo").Text!.Contains(EditorLocalization.Get("GraphRecipeCharged")),"Commerce function preview missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text="";
            SelectLibrary("GraphFunctionLibraryDecisions");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==6,"Decision library selection missing.");
            L<TextBox>("GraphFunctionLibrarySearch").Text=EditorLocalization.Get("GraphRecipeQuorum");
            await Until(()=>L<ListBox>("GraphFunctionLibraryPicker").Items.Count==1&&
                L<TextBlock>("GraphFunctionLibraryInfo").Text!.Contains(EditorLocalization.Get("GraphRecipeRequiredCount")),"Decision function preview missing.");
            library!.Close();await Until(()=>!library.IsVisible,"Library did not close.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Gameplay library browsing changed graph.");
            Click(Find<ToggleButton>("GraphSidebarNavigationTab"));
            var section=Find<Expander>("GraphStructureSection");
            section.BringIntoView();
            section.IsExpanded=true;
            // Expander's deferred content presenter attaches on the next measured UI turn.
            // Wait for real visible controls, not merely IsExpanded or logical content.
            await Until(()=>
            {
                editor.UpdateLayout();
                return section.IsEffectivelyVisible && section.IsExpanded &&
                    editor.GetVisualDescendants().OfType<TreeView>().Any(c=>c.Name=="GraphStructureTree"&&c.IsEffectivelyVisible&&c.Bounds.Height>0) &&
                    editor.GetVisualDescendants().OfType<TextBox>().Any(c=>c.Name=="GraphStructureFilter"&&c.IsEffectivelyVisible) &&
                    editor.GetVisualDescendants().OfType<Button>().Any(c=>c.Name=="GraphStructureGo"&&c.IsEffectivelyVisible);
            },"Expanded graph structure controls did not realize.");
            var tree=Find<TreeView>("GraphStructureTree");
            var filter=Find<TextBox>("GraphStructureFilter");
            var go=Find<Button>("GraphStructureGo");
            await Until(()=>section.IsEffectivelyVisible&&tree.Items.Count==4,"Structure category roots unavailable.");
            TreeViewItem Group(string key)=>tree.Items.OfType<TreeViewItem>().Single(i=>i.Name==key);
            TreeViewItem Row(TreeViewItem parent,Guid id)=>parent.Items.OfType<TreeViewItem>()
                .Single(i=>ToolTip.GetTip(i)?.ToString()?.Contains(id.ToString("D"),StringComparison.Ordinal)==true);
            if(Group("GraphStructureObjects").Items.Count!=2||Group("GraphStructureVariables").Items.Count!=1||
                Group("GraphStructureFunctions").Items.Count!=1)
                throw new Exception("Structure omitted declarations or object bindings.");
            string Caption(TreeViewItem item)=>(item.Header as TextBlock)?.Text??"";
            if(!Caption(Row(Group("GraphStructureObjects"),a.Id)).Contains(a.Id.ToString("N")[..8],StringComparison.Ordinal)||
                !Caption(Row(Group("GraphStructureObjects"),b.Id)).Contains(b.Id.ToString("N")[..8],StringComparison.Ordinal)||
                Caption(Row(Group("GraphStructureVariables"),value)).Contains(value.ToString("N")[..8],StringComparison.Ordinal)||
                !Caption(Row(Group("GraphStructureEvents"),first)).Contains("First event",StringComparison.Ordinal))
                throw new Exception("Structure must show authored captions and distinguish only duplicate object names.");
            filter.Text=b.Id.ToString("D");
            await Until(()=>tree.Items.OfType<TreeViewItem>().Any(i=>i.Name=="GraphStructureObjects"&&i.Items.Count==1),
                "Exact object UUID filter did not distinguish duplicate names.");
            var bRow=Row(Group("GraphStructureObjects"),b.Id);
            var bNode=baseline.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetVisible&&SceneGraphDraft.ReadId(n,"entity_id")==b.Id);
            var bRef=Row(bRow,bNode.Id);
            tree.SelectedItem=bRef;
            if(editor.StructureSelectedNodeForSmoke!=first||!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))
                throw new Exception("Structure highlighting selected or mutated graph before navigation.");
            await Until(()=>go.IsEnabled,"Exact node navigation unavailable.");Click(go);
            await Until(()=>editor.StructureSelectedNodeForSmoke==bNode.Id,"Object reference did not navigate to exact node.");
            filter.Text=functionId.ToString("D");
            await Until(()=>tree.Items.OfType<TreeViewItem>().Any(i=>i.Name=="GraphStructureFunctions"&&i.Items.Count==1),
                "Exact function UUID filter unavailable.");
            tree.SelectedItem=Row(Group("GraphStructureFunctions"),functionEntry);
            await Until(()=>go.IsEnabled,"Function navigation unavailable.");Click(go);
            await Until(()=>editor.StructureSelectedNodeForSmoke==functionEntry,"Function declaration did not navigate to exact entry.");
            filter.Text=value.ToString("D");
            await Until(()=>tree.Items.OfType<TreeViewItem>().Any(i=>i.Name=="GraphStructureVariables"&&i.Items.Count==1),
                "Exact variable UUID filter unavailable.");
            tree.SelectedItem=Row(Group("GraphStructureVariables"),value);
            await Until(()=>go.IsEnabled,"Variable navigation unavailable.");Click(go);
            await Until(()=>Find<ToggleButton>("GraphSidebarDataTab").IsChecked==true,"Variable declaration did not open Data.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke)||editor.StructureSelectedNodeForSmoke!=functionEntry)
                throw new Exception("Structure variable navigation changed node selection or authored graph.");
            Click(Find<ToggleButton>("GraphSidebarNavigationTab"));
            await Until(()=>filter.IsEffectivelyVisible&&filter.Text==value.ToString("D"),"Structure query lost through sidebar switch.");
            filter.Text="";await Until(()=>tree.Items.Count==4,"Structure filter clear failed.");
            foreach(var group in tree.Items.OfType<TreeViewItem>())group.IsExpanded=true;
            section.BringIntoView();await Task.Delay(150);CaptureTestWindow(editor,"graph-structure-navigator");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Structure navigation edited graph.");
        }
        finally{editor.Close(false);await opened;}
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=sourceAsset.Digest)
            throw new Exception("Structure navigator wrote stored graph.");
    }

    /// <summary>Actual object-scripts UI, explicit file review and one independent attachment; native picking only is substituted.</summary>
    private async Task VerifyObjectPairRuleUiAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Pair rule UI");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Make(string name,SceneBox2D box,int x)=>SceneBox2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1)),box);
        var a=Make("Same body",new SceneBox2D(16,16,Dynamic:true),0);
        var b=Make("Same body",new SceneBox2D(16,16,Dynamic:true),64);
        var wall=Make("Wall",new SceneBox2D(16,16),128);
        var sensor=Make("Sensor",new SceneBox2D(32,32,IsTrigger:true),192);
        scene=scene with{Entities=[a,b,wall,sensor]};await _projectService.SaveSceneAsync(project,scene);
        scene=await _projectService.LoadMainSceneAsync(project);
        var draft=SceneGraphDraft.Create(scene.Name,[sensor.Id],sceneEntities:[a.Id,b.Id,wall.Id,sensor.Id],
            dynamicBodies:[a.Id,b.Id],solidBodies:[a.Id,b.Id,wall.Id]);
        await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var editor=new GraphEditorWindow(project,scene,source);
        var opened=editor.ShowDialog<bool>(this);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}throw new Exception(error);}
        async Task<Window> OpenObjects(Guid id)
        {
            var button=Find<Button>(editor,"GraphScriptsButton");Click(button);
            await Until(()=>button.ContextMenu is {IsOpen:true},"Scripts menu unavailable.");
            button.ContextMenu!.Items.OfType<MenuItem>().Single(i=>i.Name=="GraphObjectScriptsMenu")
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow"),"Object scripts unavailable.");
            var objects=editor.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow");
            var list=Find<ListBox>(objects,"ObjectScriptsObjects");
            list.SelectedItem=list.Items.Cast<object>().Single(o=>o.ToString()!.Contains(id.ToString("N")[..8],StringComparison.Ordinal));
            return objects;
        }
        try
        {
            await Task.Delay(100);
            var baseline=editor.ObjectScriptDocumentForSmoke;
            // Keep the numeric group reachable in the normal PR smoke, not only the full release suite.
            Click(Find<Button>(editor,"GraphFunctionLibrary"));
            await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="GraphFunctionLibraryDialog"),"Function library unavailable.");
            var library=editor.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GraphFunctionLibraryDialog");
            var sourcePicker=Find<ComboBox>(library,"GraphFunctionLibrarySource");
            sourcePicker.SelectedItem=sourcePicker.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("GraphFunctionLibraryNumbers"));
            await Until(()=>Find<ListBox>(library,"GraphFunctionLibraryPicker").Items.Count==6,"Numeric library unavailable.");
            Click(Find<Button>(library,"GraphFunctionLibraryLoad"));
            await Until(()=>Find<ListBox>(library,"GraphFunctionLibraryPicker").Items.Count==6&&
                Find<Button>(library,"GraphFunctionLibraryImport").IsEnabled,"Numeric library reload unavailable.");
            library.Close();
            await Until(()=>!library.IsVisible,"Numeric library did not close.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Numeric library browsing changed graph.");
            var objects=await OpenObjects(wall.Id);
            var events=Find<ComboBox>(objects,"RuleEvent");
            events.SelectedItem=events.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("GraphContactEnter"));
            var pair=Find<ComboBox>(objects,"RulePairOther");
            var create=Find<Button>(objects,"RuleCreate");
            Find<TextBox>(objects,"RuleTitle").Text="Wall contact";
            await Until(()=>pair.IsEffectivelyVisible&&pair.Items.Count==2&&!create.IsEnabled,"Ambiguous contact must not silently select a body.");
            Find<TextBox>(objects,"RulePairSearch").Text=b.Id.ToString();
            await Until(()=>pair.Items.Count==1&&!create.IsEnabled,"Exact UUID search did not preserve explicit selection.");
            pair.SelectedIndex=0;
            await Until(()=>create.IsEnabled,"Reviewed contact unavailable.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Contact preview changed graph.");
            Click(create);
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Contact rule not created.");
            var created=editor.ObjectScriptDocumentForSmoke;
            var entry=created.Events.Single(e=>!baseline.Events.Any(old=>old.Id==e.Id));
            var eventNode=created.Nodes.Single(n=>n.Id==entry.EntryNodeId);
            if(SceneGraphDraft.ReadId(eventNode,"entity_id")!=b.Id||SceneGraphDraft.ReadId(eventNode,"other_entity_id")!=wall.Id||
                SceneGraphDraft.ObjectRuleOwners(created).GetValueOrDefault(entry.EntryNodeId)!=wall.Id)
                throw new Exception("Contact selected wrong duplicate-name body or owner.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Contact not one Undo.");
            objects=await OpenObjects(sensor.Id);
            Click(Find<Button>(objects,"MechanicRecipesButton"));
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="MechanicRecipesWindow"),"Mechanic picker unavailable.");
            var mechanics=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="MechanicRecipesWindow");
            Find<TextBox>(mechanics,"MechanicSearch").Text=EditorLocalization.Get("MechanicSensorVisible");
            var other=Find<ComboBox>(mechanics,"MechanicPair");
            var install=Find<Button>(mechanics,"MechanicCreate");
            await Until(()=>other.IsEffectivelyVisible&&other.Items.Count==2&&!install.IsEnabled,"Sensor mechanic must require exact participant.");
            other.SelectedItem=other.Items.Cast<object>().Single(o=>o.ToString()!.Contains(a.Id.ToString("N")[..8],StringComparison.Ordinal));
            await Until(()=>install.IsEnabled,"Sensor mechanic review unavailable.");
            Find<TextBox>(mechanics,"MechanicLibraryName").Text="Prepared sensor without scene edits";
            var savePrepared=Find<Button>(mechanics,"MechanicLibrarySave");
            await Until(()=>savePrepared.IsEnabled,"Prepared mechanic save unavailable.");Click(savePrepared);
            var saveStatus=Find<TextBlock>(mechanics,"MechanicLibraryStatus");
            // Disk persistence can be slower on Windows backend runners. Stop as soon as the reviewed save completes.
            var saveDeadline=System.Diagnostics.Stopwatch.StartNew();
            while((!install.IsEnabled||string.IsNullOrWhiteSpace(saveStatus.Text))&&saveDeadline.Elapsed<TimeSpan.FromSeconds(15))await Task.Delay(20);
            if(!install.IsEnabled||saveStatus.Text?.Contains(EditorLocalization.Get("RecipeLibraryNoChange"))!=true)
                throw new Exception("Prepared mechanic library save failed: "+saveStatus.Text);
            var saved=await ProjectObjectScriptLibrary.ReadCatalogAsync(project);
            var preparedPackage=saved.Entries.Single().Package!;
            if(saveStatus.Text?.Contains(EditorLocalization.Get("RecipeLibraryNoChange"))!=true)
                throw new Exception("Deferred field refresh erased a completed mechanic publication status.");
            Find<TextBox>(mechanics,"MechanicLibraryName").Text="Different library name";
            await Until(()=>string.IsNullOrEmpty(saveStatus.Text),"Changed mechanic name retained a stale publication result.");
            if(preparedPackage.Name!="Prepared sensor without scene edits"||preparedPackage.Events.Length!=2||
                GraphObjectScriptPairBindings.Read(preparedPackage).Single().Source!=a.Id||!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))
                throw new Exception("Prepared v6 library save did not preserve the reviewed pair or source scene.");
            Click(install);
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Sensor mechanic not created.");
            var updated=editor.ObjectScriptDocumentForSmoke;
            var world=new SceneGraphDraft(updated,[sensor.Id],sceneEntities:[a.Id,b.Id,wall.Id,sensor.Id],
                dynamicBodies:[a.Id,b.Id],solidBodies:[a.Id,b.Id,wall.Id]).Compile().Instantiate();world.Start();
            if(world.ContactChanged(GraphContactPair.Create(sensor.Id,b.Id,true),true,GraphCompiler.MaxNodes).Commands.Length!=0||
                world.ContactChanged(GraphContactPair.Create(sensor.Id,a.Id,true),true,GraphCompiler.MaxNodes).Commands.Single() is not
                    {Kind:GraphGameCommandKind.SetVisible,EntityId:var show,Visible:true}||show!=sensor.Id||
                world.ContactChanged(GraphContactPair.Create(sensor.Id,a.Id,true),false,GraphCompiler.MaxNodes).Commands.Single() is not
                    {Kind:GraphGameCommandKind.SetVisible,EntityId:var hide,Visible:false}||hide!=sensor.Id)
                throw new Exception("Sensor mechanic routed the wrong pair.");
            // Export both events of the exact sensor mechanic, attach an independent copy to another participant.
            var entries=updated.Events.Where(e=>!baseline.Events.Any(old=>old.Id==e.Id)).ToArray();
            var file=Path.Combine(root.FullName,Guid.NewGuid()+GraphObjectScriptPackageFile.Extension);
            editor.ObjectScriptPackagePathForSmoke=file;
            objects=await OpenObjects(sensor.Id);
            var refs=Find<ListBox>(objects,"ObjectScriptsReferences");
            refs.SelectedItem=refs.Items.Cast<object>().Single(o=>o.ToString()!.Contains(entries[0].EntryNodeId.ToString("N")[..8],StringComparison.Ordinal));
            var save=Find<Button>(objects,"ObjectScriptSaveFile");
            await Until(()=>save.IsEnabled,"Pair export unavailable.");Click(save);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview"),"Pair export review unavailable.");
            var export=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview");
            Find<CheckBox>(export,"ExportEvent"+entries[1].EntryNodeId.ToString("N")).IsChecked=true;
            var confirm=Find<Button>(export,"ObjectScriptExportConfirm");
            await Until(()=>confirm.IsEnabled&&Find<TextBlock>(export,"ObjectScriptExportSummary").Text!.Contains("Same body"),"Pair slot caption unavailable.");
            Click(confirm);await Until(()=>!export.IsVisible&&File.Exists(file),"Pair script not saved.");
            var attachButton=Find<Button>(objects,"ObjectScriptAttachFile");
            await Until(()=>attachButton.IsEnabled,"Pair attachment button remains busy.");Click(attachButton);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview"),"Pair attach review unavailable.");
            var attach=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview");
            var assign=Find<ComboBox>(attach,"ObjectScriptPair0");
            var attachConfirm=Find<Button>(attach,"ObjectScriptAttachConfirm");
            if(!Find<CheckBox>(attach,"ObjectScriptTrack").IsEnabled||Find<CheckBox>(attach,"ObjectScriptTrack").IsChecked!=true||
                assign.Items.Count!=1||attachConfirm.IsEnabled)
                throw new Exception("Tracked pair attachment must explicitly bind a free counterpart.");
            if(!assign.Items.Cast<object>().Single().ToString()!.Contains(b.Id.ToString("N")[..8],StringComparison.Ordinal))
                throw new Exception("An occupied or foreign sensor participant was offered.");
            assign.SelectedIndex=0;
            await Until(()=>attachConfirm.IsEnabled,"Exact free pair cannot be attached.");Click(attachConfirm);
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(updated,editor.ObjectScriptDocumentForSmoke),"Pair attachment not created.");
            var attached=editor.ObjectScriptDocumentForSmoke;
            world=new SceneGraphDraft(attached,[sensor.Id],sceneEntities:[a.Id,b.Id,wall.Id,sensor.Id],
                dynamicBodies:[a.Id,b.Id],solidBodies:[a.Id,b.Id,wall.Id]).Compile().Instantiate();world.Start();
            if(world.ContactChanged(GraphContactPair.Create(sensor.Id,b.Id,true),true,GraphCompiler.MaxNodes).Commands.Single() is not
                {Kind:GraphGameCommandKind.SetVisible,EntityId:var target,Visible:true}||target!=sensor.Id)
                throw new Exception("Attached pair routed incorrectly.");
            var oldPairPackage=await GraphObjectScriptPackageFile.ReadAsync(file);
            var pairRevision=oldPairPackage with{Name="Updated sensor instance",Nodes=oldPairPackage.Nodes.Select(n=>
                n.NodeTypeId==GraphNodeTypes.SetVisible&&n.Properties["visible"].GetBoolean()?
                    n with{Properties=new(n.Properties){["visible"]=System.Text.Json.JsonSerializer.SerializeToElement(false)}}:n).ToArray()};
            var pairRevisionFile=await ProjectObjectScriptLibrary.SaveNewAsync(project,pairRevision);
            objects=await OpenObjects(sensor.Id);
            Click(Find<Button>(objects,"ObjectScriptLibraryUpdate"));
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow"),"Pair update library unavailable.");
            var pairLibrary=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow");
            Find<TextBox>(pairLibrary,"ObjectScriptLibrarySearch").Text="Updated sensor instance";
            var pairLibraryConfirm=Find<Button>(pairLibrary,"ObjectScriptLibraryConfirm");
            await Until(()=>pairLibraryConfirm.IsEnabled&&Find<ListBox>(pairLibrary,"ObjectScriptLibraryList").Items.Count==1,"Pair revision disabled.");
            Click(pairLibraryConfirm);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptUpdateReview"),"Pair update review unavailable.");
            var pairUpdate=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptUpdateReview");
            if(!pairUpdate.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text?.Contains(b.Id.ToString("N")[..8])==true&&
                x.Text.Contains(EditorLocalization.Get("ObjPairTrackingParticipants"))))
                throw new Exception("Tracked update did not display exact instance counterpart.");
            Click(Find<Button>(pairUpdate,"ObjectScriptUpdateSafeVisible"));
            var applyPair=Find<Button>(pairUpdate,"ObjectScriptUpdateApply");
            await Until(()=>applyPair.IsEnabled,"Pair update not selectable.");Click(applyPair);
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(attached,editor.ObjectScriptDocumentForSmoke),"Pair update not applied.");
            var respected=editor.ObjectScriptDocumentForSmoke;
            world=new SceneGraphDraft(respected,[sensor.Id],sceneEntities:[a.Id,b.Id,wall.Id,sensor.Id],
                dynamicBodies:[a.Id,b.Id],solidBodies:[a.Id,b.Id,wall.Id]).Compile().Instantiate();world.Start();
            if(world.ContactChanged(GraphContactPair.Create(sensor.Id,b.Id,true),true,GraphCompiler.MaxNodes).Commands.Single().Visible||
                !world.ContactChanged(GraphContactPair.Create(sensor.Id,a.Id,true),true,GraphCompiler.MaxNodes).Commands.Single().Visible)
                throw new Exception("Tracked pair revision changed another participant.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(attached,editor.ObjectScriptDocumentForSmoke),"Pair revision not one Undo.");
            File.Delete(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,pairRevisionFile));
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(updated,editor.ObjectScriptDocumentForSmoke),"Pair attachment not one Undo.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Sensor mechanic not one Undo.");
            objects=await OpenObjects(wall.Id);
            Click(Find<Button>(objects,"RuleRecipesButton"));
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="RuleRecipesWindow"),"Ready parameter catalogue unavailable.");
            var recipes=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="RuleRecipesWindow");
            Find<TextBox>(recipes,"RuleRecipeSearch").Text=EditorLocalization.Get("RuleRecipeRecharge");
            await Until(()=>Find<ListBox>(recipes,"RuleRecipeList").Items.Count==1&&Find<TextBox>(recipes,"RuleRecipeNewName").IsEffectivelyVisible&&
                Equals(Find<Button>(recipes,"RuleRecipeFill").Content,EditorLocalization.Get("RuleRecipeCreateParameter")),"New parameter recipe unavailable.");
            await Task.Delay(60);
            Find<TextBox>(recipes,"RuleRecipeNewName").Text="Saved energy";
            Find<TextBox>(recipes,"RuleRecipeNewMinimum").Text="2";
            Find<TextBox>(recipes,"RuleRecipeNewMaximum").Text="5";
            Find<TextBox>(recipes,"RuleRecipeNewInitial").Text="3";
            Find<TextBox>(recipes,"RuleRecipeNewTicks").Text="1";
            Find<TextBox>(recipes,"RuleRecipeLibraryName").Text="Prepared parameter without scene edits";
            var saveParameter=Find<Button>(recipes,"RuleRecipeLibrarySave");
            await Until(()=>saveParameter.IsEnabled&&recipes.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text?.Contains("Saved energy = 3 [2–5]")==true),
                "Prepared parameter preview unavailable.");Click(saveParameter);
            var savedStatus=Find<TextBlock>(recipes,"RuleRecipeLibraryStatus");
            // Disk publication flushes an independent local file; runner I/O can be slow.
            // Stop as soon as the operation settles, and preserve the actual error rather than polling blindly.
            for(int i=0;i<750&&(!saveParameter.IsEnabled||string.IsNullOrWhiteSpace(savedStatus.Text));i++)await Task.Delay(20);
            if(!saveParameter.IsEnabled||savedStatus.Text?.Contains(EditorLocalization.Get("RecipeLibraryNoChange"))!=true)
                throw new Exception("Prepared parameter library save failed: "+savedStatus.Text);
            var catalog=await ProjectObjectScriptLibrary.ReadCatalogAsync(project);
            if(savedStatus.Text?.Contains(EditorLocalization.Get("RecipeLibraryNoChange"))!=true)
                throw new Exception("Deferred field refresh erased a completed publication status.");
            Find<TextBox>(recipes,"RuleRecipeLibraryName").Text="Different library name";
            await Until(()=>string.IsNullOrEmpty(savedStatus.Text),"Changed recipe name retained a stale publication result.");
            var parameterPackage=catalog.Entries.Single(e=>e.Package?.Name=="Prepared parameter without scene edits").Package!;
            var declaration=GraphObjectScriptPackageFile.PortableParameters(parameterPackage).Single();
            if(declaration.Value.Label!="Saved energy"||declaration.Value.Minimum!=2||declaration.Value.Maximum!=5||
                parameterPackage.Variables.Single().DefaultValue?.GetInt32()!=3||
                catalog.Entries.Length!=2||!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))
                throw new Exception("Library save changed source or lost prepared parameter settings.");
            var receiving=SceneGraphDraft.Create("Saved parameter receiver",[],sceneEntities:[wall.Id]);
            receiving.AttachObjectScript(parameterPackage,wall.Id);
            var imported=SceneGraphDraft.ParameterOwners(receiving.Document).Single();
            var instance=receiving.Compile().Instantiate();instance.Start();
            foreach(var timer in instance.AdvanceTimerTick())instance.FireTimer(timer,GraphCompiler.MaxNodes);
            if(instance.ReadInt(imported.Key)!=4)throw new Exception("Prepared library parameter did not execute configured timer.");
            recipes.Close();
            var recipesButton=Find<Button>(objects,"RuleRecipesButton");
            await Until(()=>recipesButton.IsEnabled,"Recipe picker still busy.");Click(recipesButton);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="RuleRecipesWindow"),"Pair recipe catalogue unavailable.");
            recipes=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="RuleRecipesWindow");
            Find<TextBox>(recipes,"RuleRecipeSearch").Text=EditorLocalization.Get("RuleRecipeContactTint");
            var recipePair=Find<ComboBox>(recipes,"RuleRecipePair");
            var fillPair=Find<Button>(recipes,"RuleRecipeFill");
            await Until(()=>Find<ListBox>(recipes,"RuleRecipeList").Items.Count==1&&recipePair.Items.Count==2&&!fillPair.IsEnabled,
                "Pair recipe requires explicit body selection.");
            Find<TextBox>(recipes,"RuleRecipePairSearch").Text=b.Id.ToString();
            await Until(()=>recipePair.Items.Count==1&&!fillPair.IsEnabled,"Pair recipe UUID search not exact.");
            recipePair.SelectedIndex=0;
            await Until(()=>fillPair.IsEnabled,"Reviewed body recipe unavailable.");Click(fillPair);
            var formPair=Find<ComboBox>(objects,"RulePairOther");
            await Until(()=>!recipes.IsVisible&&formPair.SelectedItem?.ToString()?.Contains(b.Id.ToString("N")[..8],StringComparison.Ordinal)==true,
                "Recipe did not carry exact participant into editable form.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Pair recipe fill changed source.");
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Ready contact rule creation failed.");
            var ruleGraph=editor.ObjectScriptDocumentForSmoke;
            var ruleNode=ruleGraph.Nodes.Single(n=>n.Id==ruleGraph.Events.Single(e=>!baseline.Events.Any(old=>old.Id==e.Id)).EntryNodeId);
            if(SceneGraphDraft.ReadId(ruleNode,"entity_id")!=b.Id||SceneGraphDraft.ReadId(ruleNode,"other_entity_id")!=wall.Id)
                throw new Exception("Ready contact rule bound wrong object.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Ready contact rule not one Undo.");
        }
        finally
        {
            foreach(var owned in editor.OwnedWindows.ToArray())owned.Close();
            editor.Close(false);await opened;
        }
    }

    private async Task VerifyObjectScriptPackageUiAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Object script package UI");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var a=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Same object"},new ForgeTransform2D(0,0,0,1,1));
        var b=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Same object"},new ForgeTransform2D(100,0,0,1,1));
        a=SceneLighting2D.Write(a,PointLight2D.Default);
        var body=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Dynamic body"},
            new ForgeTransform2D(200,0,0,1,1)),new SceneBox2D(16,16,Dynamic:true));
        scene=scene with{Entities=[a,b,body]};await _projectService.SaveSceneAsync(project,scene);
        scene=await _projectService.LoadMainSceneAsync(project);
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:[a.Id,b.Id]);
        var localScore=draft.AddVariable("LocalScore",7);
        var entry=draft.CreateObjectBranch(a.Id,"Toggle",GraphNodeTypes.KeyDown,"K",GraphNodeTypes.SetVisible,0,false,localScore,GraphNodeTypes.BranchIntGe,1,null);
        var release=draft.CreateObjectBranch(a.Id,"Release",GraphNodeTypes.KeyUp,"K",GraphNodeTypes.SetVisible,0,true,localScore,GraphNodeTypes.BranchIntGe,1,null);
        // A graph variable and a scene entity are separate UUID domains. An ordinary start-flow
        // variable assignment using B's UUID must not appear as any object link for B.
        var variable=draft.AddVariable("Unrelated counter",0);
        var assignment=draft.AddNode(GraphNodeTypes.AddInt,100,300);
        draft.SetProperties(assignment,"",variable,1);
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        draft.Connect(start,"out",assignment);draft.Connect(assignment,"out",message);
        var collision=draft.Document with{Variables=draft.Document.Variables.Select(v=>v.Id==variable?v with{Id=b.Id}:v).ToArray(),
            Nodes=draft.Document.Nodes.Select(n=>n.Id==assignment?n with{Properties=new(n.Properties)
            {["variable_id"]=System.Text.Json.JsonSerializer.SerializeToElement(b.Id)}}:n).ToArray()};
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,collision,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var file=Path.Combine(root.FullName,Guid.NewGuid()+"-object"+GraphObjectScriptPackageFile.Extension);
        var editor=new GraphEditorWindow(project,scene,source){ObjectScriptPackagePathForSmoke=file};
        var opened=editor.ShowDialog<bool>(this);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}throw new Exception(error);}
        async Task<Window> OpenObjects()
        {
            var button=Find<Button>(editor,"GraphScriptsButton");Click(button);
            await Until(()=>button.ContextMenu is {IsOpen:true},"Scripts menu unavailable.");
            button.ContextMenu!.Items.OfType<MenuItem>().Single(i=>i.Name=="GraphObjectScriptsMenu")
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow"),"Object scripts window unavailable: "+string.Join(" | ",editor.GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text).TakeLast(20)));
            return editor.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow");
        }
        void Select(Window w,Guid target)
        {
            var objects=Find<ListBox>(w,"ObjectScriptsObjects");
            objects.SelectedItem=objects.Items.Cast<object>().Single(o=>o.ToString()!.Contains(target.ToString("N")[..8],StringComparison.Ordinal));
        }
        try
        {
            await Task.Delay(120);
            var baseline=editor.ObjectScriptDocumentForSmoke;
            var objects=await OpenObjects();Select(objects,b.Id);
            var refs=Find<ListBox>(objects,"ObjectScriptsReferences");
            await Task.Delay(60);Avalonia.Threading.Dispatcher.UIThread.RunJobs();
            if(refs.Items.Count!=0)throw new Exception("Graph-only variable UUID was incorrectly shown as a 2D object reference.");
            if(Find<ComboBox>(objects,"RuleAction").Items.Cast<object>().Any(o=>o.ToString()==EditorLocalization.Get("GraphSetLightIntensity")))
                throw new Exception("Light action offered for a plain object.");
            // Ready rules are filtered for the exact object, search/cancel never writes the graph,
            // and filling replaces only the form. The normal Create/Undo path still owns the edit.
            Find<TextBox>(objects,"RuleTitle").Text="Keep unfinished";
            async Task<Window> OpenRecipes()
            {
                Click(Find<Button>(objects,"RuleRecipesButton"));
                await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="RuleRecipesWindow"),"Ready rule catalogue unavailable.");
                return objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="RuleRecipesWindow");
            }
            var recipes=await OpenRecipes();
            var recipeList=Find<ListBox>(recipes,"RuleRecipeList");
            if(recipeList.Items.Cast<GraphRuleRecipeCatalog.Recipe>().Any(r=>r.Id=="Dim"||r.Id=="Burst"||r.Id=="Impulse"))
                throw new Exception("Incompatible recipe offered to plain object.");
            Find<TextBox>(recipes,"RuleRecipeSearch").Text=EditorLocalization.Get("RuleRecipeDim");
            await Until(()=>recipeList.Items.Count==0&&!Find<Button>(recipes,"RuleRecipeFill").IsEnabled,"Unavailable light recipe shown by search.");
            recipes.Close();
            await Until(()=>!recipes.IsVisible&&Find<Button>(objects,"RuleRecipesButton").IsEnabled,"Recipe cancellation did not return.");
            if(Find<TextBox>(objects,"RuleTitle").Text!="Keep unfinished"||!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))
                throw new Exception("Cancel changed form or graph.");
            recipes=await OpenRecipes();recipeList=Find<ListBox>(recipes,"RuleRecipeList");
            var category=Find<ComboBox>(recipes,"RuleRecipeCategory");
            var eventCategory=Find<ComboBox>(recipes,"RuleRecipeEventCategory");
            category.SelectedIndex=(int)GraphRuleRecipeCatalog.Category.Appearance;
            eventCategory.SelectedIndex=(int)GraphRuleRecipeCatalog.EventCategory.Timer;
            await Until(()=>recipeList.Items.Count==2&&recipeList.Items.Cast<GraphRuleRecipeCatalog.Recipe>()
                .All(r=>r.Id is "DelayedHide" or "DelayedShow"),"Combined category/event filters incorrect.");
            eventCategory.SelectedIndex=(int)GraphRuleRecipeCatalog.EventCategory.Parameter;
            await Until(()=>recipeList.Items.Count==4&&recipeList.Items.Cast<GraphRuleRecipeCatalog.Recipe>().All(r=>
                r.Id is "ParameterOpacity" or "ParameterVisibility" or "ParameterMirror" or "ParameterTint"),"New parameter recipes not discoverable.");
            category.SelectedIndex=(int)GraphRuleRecipeCatalog.Category.Physics;
            await Until(()=>recipeList.Items.Count==0&&!Find<Button>(recipes,"RuleRecipeFill").IsEnabled,
                "Empty category/event intersection not reflected.");
            category.SelectedIndex=(int)GraphRuleRecipeCatalog.Category.Appearance;
            eventCategory.SelectedIndex=(int)GraphRuleRecipeCatalog.EventCategory.Timer;
            Find<TextBox>(recipes,"RuleRecipeSearch").Text=EditorLocalization.Get("RuleRecipeDelayedShow");
            await Until(()=>recipeList.Items.Count==1&&Find<Button>(recipes,"RuleRecipeFill").IsEnabled,"Delayed show recipe not found.");
            Click(Find<Button>(recipes,"RuleRecipeFill"));
            await Until(()=>!recipes.IsVisible&&objects.GetVisualDescendants().OfType<ComboBox>().Count(c=>c.Name=="RuleAction")==2,
                "Two editable actions not populated.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke)||Find<TextBox>(objects,"RuleTimerTicks").Text!="60"||
                Find<CheckBox>(objects,"RuleTimerRepeat").IsChecked!=false)
                throw new Exception("Recipe fill mutated graph or lost timer settings.");
            Find<TextBox>(objects,"RuleTimerTicks").Text="2";
            objects.GetVisualDescendants().OfType<TextBox>().Where(c=>c.Name=="RuleValue").Last().Text="42";
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Filled recipe was not created.");
            var recipeGraph=editor.ObjectScriptDocumentForSmoke;
            var recipeWorld=new SceneGraphDraft(recipeGraph,[],sceneEntities:[a.Id,b.Id,body.Id]).Compile().Instantiate();
            recipeWorld.Start();
            if(recipeWorld.AdvanceTimerTick().Length!=0)throw new Exception("Edited recipe interval ignored.");
            var recipeCommands=recipeWorld.AdvanceTimerTick().SelectMany(id=>recipeWorld.FireTimer(id,GraphCompiler.MaxNodes).Commands).ToArray();
            if(recipeCommands.Length!=2||recipeCommands[0] is not {Kind:GraphGameCommandKind.SetVisible,Visible:true}||
                recipeCommands[1] is not {Kind:GraphGameCommandKind.SetOpacity,Value:42}||recipeCommands.Any(c=>c.EntityId!=b.Id))
                throw new Exception("Recipe settings, order or target lost.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Filled recipe was not one Undo.");
            objects=await OpenObjects();Select(objects,b.Id);
            recipes=await OpenRecipes();
            Find<TextBox>(recipes,"RuleRecipeSearch").Text=EditorLocalization.Get("RuleRecipeRecharge");
            await Until(()=>Find<ListBox>(recipes,"RuleRecipeList").Items.Count==1&&
                Find<TextBox>(recipes,"RuleRecipeNewName").IsEffectivelyVisible,"Recipe requiring an absent parameter is hidden.");
            Find<TextBox>(recipes,"RuleRecipeNewName").Text="Energy";
            Find<TextBox>(recipes,"RuleRecipeNewMinimum").Text="2";
            Find<TextBox>(recipes,"RuleRecipeNewMaximum").Text="5";
            Find<TextBox>(recipes,"RuleRecipeNewInitial").Text="6";
            var createParameter=Find<Button>(recipes,"RuleRecipeFill");
            await Until(()=>!createParameter.IsEnabled,"Out-of-range initial value accepted.");
            Find<TextBox>(recipes,"RuleRecipeNewInitial").Text="2";
            Find<TextBox>(recipes,"RuleRecipeNewTicks").Text="1";
            await Until(()=>createParameter.IsEnabled&&Equals(createParameter.Content,EditorLocalization.Get("RuleRecipeCreateParameter")),
                "Reviewed parameter-plus-rule creation unavailable.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Parameter preview changed source graph.");
            Click(createParameter);
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Parameter and rule were not created.");
            var created=editor.ObjectScriptDocumentForSmoke;
            var energy=SceneGraphDraft.ParameterOwners(created).Single(p=>p.Value.Label=="Energy");
            if(energy.Value.Entity!=b.Id||energy.Value.Minimum!=2||energy.Value.Maximum!=5||
                created.Variables.Length!=baseline.Variables.Length+1||created.Events.Length!=baseline.Events.Length+1)
                throw new Exception("Created parameter or rule has wrong owner, limits or cardinality.");
            var energyWorld=new SceneGraphDraft(created,[],sceneEntities:[a.Id,b.Id,body.Id]).Compile().Instantiate();energyWorld.Start();
            for(int i=0;i<5;i++)foreach(var fired in energyWorld.AdvanceTimerTick())energyWorld.FireTimer(fired,GraphCompiler.MaxNodes);
            if(energyWorld.ReadInt(energy.Key)!=5)throw new Exception("Created recharge rule exceeded or missed bound.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Parameter and rule were not one Undo.");
            objects=await OpenObjects();Select(objects,b.Id);
            Click(Find<Button>(objects,"MechanicRecipesButton"));
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="MechanicRecipesWindow"),"Mechanic picker unavailable.");
            var mechanicWindow=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="MechanicRecipesWindow");
            var mechanicList=Find<ListBox>(mechanicWindow,"MechanicList");
            if(mechanicList.Items.Cast<GraphMechanicRecipeCatalog.Mechanic>().Any(m=>m.Id is "HoldDrive" or "HoldSpin" or "AreaLight" or "MovementAnimation"))
                throw new Exception("Incompatible mechanic offered.");
            var mechanicEventFilter=Find<ComboBox>(mechanicWindow,"MechanicEventCategory");
            mechanicEventFilter.SelectedIndex=1;
            await Until(()=>mechanicList.Items.Cast<GraphMechanicRecipeCatalog.Mechanic>().All(m=>SceneGraphDraft.IsKeyEvent(m.First)),"Keyboard mechanic filter incorrect.");
            Find<TextBox>(mechanicWindow,"MechanicSearch").Text=EditorLocalization.Get("MechanicHoldTint");
            await Until(()=>mechanicList.Items.Count==1,"Color mechanic missing.");
            var tintX=Find<TextBox>(mechanicWindow,"MechanicX");var tintY=Find<TextBox>(mechanicWindow,"MechanicY");
            tintX.Text="#BAD";
            await Until(()=>!Find<Button>(mechanicWindow,"MechanicCreate").IsEnabled,"Invalid tint accepted.");
            tintX.Text="#12AB34";tintY.Text="#456789";
            await Until(()=>Find<Button>(mechanicWindow,"MechanicCreate").IsEnabled&&
                Find<TextBlock>(mechanicWindow,"MechanicPreview").Text!.Contains("#12AB34")&&
                Find<TextBlock>(mechanicWindow,"MechanicPreview").Text!.Contains("#456789"),"Color pair preview unavailable.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Color preview changed graph.");
            Find<TextBox>(mechanicWindow,"MechanicSearch").Text=EditorLocalization.Get("MechanicHoldMirror");
            await Until(()=>mechanicList.Items.Count==1&&Find<ComboBox>(mechanicWindow,"MechanicMirrorX").IsEffectivelyVisible&&
                Find<ComboBox>(mechanicWindow,"MechanicMirrorY").IsEffectivelyVisible,"Mirror pair selectors unavailable.");
            Find<ComboBox>(mechanicWindow,"MechanicMirrorX").SelectedIndex=3;
            Find<ComboBox>(mechanicWindow,"MechanicMirrorY").SelectedIndex=2;
            await Until(()=>Find<Button>(mechanicWindow,"MechanicCreate").IsEnabled&&
                Find<TextBlock>(mechanicWindow,"MechanicPreview").Text!.Contains(EditorLocalization.Get("RuleMirrorBoth"))&&
                Find<TextBlock>(mechanicWindow,"MechanicPreview").Text!.Contains(EditorLocalization.Get("RuleMirrorY")),"Mirror pair preview differs.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Mirror review changed graph.");
            if(Environment.GetEnvironmentVariable("FORGE_CAPTURE_WINDOWS")=="1")
            {
                await Until(()=>Find<ComboBox>(mechanicWindow,"MechanicMirrorX").Bounds.Height>0&&
                    Find<ComboBox>(mechanicWindow,"MechanicMirrorY").Bounds.Height>0,"Mirror selectors did not render.");
                await Task.Delay(150);CaptureTestWindow(mechanicWindow,"studio-mechanic-mirror-pair");
            }
            Find<TextBox>(mechanicWindow,"MechanicSearch").Text=EditorLocalization.Get("MechanicHoldGhost");
            await Until(()=>mechanicList.Items.Count==1&&mechanicList.SelectedItem is GraphMechanicRecipeCatalog.Mechanic{Id:"HoldGhost"}&&
                Find<TextBox>(mechanicWindow,"MechanicX").Text=="40"&&Find<TextBox>(mechanicWindow,"MechanicY").Text=="100","Hold mechanic search/defaults failed.");
            Find<TextBox>(mechanicWindow,"MechanicX").Text="55";
            Find<TextBox>(mechanicWindow,"MechanicY").Text="70";
            var createMechanic=Find<Button>(mechanicWindow,"MechanicCreate");
            await Until(()=>createMechanic.IsEnabled&&Find<TextBlock>(mechanicWindow,"MechanicPreview").Text!.Contains("55")&&
                Find<TextBlock>(mechanicWindow,"MechanicPreview").Text!.Contains("70"),"Mechanic preview unavailable: "+Find<TextBlock>(mechanicWindow,"MechanicPreview").Text);
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Mechanic preview edited graph.");
            Click(createMechanic);
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Mechanic creation did not finish.");
            var mechanicGraph=editor.ObjectScriptDocumentForSmoke;
            var pairEvents=mechanicGraph.Events.Where(e=>!baseline.Events.Any(old=>old.Id==e.Id)).ToArray();
            if(pairEvents.Length!=2)throw new Exception("Paired mechanic did not create both events.");
            string? heldKey=SceneGraphDraft.ReadValue(mechanicGraph.Nodes.Single(n=>n.Id==pairEvents[0].EntryNodeId),"key");
            if(heldKey is null||SceneGraphDraft.ReadValue(mechanicGraph.Nodes.Single(n=>n.Id==pairEvents[1].EntryNodeId),"key")!=heldKey)
                throw new Exception("Paired mechanic key not shared.");
            var mechanicWorld=new SceneGraphDraft(mechanicGraph,[],sceneEntities:[a.Id,b.Id,body.Id]).Compile().Instantiate();mechanicWorld.Start();
            if(mechanicWorld.KeyChanged(heldKey,true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetOpacity,Value:55}||
                mechanicWorld.KeyChanged(heldKey,false,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetOpacity,Value:70})
                throw new Exception("Configured mechanic dispatch differs.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Paired mechanic was not one Undo.");
            objects=await OpenObjects();Select(objects,a.Id);
            refs=Find<ListBox>(objects,"ObjectScriptsReferences");
            await Until(()=>refs.Items.Count==4,"Expected both actions and their events.");
            refs.SelectedItem=refs.Items.Cast<object>().Single(o=>o.ToString()!.Contains(entry.ToString("N")[..8],StringComparison.Ordinal));
            var save=Find<Button>(objects,"ObjectScriptSaveFile");
            await Until(()=>save.IsEnabled,"Selected exact event cannot be saved.");
            Click(save);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview"),"Export review unavailable.");
            var review=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview");
            Find<TextBox>(review,"ObjectScriptExportName").Text="Independent toggle";
            var confirm=Find<Button>(review,"ObjectScriptExportConfirm");
            if(confirm.IsEnabled)throw new Exception("Partial export of shared state allowed.");
            Find<CheckBox>(review,"ExportEvent"+release.ToString("N")).IsChecked=true;
            await Until(()=>confirm.IsEnabled&&Find<TextBlock>(review,"ObjectScriptExportSummary").Text!.Contains("Independent toggle"),"Export preview stale.");
            Click(confirm);
            await Until(()=>!review.IsVisible&&File.Exists(file),"Reviewed package not saved.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Export modified graph.");
            var bytes=File.ReadAllBytes(file);
            var package=await GraphObjectScriptPackageFile.ReadAsync(file);
            if(package.Events.Length!=2||package.Variables.Length!=1||package.Name!="Independent toggle")throw new Exception("Exported name differs.");
            // Export the same reviewed closure into the project library. A read of an absent
            // catalog must not create it, and two explicit saves never overwrite one another.
            string libraryFolder=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"Scripts","ObjectLibrary");
            var empty=await ProjectObjectScriptLibrary.ReadCatalogAsync(project);
            if(empty.Entries.Length!=0||Directory.Exists(libraryFolder))throw new Exception("Browsing created the library.");
            Click(save);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview"),"Library export review unavailable.");
            review=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview");
            Find<TextBox>(review,"ObjectScriptExportName").Text="Independent library toggle";
            Find<CheckBox>(review,"ExportEvent"+release.ToString("N")).IsChecked=true;
            var librarySave=Find<Button>(review,"ObjectScriptLibrarySave");
            await Until(()=>librarySave.IsEnabled,"Library save unavailable.");Click(librarySave);
            await Until(()=>!review.IsVisible&&Directory.Exists(libraryFolder),"Library file not created.");
            var savedLibrary=await ProjectObjectScriptLibrary.ReadCatalogAsync(project);
            var libraryEntry=savedLibrary.Entries.Single();
            if(libraryEntry.Package?.Name!="Independent library toggle"||libraryEntry.Package.Events.Length!=2)
                throw new Exception("Wrong library closure.");
            var duplicate=await ProjectObjectScriptLibrary.SaveNewAsync(project,package);
            var corruptPath=Path.Combine(libraryFolder,"broken-package-invalid-fixture"+GraphObjectScriptPackageFile.Extension);
            await File.WriteAllTextAsync(corruptPath,"not JSON");
            var catalog=await ProjectObjectScriptLibrary.ReadCatalogAsync(project);
            if(catalog.Incomplete||catalog.Entries.Length!=3||catalog.Entries.Count(e=>e.Package is null)!=1||
                (await ProjectObjectScriptLibrary.ReadSelectedAsync(project,libraryEntry)).Name!="Independent library toggle")
                throw new Exception("Invalid catalog projection, duplicate or exact package read.");
            Select(objects,b.Id);
            var genreProfile=new MechanicProfile(["Puzzle","Physics2D"],[],[]);
            editor.ReadyScriptProfileForSmoke=genreProfile;
            var attach=Find<Button>(objects,"ObjectScriptLibraryAttach");
            await Until(()=>attach.IsEnabled,"Library attach unavailable.");Click(attach);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow"),"Library picker unavailable.");
            var library=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow");
            var libraryList=Find<ListBox>(library,"ObjectScriptLibraryList");
            var libraryConfirm=Find<Button>(library,"ObjectScriptLibraryConfirm");
            await Until(()=>libraryList.Items.Count==3,"Library catalogue incomplete.");
            var sourceFilter=Find<ComboBox>(library,"ObjectScriptLibrarySource");
            sourceFilter.SelectedIndex=1;
            await Until(()=>libraryList.Items.Count==122,"Ready built-in script source unavailable.");
            var genreFilter=Find<CheckBox>(library,"ObjectScriptLibraryGenresOnly");
            var genreIds=genreProfile.ResolveReadyScripts();
            if(!genreFilter.IsEffectivelyVisible||genreFilter.IsChecked==true)throw new Exception("Genre filter is missing or unexpectedly active in the full catalogue.");
            genreFilter.IsChecked=true;
            await Until(()=>libraryList.Items.Count==genreIds.Count&&libraryConfirm.IsEnabled,"Genre recommendations did not prioritize available entries.");
            if(!libraryList.Items.Cast<ProjectObjectScriptLibrary.Entry>().Select(entry=>entry.File).ToHashSet().SetEquals(genreIds)||
                !Find<TextBlock>(library,"ObjectScriptLibraryPreview").Text!.Contains(EditorLocalization.Get("ObjScriptGenreRecommended"))||
                !ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))
                throw new Exception("Mixed genres lost an exact recommendation or edited the graph.");
            // Wait for the deferred Avalonia layout and a realized catalogue row before capturing the actual chooser.
            if(Environment.GetEnvironmentVariable("FORGE_CAPTURE_WINDOWS")=="1")
            {
                await Until(()=>libraryList.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.Name=="StudioScriptGenreBadge"&&
                    label.IsEffectivelyVisible&&label.Bounds.Width>0&&label.Bounds.Height>0),"Genre recommendation row did not render.");
                await Task.Delay(150);
                CaptureTestWindow(library,"studio-script-genre-recommendations");
            }
            var genreSearch=Find<TextBox>(library,"ObjectScriptLibrarySearch");
            genreSearch.Text="parameter-velocity";
            await Until(()=>libraryList.Items.Count==1&&!libraryConfirm.IsEnabled,"Incompatible genre recommendation was not blocked.");
            var compatibleGenre=Find<CheckBox>(library,"ObjectScriptLibraryCompatible");
            compatibleGenre.IsChecked=true;
            await Until(()=>libraryList.Items.Count==0&&!libraryConfirm.IsEnabled,"Genre filter ignored compatibility.");
            compatibleGenre.IsChecked=false;genreSearch.Text="";genreFilter.IsChecked=false;
            await Until(()=>libraryList.Items.Count==122,"Genre reset did not restore the full catalog.");
            editor.ReadyScriptProfileForSmoke=null;
            var purpose=Find<ComboBox>(library,"ObjectScriptLibraryPurpose");
            purpose.SelectedIndex=Array.IndexOf(Enum.GetValues<ReadyObjectScriptGuide.Purpose>(),ReadyObjectScriptGuide.Purpose.Animation);
            await Until(()=>libraryList.Items.Count==18,"Animation purpose did not include combined scripts.");
            if(libraryList.Items.Cast<ProjectObjectScriptLibrary.Entry>().Any(e=>!ReadyObjectScriptGuide.Matches(e,ReadyObjectScriptGuide.Purpose.Animation)))
                throw new Exception("Wrong ready script purpose.");
            var guide=(ProjectObjectScriptLibrary.Entry)libraryList.SelectedItem!;
            if(!Find<TextBlock>(library,"ObjectScriptLibraryPreview").Text!.Contains(ReadyObjectScriptGuide.Description(guide)))
                throw new Exception("Ready script guide missing from preview.");
            purpose.SelectedIndex=0;
            await Until(()=>libraryList.Items.Count==122,"Purpose reset lost ready scripts.");
            Find<TextBox>(library,"ObjectScriptLibrarySearch").Text=EditorLocalization.Get("BuiltinScriptVisibilityToggle");
            await Until(()=>libraryList.Items.Count==1&&libraryConfirm.IsEnabled,"Ready built-in script not selectable.");
            var selectedBuiltIn=(ProjectObjectScriptLibrary.Entry)libraryList.SelectedItem!;
            var builtInPackage=await ProjectObjectScriptLibrary.ReadSelectedAsync(project,selectedBuiltIn);
            if(!selectedBuiltIn.IsBuiltIn||builtInPackage.Name!=EditorLocalization.Get("BuiltinScriptVisibilityToggle")||
                !Find<TextBlock>(library,"ObjectScriptLibraryPreview").Text!.Contains(EditorLocalization.Get("ObjScriptBuiltInCopy"))||
                !ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))
                throw new Exception("Ready built-in preview did not preserve the current graph.");
            // Exercise the new field controls once in the canonical package gate, not on every native backend.
            if(Environment.GetEnvironmentVariable("FORGE_TEST_BACKEND_PROFILE")!="1")
            {
                var flow=Find<StackPanel>(library,"ObjectScriptLibraryFlow");
                var flowSteps=flow.Children.OfType<Border>().SelectMany(card=>((StackPanel)card.Child!).Children.OfType<TextBlock>())
                    .Select(label=>label.Text??"").ToArray();
                if(!flow.IsVisible||Find<Expander>(library,"ObjectScriptLibraryTechnical").IsExpanded||
                    !flowSteps.Any(row=>row.StartsWith(EditorLocalization.Get("RuleThen")) )||
                    !flowSteps.Any(row=>row.StartsWith(EditorLocalization.Get("RuleElse")) )||
                    !flowSteps.Any(row=>row.Contains(EditorLocalization.Get("ObjScriptPreviewShow")))||
                    !flowSteps.Any(row=>row.Contains(EditorLocalization.Get("ObjScriptPreviewHide"))))
                    throw new Exception("Read-only rule preview lost its actual branches or visibility values.");
                var settings=Find<StackPanel>(library,"ObjectScriptLibrarySettings");
                var settingLabels=settings.GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text??"").ToArray();
                if(!settings.IsVisible||!settingLabels.Contains(EditorLocalization.Get("ObjScriptPreviewSettings"))||
                    !settingLabels.Contains(EditorLocalization.Get("ObjScriptToggleOn"))||
                    !settingLabels.Any(t=>t.Contains(EditorLocalization.Get("BuiltinScriptVisibleState"))))
                    throw new Exception("Read-only script configuration lost its exact default.");
                var favorite=Find<Button>(library,"ObjectScriptLibraryFavorite");
                var favoritesOnly=Find<CheckBox>(library,"ObjectScriptLibraryFavoritesOnly");
                if(!favorite.IsEnabled||!Equals(favorite.Content,EditorLocalization.Get("ObjScriptFavoriteAdd")))
                    throw new Exception("Ready favorite unavailable.");
                Click(favorite);favoritesOnly.IsChecked=true;
                Find<TextBox>(library,"ObjectScriptLibrarySearch").Text="";
                await Until(()=>libraryList.Items.Count==1&&libraryList.SelectedItem is ProjectObjectScriptLibrary.Entry chosen&&chosen.File==selectedBuiltIn.File,
                    "Favorite filter did not retain the exact ready script.");
                if(!Equals(favorite.Content,EditorLocalization.Get("ObjScriptFavoriteRemove"))||
                    !ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Favorite changed graph or lost state.");
                async Task<Window> ReviewReady(Window picker)
                {
                    Click(Find<Button>(picker,"ObjectScriptLibraryConfirm"));
                    await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview"),
                        "Ready script review did not open.");
                    return objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview");
                }
                var readyReview=await ReviewReady(library);
                var toggle=Find<CheckBox>(readyReview,"ObjectScriptValue0");
                if(toggle.IsChecked!=true)throw new Exception("Ready boolean parameter did not preserve default.");
                toggle.IsChecked=false;
                await Until(()=>Find<Button>(readyReview,"ObjectScriptAttachConfirm").IsEnabled,"Ready boolean value invalid.");
                Click(readyReview.GetVisualDescendants().OfType<Button>().Single(btn=>Equals(btn.Content,EditorLocalization.Get("ObjScriptDefaults"))));
                if(toggle.IsChecked!=true)throw new Exception("Ready boolean reset failed.");
                readyReview.Close(null);
                var readyButton=Find<Button>(objects,"ObjectScriptReadyAttach");
                await Until(()=>readyButton.IsEnabled,"Ready review cancellation did not return.");
                if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Ready parameter review changed graph before confirmation.");
                Click(readyButton);
                await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow"),"Direct ready script shortcut did not reopen.");
                var direct=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow");
                var directFavorites=Find<CheckBox>(direct,"ObjectScriptLibraryFavoritesOnly");
                var directList=Find<ListBox>(direct,"ObjectScriptLibraryList");
                directFavorites.IsChecked=true;
                await Until(()=>directList.Items.Count==1&&directList.SelectedItem is ProjectObjectScriptLibrary.Entry chosen&&chosen.File==selectedBuiltIn.File,
                    "Favorite did not survive reopening direct catalog.");
                Click(Find<Button>(direct,"ObjectScriptLibraryFavorite"));
                await Until(()=>directList.Items.Count==0&&!Find<Button>(direct,"ObjectScriptLibraryConfirm").IsEnabled,
                    "Removing favorite did not refresh list.");
                directFavorites.IsChecked=false;
                Find<TextBox>(direct,"ObjectScriptLibrarySearch").Text="movement-color";
                await Until(()=>Find<ListBox>(direct,"ObjectScriptLibraryList").Items.Count==1&&
                    Find<Button>(direct,"ObjectScriptLibraryConfirm").IsEnabled,"Ready color script unavailable.");
                readyReview=await ReviewReady(direct);
                var color=readyReview.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name?.StartsWith("ObjectScriptValue")==true&&c.Text=="#6CE3AD");
                var preview=Find<Border>(readyReview,color.Name+"Preview");
                color.Text="#BAD";
                await Until(()=>!Find<Button>(readyReview,"ObjectScriptAttachConfirm").IsEnabled,"Invalid tint accepted.");
                color.Text="#F45959";
                await Until(()=>Find<Button>(readyReview,"ObjectScriptAttachConfirm").IsEnabled&&
                    preview.Background is Avalonia.Media.ISolidColorBrush brush&&brush.Color==Avalonia.Media.Color.Parse("#F45959"),
                    "Valid tint or exact preview rejected.");
                Click(Find<Button>(readyReview,"ObjectScriptAttachConfirm"));
                await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Ready color script did not attach.");
                if(!editor.ObjectScriptDocumentForSmoke.Variables.Any(v=>v.DefaultValue?.GetInt32()==0xF45959)||
                    !editor.ObjectScriptDocumentForSmoke.Variables.Any(v=>v.DefaultValue?.GetInt32()==0xFFFFFF))
                    throw new Exception("Ready color input lost exact numeric values.");
                Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
                await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Ready color attachment was not one Undo.");
                objects=await OpenObjects();Select(objects,b.Id);
                var localButton=Find<Button>(objects,"ObjectScriptLibraryAttach");
                await Until(()=>localButton.IsEnabled,"Local library shortcut unavailable.");
                Click(localButton);
                await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow"),"Local library did not reopen.");
                library=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow");
                libraryList=Find<ListBox>(library,"ObjectScriptLibraryList");libraryConfirm=Find<Button>(library,"ObjectScriptLibraryConfirm");
                sourceFilter=Find<ComboBox>(library,"ObjectScriptLibrarySource");
            }
            Find<TextBox>(library,"ObjectScriptLibrarySearch").Text="";
            sourceFilter.SelectedIndex=0;
            await Until(()=>libraryList.Items.Count==3,"Local files lost after browsing built-ins.");
            var eventFilter=Find<ComboBox>(library,"ObjectScriptLibraryEvent");
            var compatibleOnly=Find<CheckBox>(library,"ObjectScriptLibraryCompatible");
            eventFilter.SelectedIndex=(int)GraphRuleRecipeCatalog.EventCategory.Animation;
            await Until(()=>libraryList.Items.Count==0&&!libraryConfirm.IsEnabled,"Animation filter accepted keyboard packages.");
            eventFilter.SelectedIndex=(int)GraphRuleRecipeCatalog.EventCategory.Keyboard;
            compatibleOnly.IsChecked=true;
            await Until(()=>libraryList.Items.Count==2&&libraryConfirm.IsEnabled,"Keyboard availability filter lost valid packages.");
            eventFilter.SelectedIndex=0;
            compatibleOnly.IsChecked=false;
            await Until(()=>libraryList.Items.Count==3,"Reset lost invalid catalog row.");
            Find<TextBox>(library,"ObjectScriptLibrarySearch").Text=Path.GetFileName(corruptPath);
            await Until(()=>libraryList.Items.Count==1&&!libraryConfirm.IsEnabled,"Corrupt source selectable.");
            Find<TextBox>(library,"ObjectScriptLibrarySearch").Text="Independent library toggle";
            await Until(()=>libraryList.Items.Count==1&&libraryConfirm.IsEnabled,"Library search did not return selected script.");
            if(!Find<TextBlock>(library,"ObjectScriptLibraryPreview").Text!.Contains("LocalScore")||
                !ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Preview lost parameter or changed graph.");
            Click(libraryConfirm);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview"),"Attach review unavailable.");
            var attachReview=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview");
            if(!attachReview.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text?.Contains(b.Id.ToString("D"))==true))
                throw new Exception("Exact target UUID not displayed.");
            var key=Find<ComboBox>(attachReview,"ObjectScriptAttachKey");
            var attachConfirm=Find<Button>(attachReview,"ObjectScriptAttachConfirm");
            await Until(()=>key.SelectedIndex>=0&&attachConfirm.IsEnabled,"Free key/attachment unavailable.");
            var secondKey=Find<ComboBox>(attachReview,"ObjectScriptAttachKey1");
            if(secondKey.SelectedItem?.ToString()!=key.SelectedItem?.ToString())throw new Exception("Key pair split.");
            var groupToggle=attachReview.GetVisualDescendants().OfType<Expander>()
                .Single(c=>Equals(c.Header,EditorLocalization.Get("ObjScriptGroup")));
            groupToggle.IsExpanded=true;
            await Until(()=>attachReview.GetVisualDescendants().OfType<ListBox>().Any(c=>c.Name=="ObjectScriptAttachGroup"),"Group target selection unavailable.");
            var groupTargets=Find<ListBox>(attachReview,"ObjectScriptAttachGroup");
            object TargetRow(Guid id)=>groupTargets.Items.Cast<object>().Single(row=>row.ToString()!.Contains(id.ToString("D"),StringComparison.Ordinal));
            groupTargets.SelectedItems!.Add(TargetRow(a.Id));
            var ownerKeyName = "ObjectScriptGroup" + a.Id.ToString("N") + "Key";
            await Until(()=>attachReview.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name==ownerKeyName && c.SelectedIndex>=0)
                && attachConfirm.IsEnabled,"No free key assigned to the original owner.");
            var ownerKey=Find<ComboBox>(attachReview,ownerKeyName);
            if(ownerKey.Items.Cast<object>().Any(item=>item.ToString()==key.SelectedItem?.ToString()) ||
                ownerKey.SelectedItem?.ToString()!=Find<ComboBox>(attachReview,ownerKeyName+"1").SelectedItem?.ToString())
                throw new Exception("Owner key is occupied or press/release pair split.");
            ownerKey.SelectedIndex=-1;
            await Until(()=>!attachConfirm.IsEnabled,"Group review accepted a missing key.");
            groupTargets.SelectedItems!.Clear();groupTargets.SelectedItems.Add(TargetRow(body.Id));
            await Until(()=>attachConfirm.IsEnabled,"Compatible group target was not selectable.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Group preview changed the original graph.");
            groupTargets.SelectedItems!.Clear();
            groupToggle.IsExpanded=false;
            await Until(()=>attachConfirm.IsEnabled,"Canceling additional targets lost single-object review.");
            var field=Find<TextBox>(attachReview,"ObjectScriptValue0");
            field.Text="2147483648";
            await Until(()=>!attachConfirm.IsEnabled,"Overflow accepted.");
            field.Text="23";
            await Until(()=>attachConfirm.IsEnabled,"Valid per-instance override blocked.");
            await Task.Delay(100);CaptureTestWindow(attachReview,"graph-object-script-attach");
            Click(attachConfirm);
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Reviewed attachment did not install.");
            var after=editor.ObjectScriptDocumentForSmoke;
            if(after.Variables.Single(v=>!baseline.Variables.Any(old=>old.Id==v.Id)).DefaultValue?.GetInt32()!=23 ||
                after.Variables.Single(v=>v.Id==localScore).DefaultValue?.GetInt32()!=7)
                throw new Exception("Variable override leaked or was lost.");
            var localCopy=after.Variables.Single(v=>!baseline.Variables.Any(old=>old.Id==v.Id));
            if(after.Nodes.Count(n=>SceneGraphDraft.ReadId(n,"variable_id")==localCopy.Id)!=2)
                throw new Exception("Attached events lost their common variable.");
            if(after.Events.Length!=baseline.Events.Length+2||!after.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetVisible&&
                SceneGraphDraft.ReadId(n,"entity_id")==b.Id)||!File.ReadAllBytes(file).SequenceEqual(bytes))
                throw new Exception("Attachment wrong object or changed independent file.");
            // Select a revised library file containing the same exact source UUIDs and review
            // tracked copies, keeping per-instance values and the original source intact.
            var oldPackage=libraryEntry.Package!;
            var hiddenNode=oldPackage.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetVisible&&!n.Properties["visible"].GetBoolean());
            var revision=oldPackage with{Name="Updated library toggle",Nodes=oldPackage.Nodes.Select(n=>n.Id==hiddenNode.Id?
                n with{Properties=new(n.Properties){["visible"]=System.Text.Json.JsonSerializer.SerializeToElement(true)}}:n).ToArray()};
            await ProjectObjectScriptLibrary.SaveNewAsync(project,revision);
            objects=await OpenObjects();Select(objects,b.Id);
            Click(Find<Button>(objects,"ObjectScriptLibraryUpdate"));
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow"),"Update library unavailable.");
            library=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptLibraryWindow");
            libraryList=Find<ListBox>(library,"ObjectScriptLibraryList");
            libraryConfirm=Find<Button>(library,"ObjectScriptLibraryConfirm");
            await Until(()=>libraryList.Items.Count==4,"Updated source missing from library.");
            Find<TextBox>(library,"ObjectScriptLibrarySearch").Text="Updated library toggle";
            await Until(()=>libraryList.Items.Count==1&&libraryConfirm.IsEnabled,"Updated source not selectable.");
            Click(libraryConfirm);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptUpdateReview"),"Tracked library update review unavailable.");
            var updateReview=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptUpdateReview");
            Click(Find<Button>(updateReview,"ObjectScriptUpdateSafeVisible"));
            var applyUpdate=Find<Button>(updateReview,"ObjectScriptUpdateApply");
            await Until(()=>applyUpdate.IsEnabled,"Exact tracked change not selectable.");
            Click(applyUpdate);
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(after,editor.ObjectScriptDocumentForSmoke),"Tracked update not applied.");
            var updated=editor.ObjectScriptDocumentForSmoke;
            if(updated.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetVisible&&SceneGraphDraft.ReadId(n,"entity_id")==b.Id&&n.Properties["visible"].GetBoolean())!=2||
                updated.Variables.Single(v=>v.Id==localCopy.Id).DefaultValue?.GetInt32()!=23||
                !updated.Nodes.Any(n=>SceneGraphDraft.ReadId(n,"entity_id")==a.Id&&n.NodeTypeId==GraphNodeTypes.SetVisible&&!n.Properties["visible"].GetBoolean()))
                throw new Exception("Tracked library update changed original or instance value.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(after,editor.ObjectScriptDocumentForSmoke),"Library update not one Undo.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Attachment was not one Undo.");
            var libraryPath=Path.Combine(libraryFolder,libraryEntry.File);
            await File.AppendAllTextAsync(libraryPath," ");
            bool stale=false;
            try{await ProjectObjectScriptLibrary.ReadSelectedAsync(project,libraryEntry);}
            catch(InvalidDataException){stale=true;}
            if(!stale||!File.Exists(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,duplicate)))
                throw new Exception("Changed source accepted or duplicate overwritten.");
            objects=await OpenObjects();Select(objects,a.Id);
            Find<TextBox>(objects,"RuleTitle").Text="Ordered rule";
            Find<ComboBox>(objects,"RuleCondition").SelectedIndex=1;
            Click(Find<Button>(objects,"RuleAddThen"));
            Click(Find<Button>(objects,"RuleAddElse"));
            await Until(()=>objects.GetVisualDescendants().OfType<ComboBox>().Count(c=>c.Name=="RuleAction")==3,
                "Rule step cards not visible.");
            var actionCards=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleAction").ToArray();
            actionCards[0].SelectedIndex=1; // hide
            actionCards[1].SelectedIndex=0; // show
            actionCards[2].SelectedIndex=2; // opacity
            Click(objects.GetVisualDescendants().OfType<Button>().Where(c=>c.Name=="RuleStepUp").ElementAt(1));
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),
                "Ordered rule was not created from the editor.");
            var newRule=editor.ObjectScriptDocumentForSmoke;
            var newEntry=newRule.Events.Single(e=>!baseline.Events.Any(old=>old.Id==e.Id)).EntryNodeId;
            var projected=GraphRuleProjection.Read(newRule,newEntry);
            var effects=projected.Select(r=>newRule.Nodes.Single(n=>n.Id==r.Node))
                .Where(n=>n.NodeTypeId is GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity).ToArray();
            if(effects.Length!=3||!effects[0].Properties["visible"].GetBoolean()||
                effects[1].Properties["visible"].GetBoolean()||effects[2].NodeTypeId!=GraphNodeTypes.SetOpacity)
                throw new Exception("Rule editor lost the reordered steps or else branch.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Rule UI creation was not one Undo.");
            // Configure two calls to the same built-in function in the initial object-rule form, without modifying the draft.
            objects=await OpenObjects();Select(objects,a.Id);Find<TextBox>(objects,"RuleTitle").Text="Configured function rule";
            Click(Find<Button>(objects,"RuleAddThen"));
            var cards=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleAction").ToArray();
            var functions=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleFunction").ToArray();
            for(int i=0;i<2;i++)
            {
                cards[i].SelectedItem=cards[i].Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("ObjCall"));
                var search=objects.GetVisualDescendants().OfType<TextBox>().Where(c=>c.Name=="RuleFunctionSearch").ElementAt(i);
                search.Text=EditorLocalization.Get("GraphRecipeSpend");
                await Until(()=>functions[i].Items.Count is >=1 and <=2,"Object function search returned an unfiltered catalog.");
                functions[i].SelectedItem=functions[i].Items.Cast<object>().Single(o=>o.ToString()!.Contains(EditorLocalization.Get("GraphRecipeSpend"),StringComparison.Ordinal));
                if(!objects.GetVisualDescendants().OfType<TextBlock>().Where(c=>c.Name=="RuleFunctionInfo").ElementAt(i).IsEffectivelyVisible)
                    throw new Exception("Object function description unavailable.");
                var configure=objects.GetVisualDescendants().OfType<Button>().Where(b=>b.Name=="RuleConfigureFunction").ElementAt(i);
                await Until(()=>configure.IsEffectivelyVisible&&configure.IsEnabled,"Rule function configure unavailable.");Click(configure);
                Window? settings=null;
                await Until(()=>{settings=objects.OwnedWindows.SingleOrDefault(w=>w.IsVisible&&w.Name=="GraphReadyFunctionWindow");return settings is not null;},"Rule function setup missing.");
                Find<TextBox>(settings!,"GraphReadyInputValue0").Text="9";Find<TextBox>(settings!,"GraphReadyInputValue1").Text=(i+1).ToString();
                if(i==1)
                {
                    var mode=Find<ComboBox>(settings!,"GraphReadyInputMode0");
                    mode.SelectedItem=mode.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Rule result 0",StringComparison.Ordinal));
                }
                Find<ComboBox>(settings!,"GraphReadyOutputMode0").SelectedIndex=1;
                Find<TextBox>(settings!,"GraphReadyOutputName0").Text="Rule result "+i;
                await Until(()=>Find<Button>(settings!,"GraphReadyApply").IsEnabled,"Configured rule function unavailable.");Click(Find<Button>(settings!,"GraphReadyApply"));
                await Until(()=>!settings!.IsVisible,"Rule function setup did not close.");await Task.Delay(50);
                var picked=functions[i].SelectedItem;
                search.Text="unmatched-4f4b-unique";
                await Until(()=>functions[i].Items.Count==1,"Search failed to retain only the configured choice.");
                if(!ReferenceEquals(picked,functions[i].SelectedItem)||!objects.GetVisualDescendants().OfType<TextBlock>()
                    .Where(c=>c.Name=="RuleFunctionConfiguration").ElementAt(i).Text!.Contains("Rule result "+i,StringComparison.Ordinal))
                    throw new Exception("Filtering removed the exact configured choice or result.");
                search.Text="";
                if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Rule setup modified graph before confirmation.");
            }
            // A ready result can also drive a visual parameter directly; no extra hand-written graph is required.
            Click(Find<Button>(objects,"RuleAddThen"));
            var effect=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleAction").ElementAt(2);
            effect.SelectedItem=effect.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("GraphSetLightIntensity"));
            var effectSource=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleOperand").ElementAt(2);
            effectSource.SelectedItem=effectSource.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Rule result 1",StringComparison.Ordinal));
            Click(Find<Button>(objects,"RuleAddThen"));
            var mirror=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleAction").ElementAt(3);
            mirror.SelectedItem=mirror.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("GraphSetMirror"));
            var modePicker=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleEffectMode").ElementAt(3);
            if(modePicker.Items.Count!=4||!modePicker.IsEffectivelyVisible)throw new Exception("Reflection mode picker unavailable.");
            modePicker.SelectedIndex=3;
            Click(Find<Button>(objects,"RuleAddThen"));
            var move=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleAction").ElementAt(4);
            move.SelectedItem=move.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("GraphTranslate"));
            var xSource=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleOperand").ElementAt(4);
            xSource.SelectedItem=xSource.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Rule result 1",StringComparison.Ordinal));
            var yValue=objects.GetVisualDescendants().OfType<TextBox>().Where(c=>c.Name=="RuleSecondaryValue").ElementAt(4);
            if(!yValue.IsEffectivelyVisible)throw new Exception("Second axis unavailable.");
            yValue.Text="-20";

            // Rename the producer's result without changing its identity or the dependent card.
            Click(objects.GetVisualDescendants().OfType<Button>().First(b=>b.Name=="RuleConfigureFunction"));
            Window? rename=null;
            await Until(()=>{rename=objects.OwnedWindows.SingleOrDefault(w=>w.IsVisible&&w.Name=="GraphReadyFunctionWindow");return rename is not null;},"Producer settings missing.");
            Find<TextBox>(rename!,"GraphReadyOutputName0").Text="Rule result renamed";
            Click(Find<Button>(rename!,"GraphReadyApply"));await Until(()=>!rename!.IsVisible,"Producer rename did not close.");
            await Until(()=>objects.GetVisualDescendants().OfType<TextBlock>().Count(c=>c.Name=="RuleFunctionConfiguration"&&c.Text!.Contains("Rule result renamed"))==2,"Dependent preview did not follow rename.");
            // A reordered dependency is explicitly invalid; it cannot bind to a different variable or publish a partial rule.
            Click(objects.GetVisualDescendants().OfType<Button>().Where(b=>b.Name=="RuleStepUp").ElementAt(1));
            await Until(()=>objects.GetVisualDescendants().OfType<TextBlock>().Any(c=>c.Name=="RuleFunctionConfiguration"&&c.Text==EditorLocalization.Get("RulePendingUnavailable")),"Invalid order not visible.");
            Click(Find<Button>(objects,"RuleCreate"));
            if(!objects.IsVisible||!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Invalid order changed rule.");
            Click(objects.GetVisualDescendants().OfType<Button>().First(b=>b.Name=="RuleStepDown"));
            await Until(()=>objects.GetVisualDescendants().OfType<TextBlock>().Count(c=>c.Name=="RuleFunctionConfiguration"&&c.Text!.Contains("Rule result renamed"))==2,"Restored order did not restore preview.");
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Configured function rule was not created.");
            var callRule=editor.ObjectScriptDocumentForSmoke;
            var definition=new SceneGraphDraft(callRule,[]).LocalFunctions().Single(f=>f.Name==EditorLocalization.Get("GraphRecipeSpend"));
            var calls=callRule.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(n,"function_id")==definition.Id).ToArray();
            if(callRule.Functions.Length!=baseline.Functions.Length+1||calls.Length!=2||
                !calls.Select(n=>SceneGraphDraft.ReadCallBinding(n,"inputs",definition.Inputs[1].Id).GetInt32()).SequenceEqual(new[]{1,2})||
                !calls.Select(n=>SceneGraphDraft.ReadCallBinding(n,"outputs",definition.Outputs[0].Id).GetGuid()).SequenceEqual(
                    callRule.Variables.Where(v=>v.Name.StartsWith("Rule result ",StringComparison.Ordinal)).Select(v=>v.Id))||
                SceneGraphDraft.ReadCallBinding(calls[1],"inputs",definition.Inputs[0].Id).GetGuid()!=callRule.Variables.Single(v=>v.Name=="Rule result renamed").Id)
                throw new Exception("Rule function definition reuse or exact bindings failed.");
            var lightNode=callRule.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetLightIntensity);
            var mirrorNode=callRule.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetMirror);
            var moveNode=callRule.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Translate2D);
            if(SceneGraphDraft.ReadId(lightNode,"entity_id")!=a.Id||SceneGraphDraft.ReadId(lightNode,"operand_variable_id")!=callRule.Variables.Single(v=>v.Name=="Rule result 1").Id||
                SceneGraphDraft.ReadId(mirrorNode,"entity_id")!=a.Id||mirrorNode.Properties["mode"].GetInt32()!=3||
                SceneGraphDraft.ReadId(moveNode,"entity_id")!=a.Id||SceneGraphDraft.ReadId(moveNode,"operand_variable_id")!=callRule.Variables.Single(v=>v.Name=="Rule result 1").Id||moveNode.Properties["y"].GetInt32()!=-20)
                throw new Exception("Contextual effects lost exact target, result or mode.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Configured rule import, calls and results were not one undo.");
            objects=await OpenObjects();Select(objects,a.Id);Find<TextBox>(objects,"RuleTitle").Text="Delayed visibility";
            var timer=Find<ComboBox>(objects,"RuleEvent");
            timer.SelectedItem=timer.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("GraphTimer"));
            var ticks=Find<TextBox>(objects,"RuleTimerTicks");var repeat=Find<CheckBox>(objects,"RuleTimerRepeat");
            await Until(()=>ticks.IsEffectivelyVisible&&repeat.IsEffectivelyVisible,"Timer fields unavailable.");
            ticks.Text="0";Click(Find<Button>(objects,"RuleCreate"));
            if(!objects.IsVisible||!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Invalid UI timer changed graph.");
            ticks.Text="120";repeat.IsChecked=false;Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Timer rule not created.");
            var timerDoc=editor.ObjectScriptDocumentForSmoke;
            var timerNode=timerDoc.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Timer);
            if(timerNode.Properties["interval_ticks"].GetInt32()!=120||timerNode.Properties["repeat"].GetBoolean())
                throw new Exception("Timer form lost interval or mode.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Timer rule not one Undo.");
            objects=await OpenObjects();Select(objects,body.Id);Find<TextBox>(objects,"RuleTitle").Text="Physical rule";
            var physical=Find<ComboBox>(objects,"RuleAction");
            if(physical.Items.Cast<object>().Any(o=>o.ToString()==EditorLocalization.Get("GraphTranslate")))
                throw new Exception("Free transform is offered on a physical body.");
            physical.SelectedItem=physical.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("GraphVelocity"));
            var xOperand=Find<ComboBox>(objects,"RuleOperand");
            xOperand.SelectedItem=xOperand.Items.Cast<object>().Single(o=>o.ToString()!.Contains("LocalScore",StringComparison.Ordinal));
            Find<TextBox>(objects,"RuleSecondaryValue").Text="-12";
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Physical rule not created.");
            var physicalDoc=editor.ObjectScriptDocumentForSmoke;
            var physicalNode=physicalDoc.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetVelocity2D);
            if(SceneGraphDraft.ReadId(physicalNode,"entity_id")!=body.Id||SceneGraphDraft.ReadId(physicalNode,"operand_variable_id")!=localScore||
                physicalNode.Properties["y_tenths"].GetInt32()!=-12)throw new Exception("Physical card lost exact body or axis.");
            objects=await OpenObjects();Select(objects,body.Id);
            var physicalRefs=Find<ListBox>(objects,"ObjectScriptsReferences");
            physicalRefs.SelectedItem=physicalRefs.Items.Cast<object>().Single(o=>o.ToString()!.Contains(physicalNode.Id.ToString("N")[..8],StringComparison.Ordinal));
            Click(objects.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphFindGo"))));
            await Until(()=>!objects.IsVisible&&editor.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name=="PhysicsOperandInput"&&c.IsEffectivelyVisible),"Physical action navigation unavailable.");
            var fieldSource=Find<ComboBox>(editor,"PhysicsOperandInput");
            if(!fieldSource.SelectedItem!.ToString()!.Contains("LocalScore",StringComparison.Ordinal))
                throw new Exception("Physics graph inspector lost variable binding.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Physical rule not one Undo.");
            objects=await OpenObjects();Select(objects,a.Id);Find<TextBox>(objects,"RuleTitle").Text="Any condition";
            var condition=Find<ComboBox>(objects,"RuleCondition");
            condition.SelectedItem=condition.Items.Cast<object>().Single(o=>o.ToString()=="LocalScore");
            var rhs=Find<ComboBox>(objects,"RuleConditionOperand");
            rhs.SelectedItem=rhs.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Unrelated counter",StringComparison.Ordinal));
            Click(Find<Button>(objects,"RuleAddCondition"));
            var more=Find<ComboBox>(objects,"RuleExtraConditionLeft");
            more.SelectedItem=more.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Unrelated counter",StringComparison.Ordinal));
            Find<TextBox>(objects,"RuleExtraConditionValue").Text="4";
            Find<ComboBox>(objects,"RuleConditionJoin").SelectedIndex=1;
            Click(Find<Button>(objects,"RuleAddElse"));
            var elseAction=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleAction").ElementAt(1);
            elseAction.SelectedIndex=1;
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Compound rule not created.");
            var compound=editor.ObjectScriptDocumentForSmoke;
            var branches=compound.Nodes.Where(n=>GraphNodeTypes.IsBranch(n.NodeTypeId)&&!baseline.Nodes.Any(old=>old.Id==n.Id)).ToArray();
            if(branches.Length!=2||SceneGraphDraft.ReadId(branches[0],"variable_id")!=localScore||
                SceneGraphDraft.ReadId(branches[0],"operand_variable_id")!=b.Id||
                compound.Connections.Single(e=>e.FromNodeId==branches[0].Id&&e.FromPortId=="false").ToNodeId!=branches[1].Id||
                compound.Connections.Single(e=>e.FromNodeId==branches[0].Id&&e.FromPortId=="true").ToNodeId!=
                compound.Connections.Single(e=>e.FromNodeId==branches[1].Id&&e.FromPortId=="true").ToNodeId)
                throw new Exception("Compound UI lost exact operand or ANY short circuit.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Compound rule not one Undo.");
            objects=await OpenObjects();Select(objects,a.Id);Find<TextBox>(objects,"RuleTitle").Text="Read pose";
            var readAction=Find<ComboBox>(objects,"RuleAction");
            if(readAction.Items.Cast<object>().Any(o=>o.ToString()==EditorLocalization.Get("GraphAnimationRead")))
                throw new Exception("Non-animated object offered animation read.");
            readAction.SelectedItem=readAction.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("GraphPoseRead"));
            var readFields=Find<ComboBox>(objects,"RuleReadField");
            readFields.SelectedItem=readFields.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("GraphPoseX"));
            var readResult=Find<TextBox>(objects,"RuleReadResultName");readResult.Text="Live position";
            Click(Find<Button>(objects,"RuleAddThen"));
            var apply=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleAction").ElementAt(1);
            apply.SelectedItem=apply.Items.Cast<object>().SingleOrDefault(o=>o.ToString()==EditorLocalization.Get("GraphSetOpacity"))
                ??throw new Exception("Opacity action unavailable: "+string.Join(" | ",apply.Items.Cast<object>()));
            var readSource=objects.GetVisualDescendants().OfType<ComboBox>().Where(c=>c.Name=="RuleOperand").ElementAt(1);
            readSource.SelectedItem=readSource.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Live position",StringComparison.Ordinal));
            readResult.Text="Renamed live position";
            await Until(()=>readSource.SelectedItem!.ToString()!.Contains("Renamed live position",StringComparison.Ordinal),"Read result rename lost binding.");
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Snapshot rule not created.");
            var readDocument=editor.ObjectScriptDocumentForSmoke;var readVariable=readDocument.Variables.Single(v=>v.Name=="Renamed live position");
            var poseRead=readDocument.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.ReadTransform2D);
            var applyRead=readDocument.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetOpacity&&!baseline.Nodes.Any(old=>old.Id==n.Id));
            if(SceneGraphDraft.ReadId(poseRead,"entity_id")!=a.Id||SceneGraphDraft.ReadId(poseRead,"variable_id")!=readVariable.Id||
                SceneGraphDraft.ReadValue(poseRead,"source")!="position_x"||SceneGraphDraft.ReadId(applyRead,"operand_variable_id")!=readVariable.Id)
                throw new Exception("Read UI lost exact source or pending result UUID.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Snapshot creation not one Undo.");
            objects=await OpenObjects();Select(objects,a.Id);Find<TextBox>(objects,"RuleTitle").Text="Player movement start";
            var movement=Find<ComboBox>(objects,"RuleEvent");
            movement.SelectedItem=movement.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("GraphMovementStart"));
            if(!objects.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==EditorLocalization.Get("RulePlayerMovementHelp")&&t.IsEffectivelyVisible))
                throw new Exception("Global player movement scope was not visible.");
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Movement rule not created.");
            var movementDoc=editor.ObjectScriptDocumentForSmoke;
            if(movementDoc.Events.Count(e=>e.EventTypeId==GraphNodeTypes.MovementStart)!=1||
                !movementDoc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetVisible&&SceneGraphDraft.ReadId(n,"entity_id")==a.Id&&!baseline.Nodes.Any(old=>old.Id==n.Id)))
                throw new Exception("Movement UI lost selected target.");
            objects=await OpenObjects();Select(objects,b.Id);
            if(!Find<ComboBox>(objects,"RuleEvent").Items.Cast<object>().Any(o=>o.ToString()==EditorLocalization.Get("GraphMovementStart")))
                throw new Exception("Independent movement event unavailable on a second object.");
            objects.Close();await Until(()=>!objects.IsVisible,"Movement review did not close.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Movement rule not one Undo.");

        }
        finally{editor.Close(false);await opened;}
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=asset.Digest)
            throw new Exception("Object package review wrote saved scene graph.");
    }

    /// <summary>Exercise the actual graph compiler, target remapping and undo boundaries.</summary>
    private static void VerifyObjectEventBranches()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        var graph = SceneGraphDraft.Create("Objects", [a,b], sceneEntities: [a,b]);
        var value = graph.AddVariable("Count", 3);
        var branch = graph.CreateObjectBranch(a, "Вход", GraphNodeTypes.TriggerEnter, "",
            GraphNodeTypes.SetVisible, 0, false, value, GraphNodeTypes.BranchIntGe, 2, null);
        var before = graph.Document;
        var copy = graph.CopyObjectBranch(branch, a, b, "", "Копия");
        graph.Compile();
        if (copy == branch || graph.NodeNote(copy) != "Копия" ||
            graph.Document.Nodes.Count(n => n.NodeTypeId == GraphNodeTypes.SetVisible &&
                SceneGraphDraft.ReadId(n,"entity_id") == b) != 1 ||
            graph.Document.Nodes.Count(n => n.NodeTypeId == GraphNodeTypes.BranchIntGe &&
                SceneGraphDraft.ReadId(n,"variable_id") == value) != 2)
            throw new Exception("Object graph binding mismatch");
        graph.Undo(false);
        if (graph.Find(copy) is not null || graph.Document.Nodes.Length != before.Nodes.Length ||
            !graph.ObjectEventAvailable(b,GraphNodeTypes.TriggerEnter))
            throw new Exception("Object graph copy was not one undo step");
        graph.Undo(true);
        graph.Compile();
        VerifyObjectVisualRuleActions();
        VerifyObjectTimerRules();
        VerifyObjectPhysicsRules();
        VerifyCompoundObjectConditions();
        VerifyObjectSnapshotRules();
        VerifyMovementRuleEvents();
        VerifySharedInputEvents();
        VerifyObjectAnimationRuleEvents();
        VerifyObjectPairRuleEvents();
        VerifyPortablePairBindings();
        VerifyPortableAnimationBindings();
        VerifyObjectRuleRecipes();
        VerifyAnimationRuleRecipes();
        VerifyParameterRuleRecipes();
        VerifyExplicitObjectRuleOwnership();
        VerifyPortableParameterWatchers();
    }

    /// <summary>Each catalogue recipe compiles into an ordinary rule and dispatches to the exact selected object.</summary>
    private static void VerifyObjectRuleRecipes()
    {
        Guid a=Guid.NewGuid(),plain=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Recipes",[a],sceneEntities:[a,plain],sceneAnimations:[a],
            sceneLights:[a],sceneEmitters:[a],dynamicBodies:[a],angularBodies:[a],transformTargets:[a]);
        var before=graph.Document;
        var catalogue=GraphRuleRecipeCatalog.All().Where(r=>r.Parameter==GraphRuleRecipeCatalog.ParameterUse.None&&r.Animation==GraphRuleRecipeCatalog.AnimationUse.None&&!SceneGraphDraft.IsContactEvent(r.Event)).ToArray();
        if(catalogue.Length!=42||GraphRuleRecipeCatalog.All().Count!=88||catalogue.Select(r=>r.Id).Distinct().Count()!=catalogue.Length||
            GraphRuleRecipeCatalog.Compatible(graph,a).Length!=catalogue.Length||
            GraphRuleRecipeCatalog.Compatible(graph,plain).Any(r=>r.Id is not ("DelayedHide" or "DelayedShow" or "KeyReveal" or "KeyHide" or "KeyGhost" or "ReleaseOpaque" or "KeyMirror" or "KeyFocus" or "KeyTint" or "ReleaseTint" or "MoveCamera" or "MoveTint" or "StopClearTint")))
            throw new Exception("Recipe compatibility catalogue differs.");
        var allMechanics=GraphMechanicRecipeCatalog.All();
        if(allMechanics.Length!=45||allMechanics.Select(m=>m.Id).Distinct().Count()!=45||
            allMechanics.Any(m=>Enum.GetValues<GraphRuleRecipeCatalog.EventCategory>().Skip(1).Count(c=>GraphMechanicRecipeCatalog.Matches(m,c))!=1))
            throw new Exception("Mechanic categories or catalogue differ.");
        foreach(var mechanic in GraphMechanicRecipeCatalog.Compatible(graph,a))
        {
            string key=GraphMechanicRecipeCatalog.FreeKeys(graph,a,mechanic).FirstOrDefault()??"";
            int valueX=mechanic.Values switch{GraphMechanicRecipeCatalog.Settings.Mirror=>3,GraphMechanicRecipeCatalog.Settings.Scale=>130,GraphMechanicRecipeCatalog.Settings.AngularSpeed=>-20,_=>mechanic.DefaultX};
            int velocityY=mechanic.Values switch{GraphMechanicRecipeCatalog.Settings.Velocity=>-7,GraphMechanicRecipeCatalog.Settings.Mirror=>2,
                GraphMechanicRecipeCatalog.Settings.Scale=>80,GraphMechanicRecipeCatalog.Settings.AngularSpeed=>15,_=>mechanic.DefaultY};
            var prepared=graph.PrepareMechanic(a,mechanic.Id,key,valueX,velocityY);
            if(!ReferenceEquals(before,graph.Document)||prepared.Candidate.Events.Length!=before.Events.Length+2)
                throw new Exception("Mechanic preview changed graph or missed an event.");
            graph.ApplyMechanic(prepared);
            var pair=graph.Compile().Instantiate();pair.Start();
            var first=mechanic.First switch
            {
                GraphNodeTypes.KeyDown=>pair.KeyChanged(key,true,GraphCompiler.MaxNodes).Commands,
                GraphNodeTypes.TriggerEnter=>pair.Enter(a).Commands,
                _=>pair.MovementChanged(true,GraphCompiler.MaxNodes).Commands
            };
            var second=mechanic.Second switch
            {
                GraphNodeTypes.KeyUp=>pair.KeyChanged(key,false,GraphCompiler.MaxNodes).Commands,
                GraphNodeTypes.TriggerExit=>pair.Exit(a).Commands,
                _=>pair.MovementChanged(false,GraphCompiler.MaxNodes).Commands
            };
            var steps=GraphMechanicRecipeCatalog.Actions(mechanic,valueX,velocityY);
            if(first.Length!=steps.First.Length||second.Length!=steps.Second.Length||first.Concat(second).Any(c=>c.EntityId!=a)||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.Tint&&
                (first.Single().Kind!=GraphGameCommandKind.SetTint||second.Single().Kind!=GraphGameCommandKind.SetTint||
                 first.Single().Value!=mechanic.DefaultX||second.Single().Value!=mechanic.DefaultY))||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.Opacity&&
                (first.Single().Kind!=GraphGameCommandKind.SetOpacity||second.Single().Kind!=GraphGameCommandKind.SetOpacity||
                 first.Single().Value!=mechanic.DefaultX||second.Single().Value!=mechanic.DefaultY))||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.Mirror&&
                (first.Single().Kind!=GraphGameCommandKind.SetMirror||second.Single().Kind!=GraphGameCommandKind.SetMirror||
                 first.Single().Value!=3||second.Single().Value!=2))||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.Scale&&
                (first.Single().Kind!=GraphGameCommandKind.SetScale2D||second.Single().Kind!=GraphGameCommandKind.SetScale2D||
                 first.Single().Value!=130||first.Single().SecondaryValue!=130||second.Single().Value!=80||second.Single().SecondaryValue!=80))||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.AngularSpeed&&
                (first.Single().Kind!=GraphGameCommandKind.SetAngularVelocity2D||second.Single().Kind!=GraphGameCommandKind.SetAngularVelocity2D||
                 first.Single().Value!=-20||second.Single().Value!=15))||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.Velocity&&
                (first.Single().Kind!=GraphGameCommandKind.SetVelocity2D||second.Single().Kind!=GraphGameCommandKind.SetVelocity2D||
                 first.Single().Value!=mechanic.DefaultX||first.Single().SecondaryValue!=velocityY||
                 second.Single().Value!=0||second.Single().SecondaryValue!=0)))
                throw new Exception("Paired mechanic dispatch differs: "+mechanic.Id);
            var portable=graph.ExportObjectScript(prepared.First,a,mechanic.Title,[prepared.Second]);
            if(portable.Events.Length!=2)throw new Exception("Mechanic not reusable as a two-event script.");
            graph.Undo(false);if(!ReferenceEquals(before,graph.Document))throw new Exception("Mechanic was not one Undo.");
        }
        foreach(var recipe in catalogue)
        {
            if(!Enum.GetValues<GraphRuleRecipeCatalog.Category>().Skip(1).Any(c=>GraphRuleRecipeCatalog.Matches(recipe,c))||
                Enum.GetValues<GraphRuleRecipeCatalog.EventCategory>().Skip(1).Count(c=>GraphRuleRecipeCatalog.Matches(recipe,c))!=1)
                throw new Exception("Recipe missing category or exact event classification: "+recipe.Id);
            var entry=graph.CreateObjectRule(a,recipe.Title,recipe.Event,"K",recipe.Actions,[],null,"",0,
                timerTicks:recipe.Ticks,timerRepeat:recipe.Repeat);
            var instance=graph.Compile().Instantiate();instance.Start();
            GraphGameCommand[] commands=[];
            switch(recipe.Event)
            {
                case GraphNodeTypes.TriggerEnter:commands=instance.Enter(a).Commands;break;
                case GraphNodeTypes.TriggerExit:commands=instance.Exit(a).Commands;break;
                case GraphNodeTypes.KeyDown:commands=instance.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands;break;
                case GraphNodeTypes.KeyUp:instance.KeyChanged("K",true,GraphCompiler.MaxNodes);commands=instance.KeyChanged("K",false,GraphCompiler.MaxNodes).Commands;break;
                case GraphNodeTypes.MovementStart:commands=instance.MovementChanged(true,GraphCompiler.MaxNodes).Commands;break;
                case GraphNodeTypes.MovementStop:commands=instance.MovementChanged(false,GraphCompiler.MaxNodes).Commands;break;
                case GraphNodeTypes.Timer:
                    for(int i=1;i<=recipe.Ticks;i++)
                    {
                        commands=instance.AdvanceTimerTick().SelectMany(id=>instance.FireTimer(id,GraphCompiler.MaxNodes).Commands).ToArray();
                        if(i<recipe.Ticks&&commands.Length!=0)throw new Exception("Premature recipe timer.");
                    }
                    break;
            }
            if(commands.Length!=recipe.Actions.Count||commands.Any(c=>c.EntityId!=a))
                throw new Exception("Recipe dispatch differs for "+recipe.Id);
            var actual=GraphRuleProjection.Read(graph.Document,entry).Select(r=>graph.Find(r.Node)!.NodeTypeId).ToArray();
            if(!recipe.Actions.Select(a=>a.Type).SequenceEqual(actual.Where(t=>recipe.Actions.Any(a=>a.Type==t))))
                throw new Exception("Recipe action order differs for "+recipe.Id);
            if(recipe.Event is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.MovementStart or GraphNodeTypes.MovementStop)
            {
                if(GraphRuleRecipeCatalog.Compatible(graph,a).Any(r=>r.Event==recipe.Event))
                    throw new Exception("Already used event exposed in recipes.");
            }
            graph.Undo(false);if(!ReferenceEquals(before,graph.Document))throw new Exception("Recipe not one Undo.");
        }
    }

    /// <summary>Ready animated rules bind exact event and action slots and create ordinary executable nodes.</summary>
    private static void VerifyAnimationRuleRecipes()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),clip=Guid.NewGuid(),nextClip=Guid.NewGuid(),foreignClip=Guid.NewGuid(),marker=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Animated recipes",[a],sceneEntities:[a,b],sceneAnimations:[a,b],
            sceneEmitters:[a],sceneLights:[a],animationClips:new Dictionary<Guid,IReadOnlySet<Guid>>
            {{a,new HashSet<Guid>{clip,nextClip}},{b,new HashSet<Guid>{foreignClip}}},
            animationMarkers:new Dictionary<Guid,IReadOnlySet<Guid>>{{a,new HashSet<Guid>{marker}}});
        var before=graph.Document;
        var recipes=GraphRuleRecipeCatalog.All().Where(r=>r.Animation!=GraphRuleRecipeCatalog.AnimationUse.None).ToArray();
        if(recipes.Length!=11||recipes.Any(r=>!GraphRuleRecipeCatalog.Compatible(graph,a).Any(x=>x.Id==r.Id))||
            GraphRuleRecipeCatalog.Compatible(graph,b).Any(r=>r.Id is "FinishNext" or "MarkerSound" or "MarkerBurst" or "MarkerLight" or "TriggerClip"))
            throw new Exception("Animation recipe compatibility differs.");
        foreach(var recipe in recipes)
        {
            Guid? eventId=recipe.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Event)?
                recipe.Event==GraphNodeTypes.AnimationCompleted?clip:marker:null;
            Guid? actionClip=recipe.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Clip)?nextClip:null;
            try
            {
                GraphRuleRecipeCatalog.Bind(graph,a,recipe,null,eventId.HasValue?foreignClip:null,actionClip.HasValue?foreignClip:null);
                throw new Exception("Foreign animation recipe slot accepted.");
            }
            catch(InvalidOperationException){}
            var filled=GraphRuleRecipeCatalog.Bind(graph,a,recipe,null,eventId,actionClip);
            if(filled.AnimationEvent!=eventId)throw new Exception("Animation event slot lost.");
            var entry=graph.CreateObjectRule(a,recipe.Title,recipe.Event,"K",filled.Actions,filled.Otherwise,null,"",0,
                timerTicks:recipe.Ticks,timerRepeat:recipe.Repeat,animationEventId:filled.AnimationEvent);
            var world=graph.Compile().Instantiate();world.Start();
            var commands=recipe.Event switch
            {
                GraphNodeTypes.TriggerEnter=>world.Enter(a).Commands,
                GraphNodeTypes.KeyDown=>world.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands,
                GraphNodeTypes.MovementStart=>world.MovementChanged(true,GraphCompiler.MaxNodes).Commands,
                GraphNodeTypes.MovementStop=>world.MovementChanged(false,GraphCompiler.MaxNodes).Commands,
                GraphNodeTypes.AnimationCompleted=>world.AnimationCompleted(a,clip,GraphCompiler.MaxNodes).Commands,
                GraphNodeTypes.AnimationMarker=>world.AnimationMarker(a,marker,GraphCompiler.MaxNodes).Commands,
                _=>throw new Exception("Unexpected animation recipe event.")
            };
            if(commands.Length!=1||commands[0].EntityId!=a||actionClip.HasValue&&
                (commands[0].Kind!=GraphGameCommandKind.SelectAnimation||commands[0].AnimationClipId!=actionClip))
                throw new Exception("Animation recipe dispatch differs for "+recipe.Id);
            var package=graph.ExportObjectScript(entry,a,recipe.Title);
            if(package.Metadata?.GetProperty(GraphObjectScriptPackageFile.VersionKey).GetInt32()!=5)
                throw new Exception("Animation recipe not portable.");
            graph.Undo(false);if(!ReferenceEquals(before,graph.Document))throw new Exception("Animation recipe not one Undo.");
        }
    }

    /// <summary>Ready parameter recipes bind an exact owned declaration, respect boundaries and fire real watcher branches.</summary>
    private static void VerifyParameterRuleRecipes()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid();
        var recipes=GraphRuleRecipeCatalog.All().Where(r=>r.Parameter!=GraphRuleRecipeCatalog.ParameterUse.None).ToArray();
        if(recipes.Length!=20)throw new Exception("Parameter recipe catalogue size.");
        foreach(var recipe in recipes)
        {
            var graph=SceneGraphDraft.Create("Parameter recipes",[a],sceneEntities:[a,b],sceneLights:[a],sceneAnimations:[a],sceneEmitters:[a],dynamicBodies:[a],angularBodies:[a],transformTargets:[a]);
            var num=graph.SaveObjectParameter(a,"A","Charge",3,minimum:2,maximum:4);
            var flag=graph.SaveObjectParameter(a,"A","Active",0,toggle:true);
            var other=graph.SaveObjectParameter(b,"B","Charge",3,minimum:2,maximum:4);
            var shared=graph.AddVariable("Global",5);
            Guid chosen=recipe.Parameter==GraphRuleRecipeCatalog.ParameterUse.Toggle?flag:num;
            var before=graph.Document;
            if(!GraphRuleRecipeCatalog.Compatible(graph,a).Any(r=>r.Id==recipe.Id)||
                GraphRuleRecipeCatalog.Parameters(graph,a,recipe).Single().Key!=chosen||
                GraphRuleRecipeCatalog.Compatible(graph,b).Any(r=>r.Id is "ParameterLight" or "ParameterLightRadius" or "ParameterLightCone" or "ParameterLightColor" or "ParameterLightTint" or "ParameterLightSwitch" or "ParameterAnimation" or "ParameterParticles" or "SwitchVisibility" or "ParameterRotation" or "ParameterScale" or "ParameterAngularSpeed"))
                throw new Exception("Exact parameter compatibility broken for "+recipe.Id);
            foreach(var bad in new[]{other,shared})
            {
                try{GraphRuleRecipeCatalog.Bind(graph,a,recipe,bad);throw new Exception("Foreign recipe parameter accepted.");}
                catch(InvalidOperationException){}
            }
            var filled=GraphRuleRecipeCatalog.Bind(graph,a,recipe,chosen);
            if(recipe.Watch)
            {
                var defaults=GraphRuleRecipeCatalog.ParameterDefaults(recipe);
                if(defaults.Initial<defaults.Minimum||defaults.Initial>defaults.Maximum)
                    throw new Exception("Invalid suggested parameter bounds: "+recipe.Id);
                var prepared=graph.PrepareParameterRecipe(a,"A",recipe,new("New value",defaults.Initial,defaults.Minimum,defaults.Maximum,"",1,true));
                if(prepared.Prepared is not { } exact||!ReferenceEquals(before,graph.Document)||
                    SceneGraphDraft.ParameterOwners(exact.Candidate)[exact.Parameter] is not { } parameter||
                    parameter.Minimum!=defaults.Minimum||parameter.Maximum!=defaults.Maximum||
                    graph.ExportPreparedParameterRecipe(exact,recipe.Title).Events.Length!=1)
                    throw new Exception("Suggested watcher is not independently reusable: "+recipe.Id);
            }
            if(!ReferenceEquals(before,graph.Document))throw new Exception("Recipe preview mutated graph.");
            var entry=graph.CreateObjectRule(a,recipe.Title,recipe.Event,"K",filled.Actions,filled.Otherwise,
                filled.Condition?.Variable,filled.Condition?.Comparison??"",filled.Condition?.Value??0,
                watchVariable:filled.WatchVariable,watchDirection:filled.WatchDirection,timerTicks:recipe.Ticks,timerRepeat:recipe.Repeat);
            var authored=graph.Document;
            if(filled.WatchVariable.HasValue)
                graph.CreateObjectRule(a,"Change watched parameter",GraphNodeTypes.KeyDown,"J",
                    [new(GraphNodeTypes.SetInt,chosen==flag?1:4,Destination:chosen,Toggle:chosen==flag)],[],null,"",0);
            var instance=graph.Compile().Instantiate();instance.Start();
            GraphGameCommand[] Tick()=>instance.AdvanceTimerTick().SelectMany(id=>instance.FireTimer(id,GraphCompiler.MaxNodes).Commands).ToArray();
            if(filled.WatchVariable.HasValue)
            {
                if(Tick().Length!=0)throw new Exception("Initial watcher value incorrectly fired.");
                instance.KeyChanged("J",true,GraphCompiler.MaxNodes);
                var command=Tick().Single();
                var (expected,value)=recipe.Id switch
                {
                    "ParameterOpacity"=>(GraphGameCommandKind.SetOpacity,4),
                    "ParameterLight"=>(GraphGameCommandKind.SetLightIntensity,4),
                    "ParameterMirror"=>(GraphGameCommandKind.SetMirror,3),
                    "ParameterTint"=>(GraphGameCommandKind.SetTint,4),
                    "ParameterLightRadius"=>(GraphGameCommandKind.SetLightRadius,16),
                    "ParameterLightCone"=>(GraphGameCommandKind.SetLightCone,10),
                    "ParameterLightColor"=>(GraphGameCommandKind.SetLightColor,4),
                    "ParameterLightTint"=>(GraphGameCommandKind.SetLightTint,4),
                    "ParameterParticles"=>(GraphGameCommandKind.ParticleBurst,4),
                    "ParameterRotation"=>(GraphGameCommandKind.SetRotation2D,4),
                    "ParameterScale"=>(GraphGameCommandKind.SetScale2D,4),
                    "ParameterAngularSpeed"=>(GraphGameCommandKind.SetAngularVelocity2D,4),
                    "ParameterAnimation"=>(GraphGameCommandKind.ControlAnimation,(int)GraphAnimationAction.Resume),
                    "ParameterLightSwitch"=>(GraphGameCommandKind.SetLightIntensity,100),
                    "ParameterVisibility"=>(GraphGameCommandKind.SetVisible,0),
                    _=>throw new Exception("Unexpected watcher: "+recipe.Id)
                };
                if(command.Kind!=expected||command.EntityId!=a||
                    (expected==GraphGameCommandKind.SetVisible?!command.Visible:command.Value!=value)||
                    (recipe.Id=="ParameterScale"&&command.SecondaryValue!=value)||Tick().Length!=0)throw new Exception("Parameter watcher did not dispatch once to exact owner.");
                if(chosen==flag)
                {
                    instance.KeyChanged("J",true,GraphCompiler.MaxNodes);
                    var off=Tick().Single();
                    if(off.Kind!=expected||off.EntityId!=a||
                        (expected==GraphGameCommandKind.SetVisible?off.Visible:off.Value!=0)||Tick().Length!=0)
                        throw new Exception("Toggle watcher lost its off branch: "+recipe.Id);
                }
                graph.Undo(false);if(!ReferenceEquals(authored,graph.Document))throw new Exception("Fixture watcher writer undo.");
            }
            else if(recipe.Id=="SwitchVisibility")
            {
                if(instance.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetVisible,EntityId:var e,Visible:true}||e!=a||instance.ReadInt(flag)!=1||
                    instance.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetVisible,EntityId:var f,Visible:false}||f!=a||instance.ReadInt(flag)!=0)
                    throw new Exception("Switch preset lost either branch.");
            }
            else
            {
                int expected=recipe.Id is "Recharge" or "TriggerCount"?4:2;
                for(int attempt=0;attempt<2;attempt++)
                {
                    if(recipe.Event==GraphNodeTypes.TriggerEnter)instance.Enter(a);
                    else if(recipe.Event==GraphNodeTypes.KeyDown)instance.KeyChanged("K",true,GraphCompiler.MaxNodes);
                    else for(int t=0;t<recipe.Ticks;t++)Tick();
                    if(instance.ReadInt(num)!=expected||instance.ReadInt(other)!=3||instance.ReadInt(shared)!=5)
                        throw new Exception("Wrong resource threshold or foreign parameter changed.");
                }
            }
            graph.Undo(false);if(!ReferenceEquals(before,graph.Document))throw new Exception("Parameter recipe not one Undo.");
        }
    }

    /// <summary>Real catalogue selects a particular parameter, fills both editable branches, then creates one undoable rule.</summary>
    private async Task VerifyParameterRuleRecipeUiAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Parameter recipe UI");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var a=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Same"},new ForgeTransform2D(0,0,0,1,1));
        var b=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Same"},new ForgeTransform2D(32,0,0,1,1));
        Guid finishClip=Guid.NewGuid(),loopClip=Guid.NewGuid(),otherClip=Guid.NewGuid();
        var marker=new AnimationFrameMarker(Guid.NewGuid(),"Pulse");
        var otherMarker=new AnimationFrameMarker(Guid.NewGuid(),"Pulse");
        const string framePath="Assets/Sprites/rule-animation.png";
        var imagePath=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,framePath);
        Directory.CreateDirectory(Path.GetDirectoryName(imagePath)!);
        using(var bitmap=new SkiaSharp.SKBitmap(8,8))
        {
            bitmap.Erase(SkiaSharp.SKColors.Blue);
            using var image=SkiaSharp.SKImage.FromBitmap(bitmap);
            using var bytes=image.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(imagePath,bytes.ToArray());
        }
        a=new SceneAnimationLibrary(finishClip,[new(finishClip,"Pulse",new([framePath],8,false,Markers:[marker])),
            new(loopClip,"Loop",new([framePath],8,true))]).Write(ForgeSceneSprite2D.Write(a,framePath));
        b=new SceneAnimationLibrary(otherClip,[new(otherClip,"Pulse",new([framePath],8,false,Markers:[otherMarker]))])
            .Write(ForgeSceneSprite2D.Write(b,framePath));
        scene=scene with{Entities=[a,b]};await _projectService.SaveSceneAsync(project,scene);
        scene=await _projectService.LoadMainSceneAsync(project);
        var graph=SceneGraphDraft.Create(scene.Name,[],sceneEntities:[a.Id,b.Id]);
        var first=graph.SaveObjectParameter(a.Id,"Same","A flag",0,toggle:true);
        var second=graph.SaveObjectParameter(a.Id,"Same","B flag",0,toggle:true);
        var foreign=graph.SaveObjectParameter(b.Id,"Same","B flag",0,toggle:true);
        var opacity=graph.SaveObjectParameter(a.Id,"Same","Opacity",5);
        var charge=graph.SaveObjectParameter(a.Id,"Same","Charge",2);
        graph.CreateObjectRule(a.Id,"Opacity writer",GraphNodeTypes.KeyDown,"J",[new(GraphNodeTypes.SetInt,37,Destination:opacity)],[],null,"",0);
        await ProjectService.SaveSceneGraphAsync(project,scene,graph.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var file=Path.Combine(root.FullName,Guid.NewGuid()+"-pure-rule"+GraphObjectScriptPackageFile.Extension);
        var editor=new GraphEditorWindow(project,scene,source){ObjectScriptPackagePathForSmoke=file};
        var opened=editor.ShowDialog<bool>(this);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        async Task Until(Func<bool> done,string error)
        {for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}throw new Exception(error);}
        async Task<Window> OpenObjects()
        {
            var button=Find<Button>(editor,"GraphScriptsButton");Click(button);
            await Until(()=>button.ContextMenu is {IsOpen:true},"Scripts menu unavailable.");
            button.ContextMenu!.Items.OfType<MenuItem>().Single(i=>i.Name=="GraphObjectScriptsMenu")
                .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow"),"Object scripts unavailable.");
            return editor.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow");
        }
        void Select(Window objects,Guid owner)
        {
            var list=Find<ListBox>(objects,"ObjectScriptsObjects");
            list.SelectedItem=list.Items.Cast<object>().Single(o=>o.ToString()!.Contains(owner.ToString("N")[..8],StringComparison.Ordinal));
        }
        async Task<(Window Objects,Window Recipes)> Open(string recipe)
        {
            var objects=await OpenObjects();Select(objects,a.Id);
            Click(Find<Button>(objects,"RuleRecipesButton"));
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="RuleRecipesWindow"),"Parameter recipe catalogue unavailable.");
            var recipes=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="RuleRecipesWindow");
            Find<TextBox>(recipes,"RuleRecipeSearch").Text=EditorLocalization.Get("RuleRecipe"+recipe);
            await Until(()=>Find<ListBox>(recipes,"RuleRecipeList").Items.Count==1,"Parameter recipe search did not match exactly.");
            return(objects,recipes);
        }
        try
        {
            await Task.Delay(100);
            var baseline=editor.ObjectScriptDocumentForSmoke;
            var (objects,recipes)=await Open("SwitchVisibility");
            var parameter=Find<ComboBox>(recipes,"RuleRecipeParameter");
            if(parameter.Items.Count!=3||parameter.Items.Cast<object>().Any(o=>o.ToString()!.Contains(foreign.ToString("N")[..8])))
                throw new Exception("Recipe picker exposed non-owner or incompatible parameter.");
            parameter.SelectedItem=parameter.Items.Cast<object>().Single(o=>o.ToString()!.Contains(second.ToString("N")[..8]));
            Find<TextBox>(recipes,"RuleRecipeSearch").Text=EditorLocalization.Get("RuleRecipeSwitchVisibility")+" ";
            await Until(()=>parameter.SelectedItem?.ToString()?.Contains(second.ToString("N")[..8])==true,
                "Search changed the reviewed parameter selection.");
            Click(Find<Button>(recipes,"RuleRecipeFill"));
            await Until(()=>!recipes.IsVisible&&objects.GetVisualDescendants().OfType<ComboBox>().Count(c=>c.Name=="RuleAction")==4,
                "Switch recipe did not fill two branches.");
            if(!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke))throw new Exception("Parameter fill mutated graph.");
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Switch recipe creation failed.");
            var after=editor.ObjectScriptDocumentForSmoke;
            var entry=after.Events.Single(e=>!baseline.Events.Any(old=>old.Id==e.Id));
            var eventKey=SceneGraphDraft.ReadValue(after.Nodes.Single(n=>n.Id==entry.EntryNodeId),"key");
            var world=new SceneGraphDraft(after,[],sceneEntities:[a.Id,b.Id]).Compile().Instantiate();world.Start();
            if(world.KeyChanged(eventKey,true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetVisible,Visible:true,EntityId:var shown}||shown!=a.Id||
                world.ReadInt(second)!=1||world.ReadInt(first)!=0||world.ReadInt(foreign)!=0||
                world.KeyChanged(eventKey,true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetVisible,Visible:false}||world.ReadInt(second)!=0)
                throw new Exception("Switch recipe selected wrong parameter or lost Else.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Switch recipe not one Undo.");
            (objects,recipes)=await Open("ParameterOpacity");
            parameter=Find<ComboBox>(recipes,"RuleRecipeParameter");
            if(parameter.Items.Count!=3)throw new Exception("Numeric parameter filter differs.");
            parameter.SelectedItem=parameter.Items.Cast<object>().Single(o=>o.ToString()!.Contains(opacity.ToString("N")[..8]));
            Click(Find<Button>(recipes,"RuleRecipeFill"));
            await Until(()=>!recipes.IsVisible&&Find<ComboBox>(objects,"RuleEvent").SelectedItem?.ToString()?.Contains(EditorLocalization.Get("ParamChanged"))==true,
                "Watcher recipe selected an ordinary timer.");
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Watcher recipe creation failed.");
            world=new SceneGraphDraft(editor.ObjectScriptDocumentForSmoke,[],sceneEntities:[a.Id,b.Id]).Compile().Instantiate();world.Start();
            if(world.AdvanceTimerTick().Length!=0)throw new Exception("Initial watch fired.");
            world.KeyChanged("J",true,GraphCompiler.MaxNodes);
            if(world.AdvanceTimerTick().SelectMany(id=>world.FireTimer(id,GraphCompiler.MaxNodes).Commands).Single() is not
                {Kind:GraphGameCommandKind.SetOpacity,EntityId:var target,Value:37}||target!=a.Id)
                throw new Exception("Watch recipe did not bind selected numerical value.");
            var watchGraph=editor.ObjectScriptDocumentForSmoke;
            Guid watchId=watchGraph.Events.Single(e=>!baseline.Events.Any(old=>old.Id==e.Id)).EntryNodeId;
            Guid writerId=baseline.Events.Single(e=>e.EventTypeId==GraphNodeTypes.KeyDown).EntryNodeId;
            var watchFile=Path.Combine(root.FullName,Guid.NewGuid()+"-watch"+GraphObjectScriptPackageFile.Extension);
            editor.ObjectScriptPackagePathForSmoke=watchFile;
            objects=await OpenObjects();Select(objects,a.Id);
            var watchedRefs=Find<ListBox>(objects,"ObjectScriptsReferences");
            watchedRefs.SelectedItem=watchedRefs.Items.Cast<object>().Single(o=>o.ToString()!.Contains(watchId.ToString("N")[..8]));
            var exportWatch=Find<Button>(objects,"ObjectScriptSaveFile");
            await Until(()=>exportWatch.IsEnabled,"Watcher export action unavailable.");Click(exportWatch);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview"),"Watcher export review unavailable.");
            var watchReview=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview");
            var watchConfirm=Find<Button>(watchReview,"ObjectScriptExportConfirm");
            if(watchConfirm.IsEnabled)throw new Exception("Watcher with shared writer was detached partially.");
            Find<CheckBox>(watchReview,"ExportEvent"+writerId.ToString("N")).IsChecked=true;
            await Until(()=>watchConfirm.IsEnabled&&Find<TextBlock>(watchReview,"ObjectScriptExportSummary").Text!.Contains(EditorLocalization.Get("ParamChanged")),
                "Watcher preview did not identify change event.");
            Click(watchConfirm);
            await Until(()=>!watchReview.IsVisible&&File.Exists(watchFile),"Watcher file not saved.");
            Select(objects,b.Id);
            var attachWatcher=Find<Button>(objects,"ObjectScriptAttachFile");
            await Until(()=>attachWatcher.IsEnabled,"Watcher attach action unavailable.");Click(attachWatcher);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview"),"Watcher attach review unavailable.");
            var watchAttach=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview");
            Click(Find<Button>(watchAttach,"ObjectScriptAttachConfirm"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(watchGraph,editor.ObjectScriptDocumentForSmoke),"Watcher attachment failed.");
            var watchCopy=editor.ObjectScriptDocumentForSmoke;
            var copiedEvents=watchCopy.Events.Where(e=>!watchGraph.Events.Any(old=>old.Id==e.Id)).ToArray();
            if(copiedEvents.Length!=2||copiedEvents.Any(e=>SceneGraphDraft.ObjectRuleBranchOwner(watchCopy,e.EntryNodeId)!=b.Id))
                throw new Exception("Watcher copied event ownership differs.");
            var copyKey=SceneGraphDraft.ReadValue(watchCopy.Nodes.Single(n=>n.Id==copiedEvents.Single(e=>e.EventTypeId==GraphNodeTypes.KeyDown).EntryNodeId),"key");
            world=new SceneGraphDraft(watchCopy,[],sceneEntities:[a.Id,b.Id]).Compile().Instantiate();world.Start();
            world.KeyChanged(copyKey,true,GraphCompiler.MaxNodes);
            var reactions=world.AdvanceTimerTick().SelectMany(id=>world.FireTimer(id,GraphCompiler.MaxNodes).Commands).ToArray();
            if(copyKey!="J"||reactions.Length!=2||reactions.Any(c=>c.Kind!=GraphGameCommandKind.SetOpacity||c.Value!=37)||
                !reactions.Select(c=>c.EntityId).SequenceEqual(new Guid?[]{a.Id,b.Id}))
                throw new Exception("Attached watcher did not share the original key with independent owner state.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(watchGraph,editor.ObjectScriptDocumentForSmoke),"Watcher attachment not one Undo.");
            editor.ObjectScriptPackagePathForSmoke=file;
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Watcher recipe not one Undo.");
            (objects,recipes)=await Open("Recharge");
            parameter=Find<ComboBox>(recipes,"RuleRecipeParameter");
            parameter.SelectedItem=parameter.Items.Cast<object>().Single(o=>o.ToString()!.Contains(charge.ToString("N")[..8]));
            Click(Find<Button>(recipes,"RuleRecipeFill"));
            await Until(()=>!recipes.IsVisible&&Find<TextBox>(objects,"RuleTitle").Text==EditorLocalization.Get("RuleRecipeRecharge")&&
                Find<ComboBox>(objects,"RuleCondition").SelectedItem?.ToString()?.Contains("Charge")==true,"Recharge recipe did not fill.");
            Find<TextBox>(objects,"RuleTimerTicks").Text="2";
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Pure recharge creation failed: "+
                string.Join(" | ",objects.GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text).TakeLast(24)));
            var recharge=editor.ObjectScriptDocumentForSmoke;
            Guid rootId=recharge.Events.Single(e=>!baseline.Events.Any(old=>old.Id==e.Id)).EntryNodeId;
            objects=await OpenObjects();Select(objects,a.Id);
            var refs=Find<ListBox>(objects,"ObjectScriptsReferences");
            refs.SelectedItem=refs.Items.Cast<object>().Single(o=>o.ToString()!.Contains(rootId.ToString("N")[..8]));
            var save=Find<Button>(objects,"ObjectScriptSaveFile");
            await Until(()=>save.IsEnabled,"Pure event export action hidden.");Click(save);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview"),"Pure event export review unavailable.");
            var export=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview");
            Click(Find<Button>(export,"ObjectScriptExportConfirm"));
            await Until(()=>!export.IsVisible&&File.Exists(file),"Pure rule was not exported.");
            var package=await GraphObjectScriptPackageFile.ReadAsync(file);
            if(package.Metadata?.GetProperty(GraphObjectScriptPackageFile.VersionKey).GetInt32()!=4||!ReferenceEquals(recharge,editor.ObjectScriptDocumentForSmoke))
                throw new Exception("Pure UI export not detached v4.");
            Select(objects,b.Id);Click(Find<Button>(objects,"ObjectScriptAttachFile"));
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview"),"Pure attachment review unavailable.");
            var attach=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview");
            Find<TextBox>(attach,"ObjectScriptValue0").Text="9";
            Click(Find<Button>(attach,"ObjectScriptAttachConfirm"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(recharge,editor.ObjectScriptDocumentForSmoke),"Pure attachment failed.");
            var copy=editor.ObjectScriptDocumentForSmoke;
            var attachedId=copy.Events.Single(e=>!recharge.Events.Any(old=>old.Id==e.Id)).EntryNodeId;
            if(SceneGraphDraft.ObjectRuleBranchOwner(copy,attachedId)!=b.Id||
                copy.Variables.Single(v=>!recharge.Variables.Any(old=>old.Id==v.Id)).DefaultValue?.GetInt32()!=9)
                throw new Exception("Pure UI copy lost exact owner or initial value.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(recharge,editor.ObjectScriptDocumentForSmoke),"Pure UI attachment not one Undo.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Pure UI creation not one Undo.");
            objects=await OpenObjects();Select(objects,a.Id);
            var events=Find<ComboBox>(objects,"RuleEvent");
            var eventNames=events.Items.Cast<object>().Select(o=>o.ToString()!).ToArray();
            if(!eventNames.Any(n=>n.Contains(finishClip.ToString("N")[..8]))||
                eventNames.Any(n=>n.Contains(loopClip.ToString("N")[..8])||n.Contains(otherClip.ToString("N")[..8])||n.Contains(otherMarker.Id.ToString("N")[..8])))
                throw new Exception("Animation event picker is not scoped to exact non-loop clip.");
            events.SelectedItem=events.Items.Cast<object>().Single(o=>o.ToString()!.Contains(marker.Id.ToString("N")[..8]));
            Find<TextBox>(objects,"RuleTitle").Text="Pulse marker";
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Animation rule UI creation failed.");
            var markerRule=editor.ObjectScriptDocumentForSmoke.Events.Single(e=>!baseline.Events.Any(old=>old.Id==e.Id));
            var markerNode=editor.ObjectScriptDocumentForSmoke.Nodes.Single(n=>n.Id==markerRule.EntryNodeId);
            if(markerRule.EventTypeId!=GraphNodeTypes.AnimationMarker||SceneGraphDraft.ReadId(markerNode,"marker_id")!=marker.Id||
                SceneGraphDraft.ReadId(markerNode,"entity_id")!=a.Id)
                throw new Exception("Animation picker used name instead of exact marker identity.");
            var markerGraph=editor.ObjectScriptDocumentForSmoke;
            editor.ObjectScriptPackagePathForSmoke=Path.Combine(root.FullName,Guid.NewGuid()+"-animation"+GraphObjectScriptPackageFile.Extension);
            objects=await OpenObjects();Select(objects,a.Id);
            refs=Find<ListBox>(objects,"ObjectScriptsReferences");
            refs.SelectedItem=refs.Items.Cast<object>().Single(o=>o.ToString()!.Contains(markerNode.Id.ToString("N")[..8]));
            var exportMarker=Find<Button>(objects,"ObjectScriptSaveFile");
            await Until(()=>exportMarker.IsEnabled,"Animation script export unavailable.");Click(exportMarker);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview"),"Animation export review unavailable.");
            export=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptExportReview");
            var exportConfirmation=Find<Button>(export,"ObjectScriptExportConfirm");
            await Until(()=>exportConfirmation.IsEnabled&&Find<TextBlock>(export,"ObjectScriptExportSummary").Text!.Contains("Pulse"),"Animation slot caption missing.");
            Click(exportConfirmation);
            await Until(()=>!export.IsVisible&&File.Exists(editor.ObjectScriptPackagePathForSmoke),"Animation package not saved.");
            Select(objects,b.Id);
            var attachAnimation=Find<Button>(objects,"ObjectScriptAttachFile");
            await Until(()=>attachAnimation.IsEnabled,"Animation attach action unavailable.");Click(attachAnimation);
            await Until(()=>objects.OwnedWindows.Any(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview"),"Animation attach review unavailable.");
            attach=objects.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="ObjectScriptAttachReview");
            var animationField=Find<ComboBox>(attach,"ObjectScriptAnimationBinding0");
            var animationConfirm=Find<Button>(attach,"ObjectScriptAttachConfirm");
            if(animationField.SelectedIndex!=-1||animationConfirm.IsEnabled||animationField.Items.Count!=1||
                !animationField.Items.Cast<object>().Single().ToString()!.Contains(otherMarker.Id.ToString("N")[..8]))
                throw new Exception("Animation binding was inferred or exposed a foreign slot.");
            animationField.SelectedIndex=0;
            await Until(()=>animationConfirm.IsEnabled,"Exact animation binding rejected.");Click(animationConfirm);
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(markerGraph,editor.ObjectScriptDocumentForSmoke),"Animation attachment not published.");
            var attachedMarker=editor.ObjectScriptDocumentForSmoke.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.AnimationMarker&&
                SceneGraphDraft.ReadId(n,"entity_id")==b.Id);
            if(SceneGraphDraft.ReadId(attachedMarker,"marker_id")!=otherMarker.Id)
                throw new Exception("Attached marker identity differs.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(markerGraph,editor.ObjectScriptDocumentForSmoke),"Animation attachment not one Undo.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Animation UI rule not one Undo.");
            (objects,recipes)=await Open("FinishNext");
            var eventChoice=Find<ComboBox>(recipes,"RuleRecipeAnimationEvent");
            var clipChoice=Find<ComboBox>(recipes,"RuleRecipeAnimationClip");
            if(eventChoice.Items.Count!=1||clipChoice.Items.Count!=1||
                !eventChoice.SelectedItem!.ToString()!.Contains(finishClip.ToString("N")[..8])||
                !clipChoice.SelectedItem!.ToString()!.Contains(loopClip.ToString("N")[..8]))
                throw new Exception("Completion recipe offered loop source, repeated clip or foreign animation.");
            Click(Find<Button>(recipes,"RuleRecipeFill"));
            await Until(()=>!recipes.IsVisible&&Find<TextBox>(objects,"RuleTitle").Text==EditorLocalization.Get("RuleRecipeFinishNext")&&
                Find<ComboBox>(objects,"RuleEvent").SelectedItem?.ToString()?.Contains(finishClip.ToString("N")[..8])==true,
                "Animation recipe failed to fill exact event.");
            if(!Find<ComboBox>(objects,"RuleAnimationClip").SelectedItem!.ToString()!.Contains(loopClip.ToString("N")[..8]))
                throw new Exception("Animation action card lost clip binding.");
            Click(Find<Button>(objects,"RuleCreate"));
            await Until(()=>!objects.IsVisible&&!ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Animation recipe creation failed.");
            var recipeGraph=editor.ObjectScriptDocumentForSmoke;
            var selectedClip=recipeGraph.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SelectAnimation);
            if(SceneGraphDraft.ReadId(selectedClip,"clip_id")!=loopClip||SceneGraphDraft.ReadId(selectedClip,"entity_id")!=a.Id)
                throw new Exception("Animation action selected foreign or wrong clip.");
            Click(editor.GetVisualDescendants().OfType<Button>().Single(c=>Equals(c.Content,EditorLocalization.Get("GraphUndo"))));
            await Until(()=>ReferenceEquals(baseline,editor.ObjectScriptDocumentForSmoke),"Animation recipe not one Undo.");

        }
        finally{editor.Close(false);await opened;}
    }

    /// <summary>Portable v4 retains explicit event ownership even when no object field exists; legacy files keep strict bounds.</summary>
    private static void VerifyExplicitObjectRuleOwnership()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),c=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Independent calculations",[],sceneEntities:[a,b]);
        var points=graph.SaveObjectParameter(a,"A","Charge",2);
        var other=graph.SaveObjectParameter(b,"B","Charge",9);
        var before=graph.Document;
        Guid up=graph.CreateObjectRule(a,"Recharge",GraphNodeTypes.Timer,"",[new(GraphNodeTypes.AddInt,1,Destination:points)],[],null,"",0,timerTicks:2);
        Guid down=graph.CreateObjectRule(a,"Spend",GraphNodeTypes.KeyDown,"K",[new(GraphNodeTypes.SubtractInt,1,Destination:points)],[],null,"",0);
        var authored=graph.Document;
        if(SceneGraphDraft.ObjectRuleOwners(authored).Count!=2||SceneGraphDraft.ObjectRuleBranchOwner(authored,up)!=a||
            SceneGraphDraft.ObjectRuleBranchOwner(authored,down)!=a||authored.Nodes.Any(n=>SceneGraphDraft.ReadId(n,"entity_id")==a))
            throw new Exception("Pure rules did not retain explicit object ownership.");
        try{graph.ExportObjectScript(up,a,"Partial");throw new Exception("Shared rule state was silently detached.");}catch(InvalidDataException){}
        try{graph.ExportObjectScript(up,b,"Wrong owner",[down]);throw new Exception("Wrong owner exported.");}catch(InvalidDataException){}
        var package=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(graph.ExportObjectScript(up,a,"Independent charge",[down])));
        if(package.Metadata?.GetProperty(GraphObjectScriptPackageFile.VersionKey).GetInt32()!=4||
            SceneGraphDraft.ObjectRuleOwners(package).Count!=2||SceneGraphDraft.ObjectRuleOwners(package).Values.Any(id=>id!=GraphObjectScriptPackageFile.Self)||
            package.Variables.Single().Id!=points||package.Nodes.Any(n=>n.Properties.ContainsKey("entity_id")))
            throw new Exception("Portable v4 did not detach pure owner mapping.");
        var metadata=package.Metadata!.Value.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
        void Reject(Dictionary<string,System.Text.Json.JsonElement> m)
        {
            try{GraphObjectScriptPackageFile.Validate(package with{Metadata=System.Text.Json.JsonSerializer.SerializeToElement(m)});}
            catch(InvalidDataException){return;}
            throw new Exception("Malformed explicit owner metadata was accepted.");
        }
        Reject(metadata.Where(p=>p.Key!=SceneGraphDraft.ObjectRuleOwnersKey).ToDictionary(p=>p.Key,p=>p.Value));
        Reject(new(metadata){[SceneGraphDraft.ObjectRuleOwnersKey]=System.Text.Json.JsonSerializer.SerializeToElement(new Dictionary<Guid,Guid>{{up,GraphObjectScriptPackageFile.Self}})});
        Reject(new(metadata){[SceneGraphDraft.ObjectRuleOwnersKey]=System.Text.Json.JsonSerializer.SerializeToElement(new Dictionary<Guid,Guid>{{up,a},{down,GraphObjectScriptPackageFile.Self}})});
        Reject(new(metadata){[GraphObjectScriptPackageFile.VersionKey]=System.Text.Json.JsonSerializer.SerializeToElement(3)});
        var target=SceneGraphDraft.Create("Receiving scene",[],sceneEntities:[b,c]);
        var empty=target.Document;
        Guid attached=target.AttachObjectScript(package,b,track:true);
        var first=target.Document;
        var remapped=first.Variables.Single().Id;
        if(remapped==points||SceneGraphDraft.ObjectRuleOwners(first).Count!=2||
            SceneGraphDraft.ObjectRuleOwners(first).Values.Any(id=>id!=b)||SceneGraphDraft.ObjectRuleBranchOwner(first,attached)!=b)
            throw new Exception("Pure attachment did not acquire independent owner and declaration.");
        var world=target.Compile().Instantiate();world.Start();
        if(world.AdvanceTimerTick().Length!=0)throw new Exception("Unexpected pure timer tick.");
        foreach(Guid due in world.AdvanceTimerTick())world.FireTimer(due,GraphCompiler.MaxNodes);
        if(world.ReadInt(remapped)!=3)throw new Exception("Pure timer did not execute on attached state.");
        world.KeyChanged("K",true,GraphCompiler.MaxNodes);
        if(world.ReadInt(remapped)!=2)throw new Exception("Pure key event did not use same local state.");
        // File comparison remains exact and does not change owner metadata or source.
        var increment=graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.AddInt);
        graph.SetProperties(increment.Id,"",points,3);
        var modified=graph.ExportObjectScript(up,a,"Independent charge",[down]);
        var review=target.CompareScriptFile(modified);
        if(review.Matched!=1||review.Edits.Count!=1||review.Edits.Single().Owner!=b)throw new Exception("Pure file update lost owner.");
        target.ApplyScriptFile(review,review.Edits);
        var updated=target.Compile().Instantiate();updated.Start();updated.AdvanceTimerTick();
        foreach(Guid due in updated.AdvanceTimerTick())updated.FireTimer(due,GraphCompiler.MaxNodes);
        if(updated.ReadInt(remapped)!=5||SceneGraphDraft.ObjectRuleOwners(target.Document).Values.Any(id=>id!=b))
            throw new Exception("Pure file update changed explicit owner or lost parameter amount.");
        target.Undo(false);if(!ReferenceEquals(first,target.Document))throw new Exception("Pure file update not one Undo.");
        target.Undo(false);if(!ReferenceEquals(empty,target.Document))throw new Exception("Pure attachment not one Undo.");
        graph.Undo(false);if(!ReferenceEquals(authored,graph.Document))throw new Exception("Source edit undo failed.");
        Guid copy=graph.CopyObjectBranch(up,a,b,"","Copy state");
        if(SceneGraphDraft.ObjectRuleBranchOwner(graph.Document,copy)!=b||!SceneGraphDraft.VariableReferences(
            graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.AddInt&&GraphObjectScriptPackageFile.Reachable(graph.Document,copy).Contains(n.Id))).Any(r=>r.Id==other))
            throw new Exception("Pure rule copy did not retarget declaration.");
        graph.Undo(false);if(!ReferenceEquals(authored,graph.Document))throw new Exception("Pure copy not one Undo.");
        graph.Remove(down);
        if(SceneGraphDraft.ObjectRuleOwners(graph.Document).ContainsKey(down))throw new Exception("Deleted event retained explicit ownership.");
        graph.Undo(false);graph.Undo(false);graph.Undo(false);
        if(!ReferenceEquals(before,graph.Document))throw new Exception("Rule association was not part of original Undo.");

        // Even a pure call without any object reference or owned parameter can be attached.
        var pure=SceneGraphDraft.Create("Pure function",[],sceneEntities:[a]);
        Guid functionEntry=pure.AddFunction("Calculate",40,400,480);
        Guid function=pure.LocalFunctions().Single(f=>f.EntryNodeId==functionEntry).Id;
        Guid call=pure.CreateObjectRule(a,"Calculate",GraphNodeTypes.KeyDown,"J",[new(GraphNodeTypes.CallFunction,Function:function)],[],null,"",0);
        var portable=pure.ExportObjectScript(call,a,"Function only");
        if(portable.Functions.Length!=1||portable.Metadata?.GetProperty(GraphObjectScriptPackageFile.VersionKey).GetInt32()!=4)
            throw new Exception("Pure function was not detached.");
        target.AttachObjectScript(portable,c,"J");
        var evaluated=target.Compile().Instantiate();evaluated.Start();evaluated.KeyChanged("J",true,GraphCompiler.MaxNodes);
        if(SceneGraphDraft.ObjectRuleOwners(target.Document).Values.Single()!=c||target.LocalFunctions().Single().Id==function)
            throw new Exception("Pure function attach lost independent owner or function identity.");
    }

    /// <summary>Portable v4 retains parameter types/ranges and exact watcher semantics, including bounded defaults and independent updates.</summary>
    private static void VerifyPortableParameterWatchers()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid();
        var source=SceneGraphDraft.Create("Portable parameter watchers",[],sceneEntities:[a,b]);
        var charge=source.SaveObjectParameter(a,"A","Charge",1,minimum:0,maximum:10);
        var flag=source.SaveObjectParameter(a,"A","Active",0,toggle:true);
        var foreign=source.SaveObjectParameter(b,"B","Charge",2,minimum:0,maximum:20);
        Guid writer=source.CreateObjectRule(a,"Fill",GraphNodeTypes.KeyDown,"K",
            [new(GraphNodeTypes.SetInt,10,Destination:charge),new(GraphNodeTypes.SetInt,1,Destination:flag)],[],null,"",0);
        Guid high=source.CreateObjectRule(a,"Full",GraphNodeTypes.Timer,"",[new(GraphNodeTypes.SetOpacity,100)],[],null,"",0,watchVariable:charge,watchDirection:2);
        Guid visible=source.CreateObjectRule(a,"Active",GraphNodeTypes.Timer,"",[new(GraphNodeTypes.SetVisible,Visible:true)],
            [new(GraphNodeTypes.SetVisible,Visible:false)],flag,GraphNodeTypes.BranchIntEq,1,watchVariable:flag);
        var authored=source.Document;
        var package=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(source.ExportObjectScript(writer,a,"Charge and active",[high,visible])));
        var templates=GraphObjectScriptPackageFile.PortableParameters(package);
        if(templates.Count!=2||templates[charge] is not {Entity:var self,Minimum:0,Maximum:10,Toggle:false}||self!=GraphObjectScriptPackageFile.Self||
            templates[flag] is not {Toggle:true,Minimum:0,Maximum:1}||
            package.Metadata?.GetProperty(GraphObjectScriptPackageFile.VersionKey).GetInt32()!=4)
            throw new Exception("Portable parameter settings not preserved in v4.");
        var metadata=package.Metadata!.Value.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
        void Reject(GraphDocument candidate)
        {try{GraphObjectScriptPackageFile.Validate(candidate);}catch(InvalidDataException){return;}throw new Exception("Malformed portable watcher accepted.");}
        Reject(package with{Metadata=System.Text.Json.JsonSerializer.SerializeToElement(metadata.Where(p=>p.Key!=SceneGraphDraft.ParameterOwnersKey).ToDictionary(p=>p.Key,p=>p.Value))});
        Reject(package with{Metadata=System.Text.Json.JsonSerializer.SerializeToElement(new Dictionary<string,System.Text.Json.JsonElement>(metadata)
        {[SceneGraphDraft.ParameterOwnersKey]=System.Text.Json.JsonSerializer.SerializeToElement(new Dictionary<Guid,SceneGraphDraft.ParameterOwner>(templates)
            {[charge]=templates[charge] with{Maximum=20}})})});
        Reject(package with{Variables=package.Variables.Select(v=>v.Id==flag?v with{DefaultValue=System.Text.Json.JsonSerializer.SerializeToElement(2)}:v).ToArray()});
        var receiving=SceneGraphDraft.Create("Receiving",[],sceneEntities:[b]);
        var existing=receiving.SaveObjectParameter(b,"B","Charge",3,minimum:0,maximum:40);
        var before=receiving.Document;
        receiving.ValidateObjectScriptAttachment(package,b);
        if(!ReferenceEquals(before,receiving.Document))throw new Exception("Watch attachment preview mutated scene.");
        receiving.AttachObjectScript(package,b,track:true);
        var attached=receiving.Document;
        var remap=SceneGraphDraft.ParameterOwners(attached);
        var numeric=remap.Single(p=>p.Key!=existing&&!p.Value.Toggle);
        var toggle=remap.Single(p=>p.Value.Toggle);
        if(numeric.Value is not {Entity:var target,Minimum:0,Maximum:10}||target!=b||numeric.Value.Label=="Charge"||
            toggle.Value is not {Toggle:true,Minimum:0,Maximum:1}||toggle.Value.Entity!=b||
            numeric.Key==charge||toggle.Key==flag||remap[existing].Maximum!=40)
            throw new Exception("Independent attachment lost type/range or collided with an existing label.");
        var world=receiving.Compile().Instantiate();world.Start();
        GraphGameCommand[] Tick()=>world.AdvanceTimerTick().SelectMany(id=>world.FireTimer(id,GraphCompiler.MaxNodes).Commands).ToArray();
        if(Tick().Length!=0)throw new Exception("Imported watcher incorrectly fired at initial value.");
        world.KeyChanged("K",true,GraphCompiler.MaxNodes);
        var commands=Tick();
        if(commands.Length!=2||commands.Any(c=>c.EntityId!=b)||
            !commands.Any(c=>c.Kind==GraphGameCommandKind.SetOpacity&&c.Value==100)||!commands.Any(c=>c.Kind==GraphGameCommandKind.SetVisible&&c.Visible)||
            world.ReadInt(numeric.Key)!=10||world.ReadInt(toggle.Key)!=1||world.ReadInt(existing)!=3||Tick().Length!=0)
            throw new Exception("Imported watcher dispatch or independent state differs.");
        // Updating the source's ordinary values remains explicit. A locally changed range is incompatible.
        var numberWrite=source.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetInt&&SceneGraphDraft.ReadId(n,"variable_id")==charge);
        source.SetProperties(numberWrite.Id,"",charge,9);
        var changed=source.ExportObjectScript(writer,a,"Charge and active",[high,visible]);
        var reviewed=receiving.CompareScriptFile(changed);
        if(reviewed.Matched!=1||reviewed.Edits.Count!=1)throw new Exception("Portable watcher file-update mapping lost.");
        receiving.SaveObjectParameter(b,"B",numeric.Value.Label,1,numeric.Key,0,20);
        if(receiving.CompareScriptFile(changed) is not {Matched:0,Skipped:1}||
            receiving.Document.Nodes.Single(n=>GraphObjectScriptPackageFile.IsParameterWatch(n)&&SceneGraphDraft.ReadId(n,"variable_id")==numeric.Key)
                .Properties["watch_threshold"].GetInt32()!=20)
            throw new Exception("Edited local range was overwritten or dropped.");
        receiving.Undo(false);if(!ReferenceEquals(attached,receiving.Document))throw new Exception("Range change not one Undo.");
        receiving.ApplyScriptFile(reviewed,reviewed.Edits);
        world=receiving.Compile().Instantiate();world.Start();world.KeyChanged("K",true,GraphCompiler.MaxNodes);
        if(Tick().Single() is not {Kind:GraphGameCommandKind.SetVisible,Visible:true}||world.ReadInt(numeric.Key)!=9)
            throw new Exception("Updated numeric writer fired a false threshold.");
        receiving.Undo(false);receiving.Undo(false);
        if(!ReferenceEquals(before,receiving.Document))throw new Exception("Watch attachment and update Undo failed.");
        source.Undo(false);
        if(!ReferenceEquals(authored,source.Document))throw new Exception("Source edit Undo failed.");
        var copy=source.CopyObjectBranch(high,a,b,"","B threshold");
        var node=source.Find(copy)!;
        if(SceneGraphDraft.ReadId(node,"variable_id")!=foreign||node.Properties["watch_threshold"].GetInt32()!=20||
            SceneGraphDraft.ObjectRuleBranchOwner(source.Document,copy)!=b)
            throw new Exception("Copied watcher didn't adopt its target parameter range.");
        source.Undo(false);if(!ReferenceEquals(authored,source.Document))throw new Exception("Watcher copy not one Undo.");
    }

    /// <summary>Pair events preserve physical role order, independent rule ownership and exact participant identities.</summary>
    private static void VerifyObjectPairRuleEvents()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),wall=Guid.NewGuid(),sensor=Guid.NewGuid(),plain=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Pair rules",[sensor],sceneEntities:[a,b,wall,sensor,plain],
            dynamicBodies:[a,b],solidBodies:[a,b,wall]);
        var initial=graph.Document;
        if(!graph.ObjectPairTargets(wall,GraphNodeTypes.ContactEnter).Select(p=>p.Other).ToHashSet().SetEquals([a,b])||
            graph.ObjectPairTargets(a,GraphNodeTypes.SensorEnter).Single() is not {First:var first,Second:var second}||
            first!=sensor||second!=a||graph.ObjectPairTargets(plain,GraphNodeTypes.ContactEnter).Length!=0)
            throw new Exception("Invalid exact contact candidates.");
        void Reject(Guid owner,string type,Guid? other)
        {
            var before=graph.Document;
            try{graph.CreateObjectRule(owner,"Invalid",type,"",[new(GraphNodeTypes.SetVisible)],[],null,"",0,pairOther:other);}
            catch(InvalidOperationException){if(ReferenceEquals(before,graph.Document))return;}
            throw new Exception("Invalid or occupied pair accepted.");
        }
        Reject(wall,GraphNodeTypes.ContactEnter,null);
        Reject(wall,GraphNodeTypes.ContactEnter,sensor);
        Reject(a,GraphNodeTypes.Timer,wall);
        if(!ReferenceEquals(initial,graph.Document))throw new Exception("Rejected rule changed draft.");
        var contact=graph.CreateObjectRule(wall,"Contact",GraphNodeTypes.ContactEnter,"",
            [new(GraphNodeTypes.SetVisible,Visible:false)],[],null,"",0,pairOther:a);
        var node=graph.Document.Nodes.Single(n=>n.Id==contact);
        if(SceneGraphDraft.ReadId(node,"entity_id")!=a||SceneGraphDraft.ReadId(node,"other_entity_id")!=wall||
            SceneGraphDraft.ObjectRuleOwners(graph.Document).GetValueOrDefault(contact)!=wall||
            graph.ObjectPairTargets(a,GraphNodeTypes.ContactEnter).Any(p=>p.Other==wall)||
            !GraphObjectScriptPackageFile.PortableEvent(node)||SceneGraphDraft.ObjectRuleBranchOwner(graph.Document,contact)!=wall)
            throw new Exception("Pair binding or explicit ownership lost.");
        Reject(a,GraphNodeTypes.ContactEnter,wall);
        var visitor=graph.CreateObjectRule(a,"Sensor",GraphNodeTypes.SensorEnter,"",
            [new(GraphNodeTypes.SetOpacity,37)],[],null,"",0,pairOther:sensor);
        var world=graph.Compile().Instantiate();world.Start();
        if(world.ContactChanged(GraphContactPair.Create(a,wall),true,GraphCompiler.MaxNodes).Commands.Single() is not
                {Kind:GraphGameCommandKind.SetVisible,EntityId:var hidden,Visible:false}||hidden!=wall||
            world.ContactChanged(GraphContactPair.Create(sensor,a,true),true,GraphCompiler.MaxNodes).Commands.Single() is not
                {Kind:GraphGameCommandKind.SetOpacity,EntityId:var dim,Value:37}||dim!=a||
            world.ContactChanged(GraphContactPair.Create(sensor,b,true),true,GraphCompiler.MaxNodes).Commands.Length!=0||
            SceneGraphDraft.ObjectRuleOwners(graph.Document).GetValueOrDefault(visitor)!=a)
            throw new Exception("Pair event dispatched to an unrelated object.");
        graph.Undo(false);
        if(graph.ObjectPairTargets(a,GraphNodeTypes.SensorEnter).Single().Other!=sensor||
            graph.ObjectPairTargets(a,GraphNodeTypes.ContactEnter).Any(p=>p.Other==wall))
            throw new Exception("Undo failed to restore only the new sensor event.");
        var mechGraph=SceneGraphDraft.Create("Paired contacts",[sensor],sceneEntities:[a,b,wall,sensor,plain],
            dynamicBodies:[a,b],solidBodies:[a,b,wall],sceneLights:[a,sensor],sceneAnimations:[a],angularBodies:[a],transformTargets:[a]);
        var baseGraph=mechGraph.Document;
        foreach(var mechanic in GraphMechanicRecipeCatalog.Compatible(mechGraph,a).Where(m=>SceneGraphDraft.IsContactEvent(m.First)))
        {
            var other=GraphNodeTypes.IsSensorEvent(mechanic.First)?sensor:wall;
            int valueX=mechanic.Values switch{GraphMechanicRecipeCatalog.Settings.Mirror=>3,GraphMechanicRecipeCatalog.Settings.Scale=>130,GraphMechanicRecipeCatalog.Settings.AngularSpeed=>-20,_=>mechanic.DefaultX};
            int velocityY=mechanic.Values switch{GraphMechanicRecipeCatalog.Settings.Velocity=>-7,GraphMechanicRecipeCatalog.Settings.Mirror=>2,
                GraphMechanicRecipeCatalog.Settings.Scale=>80,GraphMechanicRecipeCatalog.Settings.AngularSpeed=>15,_=>mechanic.DefaultY};
            var prepared=mechGraph.PrepareMechanic(a,mechanic.Id,"",valueX,velocityY,other);
            if(!ReferenceEquals(baseGraph,mechGraph.Document))throw new Exception("Pair preview changed source.");
            mechGraph.ApplyMechanic(prepared);
            var executor=mechGraph.Compile().Instantiate();executor.Start();
            var physical=GraphNodeTypes.IsSensorEvent(mechanic.First)?GraphContactPair.Create(sensor,a,true):GraphContactPair.Create(a,wall);
            var firstCommands=executor.ContactChanged(physical,true,GraphCompiler.MaxNodes).Commands;
            var secondCommands=executor.ContactChanged(physical,false,GraphCompiler.MaxNodes).Commands;
            var effects=GraphMechanicRecipeCatalog.Actions(mechanic,valueX,velocityY);
            if(firstCommands.Length!=effects.First.Length||secondCommands.Length!=effects.Second.Length||
                firstCommands.Concat(secondCommands).Any(c=>c.EntityId!=a)||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.Tint&&
                (firstCommands.Single().Kind!=GraphGameCommandKind.SetTint||secondCommands.Single().Kind!=GraphGameCommandKind.SetTint||
                 firstCommands.Single().Value!=mechanic.DefaultX||secondCommands.Single().Value!=mechanic.DefaultY))||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.Opacity&&
                (firstCommands.Single().Kind!=GraphGameCommandKind.SetOpacity||secondCommands.Single().Kind!=GraphGameCommandKind.SetOpacity||
                 firstCommands.Single().Value!=mechanic.DefaultX||secondCommands.Single().Value!=mechanic.DefaultY))||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.Mirror&&
                (firstCommands.Single().Kind!=GraphGameCommandKind.SetMirror||secondCommands.Single().Kind!=GraphGameCommandKind.SetMirror||
                 firstCommands.Single().Value!=3||secondCommands.Single().Value!=2))||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.Scale&&
                (firstCommands.Single().Kind!=GraphGameCommandKind.SetScale2D||secondCommands.Single().Kind!=GraphGameCommandKind.SetScale2D||
                 firstCommands.Single().Value!=130||firstCommands.Single().SecondaryValue!=130||secondCommands.Single().Value!=80||secondCommands.Single().SecondaryValue!=80))||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.AngularSpeed&&
                (firstCommands.Single().Kind!=GraphGameCommandKind.SetAngularVelocity2D||secondCommands.Single().Kind!=GraphGameCommandKind.SetAngularVelocity2D||
                 firstCommands.Single().Value!=-20||secondCommands.Single().Value!=15))||
                (mechanic.Values==GraphMechanicRecipeCatalog.Settings.Velocity&&
                (firstCommands.Single().Kind!=GraphGameCommandKind.SetVelocity2D||secondCommands.Single().Kind!=GraphGameCommandKind.SetVelocity2D||
                 firstCommands.Single().Value!=mechanic.DefaultX||firstCommands.Single().SecondaryValue!=velocityY||
                 secondCommands.Single().Value!=0||secondCommands.Single().SecondaryValue!=0))||
                GraphMechanicRecipeCatalog.FreePairs(mechGraph,a,mechanic).Contains(other))
                throw new Exception("Paired contact mechanic failed: "+mechanic.Id);
            mechGraph.Undo(false);
            if(!ReferenceEquals(baseGraph,mechGraph.Document))throw new Exception("Pair mechanic not one Undo.");
        }
        var across=mechGraph.CreateObjectRule(a,"Occupied start",GraphNodeTypes.ContactEnter,"",
            [new(GraphNodeTypes.SetVisible)],[],null,"",0,pairOther:wall);
        mechGraph.CreateObjectRule(a,"Occupied end",GraphNodeTypes.ContactExit,"",
            [new(GraphNodeTypes.SetVisible)],[],null,"",0,pairOther:b);
        if(GraphMechanicRecipeCatalog.Compatible(mechGraph,a).Any(m=>m.First==GraphNodeTypes.ContactEnter))
            throw new Exception("Two individually free events do not imply a common free pair.");
        var recipes=SceneGraphDraft.Create("Pair recipes",[sensor],sceneEntities:[a,b,wall,sensor,plain],
            dynamicBodies:[a,b],solidBodies:[a,b,wall],sceneLights:[a],sceneEmitters:[a]);
        var recipeSource=recipes.Document;
        var available=GraphRuleRecipeCatalog.Compatible(recipes,a).Where(r=>SceneGraphDraft.IsContactEvent(r.Event)).ToArray();
        if(available.Length!=15||GraphRuleRecipeCatalog.Compatible(recipes,plain).Any(r=>SceneGraphDraft.IsContactEvent(r.Event)))
            throw new Exception("Ready pair recipe catalogue or compatibility differs.");
        foreach(var recipe in available)
        {
            var other=GraphNodeTypes.IsSensorEvent(recipe.Event)?sensor:wall;
            try{GraphRuleRecipeCatalog.Bind(recipes,a,recipe,null,pairOther:plain);throw new Exception("Invalid pair accepted.");}
            catch(InvalidOperationException){}
            var filled=GraphRuleRecipeCatalog.Bind(recipes,a,recipe,null,pairOther:other);
            if(filled.PairOther!=other||!ReferenceEquals(recipeSource,recipes.Document)||
                Enum.GetValues<GraphRuleRecipeCatalog.EventCategory>().Skip(1).Count(c=>GraphRuleRecipeCatalog.Matches(recipe,c))!=1)
                throw new Exception("Pair recipe preview or category differs.");
            var id=recipes.CreateObjectRule(a,recipe.Title,recipe.Event,"",filled.Actions,filled.Otherwise,null,"",0,pairOther:filled.PairOther);
            var run=recipes.Compile().Instantiate();run.Start();
            var physical=GraphNodeTypes.IsSensorEvent(recipe.Event)?GraphContactPair.Create(sensor,a,true):GraphContactPair.Create(a,wall);
            bool enter=recipe.Event is GraphNodeTypes.ContactEnter or GraphNodeTypes.SensorEnter;
            var commands=run.ContactChanged(physical,enter,GraphCompiler.MaxNodes).Commands;
            if(commands.Length!=filled.Actions.Count||commands.Any(c=>c.EntityId!=a)||
                GraphObjectScriptPairBindings.Read(recipes.ExportObjectScript(id,a,recipe.Title)).Single().Source!=other)
                throw new Exception("Ready pair rule dispatch or portable binding differs: "+recipe.Id);
            recipes.Undo(false);if(!ReferenceEquals(recipeSource,recipes.Document))throw new Exception("Pair recipe not one Undo.");
        }
    }

    /// <summary>Animation rule event identity is scoped to the selected object's exact clip or marker.</summary>
    private static void VerifyObjectAnimationRuleEvents()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),clip=Guid.NewGuid(),otherClip=Guid.NewGuid(),marker=Guid.NewGuid(),otherMarker=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Animation rules",[],sceneEntities:[a,b],sceneAnimations:[a,b],
            animationClips:new Dictionary<Guid,IReadOnlySet<Guid>>{{a,new HashSet<Guid>{clip}},{b,new HashSet<Guid>{otherClip}}},
            animationMarkers:new Dictionary<Guid,IReadOnlySet<Guid>>{{a,new HashSet<Guid>{marker}},{b,new HashSet<Guid>{otherMarker}}});
        var initial=graph.Document;
        try
        {
            graph.CreateObjectRule(a,"Foreign clip",GraphNodeTypes.AnimationCompleted,"",
                [new(GraphNodeTypes.SetVisible,Visible:false)],[],null,"",0,animationEventId:otherClip);
            throw new Exception("Foreign clip accepted.");
        }
        catch(InvalidOperationException){}
        if(!ReferenceEquals(initial,graph.Document)||!graph.ObjectAnimationEvents(a,GraphNodeTypes.AnimationCompleted).SequenceEqual([clip]))
            throw new Exception("Animation event availability differs.");
        Guid finish=graph.CreateObjectRule(a,"Finish",GraphNodeTypes.AnimationCompleted,"",
            [new(GraphNodeTypes.SetVisible,Visible:false)],[],null,"",0,animationEventId:clip);
        Guid frame=graph.CreateObjectRule(a,"Marker",GraphNodeTypes.AnimationMarker,"",
            [new(GraphNodeTypes.SetOpacity,37)],[],null,"",0,animationEventId:marker);
        if(SceneGraphDraft.ObjectRuleBranchOwner(graph.Document,finish)!=a||SceneGraphDraft.ObjectRuleBranchOwner(graph.Document,frame)!=a||
            graph.ObjectAnimationEvents(a,GraphNodeTypes.AnimationCompleted).Length!=0||graph.ObjectAnimationEvents(a,GraphNodeTypes.AnimationMarker).Length!=0||
            !graph.ObjectAnimationEvents(b,GraphNodeTypes.AnimationMarker).SequenceEqual([otherMarker]))
            throw new Exception("Animation events did not preserve ownership/unique identities.");
        var world=graph.Compile().Instantiate();world.Start();
        if(world.AnimationCompleted(b,otherClip,GraphCompiler.MaxNodes).Commands.Length!=0||
            world.AnimationCompleted(a,clip,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetVisible,EntityId:var hidden,Visible:false}||hidden!=a||
            world.AnimationMarker(a,marker,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetOpacity,EntityId:var dim,Value:37}||dim!=a)
            throw new Exception("Animation rule dispatch selected wrong object.");
        graph.Undo(false);if(!graph.ObjectAnimationEvents(a,GraphNodeTypes.AnimationMarker).SequenceEqual([marker]))
            throw new Exception("Marker rule Undo did not restore availability.");
    }

    /// <summary>V6 binds external pair slots explicitly, with shared participants and optional animation slots.</summary>
    private static void VerifyPortablePairBindings()
    {
        Guid a=Guid.NewGuid(),wall=Guid.NewGuid(),sensor=Guid.NewGuid(),clip=Guid.NewGuid();
        var source=SceneGraphDraft.Create("Pair package",[sensor],sceneEntities:[a,wall,sensor],dynamicBodies:[a],solidBodies:[a,wall],
            sceneAnimations:[a],animationClips:new Dictionary<Guid,IReadOnlySet<Guid>>{{a,new HashSet<Guid>{clip}}});
        var first=source.CreateObjectRule(a,"Sensor visible",GraphNodeTypes.SensorEnter,"",
            [new(GraphNodeTypes.SetVisible,Visible:true)],[],null,"",0,pairOther:sensor);
        var second=source.CreateObjectRule(a,"Sensor hidden",GraphNodeTypes.SensorExit,"",
            [new(GraphNodeTypes.SetVisible,Visible:false)],[],null,"",0,pairOther:sensor);
        var contact=source.CreateObjectRule(a,"Contact",GraphNodeTypes.ContactEnter,"",
            [new(GraphNodeTypes.SetOpacity,44)],[],null,"",0,pairOther:wall);
        var animation=source.CreateObjectRule(a,"Animation",GraphNodeTypes.AnimationCompleted,"",
            [new(GraphNodeTypes.SetOpacity,77)],[],null,"",0,animationEventId:clip);
        var original=source.Document;
        var package=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(
            source.ExportObjectScript(first,a,"Reusable", [second,contact,animation],pairCaptions:new Dictionary<Guid,string>{{wall,"Same"},{sensor,"Same"}})));
        var slots=GraphObjectScriptPairBindings.Read(package);
        if(package.Metadata?.GetProperty(GraphObjectScriptPackageFile.VersionKey).GetInt32()!=6||slots.Length!=2||
            slots.Single(p=>p.Source==sensor).Uses.Length!=2||slots.Single(p=>p.Source==wall).Uses.Length!=1||
            GraphObjectScriptAnimationBindings.Read(package).Length!=1||slots.Any(p=>p.Caption!="Same"))
            throw new Exception("Pair+animation slot identities or event groups lost.");
        var metadata=package.Metadata!.Value.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
        void RejectPackage(GraphDocument bad)
        {
            try{GraphObjectScriptPackageFile.Validate(bad);}
            catch(Exception e) when(e is InvalidDataException or GraphDiagnosticException){return;}
            throw new Exception("Malformed external slot package accepted.");
        }
        var legacy=new Dictionary<string,System.Text.Json.JsonElement>(metadata)
            {[GraphObjectScriptPackageFile.VersionKey]=System.Text.Json.JsonSerializer.SerializeToElement(5)};
        RejectPackage(package with{Metadata=System.Text.Json.JsonSerializer.SerializeToElement(legacy)});
        var omitted=new Dictionary<string,System.Text.Json.JsonElement>(metadata);omitted.Remove(GraphObjectScriptPairBindings.MetadataKey);
        RejectPackage(package with{Metadata=System.Text.Json.JsonSerializer.SerializeToElement(omitted)});
        var corrupted=package.Nodes.Select(n=>n.Id==first?n with{Properties=new(n.Properties)
            {["entity_id"]=System.Text.Json.JsonSerializer.SerializeToElement(Guid.NewGuid())}}:n).ToArray();
        RejectPackage(package with{Nodes=corrupted});
        Guid b=Guid.NewGuid(),wall2=Guid.NewGuid(),sensor2=Guid.NewGuid(),clip2=Guid.NewGuid(),unrelated=Guid.NewGuid();
        var receiver=SceneGraphDraft.Create("Receiving pair",[sensor2],sceneEntities:[b,wall2,sensor2,unrelated],dynamicBodies:[b],solidBodies:[b,wall2],
            sceneAnimations:[b],animationClips:new Dictionary<Guid,IReadOnlySet<Guid>>{{b,new HashSet<Guid>{clip2}}});
        var baseline=receiver.Document;
        var animations=new Dictionary<GraphObjectScriptAnimationBindings.Key,Guid>{{new("clip_id",clip),clip2}};
        var exact=new Dictionary<Guid,Guid>{{sensor,sensor2},{wall,wall2}};
        void RejectAttach(IReadOnlyDictionary<Guid,Guid>? mapping,bool track=false)
        {
            try{receiver.AttachObjectScript(package,b,track:track,animationBindings:animations,pairBindings:mapping);}
            catch(Exception e) when(e is InvalidDataException or InvalidOperationException or GraphDiagnosticException)
            {if(ReferenceEquals(baseline,receiver.Document))return;}
            throw new Exception("Invalid or tracked pair attachment changed receiving scene.");
        }
        RejectAttach(null);RejectAttach(new Dictionary<Guid,Guid>{{sensor,wall2},{wall,sensor2}});
        RejectAttach(new Dictionary<Guid,Guid>{{sensor,sensor2},{wall,sensor2}});
        RejectAttach(new Dictionary<Guid,Guid>{{sensor,sensor2},{wall,b}});
        receiver.ValidateObjectScriptAttachment(package,b,animationBindings:animations,pairBindings:exact);
        if(!ReferenceEquals(baseline,receiver.Document)||!ReferenceEquals(original,source.Document))throw new Exception("Pair review altered graph.");
        var copy=receiver.AttachObjectScript(package,b,track:true,animationBindings:animations,pairBindings:exact);
        var executor=receiver.Compile().Instantiate();executor.Start();
        var sensorPair=GraphContactPair.Create(sensor2,b,true);
        if(executor.ContactChanged(sensorPair,true,GraphCompiler.MaxNodes).Commands.Single() is not
                {Kind:GraphGameCommandKind.SetVisible,EntityId:var show,Visible:true}||show!=b||
            executor.ContactChanged(sensorPair,false,GraphCompiler.MaxNodes).Commands.Single() is not
                {Kind:GraphGameCommandKind.SetVisible,EntityId:var hide,Visible:false}||hide!=b||
            executor.ContactChanged(GraphContactPair.Create(b,wall2),true,GraphCompiler.MaxNodes).Commands.Single() is not
                {Kind:GraphGameCommandKind.SetOpacity,EntityId:var opacity,Value:44}||opacity!=b||
            executor.AnimationCompleted(b,clip2,GraphCompiler.MaxNodes).Commands.Single() is not
                {Kind:GraphGameCommandKind.SetOpacity,EntityId:var frame,Value:77}||frame!=b||
            SceneGraphDraft.ObjectRuleBranchOwner(receiver.Document,copy)!=b)
            throw new Exception("V6 remapping dispatched incorrectly.");
        try{receiver.AttachObjectScript(package,b,animationBindings:animations,pairBindings:exact);throw new Exception("Pair subscriptions were duplicated.");}
        catch(InvalidOperationException){}
        receiver.Undo(false);if(!ReferenceEquals(baseline,receiver.Document))throw new Exception("Pair attachment not one Undo.");
        // Copy a dynamic owner's contact onto a static owner, selecting a different dynamic participant.
        Guid d=Guid.NewGuid(),fixedBody=Guid.NewGuid(),otherDynamic=Guid.NewGuid();
        var copyDraft=SceneGraphDraft.Create("Symmetric copy",[],sceneEntities:[a,wall,d,fixedBody,otherDynamic],
            dynamicBodies:[a,d,otherDynamic],solidBodies:[a,wall,d,fixedBody,otherDynamic]);
        var oldEntry=copyDraft.CreateObjectRule(a,"Hit",GraphNodeTypes.ContactEnter,"",
            [new(GraphNodeTypes.SetVisible,Visible:false)],[],null,"",0,pairOther:wall);
        var beforeCopy=copyDraft.Document;
        Guid newEntry=copyDraft.CopyObjectBranch(oldEntry,a,fixedBody,"","Static copy",pairBindings:new Dictionary<Guid,Guid>{{wall,otherDynamic}});
        var newNode=copyDraft.Document.Nodes.Single(n=>n.Id==newEntry);
        if(SceneGraphDraft.ReadId(newNode,"entity_id")!=otherDynamic||SceneGraphDraft.ReadId(newNode,"other_entity_id")!=fixedBody||
            SceneGraphDraft.ObjectRuleBranchOwner(copyDraft.Document,newEntry)!=fixedBody)
            throw new Exception("Symmetric contact copy lost actual owner/physical role.");
        copyDraft.Undo(false);
        if(!ReferenceEquals(beforeCopy,copyDraft.Document))throw new Exception("Symmetric copy not one Undo.");

        // One file revision can extend both exact copies without assigning any new external identity.
        var initial=source.ExportObjectScript(first,a,"Tracked pair",[contact,animation]);
        Guid c=Guid.NewGuid(),wall3=Guid.NewGuid(),sensor3=Guid.NewGuid(),clip3=Guid.NewGuid();
        var tracked=SceneGraphDraft.Create("Tracked pairs",[sensor2,sensor3],sceneEntities:[b,c,wall2,wall3,sensor2,sensor3],
            dynamicBodies:[b,c],solidBodies:[b,c,wall2,wall3],sceneAnimations:[b,c],
            animationClips:new Dictionary<Guid,IReadOnlySet<Guid>>{{b,new HashSet<Guid>{clip2}},{c,new HashSet<Guid>{clip3}}});
        tracked.AttachObjectScript(initial,b,track:true,animationBindings:animations,pairBindings:exact);
        var exactC=new Dictionary<Guid,Guid>{{sensor,sensor3},{wall,wall3}};
        tracked.AttachObjectScript(initial,c,track:true,animationBindings:new Dictionary<GraphObjectScriptAnimationBindings.Key,Guid>{{new("clip_id",clip),clip3}},pairBindings:exactC);
        var beforeUpdate=tracked.Document;
        var tone=package.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetOpacity&&n.Properties["percent"].GetInt32()==44);
        var revision=package with{Nodes=package.Nodes.Select(n=>n.Id==tone.Id?
            n with{Properties=new(n.Properties){["percent"]=System.Text.Json.JsonSerializer.SerializeToElement(62)}}:n).ToArray()};
        var reviewed=tracked.CompareScriptFile(revision);
        if(reviewed.Matched!=2||reviewed.Skipped!=0||reviewed.Edits.Count!=4||
            !ReferenceEquals(beforeUpdate,tracked.Document)||
            reviewed.Edits.Single(e=>e.Owner==b&&e.IsWiring).EventPairs![second].Other!=sensor2||
            reviewed.Edits.Single(e=>e.Owner==c&&e.IsWiring).EventPairs![second].Other!=sensor3)
            throw new Exception("Shared pair event extension lost instance-specific participant.");
        var selected=reviewed.Edits.Where(e=>e.Owner==b).ToArray();
        tracked.ApplyScriptFile(reviewed,selected);
        var afterB=tracked.Document;
        var runtime=tracked.Compile().Instantiate();runtime.Start();
        if(runtime.ContactChanged(GraphContactPair.Create(sensor2,b,true),false,GraphCompiler.MaxNodes).Commands.Single().Visible||
            runtime.ContactChanged(GraphContactPair.Create(sensor3,c,true),false,GraphCompiler.MaxNodes).Commands.Length!=0||
            runtime.ContactChanged(GraphContactPair.Create(b,wall2),true,GraphCompiler.MaxNodes).Commands.Single().Value!=62||
            runtime.ContactChanged(GraphContactPair.Create(c,wall3),true,GraphCompiler.MaxNodes).Commands.Single().Value!=44||
            runtime.AnimationCompleted(b,clip2,GraphCompiler.MaxNodes).Commands.Single().Value!=77||
            tracked.CompareScriptFile(revision).Edits.Count!=2)
            throw new Exception("Pair update overwrote local bindings, clip, or unselected copy.");
        tracked.Undo(false);
        if(!ReferenceEquals(beforeUpdate,tracked.Document))throw new Exception("Tracked pair update not one Undo.");
        tracked.Undo(true);
        if(!ReferenceEquals(afterB,tracked.Document))throw new Exception("Tracked pair update Redo lost identity.");
        var occupiedExit=tracked.CreateObjectRule(c,"Local exit",GraphNodeTypes.SensorExit,"",
            [new(GraphNodeTypes.SetVisible,Visible:true)],[],null,"",0,pairOther:sensor3);
        if(tracked.CompareScriptFile(revision) is not {Matched:1,Skipped:1,Edits.Count:0}||tracked.Find(occupiedExit) is null)
            throw new Exception("Tracked revision displaced occupied local pair event.");
        tracked.Undo(false);
        var rest=tracked.CompareScriptFile(revision);tracked.ApplyScriptFile(rest,rest.Edits);
        var persisted=GraphJson.Parse(GraphJson.Serialize(tracked.Document));
        tracked=new SceneGraphDraft(persisted,[sensor2,sensor3],sceneEntities:[b,c,wall2,wall3,sensor2,sensor3],
            dynamicBodies:[b,c],solidBodies:[b,c,wall2,wall3],sceneAnimations:[b,c],
            animationClips:new Dictionary<Guid,IReadOnlySet<Guid>>{{b,new HashSet<Guid>{clip2}},{c,new HashSet<Guid>{clip3}}});
        if(tracked.CompareScriptFile(revision) is not {Matched:2,Skipped:0,Edits.Count:0})
            throw new Exception("Tracked pair anchors were not persisted.");
        Guid changedSymbol=Guid.NewGuid();
        var changedPair=revision with{Nodes=revision.Nodes.Select(n=>n.NodeTypeId==GraphNodeTypes.ContactEnter?
            n with{Properties=new(n.Properties){["other_entity_id"]=System.Text.Json.JsonSerializer.SerializeToElement(changedSymbol)}}:n).ToArray()};
        changedPair=GraphObjectScriptPairBindings.Write(changedPair,GraphObjectScriptPairBindings.Slots(changedPair.Nodes));
        if(tracked.CompareScriptFile(changedPair) is not {Matched:0,Skipped:2,Edits.Count:0})
            throw new Exception("Incoming source counterpart silently remapped.");
        if(!ReferenceEquals(original,source.Document))throw new Exception("Tracked updates mutated source package graph.");
    }

    /// <summary>V5 slots are explicit, grouped and never interpreted as an asset with the same name.</summary>
    private static void VerifyPortableAnimationBindings()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),c=Guid.NewGuid(),clip=Guid.NewGuid(),otherClip=Guid.NewGuid(),secondClip=Guid.NewGuid(),marker=Guid.NewGuid(),otherMarker=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Animation bindings",[],sceneEntities:[a,b,c],sceneAnimations:[a,b],
            animationClips:new Dictionary<Guid,IReadOnlySet<Guid>>{{a,new HashSet<Guid>{clip}},{b,new HashSet<Guid>{otherClip,secondClip}}},
            animationMarkers:new Dictionary<Guid,IReadOnlySet<Guid>>{{a,new HashSet<Guid>{marker}},{b,new HashSet<Guid>{otherMarker}}});
        var finish=graph.CreateObjectRule(a,"Finish",GraphNodeTypes.AnimationCompleted,"",
            [new(GraphNodeTypes.SetVisible,Visible:false)],[],null,"",0,animationEventId:clip);
        var frame=graph.CreateObjectRule(a,"Marker",GraphNodeTypes.AnimationMarker,"",
            [new(GraphNodeTypes.SetOpacity,37)],[],null,"",0,animationEventId:marker);
        var select=graph.AddNode(GraphNodeTypes.SelectAnimation,900,60);
        graph.SetProperties(select,"",a,0,animationClipId:clip);
        var visible=graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetVisible).Id;
        var end=graph.Document.Connections.Single(e=>e.FromNodeId==visible&&e.FromPortId=="out").ToNodeId;
        graph.Connect(visible,"out",select);graph.Connect(select,"out",end);
        var original=graph.Document;
        var clipKey=new GraphObjectScriptAnimationBindings.Key("clip_id",clip);
        var markerKey=new GraphObjectScriptAnimationBindings.Key("marker_id",marker);
        var captions=new Dictionary<GraphObjectScriptAnimationBindings.Key,string>{{clipKey,"Pulse"},{markerKey,"Pulse"}};
        var package=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(graph.ExportObjectScript(finish,a,"Animation", [frame],captions)));
        var slots=GraphObjectScriptAnimationBindings.Read(package);
        if(package.Metadata?.GetProperty(GraphObjectScriptPackageFile.VersionKey).GetInt32()!=5||slots.Length!=2||
            slots.Single(s=>s.Key==clipKey) is not {Completion:true,Event:true,Caption:"Pulse"}||
            slots.Single(s=>s.Key==markerKey) is not {Completion:false,Event:true,Caption:"Pulse"})
            throw new Exception("Animation slot grouping or captions lost.");
        var metadata=package.Metadata!.Value.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
        void RejectPackage(Dictionary<string,System.Text.Json.JsonElement> changed)
        {
            try{GraphObjectScriptPackageFile.Validate(package with{Metadata=System.Text.Json.JsonSerializer.SerializeToElement(changed)});}
            catch(InvalidDataException){return;}
            throw new Exception("Malformed animation package accepted.");
        }
        var missing=new Dictionary<string,System.Text.Json.JsonElement>(metadata);missing.Remove(GraphObjectScriptAnimationBindings.MetadataKey);RejectPackage(missing);
        RejectPackage(new(metadata){[GraphObjectScriptPackageFile.VersionKey]=System.Text.Json.JsonSerializer.SerializeToElement(4)});
        RejectPackage(new(metadata){[GraphObjectScriptAnimationBindings.MetadataKey]=System.Text.Json.JsonSerializer.SerializeToElement(new Dictionary<string,string>{{clipKey.Code,"Pulse"}})});
        void RejectAttach(Guid target,IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,Guid>? mapping)
        {
            try{graph.AttachObjectScript(package,target,animationBindings:mapping);}
            catch(Exception e) when(e is InvalidOperationException or InvalidDataException)
            {if(!ReferenceEquals(original,graph.Document))throw new Exception("Failed mapping published state.");return;}
            throw new Exception("Invalid animation mapping accepted.");
        }
        RejectAttach(b,null);RejectAttach(b,new Dictionary<GraphObjectScriptAnimationBindings.Key,Guid>{{clipKey,clip},{markerKey,otherMarker}});
        var mapping=new Dictionary<GraphObjectScriptAnimationBindings.Key,Guid>{{clipKey,otherClip},{markerKey,otherMarker}};
        RejectAttach(c,mapping);
        graph.CopyObjectBranch(frame,a,b,"","Marker copy",new Dictionary<GraphObjectScriptAnimationBindings.Key,Guid>{{markerKey,otherMarker}});
        var copyWorld=graph.Compile().Instantiate();copyWorld.Start();
        if(copyWorld.AnimationMarker(b,otherMarker,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetOpacity,EntityId:var copyTarget,Value:37}||copyTarget!=b)
            throw new Exception("Same-scene marker copy lost binding.");
        graph.Undo(false);if(!ReferenceEquals(original,graph.Document))throw new Exception("Animation copy not one Undo.");
        var entry=graph.AttachObjectScript(package,b,track:true,animationBindings:mapping);
        var attached=graph.Document;
        if(SceneGraphDraft.ObjectRuleBranchOwner(attached,entry)!=b)throw new Exception("Attachment lost owner.");
        var world=graph.Compile().Instantiate();world.Start();
        var commands=world.AnimationCompleted(b,otherClip,GraphCompiler.MaxNodes).Commands;
        if(commands.Length!=2||commands[0] is not {Kind:GraphGameCommandKind.SetVisible,EntityId:var hide,Visible:false}||hide!=b||
            commands[1] is not {Kind:GraphGameCommandKind.SelectAnimation,EntityId:var animationTarget,AnimationClipId:var animationClip}||animationTarget!=b||animationClip!=otherClip||
            world.AnimationCompleted(b,secondClip,GraphCompiler.MaxNodes).Commands.Length!=0||
            world.AnimationMarker(b,otherMarker,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetOpacity,EntityId:var opacityTarget,Value:37}||opacityTarget!=b)
            throw new Exception("Attached animation event/action mapped inconsistently.");
        var revision=package with{Nodes=package.Nodes.Select(n=>n.NodeTypeId==GraphNodeTypes.SetOpacity?n with
        {Properties=new(n.Properties){["percent"]=System.Text.Json.JsonSerializer.SerializeToElement(50)}}:n).ToArray()};
        var review=graph.CompareScriptFile(revision);
        if(review.Matched!=1||review.Edits.Count!=1)throw new Exception("Tracked animation instance did not preserve baseline.");
        graph.ApplyScriptFile(review,review.Edits);
        world=graph.Compile().Instantiate();world.Start();
        if(world.AnimationMarker(b,otherMarker,GraphCompiler.MaxNodes).Commands.Single().Value!=50||
            world.AnimationMarker(a,marker,GraphCompiler.MaxNodes).Commands.Single().Value!=37)
            throw new Exception("Tracked animation update changed wrong instance or binding.");
        graph.Undo(false);if(!ReferenceEquals(attached,graph.Document))throw new Exception("Tracked animation update not one Undo.");
        Guid changedClip=Guid.NewGuid();
        var changed=package with{Nodes=package.Nodes.Select(n=>GraphObjectScriptAnimationBindings.Reference(n)==clipKey?n with
        {Properties=new(n.Properties){["clip_id"]=System.Text.Json.JsonSerializer.SerializeToElement(changedClip)}}:n).ToArray()};
        changed=GraphObjectScriptAnimationBindings.Write(changed,GraphObjectScriptAnimationBindings.Slots(changed.Nodes));
        review=graph.CompareScriptFile(changed);
        if(review.Skipped!=1||review.Edits.Count!=0)throw new Exception("Changed animation slot inferred a target without review.");
        graph.Undo(false);if(!ReferenceEquals(original,graph.Document))throw new Exception("Animation attachment not one Undo.");
    }

    private static void VerifyMovementRuleEvents()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Player movement",[],sceneEntities:[a,b]);
        var points=graph.SaveObjectParameter(a,"A","Points",95);
        var original=graph.Document;
        try
        {
            graph.CreateObjectRule(a,"Invalid division",GraphNodeTypes.MovementStart,"",
                [new(GraphNodeTypes.DivideInt,0,Destination:points)],[],null,"",0);
            throw new Exception("Zero divisor accepted.");
        }
        catch(InvalidOperationException){}
        if(!ReferenceEquals(original,graph.Document))throw new Exception("Invalid division changed graph.");
        var start=graph.CreateObjectRule(a,"When player moves",GraphNodeTypes.MovementStart,"",
            [new(GraphNodeTypes.DivideInt,4,Destination:points),new(GraphNodeTypes.ModuloInt,7,Destination:points),
             new(GraphNodeTypes.SetOpacity,Operand:points)],[],null,"",0);
        if(graph.ObjectEventAvailable(a,GraphNodeTypes.MovementStart)||!graph.ObjectEventAvailable(b,GraphNodeTypes.MovementStart)||
            !graph.ObjectEventAvailable(b,GraphNodeTypes.MovementStop))throw new Exception("Owned movement event availability incorrect.");
        var stop=graph.CreateObjectRule(a,"When player stops",GraphNodeTypes.MovementStop,"",
            [new(GraphNodeTypes.SetVisible,Visible:false)],[],null,"",0);
        var authored=graph.Document;
        var instance=graph.Compile().Instantiate();instance.Start();
        if(instance.MovementChanged(true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetOpacity,EntityId:var e,Value:2}||e!=a||
            instance.ReadInt(points)!=2||instance.MovementChanged(false,GraphCompiler.MaxNodes).Commands.Single() is not
                {Kind:GraphGameCommandKind.SetVisible,EntityId:var stopped,Visible:false}||stopped!=a)
            throw new Exception("Movement event and integer operation sequencing.");
        var package=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(graph.ExportObjectScript(start,a,"Movement events",[stop])));
        graph.ValidateObjectScriptAttachment(package,b);
        if(!ReferenceEquals(authored,graph.Document))throw new Exception("Movement preview mutated graph.");
        graph.AttachObjectScript(package,b);
        var shared=graph.Compile().Instantiate();shared.Start();
        var starts=shared.MovementChanged(true,GraphCompiler.MaxNodes).Commands;
        var stops=shared.MovementChanged(false,GraphCompiler.MaxNodes).Commands;
        if(!starts.Select(c=>c.EntityId).SequenceEqual(new Guid?[]{a,b})||starts.Any(c=>c.Kind!=GraphGameCommandKind.SetOpacity||c.Value!=2)||
            !stops.Select(c=>c.EntityId).SequenceEqual(new Guid?[]{a,b})||stops.Any(c=>c.Kind!=GraphGameCommandKind.SetVisible||c.Visible))
            throw new Exception("Shared movement did not visit independently bound objects in authored order.");
        var sharedDocument=graph.Document;
        try{graph.ValidateObjectScriptAttachment(package,b);throw new Exception("Duplicate same-owner movement event accepted.");}
        catch(InvalidDataException){}
        if(!ReferenceEquals(sharedDocument,graph.Document))throw new Exception("Rejected movement event mutated graph.");
        graph.Undo(false);if(!ReferenceEquals(authored,graph.Document))throw new Exception("Shared movement attachment not one Undo.");
        var target=SceneGraphDraft.Create("Second scene",[],sceneEntities:[b]);
        var targetBefore=target.Document;target.AttachObjectScript(package,b);
        var attached=target.Compile().Instantiate();attached.Start();
        if(attached.MovementChanged(true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetOpacity,EntityId:var e2,Value:2}||e2!=b||
            attached.MovementChanged(false,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetVisible,EntityId:var e3,Visible:false}||e3!=b||
            target.Document.Variables.Single().Id==points)throw new Exception("Movement script independent attachment incorrect.");
        target.Undo(false);if(!ReferenceEquals(targetBefore,target.Document))throw new Exception("Movement package not one Undo.");
        var rollback=SceneGraphDraft.Create("Divisor rollback",[],sceneEntities:[a]);
        var counter=rollback.SaveObjectParameter(a,"A","Counter",10);var zero=rollback.AddVariable("Divisor",0);
        rollback.CreateObjectRule(a,"Divide by variable",GraphNodeTypes.KeyDown,"K",
            [new(GraphNodeTypes.AddInt,1,Destination:counter),new(GraphNodeTypes.DivideInt,Destination:counter,Operand:zero)],[],null,"",0);
        var executing=rollback.Compile().Instantiate();executing.Start();
        try{executing.KeyChanged("K",true,GraphCompiler.MaxNodes);throw new Exception("Zero variable divisor succeeded.");}
        catch(GraphDiagnosticException error){if(error.Code!="GRAPH_DIVIDE_ZERO")throw;}
        if(executing.ReadInt(counter)!=10)throw new Exception("Divisor error committed a partial write.");
    }

    /// <summary>Physical input dispatch is deterministic, independently attachable and atomic across all listeners.</summary>
    private static void VerifySharedInputEvents()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),c=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Shared keyboard",[],sceneEntities:[a,b,c]);
        var points=graph.SaveObjectParameter(a,"A","Points",3);
        var entry=graph.CreateObjectRule(a,"Press",GraphNodeTypes.KeyDown,"K",
            [new(GraphNodeTypes.AddInt,2,Destination:points),new(GraphNodeTypes.SetOpacity,Operand:points)],[],null,"",0);
        var release=graph.CreateObjectRule(a,"Release",GraphNodeTypes.KeyUp,"K",
            [new(GraphNodeTypes.SetVisible,Visible:false)],[],null,"",0);
        var original=graph.Document;
        var package=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(graph.ExportObjectScript(entry,a,"Keyboard",[release])));
        graph.ValidateObjectScriptAttachment(package,b);
        if(!ReferenceEquals(original,graph.Document)||!graph.FreeInputKeys(b,GraphNodeTypes.KeyDown).Contains("K")||
            graph.FreeInputKeys(a,GraphNodeTypes.KeyDown).Contains("K")||graph.FreeInputKeys(null,GraphNodeTypes.KeyDown).Contains("K"))
            throw new Exception("Owner-specific availability differs.");
        graph.AttachObjectScript(package,b,track:true);
        var authored=graph.Document;
        var copied=SceneGraphDraft.ParameterOwners(authored).Single(p=>p.Value.Entity==b).Key;
        var reopened=new SceneGraphDraft(GraphJson.Parse(GraphJson.Serialize(authored)),[],sceneEntities:[a,b,c]);
        var world=reopened.Compile().Instantiate();world.Start();
        var press=world.KeyChanged("K",true,GraphCompiler.MaxNodes);
        if(!press.Commands.Select(command=>command.EntityId).SequenceEqual(new Guid?[]{a,b})||
            press.Commands.Any(command=>command.Kind!=GraphGameCommandKind.SetOpacity||command.Value!=5)||
            world.ReadInt(points)!=5||world.ReadInt(copied)!=5||press.Trace.Count(id=>id==entry)!=1)
            throw new Exception("Shared press lost authored order or independent variables.");
        var up=world.KeyChanged("K",false,GraphCompiler.MaxNodes);
        if(!up.Commands.Select(command=>command.EntityId).SequenceEqual(new Guid?[]{a,b})||
            up.Commands.Any(command=>command.Kind!=GraphGameCommandKind.SetVisible||command.Visible))
            throw new Exception("Shared release missing an owner.");
        var limited=reopened.Compile().Instantiate();limited.Start();
        try{limited.KeyChanged("K",true,press.Trace.Length-1);throw new Exception("Shared input exceeded its single budget.");}
        catch(GraphDiagnosticException error){if(error.Code!="GRAPH_BUDGET")throw;}
        if(limited.ReadInt(points)!=3||limited.ReadInt(copied)!=3)throw new Exception("Budget failure committed one listener.");
        var broken=reopened.AddVariable("Zero divisor",0);
        var counter=reopened.SaveObjectParameter(c,"C","Counter",8);
        reopened.CreateObjectRule(c,"Fail last",GraphNodeTypes.KeyDown,"K",
            [new(GraphNodeTypes.DivideInt,Destination:counter,Operand:broken)],[],null,"",0);
        var failed=reopened.Compile().Instantiate();failed.Start();
        try{failed.KeyChanged("K",true,GraphCompiler.MaxNodes);throw new Exception("Invalid last listener succeeded.");}
        catch(GraphDiagnosticException error){if(error.Code!="GRAPH_DIVIDE_ZERO")throw;}
        if(failed.ReadInt(points)!=3||failed.ReadInt(copied)!=3||failed.ReadInt(counter)!=8)
            throw new Exception("Later listener failure did not roll back earlier listeners.");
        // Old unowned duplicates and same-owner duplicates still fail the compiler even in hand-authored data.
        var owners=SceneGraphDraft.ObjectRuleOwners(authored);
        var otherPress=authored.Events.Single(e=>e.EventTypeId==GraphNodeTypes.KeyDown&&e.EntryNodeId!=entry).EntryNodeId;
        void Reject(GraphDocument candidate)
        {
            try{new SceneGraphDraft(candidate,[],sceneEntities:[a,b,c]).Compile();throw new Exception("Ambiguous shared binding compiled.");}
            catch(GraphDiagnosticException error){if(error.Code!="GRAPH_EVENT")throw;}
        }
        Reject(SceneGraphDraft.WithObjectRuleOwners(authored,[new(otherPress,a)]));
        var metadata=authored.Metadata!.Value.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
        owners.Remove(otherPress);metadata[SceneGraphDraft.ObjectRuleOwnersKey]=System.Text.Json.JsonSerializer.SerializeToElement(owners);
        Reject(authored with{Metadata=System.Text.Json.JsonSerializer.SerializeToElement(metadata)});
        var sceneIds=new Dictionary<Guid,Guid>{{a,Guid.NewGuid()},{b,Guid.NewGuid()}};
        var copiedGraph=authored with{Nodes=authored.Nodes.Select(node=>SceneGraphDraft.ReadId(node,"entity_id") is Guid entity&&sceneIds.TryGetValue(entity,out var mapped)
            ?node with{Properties=new(node.Properties){["entity_id"]=System.Text.Json.JsonSerializer.SerializeToElement(mapped)}}:node).ToArray()};
        copiedGraph=SceneGraphDraft.RemapSceneObjectMetadata(copiedGraph,sceneIds);
        var sceneCopy=new SceneGraphDraft(copiedGraph,[],sceneEntities:sceneIds.Values.ToHashSet());
        if(SceneGraphDraft.ObjectRuleOwners(copiedGraph).Values.Any(owner=>!sceneIds.Values.Contains(owner))||
            SceneGraphDraft.ParameterOwners(copiedGraph)[points].Entity!=sceneIds[a]||
            SceneGraphDraft.ParameterOwners(copiedGraph)[copied].Entity!=sceneIds[b]||sceneCopy.CompareScriptFile(package).Matched!=1)
            throw new Exception("Scene copy lost exact shared-input ownership or tracking.");
        var copyWorld=sceneCopy.Compile().Instantiate();copyWorld.Start();
        if(!copyWorld.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Select(command=>command.EntityId)
            .SequenceEqual(new Guid?[]{sceneIds[a],sceneIds[b]}))
            throw new Exception("Scene copy dispatched to original objects.");
        graph.Undo(false);if(!ReferenceEquals(original,graph.Document))throw new Exception("Shared input attachment not one Undo.");
        graph.ValidateObjectScriptGroup(package,[b,c]);
        if(!ReferenceEquals(original,graph.Document))throw new Exception("Group preview changed the original draft.");
        // The last target conflicts; earlier compatible targets must not be partially applied.
        bool rejected=false;
        try{graph.AttachObjectScriptGroup(package,[b,a],track:true);}
        catch(SceneGraphDraft.ObjectScriptGroupTargetException error){rejected=error.Target==a;}
        if(!rejected||!ReferenceEquals(original,graph.Document))
            throw new Exception("Rejected group attachment committed an earlier target or accepted a conflict.");
        var groupEntries=graph.AttachObjectScriptGroup(package,[b,c],track:true);
        var grouped=graph.Document;
        var groupedOwners=SceneGraphDraft.ObjectRuleOwners(grouped);
        if(groupEntries.Length!=2||groupedOwners[groupEntries[0]]!=b||groupedOwners[groupEntries[1]]!=c||
            graph.CompareScriptFile(package).Matched!=2)
            throw new Exception("Group attachment lost exact identity or tracking.");
        var groupParameters=SceneGraphDraft.ParameterOwners(grouped);
        var bParameter=groupParameters.Single(p=>p.Value.Entity==b).Key;
        var cParameter=groupParameters.Single(p=>p.Value.Entity==c).Key;
        var groupWorld=new SceneGraphDraft(GraphJson.Parse(GraphJson.Serialize(grouped)),[],sceneEntities:[a,b,c]).Compile().Instantiate();
        groupWorld.Start();
        if(!groupWorld.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Select(command=>command.EntityId)
            .SequenceEqual(new Guid?[]{a,b,c})||groupWorld.ReadInt(points)!=5||groupWorld.ReadInt(bParameter)!=5||groupWorld.ReadInt(cParameter)!=5)
            throw new Exception("Group attachment did not dispatch to every independent copy.");
        graph.Undo(false);
        if(!ReferenceEquals(original,graph.Document))throw new Exception("Group attachment did not undo as one edit.");
        graph.Undo(true);
        if(!ReferenceEquals(grouped,graph.Document))throw new Exception("Group attachment did not redo as one edit.");
    }

    /// <summary>Read samples only for the two exact objects; copies must query their own live state.</summary>
    private sealed class RuleSnapshotReader(Guid a,Guid b):IGraphTransformReader,IGraphAnimationStateReader
    {
        private readonly Guid _clip=Guid.NewGuid();
        public bool TryReadTransform(Guid entity,out GraphTransformSample sample)
        {
            sample=new(entity==a?20:70,0,0,1,1);
            return entity==a||entity==b;
        }
        public bool TryReadActiveAnimation(Guid entity,out Guid clip)
        { clip=_clip;return entity==a||entity==b; }
        public bool TryReadAnimationState(Guid entity,out GraphAnimationSample sample)
        {
            sample=new(_clip,2,4,2,4,entity==a?45:85,false,false);
            return entity==a||entity==b;
        }
    }

    /// <summary>Snapshot results can drive later actions; portable attachment remaps both owner and result UUIDs.</summary>
    private static void VerifyObjectSnapshotRules()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),plain=Guid.NewGuid(),pose=Guid.NewGuid(),progress=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Snapshot rules",[],sceneEntities:[a,b,plain],sceneAnimations:[a,b]);
        var foreign=graph.SaveObjectParameter(b,"B","Other",9);
        var watched=graph.SaveObjectParameter(a,"A","Watched",1);
        var before=graph.Document;
        SceneGraphDraft.RuleAction readPose=new(GraphNodeTypes.ReadTransform2D,Destination:pose,Text:"position_x",NewResultName:"Position result");
        SceneGraphDraft.RuleAction readAnimation=new(GraphNodeTypes.ReadAnimationState,Destination:progress,Text:"progress_percent",NewResultName:"Progress result");
        SceneGraphDraft.RuleAction applyPose=new(GraphNodeTypes.SetOpacity,Operand:pose);
        SceneGraphDraft.RuleAction applyProgress=new(GraphNodeTypes.SetOpacity,Operand:progress);
        void Reject(Guid owner,SceneGraphDraft.RuleAction[] steps,bool watch=false)
        {
            try
            {
                graph.CreateObjectRule(owner,"Invalid snapshot",watch?GraphNodeTypes.Timer:GraphNodeTypes.KeyDown,"K",steps,[],null,"",0,
                    watchVariable:watch?watched:null);
                throw new Exception("Invalid snapshot accepted.");
            }
            catch(InvalidOperationException){}
            if(!ReferenceEquals(before,graph.Document))throw new Exception("Invalid read mutated graph.");
        }
        Reject(plain,[readAnimation]);Reject(a,[readPose with{Text="arbitrary"}]);Reject(a,[readPose with{Destination=foreign,NewResultName=null}]);
        Reject(a,[readPose with{Destination=watched,NewResultName=null}],true);Reject(a,[applyPose,readPose]);
        Reject(a,[readPose,readAnimation with{NewResultName="Position result"}]);Reject(a,[readPose,readAnimation with{Destination=pose}]);
        var entry=graph.CreateObjectRule(a,"Pose and animation",GraphNodeTypes.KeyDown,"K",[readPose,readAnimation,applyPose,applyProgress],[],null,"",0);
        var authored=graph.Document;
        var package=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(graph.ExportObjectScript(entry,a,"Portable reads")));
        if(GraphObjectScriptPackageFile.RequiredComponents(package)!=GraphObjectScriptPackageFile.Components.Animation)
            throw new Exception("Snapshot script lost animation requirement.");
        try{graph.ValidateObjectScriptAttachment(package,plain,"J");throw new Exception("Non-animated attachment accepted.");}
        catch(InvalidOperationException){}
        graph.AttachObjectScript(package,b,"J");
        var reader=new RuleSnapshotReader(a,b);
        var context=new GraphGameSnapshot(100,0,0){TransformReader=reader,AnimationReader=reader};
        var instance=graph.Compile().Instantiate();instance.Start();
        foreach(var (key,owner,x,percentage) in new[]{("K",a,20,45),("J",b,70,85)})
        {
            var commands=instance.KeyChanged(key,true,GraphCompiler.MaxNodes,context).Commands;
            if(commands.Length!=2||commands.Any(c=>c.EntityId!=owner||c.Kind!=GraphGameCommandKind.SetOpacity)||
                !commands.Select(c=>c.Value).SequenceEqual([x,percentage]))throw new Exception("Exact read target or same-event results lost.");
        }
        if(instance.ReadInt(pose)!=20||instance.ReadInt(progress)!=45||
            instance.ReadInt(graph.Document.Variables.Single(v=>!authored.Variables.Any(old=>old.Id==v.Id)&&v.Name.StartsWith("Position result",StringComparison.Ordinal)).Id)!=70)
            throw new Exception("Portable snapshot results share source state.");
        graph.Undo(false);if(!ReferenceEquals(authored,graph.Document))throw new Exception("Read attachment not one Undo.");
        graph.Undo(false);if(!ReferenceEquals(before,graph.Document))throw new Exception("Snapshot rule not one Undo.");
    }

    /// <summary>Both short-circuit modes execute exactly one shared path and retain normal portable graph identities.</summary>
    private static void VerifyCompoundObjectConditions()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid();
        foreach(bool any in new[]{false,true})
        foreach(int left in new[]{0,2})
        foreach(int right in new[]{0,2})
        {
            var graph=SceneGraphDraft.Create("Compound conditions",[],sceneEntities:[a,b]);
            var first=graph.AddVariable("First",left);var second=graph.AddVariable("Second",right);var limit=graph.AddVariable("Limit",1);
            var baseline=graph.Document;
            var entry=graph.CreateObjectRule(a,"Compound",GraphNodeTypes.KeyDown,"K",
                [new(GraphNodeTypes.SetVisible,Visible:true)],[new(GraphNodeTypes.SetVisible,Visible:false)],
                first,GraphNodeTypes.BranchIntGe,0,conditionOperand:limit,
                extraConditions:[new(second,GraphNodeTypes.BranchIntGe,1)],anyCondition:any);
            var authored=graph.Document;
            if(authored.Nodes.Count(n=>GraphNodeTypes.IsBranch(n.NodeTypeId))!=2||
                authored.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetVisible)!=2)
                throw new Exception("Compound rule duplicated conditions or action paths.");
            var compiled=graph.Compile().Instantiate();compiled.Start();
            var result=compiled.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands;
            bool expected=any?left>=1||right>=1:left>=1&&right>=1;
            if(result.Single() is not {Kind:GraphGameCommandKind.SetVisible,EntityId:Guid owner} command||owner!=a||command.Visible!=expected)
                throw new Exception("Compound condition selected the wrong or multiple outcomes.");
            var package=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(graph.ExportObjectScript(entry,a,"Portable conditions")));
            graph.AttachObjectScript(package,b,"J");
            var copy=graph.Compile().Instantiate();copy.Start();
            if(copy.KeyChanged("J",true,GraphCompiler.MaxNodes).Commands.Single() is not {EntityId:Guid target} value||
                target!=b||value.Visible!=expected)throw new Exception("Portable compound condition changed outcome or target.");
            graph.Undo(false);if(!ReferenceEquals(graph.Document,authored))throw new Exception("Compound attachment not one undo.");
            graph.Undo(false);if(!ReferenceEquals(graph.Document,baseline))throw new Exception("Compound rule not one undo.");
            Guid foreign=graph.SaveObjectParameter(b,"B","Private",4);
            var stable=graph.Document;
            foreach(var (operand,extra) in new (Guid?,SceneGraphDraft.RuleCondition[])[]
            { (foreign,[]),(null,[new(foreign,GraphNodeTypes.BranchIntGe,1)]),
              (null,[new(first,GraphNodeTypes.SetInt,1)]),
              (null,Enumerable.Repeat(new SceneGraphDraft.RuleCondition(first,GraphNodeTypes.BranchIntGe,1),SceneGraphDraft.MaxRuleConditions).ToArray()) })
            {
                try{graph.CreateObjectRule(a,"Invalid compound",GraphNodeTypes.KeyDown,"K",[new(GraphNodeTypes.SetVisible)],[],
                    first,GraphNodeTypes.BranchIntGe,1,conditionOperand:operand,extraConditions:extra);
                    throw new Exception("Invalid compound condition accepted.");}
                catch(InvalidOperationException){}
                if(!ReferenceEquals(graph.Document,stable))throw new Exception("Invalid compound rule changed graph.");
            }
        }
    }

    /// <summary>Physical rules preserve exact body restrictions, variable slots, portable state and typed solver commands.</summary>
    private static void VerifyObjectPhysicsRules()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),locked=Guid.NewGuid(),plain=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Physical actions",[],sceneEntities:[a,b,locked,plain],dynamicBodies:[a,b,locked],angularBodies:[a,b],transformTargets:[plain]);
        var x=graph.AddVariable("X",int.MaxValue);var y=graph.AddVariable("Y",int.MinValue);var zero=graph.AddVariable("Zero",0);
        var original=graph.Document;
        if(graph.ObjectRuleVisualActions(a).Count(GraphNodeTypes.IsPhysics2DCommand)!=4||
            graph.ObjectRuleVisualActions(locked).Count(GraphNodeTypes.IsPhysics2DCommand)!=2||
            graph.ObjectRuleVisualActions(plain).Any(GraphNodeTypes.IsPhysics2DCommand))
            throw new Exception("Physics rule catalog ignores body requirements.");
        foreach(var (owner,step) in new (Guid,SceneGraphDraft.RuleAction)[]
        { (plain,new(GraphNodeTypes.SetVelocity2D,10)),(locked,new(GraphNodeTypes.SetAngularVelocity2D,10)),
          (a,new(GraphNodeTypes.ApplyImpulse2D)),(a,new(GraphNodeTypes.SetVelocity2D,1001)),
          (a,new(GraphNodeTypes.ApplyAngularImpulse2D)),(a,new(GraphNodeTypes.SetAngularVelocity2D,5,SecondaryOperand:x)),
          (a,new(GraphNodeTypes.ApplyImpulse2D,Operand:Guid.NewGuid(),SecondaryAmount:10)) })
        {
            try{graph.CreateObjectRule(owner,"Invalid",GraphNodeTypes.KeyDown,"K",[step],[],null,"",0);throw new Exception("Invalid physics rule accepted.");}
            catch(InvalidOperationException){}
            if(!ReferenceEquals(original,graph.Document))throw new Exception("Invalid physics rule changed graph.");
        }
        var entry=graph.CreateObjectRule(a,"Physical actions",GraphNodeTypes.KeyDown,"K",
            [new(GraphNodeTypes.SetVelocity2D,Operand:x,SecondaryOperand:y),
             new(GraphNodeTypes.ApplyImpulse2D,Operand:zero,SecondaryOperand:zero),
             new(GraphNodeTypes.ApplyImpulse2D,Operand:y,SecondaryAmount:15),
             new(GraphNodeTypes.SetAngularVelocity2D,Operand:zero),
             new(GraphNodeTypes.ApplyAngularImpulse2D,Operand:zero),
             new(GraphNodeTypes.ApplyAngularImpulse2D,Operand:x),
             new(GraphNodeTypes.PlayMaterialAudio)],[],null,"",0);
        var authored=graph.Document;
        var source=graph.ExportObjectScript(entry,a,"Portable physical actions");
        var package=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(source));
        if(GraphObjectScriptPackageFile.RequiredComponents(package)!=(GraphObjectScriptPackageFile.Components.DynamicBody|GraphObjectScriptPackageFile.Components.AngularBody))
            throw new Exception("Portable physics requirements absent.");
        foreach(var target in new[]{locked,plain})
        {
            try{graph.ValidateObjectScriptAttachment(package,target,"J");throw new Exception("Wrong physics target accepted.");}
            catch(InvalidOperationException error){if(!error.Message.Contains(EditorLocalization.Get("ObjScriptAngularBody")))throw;}
            if(!ReferenceEquals(authored,graph.Document))throw new Exception("Rejected physics attachment changed graph.");
        }
        graph.AttachObjectScript(package,b,"J");
        var instance=graph.Compile().Instantiate();instance.Start();
        var expected=new[]{(GraphGameCommandKind.SetVelocity2D,1000,-1000),(GraphGameCommandKind.ApplyImpulse2D,-1000,15),
            (GraphGameCommandKind.SetAngularVelocity2D,0,0),(GraphGameCommandKind.ApplyAngularImpulse2D,1000,0),(GraphGameCommandKind.PlayMaterialAudio,0,0)};
        foreach(var (key,owner) in new[]{("K",a),("J",b)})
        {
            var commands=instance.KeyChanged(key,true,GraphCompiler.MaxNodes).Commands;
            if(commands.Any(c=>c.EntityId!=owner)||!commands.Select(c=>(c.Kind,c.Value,c.SecondaryValue)).SequenceEqual(expected))
                throw new Exception("Physics variable clamps, zero impulse or target changed.");
        }
        graph.Undo(false);if(!ReferenceEquals(graph.Document,authored))throw new Exception("Physical attachment not one undo.");
        var node=authored.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetVelocity2D);
        var mixed=node with{Properties=new(node.Properties){["x_tenths"]=System.Text.Json.JsonSerializer.SerializeToElement(10)}};
        try{GraphCompiler.Compile(authored with{Nodes=authored.Nodes.Select(n=>n.Id==node.Id?mixed:n).ToArray()},dynamicBodies:new HashSet<Guid>{a},angularBodies:new HashSet<Guid>{a});throw new Exception("Mixed constant and variable accepted.");}
        catch(GraphDiagnosticException error){if(error.Code!="GRAPH_PROPERTY")throw;}
        graph.SetProperties(node.Id,"",a,30,secondaryOperandVariable:y);
        if(SceneGraphDraft.ReadId(graph.Find(node.Id)!,"operand_variable_id") is not null||
            graph.Find(node.Id)!.Properties["x_tenths"].GetInt32()!=30||SceneGraphDraft.ReadId(graph.Find(node.Id)!,"secondary_operand_variable_id")!=y)
            throw new Exception("Physics inspector draft lost independent axes.");
        graph.Undo(false);if(!ReferenceEquals(graph.Document,authored))throw new Exception("Physics axes not one undo.");
        graph.Undo(false);if(!ReferenceEquals(graph.Document,original))throw new Exception("Physics rule not one undo.");
    }

    /// <summary>Independent repeating and one-shot timers preserve their interval and exact portable object target.</summary>
    private static void VerifyObjectTimerRules()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Timed rules",[],sceneEntities:[a,b]);
        var before=graph.Document;
        try{graph.CreateObjectRule(a,"Invalid",GraphNodeTypes.Timer,"",[new(GraphNodeTypes.SetVisible)],[],null,"",0,timerTicks:0);throw new Exception("Invalid timer accepted.");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(before,graph.Document))throw new Exception("Invalid timer changed graph.");
        var repeating=graph.CreateObjectRule(a,"Pulse",GraphNodeTypes.Timer,"",[new(GraphNodeTypes.SetVisible,Visible:true)],[],null,"",0,timerTicks:2);
        var once=graph.CreateObjectRule(a,"Delay",GraphNodeTypes.Timer,"",[new(GraphNodeTypes.SetVisible,Visible:false)],[],null,"",0,timerTicks:3,timerRepeat:false);
        var authored=graph.Document;
        var pkg=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(graph.ExportObjectScript(repeating,a,"Timed script",[once])));
        graph.AttachObjectScript(pkg,b);
        var instance=graph.Compile().Instantiate();instance.Start();
        for(int tick=1;tick<=6;tick++)
        {
            var commands=instance.AdvanceTimerTick().SelectMany(id=>instance.FireTimer(id,GraphCompiler.MaxNodes).Commands).ToArray();
            int count=tick%2==0||tick==3?2:0;
            if(commands.Length!=count||commands.Any(c=>c.Kind!=GraphGameCommandKind.SetVisible||c.Visible!=(tick!=3))||
                count>0&&!commands.Select(c=>c.EntityId).ToHashSet().SetEquals([a,b]))
                throw new Exception("Independent timer schedule or exact target mismatch.");
        }
        graph.Undo(false);if(!ReferenceEquals(graph.Document,authored))throw new Exception("Timer attachment not one undo.");
        graph.CopyObjectBranch(repeating,a,b,"","Copy pulse");
        if(graph.Document.Events.Count(e=>e.EventTypeId==GraphNodeTypes.Timer)!=3)
            throw new Exception("Timer copy lost event.");
        graph.Undo(false);if(!ReferenceEquals(graph.Document,authored))throw new Exception("Timer copy not one undo.");
    }

    /// <summary>Contextual visual effects use precise owner identities, existing runtime operations and one history edit.</summary>
    private static void VerifyObjectVisualRuleActions()
    {
        Guid a=Guid.NewGuid(),b=Guid.NewGuid(),plain=Guid.NewGuid();
        var graph=SceneGraphDraft.Create("Visual effects",[],sceneEntities:[a,b,plain],sceneLights:[a,b],sceneEmitters:[a,b],sceneAnimations:[a,b]);
        var value=graph.AddVariable("Power",150);
        var before=graph.Document;
        if(!graph.ObjectRuleVisualActions(a).Contains(GraphNodeTypes.ControlAnimation)||graph.ObjectRuleVisualActions(plain).Any(t=>
            t is GraphNodeTypes.ControlAnimation or GraphNodeTypes.ParticleBurst or GraphNodeTypes.SetLightIntensity))
            throw new Exception("Incompatible visual actions offered.");
        void Reject(Guid owner,SceneGraphDraft.RuleAction effect)
        {
            try{graph.CreateObjectRule(owner,"Invalid effect",GraphNodeTypes.KeyDown,"K",[effect],[],null,"",0);throw new Exception("Incompatible effect accepted.");}
            catch(InvalidOperationException){}
            if(!ReferenceEquals(before,graph.Document))throw new Exception("Invalid effect changed graph.");
        }
        Reject(plain,new(GraphNodeTypes.SetLightIntensity,50));Reject(plain,new(GraphNodeTypes.ParticleBurst,20));
        Reject(a,new(GraphNodeTypes.SetMirror,4));Reject(a,new(GraphNodeTypes.SetLightCone,9));Reject(a,new(GraphNodeTypes.ControlAnimation,Text:"unknown"));
        Reject(a,new(GraphNodeTypes.SetOpacity,Operand:Guid.NewGuid()));
        var entry=graph.CreateObjectRule(a,"Effects",GraphNodeTypes.KeyDown,"K",
            [new(GraphNodeTypes.SetMirror,3),new(GraphNodeTypes.ParticleBurst,Operand:value),
            new(GraphNodeTypes.SetLightIntensity,Operand:value),new(GraphNodeTypes.SetLightCone,90),
            new(GraphNodeTypes.SetLightRadius,512),new(GraphNodeTypes.SetLightColor,0x112233),
            new(GraphNodeTypes.SetLightTint,75),new(GraphNodeTypes.ControlAnimation,Text:"pause")],[],null,"",0);
        var authored=graph.Document;
        var copy=graph.CopyObjectBranch(entry,a,b,"J","Effects copy");
        var expected=new[]{(GraphGameCommandKind.SetMirror,3),(GraphGameCommandKind.ParticleBurst,128),(GraphGameCommandKind.SetLightIntensity,100),
            (GraphGameCommandKind.SetLightCone,90),(GraphGameCommandKind.SetLightRadius,512),(GraphGameCommandKind.SetLightColor,0x112233),
            (GraphGameCommandKind.SetLightTint,75),(GraphGameCommandKind.ControlAnimation,(int)GraphAnimationAction.Pause)};
        var instance=graph.Compile().Instantiate();instance.Start();
        foreach(var (key,owner) in new[]{("K",a),("J",b)})
        {
            var commands=instance.KeyChanged(key,true,GraphCompiler.MaxNodes).Commands;
            if(commands.Any(c=>c.EntityId!=owner)||!commands.Select(c=>(c.Kind,c.Value)).SequenceEqual(expected))
                throw new Exception("Visual effect sequence target or value mismatch.");
        }
        var copyDocument=graph.Document;
        try{graph.CopyObjectBranch(copy,b,plain,"P","Wrong target");throw new Exception("Incompatible target copy accepted.");}
        catch(GraphDiagnosticException){}
        if(!ReferenceEquals(copyDocument,graph.Document))throw new Exception("Incompatible copy changed graph.");
        graph.Undo(false);if(!ReferenceEquals(graph.Document,authored))throw new Exception("Effect copy not one undo.");
        var package=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(graph.ExportObjectScript(entry,a,"Portable effects")));
        if(GraphObjectScriptPackageFile.RequiredComponents(package)!=(GraphObjectScriptPackageFile.Components.Light|
            GraphObjectScriptPackageFile.Components.Particles|GraphObjectScriptPackageFile.Components.Animation))
            throw new Exception("Portable effect requirements missing.");
        try{graph.ValidateObjectScriptAttachment(package,plain,"J");throw new Exception("Unsupported attachment allowed.");}
        catch(InvalidOperationException error){if(!error.Message.Contains(EditorLocalization.Get("GraphLightTarget")))throw;}
        if(!ReferenceEquals(authored,graph.Document))throw new Exception("Rejected attachment changed graph.");
        graph.AttachObjectScript(package,b,"J");
        var independent=graph.Compile().Instantiate();independent.Start();
        var effects=independent.KeyChanged("J",true,GraphCompiler.MaxNodes).Commands;
        if(effects.Any(e=>e.EntityId!=b)||!effects.Select(e=>(e.Kind,e.Value)).SequenceEqual(expected)||
            graph.Document.Variables.Length!=2||graph.Document.Variables[1].Id==value)
            throw new Exception("Portable effect attachment did not preserve independent state and exact owner.");
        graph.Undo(false);if(!ReferenceEquals(graph.Document,authored))throw new Exception("Effect attachment not one undo.");
        graph.Undo(false);if(!ReferenceEquals(graph.Document,before))throw new Exception("Effects not one undo.");
        var motion=SceneGraphDraft.Create("Free transform",[],sceneEntities:[a,b,plain],transformTargets:[a,b]);
        var axis=motion.AddVariable("Axis",125);
        var original=motion.Document;
        if(motion.ObjectRuleVisualActions(plain).Any(GraphNodeTypes.IsTransformCommand)||
            motion.ObjectRuleVisualActions(a).Count(GraphNodeTypes.IsTransformCommand)!=5)
            throw new Exception("Free transform compatibility not reflected.");
        foreach(var (owner,step) in new (Guid,SceneGraphDraft.RuleAction)[]
        { (plain,new(GraphNodeTypes.SetPosition2D,5,SecondaryAmount:10)),
          (a,new(GraphNodeTypes.Translate2D,0,SecondaryAmount:0)),
          (a,new(GraphNodeTypes.SetScale2D,0,SecondaryAmount:100)),
          (a,new(GraphNodeTypes.SetRotation2D,5,SecondaryOperand:axis)),
          (a,new(GraphNodeTypes.SetPosition2D,5,SecondaryOperand:Guid.NewGuid())) })
        {
            try{motion.CreateObjectRule(owner,"Invalid transform",GraphNodeTypes.KeyDown,"K",[step],[],null,"",0);throw new Exception("Invalid transform accepted.");}
            catch(InvalidOperationException){}
            if(!ReferenceEquals(original,motion.Document))throw new Exception("Invalid transform changed graph.");
        }
        var moveEntry=motion.CreateObjectRule(a,"Motion",GraphNodeTypes.KeyDown,"K",
            [new(GraphNodeTypes.SetPosition2D,-50,SecondaryOperand:axis),
             new(GraphNodeTypes.Translate2D,Operand:axis,SecondaryAmount:-20),
             new(GraphNodeTypes.SetRotation2D,45),new(GraphNodeTypes.Rotate2D,-15),
             new(GraphNodeTypes.SetScale2D,100,SecondaryOperand:axis)],[],null,"",0);
        var motionAuthored=motion.Document;
        var motionPackage=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(motion.ExportObjectScript(moveEntry,a,"Motion")));
        if(GraphObjectScriptPackageFile.RequiredComponents(motionPackage)!=GraphObjectScriptPackageFile.Components.FreeTransform)
            throw new Exception("Portable transform capability missing.");
        try{motion.ValidateObjectScriptAttachment(motionPackage,plain,"J");throw new Exception("Blocked transform attachment accepted.");}
        catch(InvalidOperationException error){if(!error.Message.Contains(EditorLocalization.Get("ObjScriptFreeTransform")))throw;}
        motion.AttachObjectScript(motionPackage,b,"J");
        var motionInstance=motion.Compile().Instantiate();motionInstance.Start();
        var motionExpected=new[]{(GraphGameCommandKind.SetPosition2D,-50,125),(GraphGameCommandKind.Translate2D,125,-20),
            (GraphGameCommandKind.SetRotation2D,45,0),(GraphGameCommandKind.Rotate2D,-15,0),(GraphGameCommandKind.SetScale2D,100,125)};
        foreach(var (key,owner) in new[]{("K",a),("J",b)})
        {
            var commands=motionInstance.KeyChanged(key,true,GraphCompiler.MaxNodes).Commands;
            if(commands.Any(c=>c.EntityId!=owner)||!commands.Select(c=>(c.Kind,c.Value,c.SecondaryValue)).SequenceEqual(motionExpected))
                throw new Exception("Free transform sequence or operand mismatch.");
        }
        motion.Undo(false);if(!ReferenceEquals(motion.Document,motionAuthored))throw new Exception("Transform attachment not one undo.");
        motion.Undo(false);if(!ReferenceEquals(motion.Document,original))throw new Exception("Transform rule not one undo.");
    }

    /// <summary>Rule rows retain exact branch order and identity, even with a shared step or invalid draft cycle.</summary>
    private static void VerifyRuleProjection()
    {
        Guid a = Guid.NewGuid();
        var graph = SceneGraphDraft.Create("Rules", [a], sceneEntities:[a]);
        var count = graph.AddVariable("Count", 3);
        var root = graph.CreateObjectBranch(a, "Entry", GraphNodeTypes.TriggerEnter, "",
            GraphNodeTypes.SetVisible, 0, true, count, GraphNodeTypes.BranchIntGe, 2, null);
        var original = graph.Document;
        var steps = GraphRuleProjection.Read(original, root);
        if (steps.Length != 5 || steps[0].Node != root || steps[1].Kind != GraphRuleProjection.StepKind.Condition ||
            steps[2].Port != "true" || steps[4].Port != "false" || steps[2].Depth != 1 || steps[4].Depth != 1 ||
            !ReferenceEquals(graph.Document, original))
            throw new Exception("Rule projection changed authored order or identity.");
        var linked = original.Connections.Single(e => e.FromNodeId == steps[1].Node && e.FromPortId == "false");
        var shared = original with { Connections = original.Connections.Select(e => e.Id == linked.Id ? e with { ToNodeId = steps[3].Node } : e).ToArray() };
        var sharedSteps = GraphRuleProjection.Read(shared, root);
        if (sharedSteps[^1].Kind != GraphRuleProjection.StepKind.Reference || sharedSteps[^1].Node != steps[3].Node ||
            sharedSteps[^1].Port != "false") throw new Exception("Shared step was duplicated or hidden.");
        var cycle = shared with { Connections = shared.Connections.Append(new GraphConnection
            { Id = Guid.NewGuid(), FromNodeId = steps[3].Node, FromPortId = "out", ToNodeId = root, ToPortId = "in" }).ToArray() };
        if (GraphRuleProjection.Read(cycle, root).Count(s => s.Kind == GraphRuleProjection.StepKind.Reference) != 2)
            throw new Exception("Cycle was not bounded in rule projection.");
        var branchId=steps[1].Node;
        var yesPath=StudioFlowPath.Read(original,branchId,StudioFlowPath.Direction.Yes);
        var noPath=StudioFlowPath.Read(original,branchId,StudioFlowPath.Direction.No);
        var upstream=StudioFlowPath.Read(original,steps[3].Node,StudioFlowPath.Direction.Before);
        var allPaths=StudioFlowPath.Read(shared,branchId,StudioFlowPath.Direction.After);
        var loopPath=StudioFlowPath.Read(cycle,branchId,StudioFlowPath.Direction.No);
        if(!yesPath.Nodes.SetEquals(new[]{branchId,steps[2].Node,steps[3].Node}) ||
            !noPath.Nodes.SetEquals(new[]{branchId,steps[4].Node}) || !noPath.Edges.SetEquals(new[]{linked.Id}) ||
            !upstream.Nodes.SetEquals(new[]{root,branchId,steps[2].Node,steps[3].Node}) ||
            allPaths.Nodes.Count!=3 || allPaths.Edges.Count!=3 ||
            loopPath.Nodes.Count!=3 || loopPath.Edges.Count!=3 || loopPath.Nodes.Contains(steps[2].Node) ||
            StudioFlowPath.Read(original,Guid.Empty,StudioFlowPath.Direction.After).Nodes.Count!=0 ||
            !ReferenceEquals(graph.Document,original)) throw new Exception("Pinned flow crossed a branch or changed the draft");
        // Insert an adjacent ordinary action, move in both directions, and preserve the other branch and IDs.
        var action=steps[2].Node;
        var added=graph.InsertOnConnection(action,"out",GraphNodeTypes.Message,100,100);
        var before=graph.Document;
        if(!graph.CanMoveRuleStep(action,true)||!graph.CanMoveRuleStep(added,false)||graph.CanMoveRuleStep(action,false))
            throw new Exception("Rule movement eligibility crossed an event or condition.");
        graph.MoveRuleStep(action,true);
        var moved=graph.Document;
        var order=GraphRuleProjection.Read(moved,root);
        if(order[2].Node!=added||order[3].Node!=action||
            !moved.Nodes.SequenceEqual(before.Nodes)||!moved.Connections.Select(e=>e.Id).SequenceEqual(before.Connections.Select(e=>e.Id))||
            !moved.Connections.Contains(linked))throw new Exception("Rule move corrupted another branch, UUID or action.");
        graph.Compile();
        graph.Undo(false);if(!ReferenceEquals(graph.Document,before))throw new Exception("Rule move was not one undo.");
        graph.Undo(true);graph.MoveRuleStep(action,false);
        if(!graph.Document.Connections.SequenceEqual(before.Connections))throw new Exception("Opposite movement did not restore route.");
        var catalog=GraphFunctionRecipeCatalog.Create();
        var fn=new SceneGraphDraft(catalog,[]).LocalFunctions().Single(f=>f.Name==EditorLocalization.Get("GraphRecipeSpend"));
        var package=GraphFunctionPackage.Capture(catalog,fn.Id);
        var ready=SceneGraphDraft.Create("Ready function",[]);
        Guid stock=ready.AddVariable("Stock",9);
        var entry=ready.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var originalReady=ready.Document;
        var inputs=new Dictionary<Guid,System.Text.Json.JsonElement>{[fn.Inputs[0].Id]=System.Text.Json.JsonSerializer.SerializeToElement(stock),
            [fn.Inputs[1].Id]=System.Text.Json.JsonSerializer.SerializeToElement(4)};
        var valid=new ReadyFunctionBindings(inputs,new Dictionary<Guid,Guid>{[fn.Outputs[0].Id]=stock},new Dictionary<Guid,string>{[fn.Outputs[1].Id]="Paid"});
        var illegal=valid with{Outputs=new Dictionary<Guid,Guid>{[fn.Outputs[0].Id]=stock,[fn.Outputs[1].Id]=stock},NewOutputs=new Dictionary<Guid,string>()};
        var body=new GraphPosition{X=500,Y=800};var callPosition=new GraphPosition{X=500,Y=100};
        try{ready.InsertReadyFunction(package,entry,"out",body,callPosition,illegal);throw new Exception("Duplicate output accepted.");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(ready.Document,originalReady))throw new Exception("Rejected ready insertion changed the graph.");
        Guid call=ready.InsertReadyFunction(package,entry,"out",body,callPosition,valid);
        var paid=ready.Document.Variables.Single(v=>v.Name=="Paid").Id;
        var instance=ready.Compile().Instantiate();instance.Start();
        if(instance.ReadInt(stock)!=5||instance.ReadInt(paid)!=1||ready.LocalFunctions().Single().Id==fn.Id||ready.Find(call)?.NodeTypeId!=GraphNodeTypes.CallFunction)
            throw new Exception("Ready function execution or independent import failed.");
        var imported=ready.Document;
        var existing=ready.LocalFunctions().Single();
        var nextInputs=new Dictionary<Guid,System.Text.Json.JsonElement>{[existing.Inputs[0].Id]=System.Text.Json.JsonSerializer.SerializeToElement(stock),
            [existing.Inputs[1].Id]=System.Text.Json.JsonSerializer.SerializeToElement(3)};
        var reuse=new ReadyFunctionBindings(nextInputs,new Dictionary<Guid,Guid>{[existing.Outputs[0].Id]=stock},
            new Dictionary<Guid,string>{[existing.Outputs[1].Id]="Paid again"});
        var invalidReuse=reuse with{Outputs=new Dictionary<Guid,Guid>{[existing.Outputs[0].Id]=stock,[existing.Outputs[1].Id]=stock},NewOutputs=new Dictionary<Guid,string>()};
        try{ready.InsertLocalFunction(existing.Id,call,"out",callPosition,invalidReuse);throw new Exception("Duplicate local output accepted.");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(ready.Document,imported))throw new Exception("Rejected reuse changed graph.");
        Guid second=ready.InsertLocalFunction(existing.Id,call,"out",callPosition,reuse);
        var paidAgain=ready.Document.Variables.Single(v=>v.Name=="Paid again").Id;
        instance=ready.Compile().Instantiate();instance.Start();
        if(instance.ReadInt(stock)!=2||instance.ReadInt(paid)!=1||instance.ReadInt(paidAgain)!=1||
            !ready.Document.Functions.SequenceEqual(imported.Functions)||SceneGraphDraft.ReadId(ready.Find(second)!,"function_id")!=existing.Id)
            throw new Exception("Existing function execution or reuse failed.");
        var beforeConfigure=ready.Document;
        var current=new ReadyFunctionBindings(nextInputs,new Dictionary<Guid,Guid>{[existing.Outputs[0].Id]=stock,[existing.Outputs[1].Id]=paidAgain},new Dictionary<Guid,string>());
        if(ready.ConfigureLocalCall(second,existing.Id,current)||!ReferenceEquals(beforeConfigure,ready.Document))throw new Exception("Unchanged call recorded an edit.");
        var changedInputs=new Dictionary<Guid,System.Text.Json.JsonElement>(nextInputs){[existing.Inputs[1].Id]=System.Text.Json.JsonSerializer.SerializeToElement(1)};
        var configure=current with{Inputs=changedInputs};
        if(!ready.ConfigureLocalCall(second,existing.Id,configure)||!ready.Document.Connections.SequenceEqual(beforeConfigure.Connections)||!ready.Document.Functions.SequenceEqual(beforeConfigure.Functions)||
            !ready.Document.Nodes.Where(n=>n.Id!=second).SequenceEqual(beforeConfigure.Nodes.Where(n=>n.Id!=second)))throw new Exception("Call configuration changed its structure.");
        instance=ready.Compile().Instantiate();instance.Start();if(instance.ReadInt(stock)!=4||instance.ReadInt(paidAgain)!=1)throw new Exception("Configured call runtime value mismatch.");
        ready.Undo(false);if(!ReferenceEquals(ready.Document,beforeConfigure))throw new Exception("Call configuration was not one undo.");
        ready.Undo(false);if(!ReferenceEquals(ready.Document,imported))throw new Exception("Local function call was not one undo.");
        ready.Undo(false);if(!ReferenceEquals(ready.Document,originalReady))throw new Exception("Ready function package was not one undo.");
        VerifyGameplayFunctionRecipes();
        VerifyStateFunctionRecipes();
        VerifyMotionFunctionRecipes();
        VerifyProgressionFunctionRecipes();
    }

    /// <summary>Exercise each independent gameplay package through the actual import, call and runtime boundary values.</summary>
    private static void VerifyGameplayFunctionRecipes()
    {
        var catalog=GraphFunctionRecipeCatalog.CreateGameplay();
        var functions=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(functions.Length!=6||catalog.Variables.Length!=0)throw new Exception("Game resource catalog scope.");
        void Check(string key,int[] args,int[] expected)
        {
            var function=functions.Single(f=>f.Name==EditorLocalization.Get(key));
            var package=GraphFunctionPackage.Capture(catalog,function.Id);
            var draft=SceneGraphDraft.Create("Gameplay function",[]);
            var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var inputs=function.Inputs.Select((p,i)=>(p.Id,Value:System.Text.Json.JsonSerializer.SerializeToElement(args[i]))).ToDictionary(p=>p.Id,p=>p.Value);
            var outputs=function.Outputs.Select((p,i)=>(p.Id,Name:"Output "+i)).ToDictionary(p=>p.Id,p=>p.Name);
            draft.InsertReadyFunction(package,start,"out",new(){X=500,Y=800},new(){X=500,Y=100},new(inputs,new Dictionary<Guid,Guid>(),outputs));
            var instance=draft.Compile().Instantiate();instance.Start();
            var actual=expected.Select((_,i)=>instance.ReadInt(draft.Document.Variables.Single(v=>v.Name=="Output "+i).Id)).ToArray();
            if(!actual.SequenceEqual(expected))throw new Exception(key+" ["+string.Join(",",args)+"] -> "+string.Join(",",actual));
        }
        Check("GraphRecipeCollect",[8,5,10],[10,2,3]);Check("GraphRecipeCollect",[0,int.MaxValue,int.MaxValue],[int.MaxValue,int.MaxValue,0]);
        Check("GraphRecipeCollect",[int.MaxValue,int.MaxValue,int.MaxValue],[int.MaxValue,0,int.MaxValue]);Check("GraphRecipeCollect",[3,-1,5],[3,0,-1]);
        Check("GraphRecipeCollect",[8,9,7],[8,0,9]);Check("GraphRecipeCollect",[-1,5,10],[-1,0,5]);
        Check("GraphRecipeLoss",[9,4],[5,4,0]);Check("GraphRecipeLoss",[9,int.MaxValue],[0,9,1]);Check("GraphRecipeLoss",[0,1],[0,0,1]);
        Check("GraphRecipeLoss",[7,-1],[7,0,0]);Check("GraphRecipeLoss",[-1,3],[-1,0,0]);
        Check("GraphRecipeSplitCost",[5,7,4],[1,7,0]);Check("GraphRecipeSplitCost",[5,7,8],[0,4,0]);Check("GraphRecipeSplitCost",[5,7,15],[0,0,3]);
        Check("GraphRecipeSplitCost",[int.MaxValue,int.MaxValue,int.MaxValue],[0,int.MaxValue,0]);Check("GraphRecipeSplitCost",[-1,2,3],[-1,2,3]);
        Check("GraphRecipeGoalStatus",[7,10],[3,0]);Check("GraphRecipeGoalStatus",[10,10],[0,1]);Check("GraphRecipeGoalStatus",[int.MinValue,int.MaxValue],[int.MaxValue,0]);
        Check("GraphRecipeGoalStatus",[int.MinValue,0],[0,1]);
        Check("GraphRecipeExchange",[12,3,7,3,10],[9,10,1]);Check("GraphRecipeExchange",[2,3,7,3,10],[2,7,0]);
        Check("GraphRecipeExchange",[12,3,8,3,10],[12,8,0]);Check("GraphRecipeExchange",[int.MaxValue,int.MaxValue,0,int.MaxValue,int.MaxValue],[0,int.MaxValue,1]);
        Check("GraphRecipeExchange",[8,-1,0,1,10],[8,0,0]);Check("GraphRecipeExchange",[8,1,0,-1,10],[8,0,0]);
        Check("GraphRecipeCrossUp",[4,5,5],[1]);Check("GraphRecipeCrossUp",[5,8,5],[0]);Check("GraphRecipeCrossUp",[int.MinValue,int.MaxValue,0],[1]);
        Check("GraphRecipeCrossUp",[int.MaxValue,int.MinValue,0],[0]);
    }

    /// <summary>Run each state package through independent import and runtime, including boundary values.</summary>
    private static void VerifyStateFunctionRecipes()
    {
        var catalog=GraphFunctionRecipeCatalog.CreateStates();
        var functions=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(functions.Length!=6||catalog.Variables.Length!=0)throw new Exception("Game states catalog scope.");
        void Check(string key,int[] args,int[] expected)
        {
            var function=functions.Single(f=>f.Name==EditorLocalization.Get(key));var package=GraphFunctionPackage.Capture(catalog,function.Id);
            var draft=SceneGraphDraft.Create("State function",[]);var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var inputs=function.Inputs.Select((p,i)=>(p.Id,Value:System.Text.Json.JsonSerializer.SerializeToElement(args[i]))).ToDictionary(p=>p.Id,p=>p.Value);
            var outputs=function.Outputs.Select((p,i)=>(p.Id,Name:"Result "+i)).ToDictionary(p=>p.Id,p=>p.Name);
            draft.InsertReadyFunction(package,start,"out",new(){X=500,Y=800},new(){X=500,Y=100},new(inputs,new Dictionary<Guid,Guid>(),outputs));
            var instance=draft.Compile().Instantiate();instance.Start();
            var actual=expected.Select((_,i)=>instance.ReadInt(draft.Document.Variables.Single(v=>v.Name=="Result "+i).Id)).ToArray();
            if(!actual.SequenceEqual(expected))throw new Exception(key+" ["+string.Join(",",args)+"] -> "+string.Join(",",actual));
        }
        Check("GraphRecipeTransition",[0,0,1],[1,1]);Check("GraphRecipeTransition",[2,0,1],[2,0]);Check("GraphRecipeTransition",[7,7,7],[7,0]);
        Check("GraphRecipeTransition",[int.MinValue,int.MinValue,int.MaxValue],[int.MaxValue,1]);
        Check("GraphRecipeCycleState",[0,3],[1]);Check("GraphRecipeCycleState",[2,3],[0]);Check("GraphRecipeCycleState",[-1,3],[0]);
        Check("GraphRecipeCycleState",[3,3],[0]);Check("GraphRecipeCycleState",[0,0],[0]);Check("GraphRecipeCycleState",[int.MaxValue-2,int.MaxValue],[int.MaxValue-1]);
        Check("GraphRecipeCooldown",[12,5],[7,0]);Check("GraphRecipeCooldown",[12,12],[0,1]);Check("GraphRecipeCooldown",[12,int.MaxValue],[0,1]);
        Check("GraphRecipeCooldown",[12,-1],[12,0]);Check("GraphRecipeCooldown",[int.MinValue,0],[0,1]);Check("GraphRecipeCooldown",[int.MaxValue,1],[int.MaxValue-1,0]);
        Check("GraphRecipeHysteresis",[0,5,0,10],[0]);Check("GraphRecipeHysteresis",[-1,5,0,10],[1]);Check("GraphRecipeHysteresis",[1,0,0,10],[0]);
        Check("GraphRecipeHysteresis",[0,10,0,10],[1]);Check("GraphRecipeHysteresis",[1,5,10,0],[1]);Check("GraphRecipeHysteresis",[0,5,5,5],[1]);
        Check("GraphRecipeHysteresis",[1,int.MinValue,int.MaxValue,int.MinValue],[0]);
        Check("GraphRecipeEdges",[0,-1],[1,0,1]);Check("GraphRecipeEdges",[1,0],[0,1,1]);Check("GraphRecipeEdges",[1,-1],[0,0,0]);Check("GraphRecipeEdges",[0,0],[0,0,0]);
        Check("GraphRecipeCrossDown",[9,5,5],[1]);Check("GraphRecipeCrossDown",[5,4,5],[0]);Check("GraphRecipeCrossDown",[int.MaxValue,int.MinValue,0],[1]);
        Check("GraphRecipeCrossDown",[int.MinValue,int.MaxValue,0],[0]);
    }

    /// <summary>Check all motion recipes through real package capture, independent configured import and graph execution.</summary>
    private static void VerifyMotionFunctionRecipes()
    {
        var catalog=GraphFunctionRecipeCatalog.CreateMotion();
        var functions=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(functions.Length!=6||catalog.Variables.Length!=0)throw new Exception("Motion catalog scope.");
        void Check(string key,int[] args,int[] expected)
        {
            var function=functions.Single(f=>f.Name==EditorLocalization.Get(key));var package=GraphFunctionPackage.Capture(catalog,function.Id);
            var draft=SceneGraphDraft.Create("Motion function",[]);var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var inputs=function.Inputs.Select((p,i)=>(p.Id,Value:System.Text.Json.JsonSerializer.SerializeToElement(args[i]))).ToDictionary(p=>p.Id,p=>p.Value);
            var outputs=function.Outputs.Select((p,i)=>(p.Id,Name:"Result "+i)).ToDictionary(p=>p.Id,p=>p.Name);
            draft.InsertReadyFunction(package,start,"out",new(){X=500,Y=800},new(){X=500,Y=100},new(inputs,new Dictionary<Guid,Guid>(),outputs));
            var instance=draft.Compile().Instantiate();instance.Start();
            var actual=expected.Select((_,i)=>instance.ReadInt(draft.Document.Variables.Single(v=>v.Name=="Result "+i).Id)).ToArray();
            if(!actual.SequenceEqual(expected))throw new Exception(key+" ["+string.Join(",",args)+"] -> "+string.Join(",",actual));
        }
        Check("GraphRecipeAxis",[0,0,10],[0]);Check("GraphRecipeAxis",[1,0,10],[-10]);Check("GraphRecipeAxis",[0,-1,int.MaxValue],[int.MaxValue]);
        Check("GraphRecipeAxis",[1,1,int.MaxValue],[0]);Check("GraphRecipeAxis",[int.MinValue,0,int.MaxValue],[-int.MaxValue]);Check("GraphRecipeAxis",[0,1,-1],[0]);
        Check("GraphRecipeApproach",[0,10,3],[3]);Check("GraphRecipeApproach",[8,10,3],[10]);Check("GraphRecipeApproach",[10,0,3],[7]);
        Check("GraphRecipeApproach",[2,0,3],[0]);Check("GraphRecipeApproach",[5,5,3],[5]);Check("GraphRecipeApproach",[0,10,0],[0]);
        Check("GraphRecipeApproach",[int.MaxValue-1,int.MaxValue,int.MaxValue],[int.MaxValue]);Check("GraphRecipeApproach",[int.MinValue+1,int.MinValue,int.MaxValue],[int.MinValue]);
        Check("GraphRecipeApproach",[int.MinValue,int.MaxValue,int.MaxValue],[-1]);Check("GraphRecipeApproach",[int.MaxValue,int.MinValue,int.MaxValue],[0]);
        Check("GraphRecipeDeadzone",[2,2],[0]);Check("GraphRecipeDeadzone",[-2,2],[0]);Check("GraphRecipeDeadzone",[-3,2],[-3]);
        Check("GraphRecipeDeadzone",[3,2],[3]);Check("GraphRecipeDeadzone",[int.MinValue,int.MaxValue],[int.MinValue]);Check("GraphRecipeDeadzone",[3,-1],[3]);
        Check("GraphRecipePingPong",[0,4,1],[1,1]);Check("GraphRecipePingPong",[3,4,1],[2,-1]);Check("GraphRecipePingPong",[2,4,-1],[1,-1]);Check("GraphRecipePingPong",[0,4,-1],[1,1]);
        Check("GraphRecipePingPong",[int.MaxValue,int.MaxValue,1],[int.MaxValue-2,-1]);Check("GraphRecipePingPong",[-5,4,0],[1,1]);Check("GraphRecipePingPong",[4,1,-1],[0,1]);
        Check("GraphRecipeGridSnap",[19,10],[10]);Check("GraphRecipeGridSnap",[-19,10],[-10]);Check("GraphRecipeGridSnap",[int.MinValue,1],[int.MinValue]);
        Check("GraphRecipeGridSnap",[int.MinValue,int.MaxValue],[-int.MaxValue]);Check("GraphRecipeGridSnap",[5,0],[5]);
        Check("GraphRecipeNear",[5,5,0],[1]);Check("GraphRecipeNear",[6,5,0],[0]);Check("GraphRecipeNear",[3,5,2],[1]);Check("GraphRecipeNear",[7,5,2],[1]);
        Check("GraphRecipeNear",[2,5,2],[0]);Check("GraphRecipeNear",[8,5,2],[0]);Check("GraphRecipeNear",[5,5,-1],[0]);
        Check("GraphRecipeNear",[int.MaxValue,int.MinValue,int.MaxValue],[0]);Check("GraphRecipeNear",[int.MinValue,int.MaxValue,int.MaxValue],[0]);
        Check("GraphRecipeNear",[int.MaxValue,int.MaxValue-1,2],[1]);Check("GraphRecipeNear",[int.MinValue,int.MinValue+1,2],[1]);
    }

    /// <summary>Exercise each new economy package through its actual import, isolated call, and boundary values.</summary>
    private static void VerifyProgressionFunctionRecipes()
    {
        var catalog=GraphFunctionRecipeCatalog.CreateProgression();
        var functions=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(functions.Length!=6||catalog.Variables.Length!=0)throw new Exception("Progression catalog scope.");
        void Check(string key,int[] args,int[] expected)
        {
            var function=functions.Single(f=>f.Name==EditorLocalization.Get(key));var package=GraphFunctionPackage.Capture(catalog,function.Id);
            var draft=SceneGraphDraft.Create("Progression function",[]);var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var inputs=function.Inputs.Select((p,i)=>(p.Id,Value:System.Text.Json.JsonSerializer.SerializeToElement(args[i]))).ToDictionary(p=>p.Id,p=>p.Value);
            var outputs=function.Outputs.Select((p,i)=>(p.Id,Name:"Result "+i)).ToDictionary(p=>p.Id,p=>p.Name);
            draft.InsertReadyFunction(package,start,"out",new(){X=500,Y=800},new(){X=500,Y=100},new(inputs,new Dictionary<Guid,Guid>(),outputs));
            var instance=draft.Compile().Instantiate();instance.Start();
            var actual=expected.Select((_,i)=>instance.ReadInt(draft.Document.Variables.Single(v=>v.Name=="Result "+i).Id)).ToArray();
            if(!actual.SequenceEqual(expected))throw new Exception(key+" ["+string.Join(",",args)+"] -> "+string.Join(",",actual));
        }
        Check("GraphRecipeExperienceLevels",[250,100],[2,50,1]);Check("GraphRecipeExperienceLevels",[10,100],[0,10,1]);
        Check("GraphRecipeExperienceLevels",[int.MaxValue,1],[int.MaxValue,0,1]);Check("GraphRecipeExperienceLevels",[25,0],[0,25,0]);
        Check("GraphRecipeExperienceLevels",[int.MinValue,1],[0,int.MinValue,0]);
        Check("GraphRecipeClaimOnce",[1,0],[1,1]);Check("GraphRecipeClaimOnce",[1,1],[0,1]);Check("GraphRecipeClaimOnce",[0,0],[0,0]);
        Check("GraphRecipeClaimOnce",[0,-1],[0,1]);Check("GraphRecipeClaimOnce",[-1,0],[1,1]);
        Check("GraphRecipeRewardMultiplier",[5,4,50],[20,1]);Check("GraphRecipeRewardMultiplier",[5,4,12],[12,1]);
        Check("GraphRecipeRewardMultiplier",[int.MaxValue,int.MaxValue,int.MaxValue],[int.MaxValue,1]);
        Check("GraphRecipeRewardMultiplier",[int.MaxValue,0,100],[0,1]);Check("GraphRecipeRewardMultiplier",[-1,2,100],[0,0]);
        Check("GraphRecipeRewardMultiplier",[5,-1,100],[0,0]);Check("GraphRecipeRewardMultiplier",[5,2,-1],[0,0]);
        Check("GraphRecipeBatchCraft",[14,3,7],[4,2,1]);Check("GraphRecipeBatchCraft",[14,3,2],[2,8,1]);
        Check("GraphRecipeBatchCraft",[int.MaxValue,int.MaxValue,int.MaxValue],[1,0,1]);Check("GraphRecipeBatchCraft",[int.MaxValue,1,int.MaxValue],[int.MaxValue,0,1]);
        Check("GraphRecipeBatchCraft",[7,0,2],[0,7,0]);Check("GraphRecipeBatchCraft",[7,1,-1],[0,7,0]);
        Check("GraphRecipeBatchCraft",[7,1,0],[0,7,1]);Check("GraphRecipeBatchCraft",[-1,2,3],[0,-1,0]);
        Check("GraphRecipePriceDiscount",[99,10],[90,9,1]);Check("GraphRecipePriceDiscount",[101,33],[68,33,1]);
        Check("GraphRecipePriceDiscount",[int.MaxValue,100],[0,int.MaxValue,1]);Check("GraphRecipePriceDiscount",[int.MaxValue,99],[21474837,2126008810,1]);
        Check("GraphRecipePriceDiscount",[int.MaxValue,0],[int.MaxValue,0,1]);Check("GraphRecipePriceDiscount",[12,101],[12,0,0]);
        Check("GraphRecipePriceDiscount",[12,-1],[12,0,0]);Check("GraphRecipePriceDiscount",[-1,10],[-1,0,0]);
        Check("GraphRecipeStackTransfer",[8,7,10,5],[5,10,3]);Check("GraphRecipeStackTransfer",[2,0,10,5],[0,2,2]);
        Check("GraphRecipeStackTransfer",[int.MaxValue,0,int.MaxValue,int.MaxValue],[0,int.MaxValue,int.MaxValue]);
        Check("GraphRecipeStackTransfer",[int.MaxValue,int.MaxValue-1,int.MaxValue,int.MaxValue],[int.MaxValue-1,int.MaxValue,1]);
        Check("GraphRecipeStackTransfer",[8,12,10,5],[8,12,0]);Check("GraphRecipeStackTransfer",[8,0,10,-1],[8,0,0]);
    }

    /// <summary>Each UI and collection helper is imported as an ordinary editable function and executed at signed Int32 boundaries.</summary>
    private static void VerifyInterfaceFunctionRecipes()
    {
        var catalog=GraphFunctionRecipeCatalog.CreateInterface();
        var functions=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(functions.Length!=6||catalog.Variables.Length!=0)throw new Exception("Interface catalog scope.");
        void Check(string key,int[] args,int[] expected)
        {
            var function=functions.Single(f=>f.Name==EditorLocalization.Get(key));var package=GraphFunctionPackage.Capture(catalog,function.Id);
            var draft=SceneGraphDraft.Create("Interface helper",[]);var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var inputs=function.Inputs.Select((p,i)=>(p.Id,Value:System.Text.Json.JsonSerializer.SerializeToElement(args[i]))).ToDictionary(p=>p.Id,p=>p.Value);
            var outputs=function.Outputs.Select((p,i)=>(p.Id,Name:"Result "+i)).ToDictionary(p=>p.Id,p=>p.Name);
            draft.InsertReadyFunction(package,start,"out",new(){X=500,Y=800},new(){X=500,Y=100},new(inputs,new Dictionary<Guid,Guid>(),outputs));
            var instance=draft.Compile().Instantiate();instance.Start();
            var actual=expected.Select((_,i)=>instance.ReadInt(draft.Document.Variables.Single(v=>v.Name=="Result "+i).Id)).ToArray();
            if(!actual.SequenceEqual(expected))throw new Exception(key+" ["+string.Join(",",args)+"] -> "+string.Join(",",actual));
        }
        Check("GraphRecipePageCount",[0,5],[0,1]);Check("GraphRecipePageCount",[12,5],[3,1]);
        Check("GraphRecipePageCount",[int.MaxValue,1],[int.MaxValue,1]);Check("GraphRecipePageCount",[int.MaxValue,int.MaxValue],[1,1]);
        Check("GraphRecipePageCount",[-1,5],[0,0]);Check("GraphRecipePageCount",[1,0],[0,0]);
        Check("GraphRecipePageRange",[12,5,0],[0,0,5,1]);Check("GraphRecipePageRange",[12,5,100],[2,10,12,1]);
        Check("GraphRecipePageRange",[12,5,-1],[0,0,5,1]);Check("GraphRecipePageRange",[int.MaxValue,1,int.MaxValue],[int.MaxValue-1,int.MaxValue-1,int.MaxValue,1]);
        Check("GraphRecipePageRange",[int.MaxValue,int.MaxValue,5],[0,0,int.MaxValue,1]);Check("GraphRecipePageRange",[0,5,1],[0,0,0,1]);
        Check("GraphRecipePageRange",[12,0,1],[0,0,0,0]);
        Check("GraphRecipeSelectItem",[1,1,5],[-1,1]);Check("GraphRecipeSelectItem",[-1,0,1],[0,1]);
        Check("GraphRecipeSelectItem",[1,4,4],[1,0]);Check("GraphRecipeSelectItem",[3,-1,5],[3,0]);
        Check("GraphRecipeListMove",[2,5,2],[4]);Check("GraphRecipeListMove",[2,5,int.MaxValue],[4]);Check("GraphRecipeListMove",[2,5,int.MinValue],[0]);
        Check("GraphRecipeListMove",[int.MaxValue,int.MaxValue,int.MaxValue],[int.MaxValue-1]);Check("GraphRecipeListMove",[int.MinValue,5,0],[0]);Check("GraphRecipeListMove",[0,0,0],[-1]);
        Check("GraphRecipeGridIndex",[2,1,4,10],[9,1]);Check("GraphRecipeGridIndex",[2,2,4,10],[-1,0]);
        Check("GraphRecipeGridIndex",[0,0,0,1],[-1,0]);Check("GraphRecipeGridIndex",[int.MaxValue,0,1,int.MaxValue],[-1,0]);
        Check("GraphRecipeGridIndex",[int.MaxValue-1,0,1,int.MaxValue],[int.MaxValue-1,1]);
        Check("GraphRecipeGridIndex",[1,0,int.MaxValue-1,int.MaxValue],[int.MaxValue-1,1]);
        Check("GraphRecipeGridIndex",[1,int.MaxValue-2,int.MaxValue-1,int.MaxValue],[-1,0]);
        Check("GraphRecipeGridCell",[9,4,10],[2,1,1]);Check("GraphRecipeGridCell",[10,4,10],[-1,-1,0]);
        Check("GraphRecipeGridCell",[int.MaxValue-1,1,int.MaxValue],[int.MaxValue-1,0,1]);
        Check("GraphRecipeGridCell",[int.MaxValue-1,int.MaxValue,int.MaxValue],[0,int.MaxValue-1,1]);
        Check("GraphRecipeGridCell",[-1,4,10],[-1,-1,0]);
    }

    /// <summary>Import and call the character helpers through the normal portable graph path, including Int32 boundaries.</summary>
    private static void VerifyCharacterFunctionRecipes()
    {
        var catalog=GraphFunctionRecipeCatalog.CreateCharacter();
        var functions=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(functions.Length!=6||catalog.Variables.Length!=0)throw new Exception("Character catalog scope.");
        void Check(string key,int[] args,int[] expected)
        {
            var function=functions.Single(f=>f.Name==EditorLocalization.Get(key));var package=GraphFunctionPackage.Capture(catalog,function.Id);
            var draft=SceneGraphDraft.Create("Character helper",[]);var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var inputs=function.Inputs.Select((p,i)=>(p.Id,Value:System.Text.Json.JsonSerializer.SerializeToElement(args[i]))).ToDictionary(p=>p.Id,p=>p.Value);
            var outputs=function.Outputs.Select((p,i)=>(p.Id,Name:"Result "+i)).ToDictionary(p=>p.Id,p=>p.Name);
            draft.InsertReadyFunction(package,start,"out",new(){X=500,Y=800},new(){X=500,Y=100},new(inputs,new Dictionary<Guid,Guid>(),outputs));
            var instance=draft.Compile().Instantiate();instance.Start();
            var actual=expected.Select((_,i)=>instance.ReadInt(draft.Document.Variables.Single(v=>v.Name=="Result "+i).Id)).ToArray();
            if(!actual.SequenceEqual(expected))throw new Exception(key+" ["+string.Join(",",args)+"] -> "+string.Join(",",actual));
        }
        Check("GraphRecipeShieldDamage",[100,20,10],[100,10,0]);Check("GraphRecipeShieldDamage",[100,20,35],[85,0,0]);
        Check("GraphRecipeShieldDamage",[15,20,35],[0,0,1]);Check("GraphRecipeShieldDamage",[0,20,35],[0,20,1]);
        Check("GraphRecipeShieldDamage",[int.MaxValue,0,int.MaxValue],[0,0,1]);Check("GraphRecipeShieldDamage",[1,int.MaxValue,int.MaxValue],[1,0,0]);
        Check("GraphRecipeShieldDamage",[25,3,-1],[25,3,0]);
        Check("GraphRecipeRegenerateHealth",[75,100,10,1],[85,10]);Check("GraphRecipeRegenerateHealth",[95,100,10,1],[100,5]);
        Check("GraphRecipeRegenerateHealth",[0,100,25,1],[0,0]);Check("GraphRecipeRegenerateHealth",[95,100,10,0],[95,0]);
        Check("GraphRecipeRegenerateHealth",[int.MaxValue-1,int.MaxValue,int.MaxValue,1],[int.MaxValue,1]);
        Check("GraphRecipeRegenerateHealth",[10,9,10,1],[10,0]);Check("GraphRecipeRegenerateHealth",[10,100,-1,1],[10,0]);
        Check("GraphRecipeStaminaGate",[10,5,1,1],[5,1]);Check("GraphRecipeStaminaGate",[4,5,1,1],[4,0]);
        Check("GraphRecipeStaminaGate",[10,5,0,1],[10,0]);Check("GraphRecipeStaminaGate",[10,5,1,0],[10,0]);
        Check("GraphRecipeStaminaGate",[int.MaxValue,int.MaxValue,1,1],[0,1]);Check("GraphRecipeStaminaGate",[1,-10,1,1],[1,0]);
        Check("GraphRecipeEffectTick",[60,1],[59,1,0]);Check("GraphRecipeEffectTick",[1,1],[0,0,1]);
        Check("GraphRecipeEffectTick",[0,1],[0,0,0]);Check("GraphRecipeEffectTick",[10,-1],[10,1,0]);
        Check("GraphRecipeEffectTick",[int.MaxValue,int.MaxValue],[0,0,1]);Check("GraphRecipeEffectTick",[int.MinValue,1],[int.MinValue,0,0]);
        Check("GraphRecipeEffectStack",[1,3,30,60],[2,60,1]);Check("GraphRecipeEffectStack",[3,3,90,60],[3,90,1]);
        Check("GraphRecipeEffectStack",[int.MaxValue,int.MaxValue,0,int.MaxValue],[int.MaxValue,int.MaxValue,1]);
        Check("GraphRecipeEffectStack",[0,0,0,60],[0,0,0]);Check("GraphRecipeEffectStack",[3,2,90,60],[3,90,0]);
        Check("GraphRecipeRevive",[0,100,25,1],[25,1]);Check("GraphRecipeRevive",[0,100,125,1],[100,1]);
        Check("GraphRecipeRevive",[1,100,25,1],[1,0]);Check("GraphRecipeRevive",[0,100,25,0],[0,0]);
        Check("GraphRecipeRevive",[0,int.MaxValue,int.MaxValue,1],[int.MaxValue,1]);
        Check("GraphRecipeRevive",[0,0,25,1],[0,0]);Check("GraphRecipeRevive",[-1,100,25,1],[-1,0]);
    }

    /// <summary>Exercise the new decision functions through ordinary import and exact runtime results.</summary>
    private static void VerifySpatialFunctionRecipes()
    {
        var catalog=GraphFunctionRecipeCatalog.CreateSpatial();
        var functions=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(functions.Length!=6||catalog.Variables.Length!=0)throw new Exception("Spatial catalog scope.");
        void Check(string key,int[] args,int[] expected)
        {
            var function=functions.Single(f=>f.Name==EditorLocalization.Get(key));var package=GraphFunctionPackage.Capture(catalog,function.Id);
            var draft=SceneGraphDraft.Create("Spatial helper",[]);var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var inputs=function.Inputs.Select((p,i)=>(p.Id,Value:System.Text.Json.JsonSerializer.SerializeToElement(args[i]))).ToDictionary(p=>p.Id,p=>p.Value);
            var outputs=function.Outputs.Select((p,i)=>(p.Id,Name:"Result "+i)).ToDictionary(p=>p.Id,p=>p.Name);
            draft.InsertReadyFunction(package,start,"out",new(){X=500,Y=800},new(){X=500,Y=100},new(inputs,new Dictionary<Guid,Guid>(),outputs));
            var instance=draft.Compile().Instantiate();instance.Start();
            var actual=expected.Select((_,i)=>instance.ReadInt(draft.Document.Variables.Single(v=>v.Name=="Result "+i).Id)).ToArray();
            if(!actual.SequenceEqual(expected))throw new Exception(key+" ["+string.Join(",",args)+"] -> "+string.Join(",",actual));
        }
        Check("GraphRecipePointInRect",[10,0,0,0,10,10],[1]);Check("GraphRecipePointInRect",[11,1,0,0,10,10],[0]);
        Check("GraphRecipePointInRect",[0,0,1,0,-1,1],[0]);Check("GraphRecipePointInRect",[int.MinValue,int.MaxValue,int.MinValue,0,0,int.MaxValue],[1]);
        Check("GraphRecipeRectOverlap",[0,0,10,10,9,9,20,20],[1]);Check("GraphRecipeRectOverlap",[0,0,10,10,10,0,20,10],[0]);
        Check("GraphRecipeRectOverlap",[1,0,1,10,0,0,10,10],[0]);
        Check("GraphRecipeCellAt",[-1,32],[-1,31,1]);Check("GraphRecipeCellAt",[64,32],[2,0,1]);
        Check("GraphRecipeCellAt",[int.MinValue,3],[-715827883,1,1]);Check("GraphRecipeCellAt",[10,0],[0,0,0]);
        Check("GraphRecipeCellOrigin",[-3,32],[-96,1]);Check("GraphRecipeCellOrigin",[int.MinValue,1],[int.MinValue,1]);
        Check("GraphRecipeCellOrigin",[-1073741824,2],[int.MinValue,1]);Check("GraphRecipeCellOrigin",[int.MaxValue,2],[0,0]);
        Check("GraphRecipeGridNeighbor",[2,3,5,6,-1,1],[1,4,1]);Check("GraphRecipeGridNeighbor",[0,0,5,6,-1,0],[0,0,0]);
        Check("GraphRecipeGridNeighbor",[int.MaxValue-2,0,int.MaxValue,1,1,0],[int.MaxValue-1,0,1]);
        Check("GraphRecipeRectIntersection",[0,0,10,10,5,-2,20,6],[5,0,10,6,1]);
        Check("GraphRecipeRectIntersection",[0,0,10,10,10,2,20,8],[0,0,0,0,0]);
        Check("GraphRecipeRectIntersection",[int.MinValue,int.MinValue,int.MaxValue,int.MaxValue,-1,-1,1,1],[-1,-1,1,1,1]);
    }

    /// <summary>Validate all six elapsed-time helpers by importing editable bodies and dispatching their real graph code.</summary>
    private static void VerifyTimingFunctionRecipes()
    {
        var catalog=GraphFunctionRecipeCatalog.CreateTiming();
        var functions=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(functions.Length!=6||catalog.Variables.Length!=0)throw new Exception("Timing catalog scope.");
        void Check(string key,int[] args,int[] expected)
        {
            var function=functions.Single(f=>f.Name==EditorLocalization.Get(key));var package=GraphFunctionPackage.Capture(catalog,function.Id);
            var draft=SceneGraphDraft.Create("Timing helper",[]);var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var inputs=function.Inputs.Select((p,i)=>(p.Id,Value:System.Text.Json.JsonSerializer.SerializeToElement(args[i]))).ToDictionary(p=>p.Id,p=>p.Value);
            var outputs=function.Outputs.Select((p,i)=>(p.Id,Name:"Result "+i)).ToDictionary(p=>p.Id,p=>p.Name);
            draft.InsertReadyFunction(package,start,"out",new(){X=500,Y=800},new(){X=500,Y=100},new(inputs,new Dictionary<Guid,Guid>(),outputs));
            var instance=draft.Compile().Instantiate();instance.Start();
            var actual=expected.Select((_,i)=>instance.ReadInt(draft.Document.Variables.Single(v=>v.Name=="Result "+i).Id)).ToArray();
            if(!actual.SequenceEqual(expected))throw new Exception(key+" ["+string.Join(",",args)+"] -> "+string.Join(",",actual));
        }
        Check("GraphRecipeClockParts",[3661,60],[1,1,1,1]);Check("GraphRecipeClockParts",[int.MaxValue,1],[35791394,7,0,1]);
        Check("GraphRecipeClockParts",[-1,60],[0,0,0,0]);Check("GraphRecipeClockParts",[1,0],[0,0,0,0]);
        Check("GraphRecipeDurationToTicks",[5,60],[300,1]);Check("GraphRecipeDurationToTicks",[0,60],[0,1]);
        Check("GraphRecipeDurationToTicks",[1073741823,2],[2147483646,1]);Check("GraphRecipeDurationToTicks",[int.MaxValue,2],[0,0]);
        Check("GraphRecipeDurationToTicks",[10,0],[0,0]);
        Check("GraphRecipePeriodCount",[125,60],[2,5,1]);Check("GraphRecipePeriodCount",[int.MaxValue,1],[int.MaxValue,0,1]);
        Check("GraphRecipePeriodCount",[1,-1],[0,0,0]);
        Check("GraphRecipeTimedFrame",[90,4,8],[6,2,1]);Check("GraphRecipeTimedFrame",[int.MaxValue,int.MaxValue,int.MaxValue],[1,0,1]);
        Check("GraphRecipeTimedFrame",[90,4,0],[0,0,0]);Check("GraphRecipeTimedFrame",[-1,4,8],[0,0,0]);
        Check("GraphRecipeCycleWindow",[70,60,10,30],[1,10,1]);Check("GraphRecipeCycleWindow",[90,60,10,30],[0,30,1]);
        Check("GraphRecipeCycleWindow",[65,60,50,10],[1,5,1]);Check("GraphRecipeCycleWindow",[70,60,50,10],[0,10,1]);
        Check("GraphRecipeCycleWindow",[50,60,50,10],[1,50,1]);Check("GraphRecipeCycleWindow",[5,60,5,5],[0,5,1]);
        Check("GraphRecipeCycleWindow",[59,60,50,60],[1,59,1]);Check("GraphRecipeCycleWindow",[1,60,60,1],[0,0,0]);
        Check("GraphRecipeCountdownParts",[1,120,60],[119,2,0,1]);Check("GraphRecipeCountdownParts",[60,120,60],[60,1,0,1]);
        Check("GraphRecipeCountdownParts",[120,120,60],[0,0,1,1]);Check("GraphRecipeCountdownParts",[1,0,60],[0,0,1,1]);
        Check("GraphRecipeCountdownParts",[0,int.MaxValue,1],[int.MaxValue,int.MaxValue,0,1]);
        Check("GraphRecipeCountdownParts",[0,int.MaxValue,2],[int.MaxValue,1073741824,0,1]);
        Check("GraphRecipeCountdownParts",[-1,100,60],[0,0,0,0]);
    }

    /// <summary>Exercise the ordinary graph nodes at exact Int32 boundaries and verify the importable parameter-only group.</summary>
    private static void VerifyNumberFunctionRecipes()
    {
        var catalog=GraphFunctionRecipeCatalog.CreateNumbers();
        var functions=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(functions.Length!=6||catalog.Variables.Length!=0)throw new Exception("Numbers catalog scope.");
        void Check(string key,int[] args,int[] expected)
        {
            var function=functions.Single(f=>f.Name==EditorLocalization.Get(key));var package=GraphFunctionPackage.Capture(catalog,function.Id);
            var draft=SceneGraphDraft.Create("Number helper",[]);var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var inputs=function.Inputs.Select((p,i)=>(p.Id,Value:System.Text.Json.JsonSerializer.SerializeToElement(args[i]))).ToDictionary(p=>p.Id,p=>p.Value);
            var outputs=function.Outputs.Select((p,i)=>(p.Id,Name:"Result "+i)).ToDictionary(p=>p.Id,p=>p.Name);
            draft.InsertReadyFunction(package,start,"out",new(){X=500,Y=800},new(){X=500,Y=100},new(inputs,new Dictionary<Guid,Guid>(),outputs));
            var instance=draft.Compile().Instantiate();instance.Start();
            var actual=expected.Select((_,i)=>instance.ReadInt(draft.Document.Variables.Single(v=>v.Name=="Result "+i).Id)).ToArray();
            if(!actual.SequenceEqual(expected))throw new Exception(key+" ["+string.Join(",",args)+"] -> "+string.Join(",",actual));
        }
        Check("GraphRecipeCeilingDivide",[5,4],[2,1]);Check("GraphRecipeCeilingDivide",[0,1],[0,1]);
        Check("GraphRecipeCeilingDivide",[int.MaxValue,2],[1073741824,1]);Check("GraphRecipeCeilingDivide",[int.MaxValue,1],[int.MaxValue,1]);
        Check("GraphRecipeCeilingDivide",[-1,4],[0,0]);Check("GraphRecipeCeilingDivide",[8,0],[0,0]);
        foreach(var (a,b) in new (int,int)[]{(int.MinValue,1),(int.MaxValue,-1),(int.MinValue,int.MinValue),(int.MaxValue,int.MaxValue),
            (int.MaxValue,int.MinValue),(int.MinValue,int.MaxValue),(8,-5),(-8,5),(0,0),(-8,-5)})
            Check("GraphRecipeSaturatingSubtract",[a,b],[(int)Math.Clamp((long)a-b,int.MinValue,int.MaxValue)]);
        foreach(var (a,p) in new (int,int)[]{(int.MaxValue,100),(int.MaxValue,63),(99,75),(123,33),(0,50),(5,0)})
            Check("GraphRecipePercentOf",[a,p],[(int)((long)a*p/100),1]);
        Check("GraphRecipePercentOf",[-1,50],[0,0]);Check("GraphRecipePercentOf",[100,101],[0,0]);Check("GraphRecipePercentOf",[100,-1],[0,0]);
        Check("GraphRecipeNeighborMultiples",[37,10],[30,40,1]);Check("GraphRecipeNeighborMultiples",[30,10],[30,30,1]);
        Check("GraphRecipeNeighborMultiples",[int.MaxValue,2],[int.MaxValue-1,0,0]);Check("GraphRecipeNeighborMultiples",[int.MaxValue,1],[int.MaxValue,int.MaxValue,1]);
        Check("GraphRecipeNeighborMultiples",[-1,10],[0,0,0]);Check("GraphRecipeNeighborMultiples",[20,0],[0,0,0]);
        Check("GraphRecipeFairShare",[10,3,0],[4,1]);Check("GraphRecipeFairShare",[10,3,1],[3,1]);Check("GraphRecipeFairShare",[10,3,2],[3,1]);
        Check("GraphRecipeFairShare",[int.MaxValue,2,0],[1073741824,1]);Check("GraphRecipeFairShare",[int.MaxValue,2,1],[1073741823,1]);
        Check("GraphRecipeFairShare",[10,3,3],[0,0]);Check("GraphRecipeFairShare",[10,0,0],[0,0]);Check("GraphRecipeFairShare",[10,3,-1],[0,0]);
        foreach(var (a,b) in new (int,int)[]{(int.MinValue,-1),(int.MinValue,1),(int.MinValue,0),(int.MaxValue,2),
            (int.MaxValue,1),(int.MaxValue,-1),(-1073741824,2),(-1073741825,2),(2,-1073741824),(2,-1073741825),
            (-46340,-46340),(-46341,-46341),(-7,9),(7,-9),(7,9),(0,int.MinValue)})
        {
            long product=(long)a*b;
            Check("GraphRecipeCheckedProduct",[a,b],product is >=int.MinValue and <=int.MaxValue?[(int)product,1]:[0,0]);
        }
    }

    private static void VerifyDecisionsFunctionRecipes()
    {
        var catalog=GraphFunctionRecipeCatalog.CreateDecisions();
        var functions=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(functions.Length!=6||catalog.Variables.Length!=0)throw new Exception("Decisions catalog scope.");
        void Check(string key,int[] args,int[] expected)
        {
            var function=functions.Single(f=>f.Name==EditorLocalization.Get(key));var package=GraphFunctionPackage.Capture(catalog,function.Id);
            var draft=SceneGraphDraft.Create("Decisions helper",[]);var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var inputs=function.Inputs.Select((p,i)=>(p.Id,Value:System.Text.Json.JsonSerializer.SerializeToElement(args[i]))).ToDictionary(p=>p.Id,p=>p.Value);
            var outputs=function.Outputs.Select((p,i)=>(p.Id,Name:"Result "+i)).ToDictionary(p=>p.Id,p=>p.Name);
            draft.InsertReadyFunction(package,start,"out",new(){X=500,Y=800},new(){X=500,Y=100},new(inputs,new Dictionary<Guid,Guid>(),outputs));
            var instance=draft.Compile().Instantiate();instance.Start();
            var actual=expected.Select((_,i)=>instance.ReadInt(draft.Document.Variables.Single(v=>v.Name=="Result "+i).Id)).ToArray();
            if(!actual.SequenceEqual(expected))throw new Exception(key+" ["+string.Join(",",args)+"] -> "+string.Join(",",actual));
        }
        Check("GraphRecipeFlagCount",[0,-1,int.MaxValue],[2]);Check("GraphRecipeFlagCount",[0,0,0],[0]);
        Check("GraphRecipeQuorum",[1,0,-1,2],[2,1]);Check("GraphRecipeQuorum",[1,0,0,2],[1,0]);
        Check("GraphRecipeQuorum",[0,0,0,0],[0,1]);Check("GraphRecipeQuorum",[1,1,1,4],[3,0]);
        Check("GraphRecipePriorityFlag",[1,2,3],[1]);Check("GraphRecipePriorityFlag",[0,-2,3],[2]);
        Check("GraphRecipePriorityFlag",[0,0,int.MinValue],[3]);Check("GraphRecipePriorityFlag",[0,0,0],[0]);
        Check("GraphRecipeLatchFlag",[0,1,0],[1]);Check("GraphRecipeLatchFlag",[1,1,-1],[0]);
        Check("GraphRecipeLatchFlag",[-1,0,0],[1]);Check("GraphRecipeLatchFlag",[0,0,0],[0]);
        Check("GraphRecipeVetoGate",[1,-1,0],[1]);Check("GraphRecipeVetoGate",[1,1,1],[0]);Check("GraphRecipeVetoGate",[0,1,0],[0]);
        Check("GraphRecipeExclusiveFlag",[1,0],[1]);Check("GraphRecipeExclusiveFlag",[0,-1],[1]);
        Check("GraphRecipeExclusiveFlag",[1,2],[0]);Check("GraphRecipeExclusiveFlag",[0,0],[0]);
    }

    /// <summary>Use the actual portable function import and runtime for all commerce helpers, including integer limits.</summary>
    private static void VerifyCommerceFunctionRecipes()
    {
        var catalog=GraphFunctionRecipeCatalog.CreateCommerce();
        var functions=new SceneGraphDraft(catalog,[]).LocalFunctions();
        if(functions.Length!=6||catalog.Variables.Length!=0)throw new Exception("Commerce catalog scope.");
        void Check(string key,int[] args,int[] expected)
        {
            var function=functions.Single(f=>f.Name==EditorLocalization.Get(key));var package=GraphFunctionPackage.Capture(catalog,function.Id);
            var draft=SceneGraphDraft.Create("Commerce helper",[]);var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var inputs=function.Inputs.Select((p,i)=>(p.Id,Value:System.Text.Json.JsonSerializer.SerializeToElement(args[i]))).ToDictionary(p=>p.Id,p=>p.Value);
            var outputs=function.Outputs.Select((p,i)=>(p.Id,Name:"Result "+i)).ToDictionary(p=>p.Id,p=>p.Name);
            draft.InsertReadyFunction(package,start,"out",new(){X=500,Y=800},new(){X=500,Y=100},new(inputs,new Dictionary<Guid,Guid>(),outputs));
            var instance=draft.Compile().Instantiate();instance.Start();
            var actual=expected.Select((_,i)=>instance.ReadInt(draft.Document.Variables.Single(v=>v.Name=="Result "+i).Id)).ToArray();
            if(!actual.SequenceEqual(expected))throw new Exception(key+" ["+string.Join(",",args)+"] -> "+string.Join(",",actual));
        }
        Check("GraphRecipePurchaseLimit",[100,12,20,10],[8,1]);Check("GraphRecipePurchaseLimit",[0,0,20,4],[4,1]);
        Check("GraphRecipePurchaseLimit",[100,1,3,7],[3,1]);Check("GraphRecipePurchaseLimit",[1,2,20,10],[0,1]);
        Check("GraphRecipePurchaseLimit",[int.MaxValue,1,int.MaxValue,int.MaxValue],[int.MaxValue,1]);
        Check("GraphRecipePurchaseLimit",[100,-1,20,10],[0,0]);Check("GraphRecipePurchaseLimit",[0,0,-1,4],[0,0]);
        Check("GraphRecipePurchase",[100,12,3,20,10],[64,17,7,36,1]);
        Check("GraphRecipePurchase",[5,4,2,20,10],[5,20,10,0,0]);
        Check("GraphRecipePurchase",[100,1,4,3,10],[100,3,10,0,0]);Check("GraphRecipePurchase",[100,1,4,20,3],[100,20,3,0,0]);
        Check("GraphRecipePurchase",[0,0,3,20,10],[0,17,7,0,1]);
        Check("GraphRecipePurchase",[int.MaxValue,int.MaxValue,1,1,1],[0,0,0,int.MaxValue,1]);
        Check("GraphRecipePurchase",[int.MaxValue,int.MaxValue,2,4,4],[int.MaxValue,4,4,0,0]);
        Check("GraphRecipePurchase",[100,1,-1,20,10],[100,20,10,0,0]);Check("GraphRecipePurchase",[-1,0,2,5,5],[-1,5,5,0,0]);
        Check("GraphRecipeSale",[10,12,3,20],[46,17,36,1]);Check("GraphRecipeSale",[10,0,3,20],[10,17,0,1]);
        Check("GraphRecipeSale",[10,12,21,20],[10,20,0,0]);Check("GraphRecipeSale",[10,-1,3,20],[10,20,0,0]);
        Check("GraphRecipeSale",[0,int.MaxValue,1,int.MaxValue],[int.MaxValue,int.MaxValue-1,int.MaxValue,1]);
        Check("GraphRecipeSale",[int.MaxValue-1,1,1,1],[int.MaxValue,0,1,1]);
        Check("GraphRecipeSale",[int.MaxValue-1,1,2,2],[int.MaxValue-1,2,0,0]);
        Check("GraphRecipeSale",[int.MaxValue,0,1,2],[int.MaxValue,1,0,1]);
        Check("GraphRecipeStackLayout",[25,10],[2,5,3,1]);Check("GraphRecipeStackLayout",[20,10],[2,0,2,1]);
        Check("GraphRecipeStackLayout",[0,10],[0,0,0,1]);Check("GraphRecipeStackLayout",[10,0],[0,0,0,0]);
        Check("GraphRecipeStackLayout",[int.MaxValue,1],[int.MaxValue,0,int.MaxValue,1]);
        Check("GraphRecipeStackLayout",[int.MaxValue,int.MaxValue-1],[1,1,2,1]);
        Check("GraphRecipeStackSpace",[3,10,25],[5,1]);Check("GraphRecipeStackSpace",[3,10,30],[0,1]);
        Check("GraphRecipeStackSpace",[3,10,31],[0,0]);Check("GraphRecipeStackSpace",[2,10,30],[0,0]);
        Check("GraphRecipeStackSpace",[0,10,0],[0,1]);Check("GraphRecipeStackSpace",[1,0,0],[0,0]);
        Check("GraphRecipeStackSpace",[1,int.MaxValue,int.MaxValue-1],[1,1]);
        Check("GraphRecipeStackSpace",[2,int.MaxValue,int.MaxValue],[int.MaxValue,1]);
        Check("GraphRecipeStackSpace",[2,int.MaxValue,int.MaxValue-1],[int.MaxValue,1]);
        Check("GraphRecipeStackSpace",[int.MaxValue,1,int.MaxValue-1],[1,1]);
        Check("GraphRecipeStackSpace",[int.MaxValue,int.MaxValue,int.MaxValue],[int.MaxValue,1]);
        Check("GraphRecipeRestock",[5,10,3,20],[8,3,1]);Check("GraphRecipeRestock",[9,10,100,20],[20,11,1]);
        Check("GraphRecipeRestock",[10,10,3,20],[10,0,0]);Check("GraphRecipeRestock",[0,10,0,20],[0,0,0]);
        Check("GraphRecipeRestock",[5,30,3,20],[5,0,0]);Check("GraphRecipeRestock",[25,10,3,20],[25,0,0]);
        Check("GraphRecipeRestock",[int.MaxValue-1,int.MaxValue,int.MaxValue,int.MaxValue],[int.MaxValue,1,1]);
    }

    /// <summary>All built-in packages are regular closed scripts; attach and compile each with its exact required components.</summary>
    private static void VerifyBuiltInObjectScriptCatalog()
    {
        var entries=BuiltInObjectScriptCatalog.Create();
        if(entries.Length!=122||entries.Select(e=>e.File).Distinct(StringComparer.Ordinal).Count()!=122||
            entries.Any(e=>!e.IsBuiltIn||e.Package is null||e.Digest is null||ReadyObjectScriptGuide.Find(e) is null))
            throw new Exception("Built-in object script catalogue is incomplete.");
        // Mixed genres are a read-only union of real editable script identities, independent of custom native presets.
        if(!MechanicProfile.ReadyScriptPacks.Keys.ToHashSet().SetEquals(MechanicProfile.Packs.Keys)||
            MechanicProfile.ReadyScriptPacks.Any(pack=>pack.Value.Length!=8||pack.Value.Distinct().Count()!=8||
                pack.Value.Any(id=>!entries.Any(entry=>entry.File==id)))||MechanicProfile.Empty.ResolveReadyScripts().Count!=0)
            throw new Exception("Ready genre suggestions contain unknown, duplicate or missing script identities.");
        var mixedProfile=new MechanicProfile(["Puzzle","Physics2D","Puzzle","unknown"],["Player"],["Interact"]);
        var expectedGenres=MechanicProfile.ReadyScriptPacks["Puzzle"].Concat(MechanicProfile.ReadyScriptPacks["Physics2D"]).ToHashSet();
        if(!mixedProfile.ResolveReadyScripts().SetEquals(expectedGenres))
            throw new Exception("Mixed genre recommendations were not an exact stable union.");
        // Exercise the real bounded local preference format without touching the actual user's settings.
        if(Environment.GetEnvironmentVariable("FORGE_TEST_BACKEND_PROFILE")!="1")
        {
            string favoritesFolder=Path.Combine(Path.GetTempPath(),"forge-ready-favorites-"+Guid.NewGuid().ToString("N"));
            string favoritesPath=Path.Combine(favoritesFolder,"favorites.json");
            try
            {
                var ready=entries[0];var local=ready with{IsBuiltIn=false};
                var profile=new ReadyObjectScriptFavorites(favoritesPath);
                if(profile.Toggle(local)||!profile.Toggle(ready)||!profile.TrySave())throw new Exception("Ready favorite save failed.");
                var reopened=new ReadyObjectScriptFavorites(favoritesPath);
                if(reopened.Count!=1||!reopened.Contains(ready)||reopened.Contains(local)||!reopened.Toggle(ready)||!reopened.TrySave()||
                    new ReadyObjectScriptFavorites(favoritesPath).Count!=0)throw new Exception("Ready favorite identity or persistence failed.");
                File.WriteAllText(favoritesPath,"[\"../../invalid\",null]");
                if(new ReadyObjectScriptFavorites(favoritesPath).Count!=0)throw new Exception("Unknown ready favorite was accepted.");
            }
            finally{if(Directory.Exists(favoritesFolder))Directory.Delete(favoritesFolder,true);}
        }
        foreach(var entry in entries)
        {
            var package=GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(entry.Package!));
            var required=GraphObjectScriptPackageFile.RequiredComponents(package);
            Guid target=Guid.NewGuid(),other=Guid.NewGuid(),clip=Guid.NewGuid(),marker=Guid.NewGuid();
            HashSet<Guid> If(GraphObjectScriptPackageFile.Components flag)=>required.HasFlag(flag) ? [target] : [];
            var pairSlots=GraphObjectScriptPairBindings.Read(package);
            var animationSlots=GraphObjectScriptAnimationBindings.Read(package);
            bool sensor=pairSlots.Any(slot=>slot.Uses.Any(use=>GraphNodeTypes.IsSensorEvent(use.Type)));
            bool ownerFirst=pairSlots.Any(slot=>slot.Uses.Any(use=>use.OwnerFirst));
            HashSet<Guid> triggers=package.Events.Any(e=>SceneGraphDraft.IsTrigger(e.EventTypeId))?[target]:[];
            var dynamicBodies=If(GraphObjectScriptPackageFile.Components.DynamicBody);
            if(required.HasFlag(GraphObjectScriptPackageFile.Components.AngularBody))dynamicBodies.Add(target);
            if(pairSlots.Length>0)
            {
                if(sensor){triggers.Add(ownerFirst?target:other);dynamicBodies.Add(ownerFirst?other:target);}
                else dynamicBodies.Add(other);
            }
            var solid=dynamicBodies.ToHashSet();if(pairSlots.Length>0&&!sensor)solid.Add(target);
            var clips=new Dictionary<Guid,IReadOnlySet<Guid>>{{target,new HashSet<Guid>{clip}}};
            var markers=new Dictionary<Guid,IReadOnlySet<Guid>>{{target,new HashSet<Guid>{marker}}};
            var graph=SceneGraphDraft.Create("Built-in",triggers,
                sceneEntities:pairSlots.Length>0?[target,other]:[target],sceneTargets:[target],sceneAnimations:If(GraphObjectScriptPackageFile.Components.Animation),
                dynamicBodies:dynamicBodies,solidBodies:pairSlots.Length>0?solid:null,angularBodies:If(GraphObjectScriptPackageFile.Components.AngularBody),
                transformTargets:If(GraphObjectScriptPackageFile.Components.FreeTransform),sceneLights:If(GraphObjectScriptPackageFile.Components.Light),
                sceneEmitters:If(GraphObjectScriptPackageFile.Components.Particles),
                animationClips:animationSlots.Any(slot=>slot.Key.Field=="clip_id")?clips:null,
                animationMarkers:animationSlots.Any(slot=>slot.Key.Field=="marker_id")?markers:null);
            var before=graph.Document;
            if(graph.ObjectScriptAvailability(package,target) is not null)throw new Exception("Built-in unavailable: "+entry.File);
            var pairs=pairSlots.ToDictionary(slot=>slot.Source,slot=>other);
            var animations=animationSlots.ToDictionary(slot=>slot.Key,slot=>slot.Key.Field=="clip_id"?clip:marker);
            if(pairSlots.Length+animationSlots.Length>0)
            {
                bool rejected=false;
                try{graph.AttachObjectScript(package,target);}catch(InvalidOperationException){rejected=true;}catch(InvalidDataException){rejected=true;}
                if(!rejected||!ReferenceEquals(before,graph.Document))throw new Exception("Ready script accepted an unresolved symbol: "+entry.File);
            }
            graph.AttachObjectScript(package,target,animationBindings:animations,pairBindings:pairs);
            var authored=graph.Document;
            if(authored.Events.Length!=before.Events.Length+package.Events.Length||
                SceneGraphDraft.ObjectRuleOwners(authored).Values.Any(owner=>owner!=target))
                throw new Exception("Built-in attachment lost exact owner: "+entry.File);
            var compiled=graph.Compile();
            if(pairSlots.Length>0)
            {
                var bound=compiled.Instantiate();bound.Start();
                var unrelated=GraphContactPair.Create(target,Guid.NewGuid(),sensor);
                if(bound.ContactChanged(unrelated,true,GraphCompiler.MaxNodes).Commands.Length!=0)
                    throw new Exception("Ready pair script listened to unrelated counterpart: "+entry.File);
                var pair=GraphContactPair.Create(sensor&&ownerFirst?target:other,sensor&&ownerFirst?other:target,sensor);
                var enter=bound.ContactChanged(pair,true,GraphCompiler.MaxNodes).Commands;
                if(entry.File=="contact-counter")
                {
                    var contactCounterId=SceneGraphDraft.ParameterOwners(authored).Single(p=>p.Value.Label==EditorLocalization.Get("BuiltinScriptCounterValue")).Key;
                    if(enter.Length!=0||bound.ReadInt(contactCounterId)!=1)throw new Exception("Ready contact count did not follow exact counterpart.");
                }
                else if(enter.Length==0||enter.Any(c=>c.EntityId!=target))throw new Exception("Ready pair script did not target Self: "+entry.File);
                var exit=bound.ContactChanged(pair,false,GraphCompiler.MaxNodes).Commands;
                if(entry.File is "contact-tint" or "contact-opacity" or "sensor-visitor-opacity" or "sensor-visitor-tint" or "contact-radius" or "sensor-zone-light" or "contact-visibility" or "sensor-zone-opacity" or "contact-mirror" or "sensor-visitor-light")
                    if(exit.Length!=1||exit[0].EntityId!=target)throw new Exception("Ready pair exit did not restore Self.");
                if(entry.File=="contact-mirror"&&(enter[0].Kind!=GraphGameCommandKind.SetMirror||enter[0].Value!=1||
                    exit[0].Kind!=GraphGameCommandKind.SetMirror||exit[0].Value!=0))
                    throw new Exception("Ready contact mirror did not apply exact active and resting values.");
                if(entry.File=="sensor-visitor-light"&&(enter[0].Kind!=GraphGameCommandKind.SetLightIntensity||enter[0].Value!=100||
                    exit[0].Kind!=GraphGameCommandKind.SetLightIntensity||exit[0].Value!=0))
                    throw new Exception("Ready visitor light did not apply exact active and resting values.");
                if(entry.File=="sensor-zone-sound-once"&&bound.ContactChanged(pair,true,GraphCompiler.MaxNodes).Commands.Length!=0)
                    throw new Exception("Ready zone one-shot fired again.");
            }
            if(animationSlots.Length>0)
            {
                var bound=compiled.Instantiate();bound.Start();
                var wrong=animationSlots[0].Key.Field=="clip_id"
                    ?bound.AnimationCompleted(target,Guid.NewGuid(),GraphCompiler.MaxNodes).Commands
                    :bound.AnimationMarker(target,Guid.NewGuid(),GraphCompiler.MaxNodes).Commands;
                var right=animationSlots[0].Key.Field=="clip_id"
                    ?bound.AnimationCompleted(target,clip,GraphCompiler.MaxNodes).Commands
                    :bound.AnimationMarker(target,marker,GraphCompiler.MaxNodes).Commands;
                if(wrong.Length!=0||right.Length!=1||right[0].EntityId!=target)
                    throw new Exception("Ready animation slot did not bind exact authored identity: "+entry.File);
                if(entry.File=="clip-opacity"&&right[0] is not {Kind:GraphGameCommandKind.SetOpacity,Value:40})
                    throw new Exception("Ready clip opacity did not use configured value.");
            }
            graph.Undo(false);
            if(!ReferenceEquals(before,graph.Document))throw new Exception("Built-in attachment was not one Undo.");
        }
        // An input-gated area ignores unrelated triggers and does not activate before entry or after exit.
        var areaOwner=Guid.NewGuid();
        var areaGraph=SceneGraphDraft.Create("Interaction area",[areaOwner],sceneEntities:[areaOwner],sceneTargets:[areaOwner],sceneLights:[areaOwner]);
        areaGraph.AttachObjectScript(entries.Single(e=>e.File=="area-key-light").Package!,areaOwner);
        var areaRuntime=areaGraph.Compile().Instantiate();areaRuntime.Start();
        GraphGameCommand[] PressArea()
        {
            var commands=areaRuntime.KeyChanged("E",true,GraphCompiler.MaxNodes).Commands;
            areaRuntime.KeyChanged("E",false,GraphCompiler.MaxNodes);
            return commands;
        }
        if(PressArea().Length!=0||areaRuntime.Enter(Guid.NewGuid()).Commands.Length!=0||PressArea().Length!=0)
            throw new Exception("Ready area interaction fired outside the exact zone.");
        if(areaRuntime.Enter(areaOwner).Commands.Length!=0||
            PressArea().Single() is not {Kind:GraphGameCommandKind.SetLightIntensity,Value:100,EntityId:var activeOwner}||activeOwner!=areaOwner||
            areaRuntime.Exit(areaOwner).Commands.Single() is not {Kind:GraphGameCommandKind.SetLightIntensity,Value:0,EntityId:var restOwner}||restOwner!=areaOwner||
            PressArea().Length!=0)throw new Exception("Ready area interaction did not apply exact entry/exit behaviour.");
        // Two independent configured light states are preserved as ordinary graph values, including exact color.
        var colorOwner=Guid.NewGuid();
        var colorGraph=SceneGraphDraft.Create("Light state",[],sceneEntities:[colorOwner],sceneLights:[colorOwner]);
        colorGraph.AttachObjectScript(entries.Single(e=>e.File=="key-light-color").Package!,colorOwner);
        var colorRuntime=colorGraph.Compile().Instantiate();colorRuntime.Start();
        var firstColor=colorRuntime.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single();
        colorRuntime.KeyChanged("K",false,GraphCompiler.MaxNodes);
        var secondColor=colorRuntime.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single();
        if(firstColor is not {Kind:GraphGameCommandKind.SetLightColor,Value:0xFF7040}||
            secondColor is not {Kind:GraphGameCommandKind.SetLightColor,Value:0xFFE2AC}||
            firstColor.EntityId!=colorOwner||secondColor.EntityId!=colorOwner)
            throw new Exception("Ready light color switch lost exact values or owner.");
        // Threshold feedback follows the actual bounded private counter; unrelated parameter names never bind.
        var counterOwner=Guid.NewGuid();
        var thresholdGraph=SceneGraphDraft.Create("Counter feedback",[],sceneEntities:[counterOwner]);
        thresholdGraph.AttachObjectScript(entries.Single(e=>e.File=="counter-visibility").Package!,counterOwner);
        var counterParameters=SceneGraphDraft.ParameterOwners(thresholdGraph.Document);
        var counterId=counterParameters.Single(p=>p.Value.Label==EditorLocalization.Get("BuiltinScriptCounterValue")).Key;
        var counterStep=counterParameters.Single(p=>p.Value.Label==EditorLocalization.Get("BuiltinScriptCounterStep")).Key;
        var limit=counterParameters.Single(p=>p.Value.Label==EditorLocalization.Get("BuiltinScriptThreshold")).Key;
        thresholdGraph.SaveObjectParameter(counterOwner,"",counterParameters[counterStep].Label,4,existing:counterStep,minimum:1,maximum:100);
        thresholdGraph.SaveObjectParameter(counterOwner,"",counterParameters[limit].Label,5,existing:limit,minimum:0,maximum:100);
        var thresholdRuntime=thresholdGraph.Compile().Instantiate();thresholdRuntime.Start();
        GraphGameCommand[] PressCounter(string key)
        {
            var commands=thresholdRuntime.KeyChanged(key,true,GraphCompiler.MaxNodes).Commands.ToList();
            commands.AddRange(thresholdRuntime.KeyChanged(key,false,GraphCompiler.MaxNodes).Commands);
            foreach(var due in thresholdRuntime.AdvanceTimerTick())commands.AddRange(thresholdRuntime.FireTimer(due,GraphCompiler.MaxNodes).Commands);
            return commands.ToArray();
        }
        var under=PressCounter("K");var above=PressCounter("K");var below=PressCounter("J");
        if(thresholdRuntime.ReadInt(counterId)!=4||under.Length!=1||above.Length!=1||below.Length!=1||under[0].Visible||!above[0].Visible||below[0].Visible||
            under.Concat(above).Concat(below).Any(c=>c.EntityId!=counterOwner||c.Kind!=GraphGameCommandKind.SetVisible))
            throw new Exception("Ready threshold feedback did not follow bounded private counter.");
        // A parameter adapter reads the exact exposed variable from another rule, without executing on attachment.
        var adapterOwner=Guid.NewGuid();
        var adapterGraph=SceneGraphDraft.Create("Parameter adapter",[],sceneEntities:[adapterOwner]);
        adapterGraph.AttachObjectScript(entries.Single(e=>e.File=="parameter-color").Package!,adapterOwner);
        var adapterParameter=SceneGraphDraft.ParameterOwners(adapterGraph.Document).Single().Key;
        adapterGraph.CreateObjectRule(adapterOwner,"Change color",GraphNodeTypes.KeyDown,"K",
            [new(GraphNodeTypes.SetInt,0x123456,Destination:adapterParameter)],[],null,"",0);
        var adapterRuntime=adapterGraph.Compile().Instantiate();
        if(adapterRuntime.Start().Commands.Length!=0)throw new Exception("Ready parameter adapter ran on attachment.");
        adapterRuntime.KeyChanged("K",true,GraphCompiler.MaxNodes);
        var adapterCommands=adapterRuntime.AdvanceTimerTick().SelectMany(due=>adapterRuntime.FireTimer(due,GraphCompiler.MaxNodes).Commands).ToArray();
        if(adapterCommands.Single() is not {Kind:GraphGameCommandKind.SetTint,EntityId:var actualAdapter,Value:0x123456}||actualAdapter!=adapterOwner)
            throw new Exception("Ready parameter adapter lost exact setting and owner.");
        // Reactive parameters are ordinary object variables. Paired values are staged until one exact command number changes.
        void CheckReactive(string id,GraphGameCommandKind kind,int first,int second,
            (string Key,int Value)[] changes,bool commit)
        {
            var owner=Guid.NewGuid();
            var package=entries.Single(entry=>entry.File==id).Package!;
            var required=GraphObjectScriptPackageFile.RequiredComponents(package);
            HashSet<Guid> If(GraphObjectScriptPackageFile.Components flag)=>required.HasFlag(flag)?[owner]:[];
            var bodies=If(GraphObjectScriptPackageFile.Components.DynamicBody);
            if(required.HasFlag(GraphObjectScriptPackageFile.Components.AngularBody))bodies.Add(owner);
            var graph=SceneGraphDraft.Create("Reactive adapter",[],sceneEntities:[owner],sceneTargets:[owner],
                dynamicBodies:bodies,angularBodies:If(GraphObjectScriptPackageFile.Components.AngularBody),
                transformTargets:If(GraphObjectScriptPackageFile.Components.FreeTransform),
                sceneLights:If(GraphObjectScriptPackageFile.Components.Light),sceneEmitters:If(GraphObjectScriptPackageFile.Components.Particles));
            graph.AttachObjectScript(package,owner);
            var parameters=SceneGraphDraft.ParameterOwners(graph.Document);
            Guid Parameter(string key)=>parameters.Single(p=>p.Value.Entity==owner&&p.Value.Label==EditorLocalization.Get(key)).Key;
            void Rule(string key,SceneGraphDraft.RuleAction[] actions)=>graph.CreateObjectRule(owner,"Configure "+key,GraphNodeTypes.KeyDown,key,actions,[],null,"",0);
            if(changes.Length>0)Rule("K",changes.Select(change=>new SceneGraphDraft.RuleAction(GraphNodeTypes.SetInt,change.Value,Destination:Parameter(change.Key))).ToArray());
            if(commit)
            {
                Guid command=Parameter("BuiltinScriptApplyNumber");
                Rule("J",[new(GraphNodeTypes.SetInt,1,Destination:command)]);
                Rule("L",[new(GraphNodeTypes.SetInt,2,Destination:command)]);
            }
            var runtime=graph.Compile().Instantiate();
            GraphGameCommand[] Tick()=>runtime.AdvanceTimerTick().SelectMany(due=>runtime.FireTimer(due,GraphCompiler.MaxNodes).Commands).ToArray();
            GraphGameCommand[] Press(string key)
            {
                if(runtime.KeyChanged(key,true,GraphCompiler.MaxNodes).Commands.Length!=0||
                    runtime.KeyChanged(key,false,GraphCompiler.MaxNodes).Commands.Length!=0)
                    throw new Exception("A parameter setter emitted an unexpected direct command: "+id);
                return Tick();
            }
            void Expect(GraphGameCommand[] commands)
            {
                if(commands.Length!=1||commands[0].Kind!=kind||commands[0].EntityId!=owner||
                    commands[0].Value!=first||commands[0].SecondaryValue!=second)
                    throw new Exception("Reactive adapter lost exact owner or payload: "+id);
            }
            if(runtime.Start().Commands.Length!=0||Tick().Length!=0)
                throw new Exception("Reactive script started without a request: "+id);
            if(commit)
            {
                if(changes.Length>0&&Press("K").Length!=0)
                    throw new Exception("A staged payload was applied before its command: "+id);
                Expect(Press("J"));
                if(Tick().Length!=0||Press("J").Length!=0)
                    throw new Exception("Unchanged command number repeated an effect: "+id);
                Expect(Press("L"));
            }
            else
            {
                Expect(Press("K"));
                if(Tick().Length!=0||Press("K").Length!=0)
                    throw new Exception("Unchanged parameter repeated an effect: "+id);
            }
        }
        CheckReactive("parameter-position",GraphGameCommandKind.SetPosition2D,120,-80,
            [("BuiltinScriptPositionX",120),("BuiltinScriptPositionY",-80)],true);
        CheckReactive("parameter-translate",GraphGameCommandKind.Translate2D,13,-21,
            [("BuiltinScriptDeltaX",13),("BuiltinScriptDeltaY",-21)],true);
        CheckReactive("parameter-rotation",GraphGameCommandKind.SetRotation2D,-45,0,[("BuiltinScriptAbsoluteAngle",-45)],false);
        CheckReactive("parameter-velocity",GraphGameCommandKind.SetVelocity2D,240,-120,
            [("BuiltinScriptVelocityX",240),("BuiltinScriptVelocityY",-120)],true);
        CheckReactive("parameter-angular-speed",GraphGameCommandKind.SetAngularVelocity2D,-90,0,[("BuiltinScriptAngularSpeed",-90)],false);
        CheckReactive("parameter-light-cone",GraphGameCommandKind.SetLightCone,120,0,[("BuiltinScriptLightConeAngle",120)],false);
        CheckReactive("parameter-particle-burst",GraphGameCommandKind.ParticleBurst,23,0,[("BuiltinScriptBurstCount",23)],true);
        CheckReactive("parameter-material-sound",GraphGameCommandKind.PlayMaterialAudio,0,0,[],true);
        // Continuous particles are periodic only while the exposed state is enabled, not on attachment.
        var particleOwner=Guid.NewGuid();
        var particleGraph=SceneGraphDraft.Create("Particle state",[],sceneEntities:[particleOwner],sceneTargets:[particleOwner],sceneEmitters:[particleOwner]);
        particleGraph.AttachObjectScript(entries.Single(entry=>entry.File=="parameter-particle-loop").Package!,particleOwner);
        var particleParams=SceneGraphDraft.ParameterOwners(particleGraph.Document);
        Guid particleFlag=particleParams.Single(p=>p.Value.Label==EditorLocalization.Get("BuiltinScriptParticleState")).Key;
        Guid particleCount=particleParams.Single(p=>p.Value.Label==EditorLocalization.Get("BuiltinScriptBurstCount")).Key;
        particleGraph.CreateObjectRule(particleOwner,"Enable",GraphNodeTypes.KeyDown,"K",
            [new(GraphNodeTypes.SetInt,1,Destination:particleFlag),new(GraphNodeTypes.SetInt,11,Destination:particleCount)],[],null,"",0);
        particleGraph.CreateObjectRule(particleOwner,"Disable",GraphNodeTypes.KeyDown,"J",
            [new(GraphNodeTypes.SetInt,0,Destination:particleFlag)],[],null,"",0);
        var particles=particleGraph.Compile().Instantiate();
        GraphGameCommand[] ParticleTick()=>particles.AdvanceTimerTick().SelectMany(due=>particles.FireTimer(due,GraphCompiler.MaxNodes).Commands).ToArray();
        if(particles.Start().Commands.Length!=0||Enumerable.Range(0,15).SelectMany(_=>ParticleTick()).Any())
            throw new Exception("Disabled particle loop ran automatically.");
        particles.KeyChanged("K",true,GraphCompiler.MaxNodes);
        if(Enumerable.Range(0,14).SelectMany(_=>ParticleTick()).Any()||
            ParticleTick().Single() is not {Kind:GraphGameCommandKind.ParticleBurst,Value:11,EntityId:var emitter}||emitter!=particleOwner)
            throw new Exception("Enabled particle loop did not honor its exact period and count.");
        particles.KeyChanged("J",true,GraphCompiler.MaxNodes);
        if(Enumerable.Range(0,30).SelectMany(_=>ParticleTick()).Any())
            throw new Exception("Disabled particle loop kept emitting.");
        // A ready package attaches to several exact objects without sharing private state.
        Guid a=Guid.NewGuid(),b=Guid.NewGuid();
        var group=SceneGraphDraft.Create("Built-in copies",[],sceneEntities:[a,b]);
        group.AttachObjectScriptGroup(entries.Single(e=>e.File=="visibility-toggle").Package!,[a,b]);
        var instance=group.Compile().Instantiate();instance.Start();
        var hide=instance.KeyChanged("K",true,GraphCompiler.MaxNodes);instance.KeyChanged("K",false,GraphCompiler.MaxNodes);
        var show=instance.KeyChanged("K",true,GraphCompiler.MaxNodes);
        if(!hide.Commands.Select(c=>c.EntityId).SequenceEqual(new Guid?[]{a,b})||
            hide.Commands.Any(c=>c.Kind!=GraphGameCommandKind.SetVisible||c.Visible)||
            !show.Commands.Select(c=>c.EntityId).SequenceEqual(new Guid?[]{a,b})||
            show.Commands.Any(c=>c.Kind!=GraphGameCommandKind.SetVisible||!c.Visible)||
            SceneGraphDraft.ParameterOwners(group.Document).Values.Select(v=>v.Entity).Distinct().Count()!=2)
            throw new Exception("Ready group visibility script did not preserve independent state.");
        // Both directions use bounded ordinary graph functions, with a non-divisible step to test partial changes.
        foreach(bool restore in new[]{true,false})
        {
            var graph=SceneGraphDraft.Create("Resource",[],sceneEntities:[a]);
            graph.AttachObjectScript(entries.Single(e=>e.File==(restore?"resource-recharge":"resource-drain")).Package!,a);
            var owners=SceneGraphDraft.ParameterOwners(graph.Document);
            var resource=owners.Single(p=>p.Value.Label==EditorLocalization.Get("BuiltinScriptResource")).Key;
            var step=owners.Single(p=>p.Value.Label==EditorLocalization.Get("BuiltinScriptResourceStep")).Key;
            graph.SaveObjectParameter(a,"",owners[step].Label,7,existing:step,minimum:1,maximum:100);
            var world=graph.Compile().Instantiate();world.Start();
            if(world.ReadInt(resource)!=(restore?0:100))throw new Exception("Ready resource script fired on attach.");
            for(int tick=0;tick<21*60;tick++)
                foreach(var timer in world.AdvanceTimerTick())world.FireTimer(timer,GraphCompiler.MaxNodes);
            if(world.ReadInt(resource)!=(restore?100:0))throw new Exception("Ready resource did not respect its bound.");
        }
        GraphInstance Instance(string file,out SceneGraphDraft draft)
        {
            var package=entries.Single(e=>e.File==file).Package!;
            var required=GraphObjectScriptPackageFile.RequiredComponents(package);
            HashSet<Guid> If(GraphObjectScriptPackageFile.Components flag)=>required.HasFlag(flag)?[a]:[];
            draft=SceneGraphDraft.Create("Interaction",package.Events.Any(e=>SceneGraphDraft.IsTrigger(e.EventTypeId))?[a]:[],
                sceneEntities:[a],sceneTargets:[a],sceneAnimations:If(GraphObjectScriptPackageFile.Components.Animation),
                dynamicBodies:required.HasFlag(GraphObjectScriptPackageFile.Components.AngularBody)?[a]:If(GraphObjectScriptPackageFile.Components.DynamicBody),angularBodies:If(GraphObjectScriptPackageFile.Components.AngularBody),
                transformTargets:If(GraphObjectScriptPackageFile.Components.FreeTransform),sceneLights:If(GraphObjectScriptPackageFile.Components.Light),
                sceneEmitters:If(GraphObjectScriptPackageFile.Components.Particles));
            draft.AttachObjectScript(package,a);
            var instance=draft.Compile().Instantiate();instance.Start();return instance;
        }
        void Press(GraphInstance instance)
        {
            instance.KeyChanged("K",true,GraphCompiler.MaxNodes);instance.KeyChanged("K",false,GraphCompiler.MaxNodes);
        }
        var state=Instance("cycle-state",out var stateGraph);
        Guid index=SceneGraphDraft.ParameterOwners(stateGraph.Document).Single(p=>p.Value.Label==EditorLocalization.Get("BuiltinScriptStateIndex")).Key;
        for(int i=1;i<=4;i++){Press(state);if(state.ReadInt(index)!=i%3)throw new Exception("Ready state cycle.");}
        var stock=Instance("stock-restock",out var stockGraph);
        Guid stockId=SceneGraphDraft.ParameterOwners(stockGraph.Document).Single(p=>p.Value.Label==EditorLocalization.Get("BuiltinScriptStock")).Key;
        for(int i=0;i<6;i++)Press(stock);
        if(stock.ReadInt(stockId)!=4)throw new Exception("Ready stock withdrawal.");
        for(int i=0;i<120;i++)foreach(var timer in stock.AdvanceTimerTick())stock.FireTimer(timer,GraphCompiler.MaxNodes);
        if(stock.ReadInt(stockId)!=7)throw new Exception("Ready stock threshold/restock.");
        var timed=Instance("timed-visibility",out _);
        if(timed.AdvanceTimerTick().Length!=0)throw new Exception("Idle timed activation fired.");
        if(timed.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetVisible,Visible:true})
            throw new Exception("Timed visibility activation.");
        timed.KeyChanged("K",false,GraphCompiler.MaxNodes);
        var visibleChanges=new List<GraphGameCommand>();
        for(int i=0;i<181;i++)foreach(var timer in timed.AdvanceTimerTick())
            visibleChanges.AddRange(timed.FireTimer(timer,GraphCompiler.MaxNodes).Commands);
        if(visibleChanges.Count!=1||visibleChanges[0] is not {Kind:GraphGameCommandKind.SetVisible,Visible:false})
            throw new Exception("Timed visibility expiration.");
        if(timed.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetVisible,Visible:true})
            throw new Exception("Timed visibility did not rearm.");
        // Ready animation effects operate on the selected object's current clip; they do not carry a fixed scene UUID.
        var anim=Instance("animation-toggle",out _);
        if(anim.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.ControlAnimation,Value:(int)GraphAnimationAction.Pause,EntityId:var owner}||owner!=a)
            throw new Exception("Ready animation toggle did not pause the current object.");
        anim.KeyChanged("K",false,GraphCompiler.MaxNodes);
        if(anim.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.ControlAnimation,Value:(int)GraphAnimationAction.Resume})
            throw new Exception("Ready animation did not resume.");
        var area=Instance("area-animation",out _);
        if(area.Enter(a).Commands.Single() is not {Kind:GraphGameCommandKind.ControlAnimation,Value:(int)GraphAnimationAction.Restart}||
            area.Exit(a).Commands.Single() is not {Kind:GraphGameCommandKind.ControlAnimation,Value:(int)GraphAnimationAction.Pause})
            throw new Exception("Ready area animation controls were not independent.");
        var burst=Instance("held-particles",out _);
        List<GraphGameCommand> Ticks(GraphInstance world,int count)
        {
            var commands=new List<GraphGameCommand>();
            for(int i=0;i<count;i++)foreach(var timer in world.AdvanceTimerTick())commands.AddRange(world.FireTimer(timer,GraphCompiler.MaxNodes).Commands);
            return commands;
        }
        if(Ticks(burst,30).Count!=0)throw new Exception("Idle held particle script fired.");
        burst.KeyChanged("K",true,GraphCompiler.MaxNodes);
        if(Ticks(burst,30).Count(c=>c.Kind==GraphGameCommandKind.ParticleBurst&&c.Value==8)!=2)
            throw new Exception("Ready particles did not repeat while held.");
        burst.KeyChanged("K",false,GraphCompiler.MaxNodes);
        if(Ticks(burst,30).Count!=0)throw new Exception("Released particle script still fired.");
        var light=Instance("timed-light",out _);
        if(light.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetLightIntensity,Value:100})
            throw new Exception("Ready timed light did not activate.");
        light.KeyChanged("K",false,GraphCompiler.MaxNodes);
        var expired=Ticks(light,181);
        if(expired.Count!=1||expired[0] is not {Kind:GraphGameCommandKind.SetLightIntensity,Value:0})
            throw new Exception("Ready timed light did not expire.");
        var counter=Instance("area-count",out var counterGraph);
        Guid countId=SceneGraphDraft.ParameterOwners(counterGraph.Document).Single(p=>p.Value.Label==EditorLocalization.Get("BuiltinScriptResource")).Key;
        for(int i=0;i<105;i++){counter.Enter(a);counter.Exit(a);}
        if(counter.ReadInt(countId)!=100)throw new Exception("Bounded area entry counter exceeded its authored cap.");
        // Independent direction flags allow diagonals, opposite cancellation and key-specific release.
        var wasd=Instance("free-wasd",out _);
        if(Ticks(wasd,1).Count!=0)throw new Exception("Free WASD moved before input.");
        wasd.KeyChanged("W",true,GraphCompiler.MaxNodes);wasd.KeyChanged("D",true,GraphCompiler.MaxNodes);
        var diagonal=Ticks(wasd,1);
        if(diagonal.Count!=2||diagonal.Any(c=>c.Kind!=GraphGameCommandKind.Translate2D||c.EntityId!=a)||
            diagonal.Sum(c=>c.Value)!=4||diagonal.Sum(c=>c.SecondaryValue)!=-4)
            throw new Exception("Free WASD simultaneous axes.");
        wasd.KeyChanged("S",true,GraphCompiler.MaxNodes);
        if(Ticks(wasd,1).Sum(c=>c.SecondaryValue)!=0)throw new Exception("Opposite directions did not cancel.");
        foreach(string key in new[]{"W","S","D"})wasd.KeyChanged(key,false,GraphCompiler.MaxNodes);
        if(Ticks(wasd,1).Count!=0)throw new Exception("Released WASD movement continued.");
        var impulse=Instance("key-impulse",out _);
        if(impulse.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.ApplyImpulse2D,Value:0,SecondaryValue:-80})
            throw new Exception("Ready impulse vector.");
        var spin=Instance("held-spin",out _);
        if(spin.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetAngularVelocity2D,Value:60}||
            spin.KeyChanged("K",false,GraphCompiler.MaxNodes).Commands.Single() is not {Kind:GraphGameCommandKind.SetAngularVelocity2D,Value:0})
            throw new Exception("Ready angular motion.");
        var sound=Instance("cooldown-sound",out _);
        if(sound.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single().Kind!=GraphGameCommandKind.PlayMaterialAudio)
            throw new Exception("Ready cooldown sound missing.");
        sound.KeyChanged("K",false,GraphCompiler.MaxNodes);
        if(sound.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Length!=0)throw new Exception("Ready sound ignored cooldown.");
        sound.KeyChanged("K",false,GraphCompiler.MaxNodes);Ticks(sound,60);
        if(sound.KeyChanged("K",true,GraphCompiler.MaxNodes).Commands.Single().Kind!=GraphGameCommandKind.PlayMaterialAudio)
            throw new Exception("Ready cooldown sound did not rearm.");

    }

    /// <summary>Transfer selected literals across independent branches and retain per-object state.</summary>
    private static void VerifyObjectBranchUpdates()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid();
        var graph = SceneGraphDraft.Create("Updates", [], sceneEntities:[a,b,c]);
        Guid Add(Guid owner, string key, int value)
        {
            var counter = graph.AddVariable("Counter" + key, value);
            return graph.CreateObjectBranch(owner,key,GraphNodeTypes.KeyDown,key,GraphNodeTypes.SetVisible,
                0,owner == a,counter,GraphNodeTypes.BranchIntGe,value,null);
        }
        var entry = Add(a,"A",1);
        var second = Add(b,"B",2);
        var third = Add(c,"C",3);
        var before = graph.Document;
        var review = graph.CompareObjectBranches(entry,a);
        if (review.Edits.Count != 4) throw new Exception("Expected two differences per target.");
        graph.ApplyBranchReview(review,review.Edits.Where(e=>e.Field=="visible" || e.Entry==second).ToArray());
        var remaining = graph.CompareObjectBranches(entry,a).Edits.Single();
        if (remaining.Entry != third || remaining.Field != "value" ||
            !ReferenceEquals(before.Variables,graph.Document.Variables) ||
            SceneGraphDraft.ReadValue(graph.Find(second)!,"key") != "B" ||
            SceneGraphDraft.ReadValue(graph.Find(third)!,"key") != "C")
            throw new Exception("Selective transfer overwrote instance bindings.");
        try
        {
            graph.ApplyBranchReview(review,review.Edits);
            throw new Exception("Stale changes were accepted.");
        }
        catch (System.IO.InvalidDataException) { }
        graph.Undo(false);
        if (!ReferenceEquals(before,graph.Document)) throw new Exception("Update was not a single undo.");

        // One review may span both press and release events, even with separate local variables.
        var release = graph.CreateObjectBranch(a,"Up",GraphNodeTypes.KeyUp,"A",GraphNodeTypes.SetVisible,
            0,true,null,"",0,null);
        graph.CreateObjectBranch(b,"Up B",GraphNodeTypes.KeyUp,"B",GraphNodeTypes.SetVisible,0,false,null,"",0,null);
        var alternate = Add(a,"D",8);
        var snapshot = graph.Document;
        var down = graph.CompareObjectBranches(entry,a);
        var up = graph.CompareObjectBranches(release,a);
        var competing = graph.CompareObjectBranches(alternate,a);
        var duplicate = down.Edits.First(e=>e.Field=="value");
        try
        {
            graph.ApplyObjectBatch([down,competing],[duplicate,competing.Edits.Single(e=>e.Node==duplicate.Node && e.Field==duplicate.Field)]);
            throw new Exception("Conflicting edits accepted.");
        }
        catch (System.IO.InvalidDataException) { }
        if (!ReferenceEquals(snapshot,graph.Document) || up.Edits.Count!=1) throw new Exception("Unexpected conflict side effect.");
        graph.ApplyObjectBatch([down,up],down.Edits.Concat(up.Edits).ToArray());
        graph.Compile();
        if (graph.CompareObjectBranches(entry,a).Edits.Count!=0 || graph.CompareObjectBranches(release,a).Edits.Count!=0)
            throw new Exception("Incomplete event batch.");
        graph.Undo(false);
        if (!ReferenceEquals(snapshot,graph.Document)) throw new Exception("Multiple events required multiple undo steps.");
    }

    /// <summary>Round-trip the link metadata and protect divergent local values across updates.</summary>
    private static void VerifyTrackedScriptUpdates()
    {
        Guid a=Guid.NewGuid(), b=Guid.NewGuid(), c=Guid.NewGuid();
        var paramsDraft=SceneGraphDraft.Create("Owned",[],sceneEntities:[a,b]);
        var firstParam=paramsDraft.SaveObjectParameter(a,"Door","Charge",7);
        var secondParam=paramsDraft.SaveObjectParameter(b,"Door","Charge",14);
        var savedParams=GraphJson.Parse(GraphJson.Serialize(paramsDraft.Document));
        paramsDraft=new SceneGraphDraft(savedParams,[],sceneEntities:[a,b]);
        var ownerMap=SceneGraphDraft.ParameterOwners(savedParams);
        if(ownerMap[firstParam].Entity!=a || ownerMap[secondParam].Entity!=b ||
            savedParams.Variables.Single(v=>v.Id==secondParam).DefaultValue?.ToString()!="14")
            throw new Exception("Object parameters collided after reload.");
        paramsDraft.SaveObjectParameter(a,"Renamed","Battery",3,firstParam);
        if(SceneGraphDraft.ParameterOwners(paramsDraft.Document)[firstParam].Label!="Battery")
            throw new Exception("Parameter identity lost on rename.");
        paramsDraft.DeleteObjectParameter(b,secondParam);
        paramsDraft.Undo(false);
        if(!SceneGraphDraft.ParameterOwners(paramsDraft.Document).ContainsKey(secondParam))
            throw new Exception("Parameter undo lost ownership.");
        paramsDraft.SaveObjectParameter(a,"Door","Battery",4,firstParam,-5,10);
        paramsDraft.SaveObjectParameter(b,"Door","Active",1,secondParam,toggle:true);
        var bounds=SceneGraphDraft.ParameterOwners(GraphJson.Parse(GraphJson.Serialize(paramsDraft.Document)));
        if(bounds[firstParam].Minimum!=-5 || bounds[firstParam].Maximum!=10 || !bounds[secondParam].Toggle)
            throw new Exception("Input modes lost after graph reload.");
        var hudRows=HudEditorWindow.ParameterRows(paramsDraft.Document,
            [new ForgeSceneEntity {Id=a,Name="Door"},new ForgeSceneEntity {Id=b,Name="Door"}]);
        var battery=hudRows.Single(r=>r.Source.VariableId==firstParam);
        if(hudRows.Length!=2 || battery.Low!=-5 || battery.High!=10 || battery.Sample!=4 ||
            hudRows.Single(r=>r.Id==secondParam).High!=1 ||
            HudEditorWindow.ParameterRows(paramsDraft.Document,[new ForgeSceneEntity {Id=b}]).Single().Id!=secondParam)
            throw new Exception("HUD parameter source or meter limits lost.");
        var watcher=paramsDraft.CreateObjectBranch(a,"Battery low",GraphNodeTypes.Timer,"",
            GraphNodeTypes.SetVisible,0,true,firstParam,GraphNodeTypes.BranchIntLt,5,null,
            watchVariable:firstParam,watchDirection:-1);
        var watchedNode=paramsDraft.Find(watcher)!;
        if(SceneGraphDraft.ReadId(watchedNode,"variable_id")!=firstParam ||
            SceneGraphDraft.ReadValue(watchedNode,"change_direction")!="-1")
            throw new Exception("Parameter watcher lost source or direction.");
        paramsDraft.Undo(false);
        var maximumEvent=paramsDraft.CreateObjectBranch(a,"Max",GraphNodeTypes.Timer,"",
            GraphNodeTypes.SetVisible,0,true,null,"",0,null,watchVariable:firstParam,watchDirection:2);
        var fixedEvent=paramsDraft.CreateObjectBranch(a,"Threshold",GraphNodeTypes.Timer,"",
            GraphNodeTypes.SetVisible,0,true,null,"",0,null,watchVariable:firstParam,watchDirection:3,watchThreshold:7);
        paramsDraft.SaveObjectParameter(a,"Door","Battery",4,firstParam,-10,20);
        if(SceneGraphDraft.ReadValue(paramsDraft.Find(maximumEvent)!,"watch_threshold")!="20" ||
            SceneGraphDraft.ReadValue(paramsDraft.Find(fixedEvent)!,"watch_threshold")!="7")
            throw new Exception("Range change rewrote the wrong event.");
        paramsDraft.Undo(false);
        if(SceneGraphDraft.ReadValue(paramsDraft.Find(maximumEvent)!,"watch_threshold")!="10")
            throw new Exception("Undo lost maximum event.");
        var stable=paramsDraft.Document;
        try { paramsDraft.SaveObjectParameter(b,"Door","Active",2,secondParam,toggle:true);
            throw new Exception("Invalid flag accepted."); }
        catch(InvalidOperationException) { }
        if(!ReferenceEquals(stable,paramsDraft.Document))throw new Exception("Invalid input modified graph.");
        var writes=SceneGraphDraft.Create("Rules",[],sceneEntities:[a,b]);
        var pointsA=writes.SaveObjectParameter(a,"A","Points",5);
        var pointsB=writes.SaveObjectParameter(b,"B","Points",10);
        var bonusA=writes.SaveObjectParameter(a,"A","Bonus",2);
        writes.SaveObjectParameter(b,"B","Bonus",3);
        var enabledA=writes.SaveObjectParameter(a,"A","Active",0,toggle:true);
        var addEntry=writes.CreateObjectBranch(a,"Collect",GraphNodeTypes.KeyDown,"K",
            GraphNodeTypes.AddInt,0,true,null,"",0,null,destination:pointsA,operand:bonusA);
        writes.CopyObjectBranch(addEntry,a,b,"J","Collect B");
        writes.CreateObjectBranch(a,"Toggle",GraphNodeTypes.KeyDown,"T",
            GraphNodeTypes.SetInt,0,true,null,"",0,null,destination:enabledA,toggle:true);
        var ruleInstance=writes.Compile().Instantiate();
        ruleInstance.Start();
        ruleInstance.KeyChanged("K",true,GraphCompiler.MaxNodes);
        ruleInstance.KeyChanged("J",true,GraphCompiler.MaxNodes);
        ruleInstance.KeyChanged("T",true,GraphCompiler.MaxNodes);
        if(ruleInstance.ReadInt(pointsA)!=7 || ruleInstance.ReadInt(pointsB)!=13 || ruleInstance.ReadInt(enabledA)!=1)
            throw new Exception("Object rule wrote the wrong target or operand.");
        ruleInstance.KeyChanged("T",false,GraphCompiler.MaxNodes);
        ruleInstance.KeyChanged("T",true,GraphCompiler.MaxNodes);
        if(ruleInstance.ReadInt(enabledA)!=0)throw new Exception("Toggle failed to switch off.");
        // A toggle's two internal branches must rejoin before the next action. Both rule paths
        // act in order, and all nodes are removed by one undo.
        {
            // A ready function can be configured at creation and copied to another object's corresponding parameters.
            var calls=SceneGraphDraft.Create("Function rules",[],sceneEntities:[a,b]);
            var stockA=calls.SaveObjectParameter(a,"A","Stock",9);var stockB=calls.SaveObjectParameter(b,"B","Stock",6);
            var costA=calls.SaveObjectParameter(a,"A","Cost",2);var costB=calls.SaveObjectParameter(b,"B","Cost",3);
            var catalog=GraphFunctionRecipeCatalog.Create();
            var fn=new SceneGraphDraft(catalog,[]).LocalFunctions().Single(f=>f.Name==EditorLocalization.Get("GraphRecipeSpend"));
            var rulePackage=GraphFunctionPackage.Capture(catalog,fn.Id);
            var callReview=new ReadyFunctionBindings(new Dictionary<Guid,System.Text.Json.JsonElement>{[fn.Inputs[0].Id]=System.Text.Json.JsonSerializer.SerializeToElement(stockA),[fn.Inputs[1].Id]=System.Text.Json.JsonSerializer.SerializeToElement(costA)},
                new Dictionary<Guid,Guid>{[fn.Outputs[0].Id]=stockA},new Dictionary<Guid,string>());
            var beforeCallRule=calls.Document;
            try{calls.CreateObjectRule(a,"Wrong owner",GraphNodeTypes.KeyDown,"P",[new(GraphNodeTypes.CallFunction,Ready:rulePackage,Bindings:callReview with{Outputs=new Dictionary<Guid,Guid>{[fn.Outputs[0].Id]=stockB}})],[],null,"",0);throw new Exception("Foreign owned output accepted.");}
            catch(InvalidOperationException){}
            try{calls.CreateObjectRule(a,"Feedback",GraphNodeTypes.Timer,"",[new(GraphNodeTypes.CallFunction,Ready:rulePackage,Bindings:callReview)],[],null,"",0,watchVariable:stockA);throw new Exception("Watched output accepted.");}
            catch(InvalidOperationException){}
            if(!ReferenceEquals(beforeCallRule,calls.Document))throw new Exception("Rejected function rule changed graph.");
            var callEntry=calls.CreateObjectRule(a,"Spend twice",GraphNodeTypes.KeyDown,"P",[new(GraphNodeTypes.CallFunction,Ready:rulePackage,Bindings:callReview),new(GraphNodeTypes.CallFunction,Ready:rulePackage,Bindings:callReview)],[],null,"",0);
            var authored=calls.Document;
            if(calls.LocalFunctions().Length!=1||authored.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.CallFunction)!=2)throw new Exception("Ready definition duplicated across cards.");
            var copyEntry=calls.CopyObjectBranch(callEntry,a,b,"J","Spend B twice");
            var function=calls.LocalFunctions().Single();
            var copiedCalls=GraphRuleProjection.Read(calls.Document,copyEntry).Select(step=>calls.Find(step.Node)!).Where(n=>n.NodeTypeId==GraphNodeTypes.CallFunction).ToArray();
            if(copiedCalls.Length!=2||copiedCalls.Any(n=>SceneGraphDraft.ReadId(n,"function_id")!=function.Id||
                SceneGraphDraft.ReadCallBinding(n,"inputs",function.Inputs[0].Id).GetGuid()!=stockB||
                SceneGraphDraft.ReadCallBinding(n,"inputs",function.Inputs[1].Id).GetGuid()!=costB||
                SceneGraphDraft.ReadCallBinding(n,"outputs",function.Outputs[0].Id).GetGuid()!=stockB))throw new Exception("Nested call variable bindings were not retargeted.");
            var callInstance=calls.Compile().Instantiate();callInstance.Start();callInstance.KeyChanged("J",true,GraphCompiler.MaxNodes);
            if(callInstance.ReadInt(stockB)!=0||callInstance.ReadInt(stockA)!=9)throw new Exception("Copied call wrote source owner.");
            callInstance.KeyChanged("P",true,GraphCompiler.MaxNodes);if(callInstance.ReadInt(stockA)!=5||callInstance.ReadInt(stockB)!=0)throw new Exception("Original function rule lost its owner.");
            calls.Undo(false);if(!ReferenceEquals(authored,calls.Document))throw new Exception("Copied function rule not one undo.");
            calls.Undo(false);if(!ReferenceEquals(beforeCallRule,calls.Document))throw new Exception("Function rule import not one undo.");
            // A planned output is usable only after its producer, in its own path.
            Guid planned=Guid.NewGuid();
            var produce=callReview with{Outputs=new Dictionary<Guid,Guid>(),NewOutputs=new Dictionary<Guid,string>{[fn.Outputs[0].Id]="Intermediate"},NewOutputIds=new Dictionary<Guid,Guid>{[fn.Outputs[0].Id]=planned}};
            var consume=callReview with{Inputs=new Dictionary<Guid,System.Text.Json.JsonElement>{[fn.Inputs[0].Id]=System.Text.Json.JsonSerializer.SerializeToElement(planned),[fn.Inputs[1].Id]=System.Text.Json.JsonSerializer.SerializeToElement(costA)}};
            var firstStep=new SceneGraphDraft.RuleAction(GraphNodeTypes.CallFunction,Ready:rulePackage,Bindings:produce);
            var secondStep=new SceneGraphDraft.RuleAction(GraphNodeTypes.CallFunction,Ready:rulePackage,Bindings:consume);
            void Reject(IReadOnlyList<SceneGraphDraft.RuleAction> first,IReadOnlyList<SceneGraphDraft.RuleAction> other)
            {
                try{calls.CreateObjectRule(a,"Invalid sequence",GraphNodeTypes.KeyDown,"P",first,other,stockA,GraphNodeTypes.BranchIntGe,0);throw new Exception("Invalid planned result accepted.");}
                catch(InvalidOperationException){}
                if(!ReferenceEquals(beforeCallRule,calls.Document))throw new Exception("Rejected sequence changed graph.");
            }
            Reject([secondStep,firstStep],[]);Reject([firstStep],[secondStep]);Reject([firstStep,firstStep],[]);Reject([secondStep],[]);
            var display=new SceneGraphDraft.RuleAction(GraphNodeTypes.SetOpacity,Operand:planned);
            var add=new SceneGraphDraft.RuleAction(GraphNodeTypes.AddInt,Destination:stockA,Operand:planned);
            Reject([display,firstStep],[]);Reject([firstStep],[add]);
            calls.CreateObjectRule(a,"Chained spend",GraphNodeTypes.KeyDown,"P",[firstStep,secondStep,add,display],[],null,"",0);
            if(calls.Document.Variables.Single(v=>v.Name=="Intermediate").Id!=planned)throw new Exception("Planned identity lost.");
            var chain=calls.Compile().Instantiate();chain.Start();var commands=chain.KeyChanged("P",true,GraphCompiler.MaxNodes).Commands;
            if(chain.ReadInt(planned)!=7||chain.ReadInt(stockA)!=12||commands.Single() is not {Kind:GraphGameCommandKind.SetOpacity,Value:7,EntityId:var entity}||entity!=a)
                throw new Exception("Chained result runtime mismatch.");
            calls.Undo(false);if(!ReferenceEquals(beforeCallRule,calls.Document))throw new Exception("Chained rule not one Undo.");
        }
        var beforeSequence=writes.Document;
        writes.CreateObjectRule(a,"Sequence",GraphNodeTypes.KeyDown,"Q",
            [new(GraphNodeTypes.AddInt,2,Destination:pointsA),
             new(GraphNodeTypes.SetInt,Destination:enabledA,Toggle:true),
             new(GraphNodeTypes.MultiplyInt,3,Destination:pointsA)],
            [new(GraphNodeTypes.SetInt,10,Destination:pointsA),
             new(GraphNodeTypes.SetInt,0,Destination:enabledA)],
            pointsA,GraphNodeTypes.BranchIntGe,10);
        var sequence=writes.Compile().Instantiate();sequence.Start();
        sequence.KeyChanged("Q",true,GraphCompiler.MaxNodes);
        if(sequence.ReadInt(pointsA)!=10||sequence.ReadInt(enabledA)!=0)
            throw new Exception("False rule path did not execute in order.");
        sequence.KeyChanged("Q",false,GraphCompiler.MaxNodes);
        sequence.KeyChanged("Q",true,GraphCompiler.MaxNodes);
        if(sequence.ReadInt(pointsA)!=36||sequence.ReadInt(enabledA)!=1)
            throw new Exception("True rule path or toggle convergence failed.");
        sequence.KeyChanged("Q",false,GraphCompiler.MaxNodes);
        sequence.KeyChanged("Q",true,GraphCompiler.MaxNodes);
        if(sequence.ReadInt(pointsA)!=114||sequence.ReadInt(enabledA)!=0)
            throw new Exception("Second toggle arm did not converge once.");
        writes.Undo(false);
        if(!ReferenceEquals(beforeSequence,writes.Document))throw new Exception("Rule sequence requires multiple undos.");
        try
        {
            writes.CreateObjectRule(a,"Invalid",GraphNodeTypes.Timer,"",[new(GraphNodeTypes.SetVisible)],
                [new(GraphNodeTypes.AddInt,1,Destination:pointsA)],pointsA,GraphNodeTypes.BranchIntGe,1,
                watchVariable:pointsA);
            throw new Exception("False path self-write accepted.");
        }
        catch(InvalidOperationException) {}
        if(!ReferenceEquals(beforeSequence,writes.Document))throw new Exception("Invalid rule changed graph.");
        var local=SceneGraphDraft.Create("Inline",[],sceneEntities:[a]);
        var snapshot=local.Document;
        foreach(var op in new[]{GraphNodeTypes.BranchIntGt,GraphNodeTypes.BranchIntLe,GraphNodeTypes.BranchIntNe})
        {
            local.CreateObjectBranch(a,"Available",GraphNodeTypes.KeyDown,"K",
                GraphNodeTypes.SetVisible,0,true,null,op,4,null,"Door · Charge",7);
            var createdParameter=local.Document.Variables.Single(v=>v.Name=="Door · Charge");
            if(createdParameter.DefaultValue?.ToString()!="7" ||
                SceneGraphDraft.ReadId(local.Document.Nodes.Single(n=>n.NodeTypeId==op),"variable_id")!=createdParameter.Id)
                throw new Exception("Inline parameter is not bound to the condition.");
            local.Undo(false);
            if(!ReferenceEquals(snapshot,local.Document)) throw new Exception("Inline condition requires two undos.");
        }
        var original=SceneGraphDraft.Create("Source",[],sceneEntities:[a]);
        var entry=original.CreateObjectBranch(a,"Fade",GraphNodeTypes.KeyDown,"K",
            GraphNodeTypes.SetOpacity,40,true,null,"",0,null);
        var package=original.ExportObjectScript(entry,a,"Fade");
        var graph=SceneGraphDraft.Create("Copies",[],sceneEntities:[b,c]);
        graph.AttachObjectScript(package,b,"A",track:true);
        graph.AttachObjectScript(package,c,"B",track:true);
        var restored=GraphJson.Parse(GraphJson.Serialize(graph.Document));
        graph=new SceneGraphDraft(restored,[],sceneEntities:[b,c]);
        Guid Node(SceneGraphDraft d,Guid owner)=>d.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetOpacity &&
            SceneGraphDraft.ReadId(n,"entity_id")==owner).Id;
        graph.SetProperties(Node(graph,b),"",b,60);
        original.SetProperties(Node(original,a),"",a,80);
        var newer=original.ExportObjectScript(entry,a,"Updated");
        var before=graph.Document;
        var review=graph.CompareScriptFile(newer);
        if(review.Matched!=2 || review.Edits.Count!=2 || review.Edits.Single(x=>x.Conflict).Owner!=b)
            throw new Exception("Incorrect three-way script comparison.");
        graph.ApplyScriptFile(review,review.Edits.Where(e=>!e.Conflict).ToArray());
        if(SceneGraphDraft.ReadValue(graph.Find(Node(graph,b))!,"percent")!="60" ||
            SceneGraphDraft.ReadValue(graph.Find(Node(graph,c))!,"percent")!="80" ||
            graph.CompareScriptFile(newer).Edits.Single().Owner!=b)
            throw new Exception("Local override or update baseline lost.");
        try { graph.ApplyScriptFile(review,review.Edits); throw new Exception("Stale revision accepted."); }
        catch(System.IO.InvalidDataException) { }
        graph.Undo(false);
        if(!ReferenceEquals(before,graph.Document)||graph.CompareScriptFile(newer).Edits.Count!=2)
            throw new Exception("Update undo lost tracking state.");

        var seed=SceneGraphDraft.Create("Defaults",[],sceneEntities:[a]);
        var counter=seed.AddVariable("Counter",3);
        var root=seed.CreateObjectBranch(a,"Show",GraphNodeTypes.KeyDown,"K",
            GraphNodeTypes.SetVisible,0,false,counter,GraphNodeTypes.BranchIntGe,2,null);
        var file=seed.ExportObjectScript(root,a,"Show");
        GraphDocument WithDefault(int number)=>file with { Variables=file.Variables.Select(v=>
            v with { DefaultValue=System.Text.Json.JsonSerializer.SerializeToElement(number) }).ToArray() };
        var copies=SceneGraphDraft.Create("Defaults",[],sceneEntities:[b,c]);
        copies.AttachObjectScript(WithDefault(7),b,"A",track:true,sourceFile:file);
        copies.AttachObjectScript(file,c,"B",track:true);
        copies=new SceneGraphDraft(GraphJson.Parse(GraphJson.Serialize(copies.Document)),[],sceneEntities:[b,c]);
        var changed=WithDefault(9);
        var diff=copies.CompareScriptFile(changed);
        if(diff.Edits.Count!=2 || diff.Edits.Any(e=>!e.IsVariable) || diff.Edits.Single(e=>e.Conflict).Owner!=b)
            throw new Exception("Attachment overrides must retain the original file baseline.");
        copies.ApplyScriptFile(diff,diff.Edits.Where(e=>!e.Conflict).ToArray());
        if(copies.CompareScriptFile(changed).Edits.Single().Owner!=b ||
            copies.Document.Variables.Single(v=>v.Id==diff.Edits.Single(e=>e.Owner==c).Node).DefaultValue?.ToString()!="9")
            throw new Exception("Variable update crossed object boundaries.");
        copies.Undo(false);
        if(copies.CompareScriptFile(changed).Edits.Count!=2)
            throw new Exception("Variable undo lost source defaults.");

        // Feed an arithmetic action into the existing comparison in both independent copies.
        var increment=seed.AddNode(GraphNodeTypes.AddInt,350,240);
        seed.SetProperties(increment,"",counter,1);
        var edge=file.Connections.Single(w=>w.FromNodeId==root);
        var arithmetic=file with {
            Nodes=file.Nodes.Append(seed.Find(increment)!).ToArray(),
            Connections=file.Connections.Select(w=>w.Id==edge.Id ? w with {ToNodeId=increment} : w)
                .Append(edge with {Id=Guid.NewGuid(),FromNodeId=increment,FromPortId="out"}).ToArray() };
        var arithmeticReview=copies.CompareScriptFile(arithmetic);
        if(arithmeticReview.Edits.Count!=2) throw new Exception("Arithmetic action was not offered to both owners.");
        copies.ApplyScriptFile(arithmeticReview,arithmeticReview.Edits);
        foreach(var edit in arithmeticReview.Edits)
        {
            var action=copies.Find(edit.Added![increment])!;
            var expected=diff.Edits.Single(e=>e.Owner==edit.Owner).Node;
            if(SceneGraphDraft.ReadId(action,"variable_id")!=expected || action.Properties.ContainsKey("entity_id"))
                throw new Exception("Arithmetic action wrote to the wrong instance.");
        }
        copies=new SceneGraphDraft(GraphJson.Parse(GraphJson.Serialize(copies.Document)),[],sceneEntities:[b,c]);
        var revert=copies.CompareScriptFile(file);
        if(revert.Edits.Count!=2 || revert.Edits.Any(e=>e.Conflict))
            throw new Exception("Saved arithmetic bindings were lost.");
        copies.ApplyScriptFile(revert,revert.Edits);
        if(copies.CompareScriptFile(file).Edits.Count!=0)
            throw new Exception("Arithmetic removal left changes pending.");

        // Insert a second guard. Its false output shares the original exit.
        var guard=file.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchIntGe);
        var secondGuard=guard with { Id=Guid.NewGuid(),Position=guard.Position with { Y=guard.Position.Y+200 } };
        var negative=file.Connections.Single(w=>w.FromNodeId==guard.Id && w.FromPortId=="false");
        var guarded=file with {
            Nodes=file.Nodes.Append(secondGuard).ToArray(),
            Connections=file.Connections.Select(w=>w.Id==edge.Id ? w with {ToNodeId=secondGuard.Id} : w)
                .Append(edge with {Id=Guid.NewGuid(),FromNodeId=secondGuard.Id,FromPortId="true"})
                .Append(negative with {Id=Guid.NewGuid(),FromNodeId=secondGuard.Id}).ToArray() };
        var conditions=copies.CompareScriptFile(guarded);
        var forB=conditions.Edits.Single(e=>e.Owner==b);
        copies.ApplyScriptFile(conditions,[forB]);
        if(SceneGraphDraft.ReadId(copies.Find(forB.Added![secondGuard.Id])!,"variable_id")!=diff.Edits.Single(e=>e.Owner==b).Node ||
            copies.CompareScriptFile(guarded).Edits.Single().Owner!=c)
            throw new Exception("Condition lost its local binding or changed an unselected copy.");
        copies.Undo(false);
        if(copies.CompareScriptFile(file).Edits.Count!=0)
            throw new Exception("Condition undo left connections behind.");

        // New variables are introduced with their consuming nodes, separately for each tracked copy.
        Guid extraVariable=seed.AddVariable("CounterExtra",12);
        var extraAction=seed.Find(increment)! with { Properties=new Dictionary<string,System.Text.Json.JsonElement>(
            seed.Find(increment)!.Properties) { ["variable_id"]=System.Text.Json.JsonSerializer.SerializeToElement(extraVariable) } };
        var expanded=arithmetic with { Nodes=arithmetic.Nodes.Select(n=>n.Id==increment ? extraAction : n).ToArray(),
            Variables=file.Variables.Append(seed.Document.Variables.Single(v=>v.Id==extraVariable)).ToArray() };
        var beforeExpansion=copies.Document;
        var expansion=copies.CompareScriptFile(expanded);
        if(expansion.Edits.Count!=2 || expansion.Edits.Any(e=>e.Conflict || e.AddedVariables?.Count!=1))
            throw new Exception("New declaration was not previewed in both copies.");
        var preview=expansion.Edits.Single(e=>e.Owner==b);
        var newVar=preview.AddedVariables![extraVariable];
        copies.ApplyScriptFile(expansion,[preview]);
        if(copies.Document.Variables.Length!=beforeExpansion.Variables.Length+1 ||
            copies.Document.Variables.Single(v=>v.Id==newVar.Id).DefaultValue?.ToString()!="12" ||
            SceneGraphDraft.ReadId(copies.Find(preview.Added![increment])!,"variable_id")!=newVar.Id ||
            copies.CompareScriptFile(expanded).Edits.Single().Owner!=c)
            throw new Exception("New variable changed an unselected copy.");
        copies.Undo(false);
        if(!ReferenceEquals(beforeExpansion,copies.Document)) throw new Exception("New variable undo was not atomic.");
        expansion=copies.CompareScriptFile(expanded);
        copies.ApplyScriptFile(expansion,expansion.Edits);
        if(expansion.Edits.Select(e=>e.AddedVariables![extraVariable].Id).Distinct().Count()!=2 ||
            expansion.Edits.Select(e=>e.AddedVariables![extraVariable].Name).Distinct().Count()!=2)
            throw new Exception("New variables were shared between copies.");
        var reopened=new SceneGraphDraft(GraphJson.Parse(GraphJson.Serialize(copies.Document)),[],sceneEntities:[b,c]);
        if(reopened.CompareScriptFile(expanded).Edits.Count!=0 ||
            reopened.CompareScriptFile(file).Matched!=0)
            throw new Exception("New mapping was lost or deletion of declarations accepted.");
        var updatedDefault=expanded with { Variables=expanded.Variables.Select(v=>v.Id==extraVariable ?
            v with { DefaultValue=System.Text.Json.JsonSerializer.SerializeToElement(15) } : v).ToArray() };
        var localB=expansion.Edits.Single(e=>e.Owner==b).AddedVariables![extraVariable];
        reopened.UpdateVariable(localB.Id,localB.Name,99);
        var later=reopened.CompareScriptFile(updatedDefault);
        if(later.Edits.Count!=2 || later.Edits.Any(e=>!e.IsVariable) ||
            later.Edits.Single(e=>e.Conflict).Owner!=b)
            throw new Exception("New declaration did not retain the independent default baseline.");
        reopened.ApplyScriptFile(later,later.Edits.Where(e=>!e.Conflict).ToArray());
        if(reopened.Document.Variables.Single(v=>v.Id==localB.Id).DefaultValue?.ToString()!="99" ||
            reopened.CompareScriptFile(updatedDefault).Edits.Single().Owner!=b)
            throw new Exception("New declaration default overwrote a local value.");
        copies.Undo(false);

        var up=original.CreateObjectBranch(a,"Release",GraphNodeTypes.KeyUp,"K",
            GraphNodeTypes.SetVisible,0,true,null,"",0,null);
        var pair=original.ExportObjectScript(entry,a,"Pair",[up]);
        // Append a whole release branch, pairing it with each instance's existing press key.
        var eventPair=pair with { Nodes=pair.Nodes.Select(n=>package.Nodes.FirstOrDefault(old=>old.Id==n.Id) ?? n).ToArray() };
        var handlers=SceneGraphDraft.Create("Handlers",[],sceneEntities:[b,c]);
        var bPress=handlers.AttachObjectScript(package,b,"A",track:true);
        var cPress=handlers.AttachObjectScript(package,c,"A",track:true);
        var handlerBefore=handlers.Document;
        // New event first in the package must not replace the existing placement anchor.
        var pairReordered=eventPair with { Events=eventPair.Events.Reverse().ToArray() };
        var handlerReview=handlers.CompareScriptFile(pairReordered);
        if(handlerReview.Edits.Count!=2 || handlerReview.Edits.Any(e=>e.Conflict || e.AddedEvents?.Count!=1) ||
            handlerReview.Edits.Single(e=>e.Owner==b).EventKeys![up]!="A" ||
            handlerReview.Edits.Single(e=>e.Owner==c).EventKeys![up]!="A")
            throw new Exception("New release did not retain the instance's press key.");
        var bHandler=handlerReview.Edits.Single(e=>e.Owner==b);
        handlers.ApplyScriptFile(handlerReview,[bHandler]);
        var bRelease=bHandler.Added![up];
        if(handlers.Document.Events.Length!=handlerBefore.Events.Length+1 ||
            SceneGraphDraft.ReadValue(handlers.Find(bRelease)!,"key")!="A" ||
            handlers.NodeNote(bRelease)!="Release" ||
            SceneGraphDraft.ReadValue(handlers.Find(bPress)!,"key")!="A" ||
            SceneGraphDraft.ReadValue(handlers.Find(cPress)!,"key")!="A" ||
            handlers.CompareScriptFile(eventPair).Edits.Single().Owner!=c)
            throw new Exception("Event append changed an existing or unselected handler.");
        handlers.Undo(false);
        if(!ReferenceEquals(handlerBefore,handlers.Document)) throw new Exception("Event append was not one undo.");
        handlerReview=handlers.CompareScriptFile(eventPair);
        handlers.ApplyScriptFile(handlerReview,handlerReview.Edits);
        handlers=new SceneGraphDraft(GraphJson.Parse(GraphJson.Serialize(handlers.Document)),[],sceneEntities:[b,c]);
        if(handlers.CompareScriptFile(eventPair).Edits.Count!=0 || handlers.CompareScriptFile(package).Matched!=0)
            throw new Exception("Added event metadata was not saved or event removal was accepted.");

        var runtime=handlers.Compile().Instantiate();
        var pressA=runtime.KeyChanged("A",true,GraphCompiler.MaxNodes).Commands;
        var releaseA=runtime.KeyChanged("A",false,GraphCompiler.MaxNodes).Commands;
        if(!pressA.Select(command=>command.EntityId).SequenceEqual(new Guid?[]{b,c})||
            pressA.Any(command=>command.Kind!=GraphGameCommandKind.SetOpacity)||
            !releaseA.Select(command=>command.EntityId).SequenceEqual(new Guid?[]{b,c})||
            releaseA.Any(command=>command.Kind!=GraphGameCommandKind.SetVisible))
            throw new Exception("Shared updated key events did not dispatch to the precise copies.");

        // A pre-existing release binding may not be displaced by a new event.
        var constrained=SceneGraphDraft.Create("Occupied",[],sceneEntities:[b,c]);
        constrained.AttachObjectScript(package,b,"A",track:true);
        var occupied=constrained.CreateObjectBranch(b,"Local release",GraphNodeTypes.KeyUp,"A",
            GraphNodeTypes.SetVisible,0,true,null,"",0,null);
        var freeReview=constrained.CompareScriptFile(eventPair);
        var freeChange=freeReview.Edits.Single();
        if(freeChange.EventKeys![up]=="A") throw new Exception("Occupied key offered by event synchronization.");
        constrained.ApplyScriptFile(freeReview,[freeChange]);
        if(SceneGraphDraft.ReadValue(constrained.Find(occupied)!,"key")!="A" ||
            SceneGraphDraft.ReadValue(constrained.Find(freeChange.Added![up])!,"key")!=freeChange.EventKeys[up])
            throw new Exception("Existing independent release was overwritten.");

        // Trigger events can be added only to valid trigger objects and never replace an existing handler.
        var triggerSource=SceneGraphDraft.Create("Trigger", [a],sceneEntities:[a]);
        var enter=triggerSource.CreateObjectBranch(a,"Enter",GraphNodeTypes.TriggerEnter,"",
            GraphNodeTypes.SetVisible,0,true,null,"",0,null);
        var triggerFile=triggerSource.ExportObjectScript(enter,a,"Trigger");
        var exit=triggerSource.CreateObjectBranch(a,"Exit",GraphNodeTypes.TriggerExit,"",
            GraphNodeTypes.SetVisible,0,false,null,"",0,null);
        var triggerPair=triggerSource.ExportObjectScript(enter,a,"Trigger",[exit]);
        var triggerCopies=SceneGraphDraft.Create("Trigger copies",[b,c],sceneEntities:[b,c]);
        triggerCopies.AttachObjectScript(triggerFile,b,track:true);
        triggerCopies.AttachObjectScript(triggerFile,c,track:true);
        var localExit=triggerCopies.CreateObjectBranch(c,"Local exit",GraphNodeTypes.TriggerExit,"",
            GraphNodeTypes.SetVisible,0,true,null,"",0,null);
        var triggerReview=triggerCopies.CompareScriptFile(triggerPair);
        if(triggerReview.Matched!=1 || triggerReview.Skipped!=1 || triggerReview.Edits.Single().Owner!=b)
            throw new Exception("Occupied trigger handler was not protected.");
        triggerCopies.ApplyScriptFile(triggerReview,triggerReview.Edits);
        if(SceneGraphDraft.ReadId(triggerCopies.Find(triggerReview.Edits.Single().Added![exit])!,"entity_id")!=b ||
            SceneGraphDraft.ReadId(triggerCopies.Find(localExit)!,"entity_id")!=c)
            throw new Exception("Trigger event was not bound to the exact owner.");

        var triggerRuntime=triggerCopies.Compile().Instantiate();
        var exitB=triggerRuntime.Exit(b).Commands.Single();
        var exitC=triggerRuntime.Exit(c).Commands.Single();
        if(exitB.Kind!=GraphGameCommandKind.SetVisible || exitB.EntityId!=b || exitB.Visible ||
            exitC.Kind!=GraphGameCommandKind.SetVisible || exitC.EntityId!=c || !exitC.Visible)
            throw new Exception("Runtime trigger events did not preserve independent effects.");

        var linked=SceneGraphDraft.Create("Wires",[],sceneEntities:[b,c]);
        linked.AttachObjectScript(pair,b,track:true);
        var remapped=pair with { Nodes=pair.Nodes.Select(n=>n.Properties.ContainsKey("key")
            ? n with { Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties)
                { ["key"]=System.Text.Json.JsonSerializer.SerializeToElement("J") } } : n).ToArray() };
        linked.AttachObjectScript(remapped,c,track:true,sourceFile:pair);
        linked=new SceneGraphDraft(GraphJson.Parse(GraphJson.Serialize(linked.Document)),[],sceneEntities:[b,c]);
        var downEdge=pair.Connections.Single(w=>w.FromNodeId==entry);
        var upEdge=pair.Connections.Single(w=>w.FromNodeId==up);
        var swapped=pair with { Connections=pair.Connections.Select(w=>
            w.Id==downEdge.Id ? w with { ToNodeId=upEdge.ToNodeId,ToPortId=upEdge.ToPortId } :
            w.Id==upEdge.Id ? w with { ToNodeId=downEdge.ToNodeId,ToPortId=downEdge.ToPortId } : w).ToArray() };
        var wires=linked.CompareScriptFile(swapped);
        if(wires.Edits.Count!=2 || wires.Edits.Any(e=>!e.IsWiring || e.Conflict))
            throw new Exception("Event rewiring was not detected.");
        linked.ApplyScriptFile(wires,wires.Edits.Where(e=>e.Owner==b).ToArray());
        if(linked.CompareScriptFile(swapped).Edits.Single().Owner!=c ||
            linked.CompareScriptFile(pair).Edits.Single().Owner!=b)
            throw new Exception("Connection baseline leaked into another instance.");
        linked.Undo(false);
        if(linked.CompareScriptFile(swapped).Edits.Count!=2)
            throw new Exception("Connection undo lost the original wiring.");

        // Insert an action between the event and its existing target.
        var target=pair.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetOpacity);
        var extra=target with { Id=Guid.NewGuid(),Position=target.Position with { Y=target.Position.Y+200 } };
        var incoming=pair.Connections.Single(w=>w.ToNodeId==target.Id);
        var extended=pair with { Nodes=pair.Nodes.Append(extra).ToArray(),
            Connections=pair.Connections.Select(w=>w.Id==incoming.Id ? w with {ToNodeId=extra.Id} : w)
                .Append(incoming with {Id=Guid.NewGuid(),FromNodeId=extra.Id,FromPortId="out"}).ToArray() };
        var insert=linked.CompareScriptFile(extended);
        var chosen=insert.Edits.Single(e=>e.Owner==b && e.Added?.Count==1);
        linked.ApplyScriptFile(insert,[chosen]);
        var created=chosen.Added![extra.Id];
        if(SceneGraphDraft.ReadId(linked.Find(created)!,"entity_id")!=b ||
            linked.CompareScriptFile(extended).Edits.Single().Owner!=c)
            throw new Exception("New action was not isolated to its selected owner.");
        linked.SetProperties(created,"",b,15);
        var remove=linked.CompareScriptFile(pair);
        if(remove.Edits.Single().Removed?.Single()!=created || !remove.Edits.Single().Conflict)
            throw new Exception("Removal hid a local override.");
        linked.ApplyScriptFile(remove,remove.Edits);
        if(linked.Find(created)!=null || linked.CompareScriptFile(pair).Edits.Count!=0)
            throw new Exception("Removed action remains tracked.");
        linked.Undo(false);
        if(linked.Find(created)==null || !linked.CompareScriptFile(pair).Edits.Single().Conflict)
            throw new Exception("Removal undo lost the action or its override.");
    }
}
