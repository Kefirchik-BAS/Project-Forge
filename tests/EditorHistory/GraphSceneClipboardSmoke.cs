using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Copy portable literal flow between actual scene tabs without importing local declarations or scene identities.</summary>
    private async Task VerifyGraphSceneClipboardAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Portable graph clipboard");
        var first = await _projectService.LoadMainSceneAsync(project);
        var second = await _projectService.CreateSceneAsync(project, "Other graph");
        var draft = SceneGraphDraft.Create(first.Name, []);
        Guid message = draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        Guid end = draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        Guid shared = draft.AddNode(GraphNodeTypes.CommandSessionInt, 460, 340);
        draft.SetProperties(shared, "score", null, 3, sessionOperation:"add");
        draft.Connect(message,"out",shared); draft.Connect(shared,"out",end);
        draft.SetNodeNote(message,"Portable note");
        Guid variable = draft.AddVariable("Local only", 7);
        Guid local = draft.AddNode(GraphNodeTypes.SetInt, 740, 340);
        draft.SetProperties(local,"",variable,5); draft.Connect(shared,"out",local);
        Guid operand = draft.AddVariable("Second local", 11);
        Guid add = draft.AddNode(GraphNodeTypes.AddInt, 980, 340);
        draft.SetProperties(add,"",variable,0,operandVariable:operand); draft.Connect(local,"out",add);
        Guid readGame = draft.AddNode(GraphNodeTypes.ReadGameInt, 1160, 340);
        draft.SetProperties(readGame,"health",operand,0);draft.Connect(add,"out",readGame);draft.Connect(readGame,"out",end);
        draft.SetNodeNote(add,"Independent operand");
        var target = SceneGraphDraft.Create(second.Name, []);
        target.AddVariable("Different local",8);
        target.AddVariable("Local only",99);
        var assetA = await ProjectService.SaveSceneGraphAsync(project,first,draft.Document,null);
        var assetB = await ProjectService.SaveSceneGraphAsync(project,second,target.Document,null);
        var source = await ProjectService.ReadSceneGraphSourceAsync(project,first) ?? throw new Exception("Source missing");
        var other = await ProjectService.ReadSceneGraphSourceAsync(project,second) ?? throw new Exception("Target missing");
        var captured = new SceneGraphDraft(source.Document,[]).CaptureNodeClipboard([message,shared]);
        if (!captured.IsScenePortable() || new SceneGraphDraft(source.Document,[]).CaptureNodeClipboard([local]).IsScenePortable())
            throw new Exception("Portable whitelist accepted local identity or rejected literals");
        // Literal must be exact and valid, never a fake operand hidden in properties.
        var badNode = captured.Nodes[0] with { Properties = new(captured.Nodes[0].Properties) {
            ["operand_variable_id"] = System.Text.Json.JsonSerializer.SerializeToElement(variable) } };
        if ((captured with { Nodes=[badNode,captured.Nodes[1]] }).IsScenePortable())
            throw new Exception("Nonportable property accepted");
        var targetDraft = new SceneGraphDraft(other.Document,[]);
        try { targetDraft.PasteNodeClipboard(new SceneGraphDraft(source.Document,[]).CaptureNodeClipboard([local]),20,20,true);
            throw new Exception("Local node pasted to other scene"); }
        catch(InvalidOperationException) {}
        if (!ReferenceEquals(targetDraft.Document,other.Document) || targetDraft.CanUndo) throw new Exception("Refused paste changed target");
        // Saturated source may still copy cards; limits belong to destination paste.
        var full = new SceneGraphDraft(source.Document,[]);
        while(full.Document.Nodes.Length<GraphCompiler.MaxGraphNodes) full.AddNode(GraphNodeTypes.Message,1000,1000);
        if (!full.CaptureNodeClipboard([message,shared]).IsScenePortable()) throw new Exception("Source capacity blocked copy");
        var fullBefore = full.Document;
        try { full.PasteNodeClipboard(full.CaptureNodeClipboard([message,shared]),20,20); throw new Exception("Full target pasted"); }
        catch(InvalidOperationException) {}
        if (!ReferenceEquals(fullBefore,full.Document)) throw new Exception("Capacity rejection edited target");

        // The explicit path rejects malformed properties, a stale reviewed target, and insufficient capacity.
        var localClip = new SceneGraphDraft(source.Document,[]).CaptureNodeClipboard([local,add]);
        if (!localClip.TryPortableVariables(out var declarations) || declarations.Length != 2)
            throw new Exception("Variable clipboard rejected ordinary two-variable block");
        var malformed = localClip.Nodes[0] with { Properties = new(localClip.Nodes[0].Properties) {
            ["entity_id"] = System.Text.Json.JsonSerializer.SerializeToElement(Guid.NewGuid()) } };
        if ((localClip with { Nodes=[malformed,localClip.Nodes[1]] }).TryPortableVariables(out _))
            throw new Exception("Variable clipboard accepted unrelated identity");
        var staleDraft = new SceneGraphDraft(other.Document,[]);
        var stalePlan = staleDraft.PrepareVariableClipboard(localClip);
        staleDraft.AddVariable("New target",18); var staleBefore=staleDraft.Document;
        try { staleDraft.PasteVariableClipboard(stalePlan,20,20); throw new Exception("Stale reviewed plan accepted"); }
        catch(InvalidOperationException) {}
        if(!ReferenceEquals(staleBefore,staleDraft.Document))throw new Exception("Stale plan changed target");
        while(staleDraft.Document.Variables.Length<32)staleDraft.AddVariable("Fill "+staleDraft.Document.Variables.Length,0);
        var saturated=staleDraft.Document;
        try { staleDraft.PrepareVariableClipboard(localClip); throw new Exception("Saturated target accepted"); }
        catch(InvalidOperationException) {}
        if(!ReferenceEquals(saturated,staleDraft.Document))throw new Exception("Capacity rejection changed target");

        var session = GraphEditorWindow.RunSessionAsync(this,project,first,source,[first,second],message);
        async Task<GraphEditorWindow> Current(Guid id)
        {
            for(int i=0;i<200;i++)
            {
                if(OwnedWindows.OfType<GraphEditorWindow>().FirstOrDefault(w=>w.IsVisible &&
                    w.GraphCloseStateForSmoke().Scene==id) is {} current) return current;
                await Task.Delay(20);
            }
            throw new Exception("Graph tab unavailable");
        }
        T Find<T>(Window w,string name) where T:Control => w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void KeyPress(GraphEditorWindow w,Key key,KeyModifiers modifiers=KeyModifiers.Control)
        {
            var scroll=Find<ScrollViewer>(w,"GraphCanvasScroll");
            if(!scroll.Focus()||!scroll.IsFocused)throw new Exception("Missing canvas focus");
            scroll.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent,Key=key,KeyModifiers=modifiers });
        }
        void AddSelection(GraphEditorWindow w,Guid id)
        {
            var card=w.GetVisualDescendants().OfType<Border>().Single(x=>x.Tag is Guid tag&&tag==id);
            var header=(Border)((Canvas)card.Child!).Children[0];
            var point=header.TranslatePoint(new Point(18,18),w)??throw new Exception("Missing card");
            header.RaiseEvent(new PointerPressedEventArgs(header,new Pointer(105,PointerType.Mouse,true),w,point,1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.Control,1));
        }
        void Switch(GraphEditorWindow w,Guid id) =>
            w.GetLogicalDescendants().OfType<Button>().Single(b=>b.Name=="GraphSceneTab"&&b.Tag is Guid tag&&tag==id)
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Undo(GraphEditorWindow w)=>w.GetVisualDescendants().OfType<Button>()
            .Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphUndo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var editor=await Current(first.SceneId);await Task.Delay(100);
            var original=editor.GraphCloseStateForSmoke().Document;
            AddSelection(editor,shared);KeyPress(editor,Key.C);
            if(!ReferenceEquals(original,editor.GraphCloseStateForSmoke().Document))throw new Exception("Copy edited source");
            Find<Button>(editor,"GraphScriptsButton").ContextMenu!.Items.OfType<MenuItem>().Single(m=>m.Header is TextBlock label &&
                label.Text==second.Name+" · "+Path.GetFileName(second.SceneFilePath)).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            editor=await Current(second.SceneId);await Task.Delay(100);
            var baseline=editor.GraphCloseStateForSmoke().Document;
            KeyPress(editor,Key.V);
            var changed=editor.GraphCloseStateForSmoke();
            var copies=changed.Document.Nodes.Where(n=>!baseline.Nodes.Any(old=>old.Id==n.Id)).ToArray();
            if(copies.Length!=2 || copies.Any(n=>source.Document.Nodes.Any(old=>old.Id==n.Id)) ||
                !ReferenceEquals(changed.Document.Variables,baseline.Variables) || !ReferenceEquals(changed.Document.Events,baseline.Events))
                throw new Exception("Cross-scene paste imported source identity or declarations");
            var pastedMessage=copies.Single(n=>n.NodeTypeId==GraphNodeTypes.Message);
            var pastedShared=copies.Single(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt);
            if(changed.Draft.NodeNote(pastedMessage.Id)!="Portable note" ||
                SceneGraphDraft.ReadValue(pastedShared,"key")!="score" || SceneGraphDraft.ReadValue(pastedShared,"value")!="3" ||
                !changed.Document.Connections.Any(e=>e.FromNodeId==pastedMessage.Id&&e.ToNodeId==pastedShared.Id) ||
                changed.Document.Connections.Any(e=>e.FromNodeId==pastedShared.Id))
                throw new Exception("Portable internal flow/notes/values changed");
            CaptureTestWindow(editor,"graph-cross-scene-clipboard");
            // Connect copied flow to target event using existing authoring route; target compiles with its own local declarations.
            var verification = new SceneGraphDraft(changed.Document,[]);
            verification.Connect(baseline.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id,"out",pastedMessage.Id);
            verification.Connect(pastedShared.Id,"out",baseline.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
            verification.Compile();
            Undo(editor);if(!ReferenceEquals(baseline,editor.GraphCloseStateForSmoke().Document)||changed.Draft.CanUndo)
                throw new Exception("Cross-scene paste not one Undo");
            Switch(editor,first.SceneId);editor=await Current(first.SceneId);await Task.Delay(100);
            editor.FocusGraphNodeForSmoke(local);KeyPress(editor,Key.C);
            Switch(editor,second.SceneId);editor=await Current(second.SceneId);await Task.Delay(100);
            KeyPress(editor,Key.V);
            if(!ReferenceEquals(baseline,editor.GraphCloseStateForSmoke().Document))throw new Exception("Local variable crossed tabs");
            Switch(editor,first.SceneId);editor=await Current(first.SceneId);await Task.Delay(100);
            KeyPress(editor,Key.V);
            if(editor.GraphCloseStateForSmoke().Document.Nodes.Length!=original.Nodes.Length+1)
                throw new Exception("Returning to same graph lost local clipboard");
            Undo(editor);
            if(!ReferenceEquals(original,editor.GraphCloseStateForSmoke().Document) ||
                !(await ProjectService.ReadSceneGraphSourceAsync(project,first))!.Bytes.SequenceEqual(assetA.Bytes) ||
                !(await ProjectService.ReadSceneGraphSourceAsync(project,second))!.Bytes.SequenceEqual(assetB.Bytes))
                throw new Exception("Clipboard changed source bytes without save");
            // Select a mixed graph, then explicitly narrow only the selection to portable cards.
            KeyPress(editor,Key.A);
            Find<Button>(editor,"GraphKeepPortableSelection").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!ReferenceEquals(original,editor.GraphCloseStateForSmoke().Document)||editor.GraphCloseStateForSmoke().Draft.CanUndo)
                throw new Exception("Portable selection filter edited authoring data");
            KeyPress(editor,Key.C);
            Switch(editor,second.SceneId);editor=await Current(second.SceneId);await Task.Delay(100);
            KeyPress(editor,Key.V);
            var filtered=editor.GraphCloseStateForSmoke().Document.Nodes.Where(n=>!baseline.Nodes.Any(old=>old.Id==n.Id)).ToArray();
            if(filtered.Length!=3||!filtered.Select(node=>node.NodeTypeId).ToHashSet().SetEquals(
                [GraphNodeTypes.Message,GraphNodeTypes.CommandSessionInt,GraphNodeTypes.End]))
                throw new Exception("Mixed selection filter retained protected or local cards");
            Undo(editor);
            if(!ReferenceEquals(baseline,editor.GraphCloseStateForSmoke().Document))throw new Exception("Filtered paste not atomic");
            // The alternate shortcut and explicit review make fresh independent copies, never reuse the same name.
            Switch(editor,first.SceneId);editor=await Current(first.SceneId);await Task.Delay(100);
            editor.FocusGraphNodeForSmoke(local);AddSelection(editor,add);KeyPress(editor,Key.C);
            Switch(editor,second.SceneId);editor=await Current(second.SceneId);await Task.Delay(100);
            var view=editor;
            var advanced=view.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphMoreTools"));
            advanced.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var explicitPaste=Find<Button>(view,"GraphPasteVariableClipboard");
            KeyPress(view,Key.V);
            if(!ReferenceEquals(baseline,view.GraphCloseStateForSmoke().Document))throw new Exception("Ctrl+V silently copied local declarations");
            async Task<Window> Review()
            {
                for(int i=0;i<100;i++)
                {
                    if(view.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="GraphVariablePasteWindow") is {} modal)
                    {await Task.Delay(100);return modal;}
                    await Task.Delay(20);
                }
                throw new Exception("Explicit variable review unavailable");
            }
            explicitPaste.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var review=await Review();
            var reviewRows=Find<ListBox>(review,"GraphVariablePasteRows").Items.Cast<string>().ToArray();
            if(reviewRows.Length!=2||!reviewRows.Any(row=>row.Contains(variable.ToString("D"))&&row.Contains("Local only (2)")&&row.Contains("Int32 = 7"))||
                !reviewRows.Any(row=>row.Contains(operand.ToString("D"))&&row.Contains("Second local")&&row.Contains("Int32 = 11")))
                throw new Exception("Review missing exact source names/IDs/defaults or collision suffix");
            CaptureTestWindow(review,"graph-cross-scene-variable-review");
            Find<Button>(review,"GraphVariablePasteCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            if(!ReferenceEquals(baseline,view.GraphCloseStateForSmoke().Document)||view.GraphCloseStateForSmoke().Draft.CanUndo)
                throw new Exception("Cancel changed target");
            KeyPress(view,Key.V,KeyModifiers.Control|KeyModifiers.Shift);
            review=await Review();
            Find<Button>(review,"GraphVariablePasteApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
            var imported=view.GraphCloseStateForSmoke();
            var newVariables=imported.Document.Variables.Skip(baseline.Variables.Length).ToArray();
            if(newVariables.Length!=2||!baseline.Variables.Zip(imported.Document.Variables).All(pair=>ReferenceEquals(pair.First,pair.Second))||
                newVariables.Any(v=>source.Document.Variables.Any(old=>old.Id==v.Id)))
                throw new Exception("Copy replaced or aliased declarations");
            var copiedLocal=newVariables.Single(v=>v.Name=="Local only (2)");
            var copiedOperand=newVariables.Single(v=>v.Name=="Second local");
            if(copiedLocal.DefaultValue?.GetInt32()!=7||copiedOperand.DefaultValue?.GetInt32()!=11)
                throw new Exception("Default lost");
            var importedNodes=imported.Document.Nodes.Where(n=>!baseline.Nodes.Any(old=>old.Id==n.Id)).ToArray();
            var importedSet=importedNodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetInt);
            var importedAdd=importedNodes.Single(n=>n.NodeTypeId==GraphNodeTypes.AddInt);
            if(importedNodes.Length!=2||SceneGraphDraft.ReadId(importedSet,"variable_id")!=copiedLocal.Id||
                SceneGraphDraft.ReadId(importedAdd,"variable_id")!=copiedLocal.Id||
                SceneGraphDraft.ReadId(importedAdd,"operand_variable_id")!=copiedOperand.Id||
                imported.Draft.NodeNote(importedAdd.Id)!="Independent operand"||
                !imported.Document.Connections.Any(e=>e.FromNodeId==importedSet.Id&&e.ToNodeId==importedAdd.Id))
                throw new Exception("Remap, notes or internal flow incorrect");
            var compiled=new SceneGraphDraft(imported.Document,[]);
            compiled.Connect(baseline.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id,"out",importedSet.Id);
            compiled.Connect(importedAdd.Id,"out",baseline.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
            compiled.Compile();
            Undo(view);
            if(!ReferenceEquals(baseline,view.GraphCloseStateForSmoke().Document)||imported.Draft.CanUndo)
                throw new Exception("Variable copy not atomic");
            view.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphRedo"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!ReferenceEquals(imported.Document,view.GraphCloseStateForSmoke().Document))throw new Exception("Redo changed UUIDs");
            Undo(view);
            if(!(await ProjectService.ReadSceneGraphSourceAsync(project,first))!.Bytes.SequenceEqual(assetA.Bytes)||
                !(await ProjectService.ReadSceneGraphSourceAsync(project,second))!.Bytes.SequenceEqual(assetB.Bytes))
                throw new Exception("Explicit variable transfer wrote unsaved files");
            // The alternative selection filter keeps literal plus eligible variable cards but excludes context-specific read.
            Switch(view,first.SceneId);editor=await Current(first.SceneId);await Task.Delay(100);
            KeyPress(editor,Key.A);
            Find<Button>(editor,"GraphKeepVariablePortableSelection").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!ReferenceEquals(original,editor.GraphCloseStateForSmoke().Document)||editor.GraphCloseStateForSmoke().Draft.CanUndo)
                throw new Exception("Variable-portable filter edited source");
            KeyPress(editor,Key.C);
            Switch(editor,second.SceneId);editor=await Current(second.SceneId);await Task.Delay(100);
            view=editor;KeyPress(view,Key.V,KeyModifiers.Control|KeyModifiers.Shift);
            review=await Review();
            Find<Button>(review,"GraphVariablePasteApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
            var filteredVariables=view.GraphCloseStateForSmoke().Document;
            var filteredTypes=filteredVariables.Nodes.Where(n=>!baseline.Nodes.Any(old=>old.Id==n.Id)).Select(n=>n.NodeTypeId).ToArray();
            if(filteredTypes.Length!=5||!filteredTypes.ToHashSet().SetEquals([GraphNodeTypes.Message,GraphNodeTypes.CommandSessionInt,
                GraphNodeTypes.SetInt,GraphNodeTypes.AddInt,GraphNodeTypes.End])||filteredVariables.Variables.Length!=baseline.Variables.Length+2)
                throw new Exception("Variable-portable filter did not keep exact supported block");
            Undo(view);
            if(!ReferenceEquals(baseline,view.GraphCloseStateForSmoke().Document))throw new Exception("Filtered variable paste not atomic");


        }
        finally
        {
            for(int i=0;i<100&&!session.IsCompleted;i++)
            {
                foreach(var window in OwnedWindows.OfType<GraphEditorWindow>().Where(w=>w.IsVisible).ToArray())
                { foreach(var modal in window.OwnedWindows.Where(w=>w.IsVisible).ToArray())modal.Close(false); window.Close(false); }
                await Task.Delay(20);
            }
        }
        await session;
    }
}
