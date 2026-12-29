using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Capture actual integer writes/comparisons, verify the bound and read live and retained events through F5 controls.</summary>
    private async Task VerifyGraphNodeValuesAsync(DirectoryInfo root)
    {
        VerifyObjectEventBranches();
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
            functionValue.Before != 1 || functionValue.Operand != 4 || functionValue.After != 5 || functionInstance.InspectVariables().Length != 0)
            throw new Exception($"Function parameter observation or public variable isolation failed: {functionValue}, expected node {body}, variable {output}, public count {functionInstance.InspectVariables().Length}");

        var project = await _projectService.CreateAsync(root.FullName, "Graph node values");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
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
            if (world.InspectLogic()!.NodeValues.Length != 0 || !(report.Text ?? "").Contains("1 → 2"))
                throw new Exception("Disabling capture retained live values or destroyed history");
            historyPicker.SelectedIndex = 0;
            world.Step(); preview.Render(world.CaptureSnapshot());
            if (world.InspectLogic()!.NodeValues.Length != 0 || world.InspectLogic()!.Variables.Single(v => v.Id == count).Value != 4 ||
                world.InspectLogicHistory().Length != 3 || world.InspectLogicHistory().Last().Snapshot.EventType != "GraphTimer")
                throw new Exception("Stopping capture or debugger navigation changed graph execution");
        }
        finally { preview.Close(); }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != graph.Digest)
            throw new Exception("Node debugger changed graph source");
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
    }
}
