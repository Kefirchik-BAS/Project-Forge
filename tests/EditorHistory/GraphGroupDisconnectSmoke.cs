using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Review exact link subsets in real inspector; keep cards, authored metadata, selection and undo.</summary>
    private async Task VerifyGraphGroupDisconnectAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Disconnect group");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var draft = SceneGraphDraft.Create("Disconnect links", []);
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var last = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var a = draft.AddNode(GraphNodeTypes.Message, 260, 350);
        var b = draft.AddNode(GraphNodeTypes.Message, 570, 350);
        draft.Connect(start, "out", a); draft.Connect(a, "out", b); draft.Connect(b, "out", last);
        draft.SetNodeNote(a, "Keep note");
        draft.SetCommentRegion(null, "Keep region", "blue", [a,b]);
        draft.AddVariable("Keep value", 4);
        var asset = await ProjectService.SaveSceneGraphAsync(project, scene, draft.Document, null);
        var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene) ?? throw new Exception("Missing fixture");
        Guid[] selected = [a,b];
        var direct = new SceneGraphDraft(source.Document, []);
        var plan = direct.PrepareGroupDisconnect(selected);
        if (plan.Boundary.Length != 2 || plan.Internal.Length != 1 || plan.Links(GraphGroupDisconnectMode.All).Length != 3 ||
            direct.CanUndo || !ReferenceEquals(direct.Document, source.Document) || direct.CanDisconnectGroup([a,start]))
            throw new Exception("Wrong preview or protected selection accepted");
        void CheckRetained(GraphDocument result, GraphGroupDisconnectMode mode)
        {
            var removed = plan.Links(mode);
            if (!ReferenceEquals(result.Nodes, source.Document.Nodes) ||
                !ReferenceEquals(result.Events, source.Document.Events) ||
                !ReferenceEquals(result.Variables, source.Document.Variables) ||
                !ReferenceEquals(result.Functions, source.Document.Functions) ||
                !result.Connections.SequenceEqual(source.Document.Connections.Where(edge => !removed.Contains(edge))) ||
                GraphNodeNotes.Read(result)?.GetValueOrDefault(a) != "Keep note" ||
                result.Metadata?.GetRawText() != source.Document.Metadata?.GetRawText() ||
                GraphCommentRegions.Read(result) is not [var region] || !region.Nodes.SequenceEqual(selected.Order()))
                throw new Exception("Link edit changed unrelated authored values");
        }
        foreach (var mode in Enum.GetValues<GraphGroupDisconnectMode>())
        {
            try { direct.ApplyGroupDisconnect(plan, [a,last], mode); throw new Exception("Stale group accepted"); }
            catch (InvalidOperationException) {}
            if (direct.ApplyGroupDisconnect(plan, selected, mode) != plan.Links(mode).Length) throw new Exception("Wrong number of links");
            var changed = direct.Document;
            CheckRetained(changed, mode);
            try { direct.ApplyGroupDisconnect(plan, selected, mode); throw new Exception("Stale source accepted"); }
            catch (InvalidOperationException) {}
            direct.Undo(false);
            if (!ReferenceEquals(direct.Document, source.Document) || direct.CanUndo) throw new Exception("Undo not exact");
            direct.Undo(true);
            if (!ReferenceEquals(direct.Document, changed)) throw new Exception("Redo not exact");
            direct.Undo(false);
        }
        var editor = new GraphEditorWindow(project, scene, source, initialNode:a);
        var shown = editor.ShowDialog<bool>(this);
        T Find<T>(Window window, string name) where T:Control => window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task<Window> Open()
        {
            var button = Find<Button>(editor, "GraphGroupDisconnectInspectorButton");
            if (!button.IsEnabled || !button.IsEffectivelyVisible) throw new Exception("Missing group link action");
            Click(button);
            for (int i=0;i<100;i++)
            {
                if (editor.OwnedWindows.FirstOrDefault(w=>w.IsVisible && w.Name=="GraphGroupDisconnectWindow") is {} win) return win;
                await Task.Delay(20);
            }
            throw new Exception("Link review missing");
        }
        try
        {
            await Task.Delay(150);
            var card = editor.GetVisualDescendants().OfType<Border>().Single(x=>x.Tag is Guid tag && tag==b);
            var header = (Border)((Canvas)card.Child!).Children[0];
            var point = header.TranslatePoint(new Point(5,5),editor) ?? throw new Exception("Missing card header");
            header.RaiseEvent(new PointerPressedEventArgs(header,new Pointer(75,PointerType.Mouse,true),editor,point,1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.Control,1));
            var modal = await Open();
            if (Find<ListBox>(modal,"GraphGroupDisconnectReview").ItemCount!=2) throw new Exception("Boundary default wrong");
            var modePicker = Find<ComboBox>(modal,"GraphGroupDisconnectMode");
            modePicker.SelectedIndex = 1;
            if (Find<ListBox>(modal,"GraphGroupDisconnectReview").ItemCount!=1) throw new Exception("Internal preview wrong");
            modePicker.SelectedIndex = 2;
            if (Find<ListBox>(modal,"GraphGroupDisconnectReview").ItemCount!=3) throw new Exception("All preview wrong");
            await Task.Delay(150); // The real list materializes its new rows during layout.
            var review = Find<ListBox>(modal,"GraphGroupDisconnectReview");
            var visible = review.GetVisualDescendants().OfType<TextBlock>().Where(text=>text.IsEffectivelyVisible && text.Bounds.Height>0).ToArray();
            if (!visible.Any(text=>text.Text?.Contains(a.ToString("D"))==true && text.Text.Contains(b.ToString("D"))))
                throw new Exception("Exact reviewed link is not visible on screen");
            CaptureTestWindow(modal,"graph-group-disconnect-review");
            Click(Find<Button>(modal,"GraphGroupDisconnectCancel")); await Task.Delay(100);
            if (!ReferenceEquals(editor.GraphCloseStateForSmoke().Document,editor.GraphCloseStateForSmoke().Baseline))
                throw new Exception("Cancel changed draft");
            modal = await Open();
            Click(Find<Button>(modal,"GraphGroupDisconnectConfirm")); await Task.Delay(100);
            var authored = editor.GraphCloseStateForSmoke();
            CheckRetained(authored.Document,GraphGroupDisconnectMode.Boundary);
            if (!authored.Draft.CanUndo || !Find<Button>(editor,"GraphGroupDisconnectInspectorButton").IsEnabled)
                throw new Exception("Group selection lost or edit absent");
            Button Action(string key)=>editor.GetVisualDescendants().OfType<Button>().Single(x=>x.Content?.ToString()==EditorLocalization.Get(key));
            Click(Action("GraphUndo"));
            if (!ReferenceEquals(editor.GraphCloseStateForSmoke().Document,authored.Baseline) || authored.Draft.CanUndo)
                throw new Exception("UI Undo was not atomic");
            Click(Action("GraphRedo"));
            if (!ReferenceEquals(editor.GraphCloseStateForSmoke().Document,authored.Document)) throw new Exception("UI Redo failed");
            // Undo/Redo uses the pre-existing single-card selection semantics. Re-select the group.
            editor.FocusGraphNodeForSmoke(a);
            card = editor.GetVisualDescendants().OfType<Border>().Single(x=>x.Tag is Guid tag && tag==b);
            header = (Border)((Canvas)card.Child!).Children[0];
            point = header.TranslatePoint(new Point(5,5),editor) ?? throw new Exception("Missing restored card header");
            header.RaiseEvent(new PointerPressedEventArgs(header,new Pointer(76,PointerType.Mouse,true),editor,point,1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.Control,1));
            // Only inner edge remains. The modal defaults to Inner; selecting empty Boundary disables Apply.
            modal = await Open();
            if (Find<ComboBox>(modal,"GraphGroupDisconnectMode").SelectedIndex!=1) throw new Exception("Empty boundary default");
            Find<ComboBox>(modal,"GraphGroupDisconnectMode").SelectedIndex=0;
            if (Find<Button>(modal,"GraphGroupDisconnectConfirm").IsEnabled) throw new Exception("Empty mode enabled");
            Click(Find<Button>(modal,"GraphGroupDisconnectCancel")); await Task.Delay(100);
            var untouched = await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if (untouched is null || !untouched.Bytes.SequenceEqual(asset.Bytes)) throw new Exception("Link review wrote a file");
            Click(Action("GraphUndo"));
            if (!ReferenceEquals(editor.GraphCloseStateForSmoke().Document,authored.Baseline)) throw new Exception("Final restore failed");
        }
        finally
        {
            foreach(var child in editor.OwnedWindows.ToArray()) child.Close();
            if(editor.IsVisible)editor.Close(false);
        }
        await shown;
    }
}
