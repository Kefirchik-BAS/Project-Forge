using Avalonia.Controls;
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
            world.SetPreviewFocus(true);
            if (!world.SetGraphKey("A", true)) throw new Exception("Focus fixture could not hold game input");
            // Use the real focus route; on a host without native focus, raise its same routed event deterministically.
            bool alreadyFocused = toggle.IsFocused; toggle.Focus();
            if (alreadyFocused || !toggle.IsFocused) toggle.RaiseEvent(new FocusChangedEventArgs(InputElement.GotFocusEvent) { NewFocusedElement = toggle });
            if (world.SetGraphKey("A", false)) throw new Exception("Recording checkbox did not clear game input focus");
            world.SetPreviewFocus(true);
            toggle.IsChecked = true; history.IsChecked = true;
            if (world.InspectLogic()!.NodeValues.Length != 0 || !world.LogicNodeValueTraceEnabled)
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
            picker.SelectedIndex = 0; CaptureTestWindow(preview, "graph-node-values");
            toggle.IsChecked = false;
            if (world.InspectLogic()!.NodeValues.Length != 0 || !(report.Text ?? "").Contains("1 → 2"))
                throw new Exception("Disabling capture retained live values or destroyed history");
            historyPicker.SelectedIndex = 0;
            world.Step(); preview.Render(world.CaptureSnapshot());
            if (world.InspectLogic()!.NodeValues.Length != 0 || world.InspectLogic()!.Variables.Single(v => v.Id == count).Value != 4)
                throw new Exception("Stopping capture changed graph execution");
        }
        finally { preview.Close(); }
        if ((await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != graph.Digest)
            throw new Exception("Node debugger changed graph source");
    }
}
