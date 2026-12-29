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
        draft.SetProperties(local,"",variable,5); draft.Connect(shared,"out",local); draft.Connect(local,"out",end);
        var target = SceneGraphDraft.Create(second.Name, []);
        target.AddVariable("Different local",8);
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
        while(full.Document.Nodes.Length<GraphCompiler.MaxNodes) full.AddNode(GraphNodeTypes.Message,1000,1000);
        if (!full.CaptureNodeClipboard([message,shared]).IsScenePortable()) throw new Exception("Source capacity blocked copy");
        var fullBefore = full.Document;
        try { full.PasteNodeClipboard(full.CaptureNodeClipboard([message,shared]),20,20); throw new Exception("Full target pasted"); }
        catch(InvalidOperationException) {}
        if (!ReferenceEquals(fullBefore,full.Document)) throw new Exception("Capacity rejection edited target");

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
        void KeyPress(GraphEditorWindow w,Key key)
        {
            var scroll=Find<ScrollViewer>(w,"GraphCanvasScroll");
            if(!scroll.Focus()||!scroll.IsFocused)throw new Exception("Missing canvas focus");
            scroll.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent,Key=key,KeyModifiers=KeyModifiers.Control });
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
        }
        finally
        {
            for(int i=0;i<100&&!session.IsCompleted;i++)
            {
                foreach(var window in OwnedWindows.OfType<GraphEditorWindow>().Where(w=>w.IsVisible).ToArray())window.Close(false);
                await Task.Delay(20);
            }
        }
        await session;
    }
}
