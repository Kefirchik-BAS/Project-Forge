using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the combined graph/rule view on actual branch connections, shared nodes and a disconnected node.</summary>
    private async Task VerifyStudioGraphRuleStripAsync(DirectoryInfo root)
    {
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        var project = await _projectService.CreateAsync(root.FullName, "Studio graph rule");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var draft = new SceneGraphDraft(MessageGraph("Открыть дверь"), []);
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var yes = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var counter = draft.AddVariable("Ключи", 1);
        var branch = draft.AddNode(GraphNodeTypes.BranchIntGe, 300, 30);
        draft.SetProperties(branch, "", counter, 1);
        draft.Connect(start, "out", branch);
        draft.Connect(branch, "true", yes);
        draft.Connect(branch, "false", end);
        var timer = draft.AddNode(GraphNodeTypes.Timer, 30, 230);
        draft.SetProperties(timer, "", null, 2, repeat: true);
        draft.Connect(timer, "out", branch);
        var loose = draft.AddNode(GraphNodeTypes.Message, 3100, 2500);
        draft.SetProperties(loose, "Несвязанный узел", null, 0);
        draft.Move(start, 30, 30);
        draft.Move(yes, 570, 30);
        draft.Move(end, 860, 180);
        var original = GraphJson.Serialize(draft.Document);
        var graph = new SceneGraphSource(draft.Document, original);
        var window = new GraphEditorWindow(project, scene, graph, initialNode: start);
        var opened = window.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(100);
            var rootPicker = Find<ComboBox>(window, "StudioGraphRuleRoot");
            var phrase = Find<WrapPanel>(window, "StudioGraphRulePhrase");
            var edit = Find<Button>(window, "StudioGraphRuleEdit");
            var fit = Find<Button>(window, "StudioGraphRuleFit");
            var canvas = Find<ScrollViewer>(window, "GraphCanvasScroll");
            Button[] Steps() => phrase.Children.OfType<Button>().ToArray();
            string Short(Guid id) => id.ToString("N")[..8];
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Border Card(Guid id) => canvas.GetVisualDescendants().OfType<Border>().Single(c => Equals(c.Tag, id));
            bool InView(Guid id)
            {
                var card = Card(id);
                return card.TranslatePoint(new Point(0,0), canvas) is Point top &&
                    card.TranslatePoint(new Point(card.Bounds.Width,card.Bounds.Height), canvas) is Point bottom &&
                    top.X >= -2 && top.Y >= -2 && bottom.X <= canvas.Viewport.Width + 2 && bottom.Y <= canvas.Viewport.Height + 2;
            }
            async Task FitChecked(params Guid[] ids)
            {
                for(int i=0;i<100;i++)
                {
                    if(ids.All(InView)&&!InView(loose))return;
                    await Task.Delay(20);
                }
                throw new Exception("Fit rule did not show all actual linked cards while excluding the distant disconnected card.");
            }
            if (!canvas.IsEffectivelyVisible || !phrase.IsEffectivelyVisible || !edit.IsEnabled || !fit.IsEnabled ||
                rootPicker.Items.Count != 2 || !rootPicker.SelectedItem!.ToString()!.Contains(Short(start)) ||
                !Steps().Select(button => button.Tag).SequenceEqual(new object[] { start, branch, yes, end, end }) ||
                !Steps().Any(button => button.Content is TextBlock text && text.Text!.StartsWith(EditorLocalization.Get("RuleElse"))))
                throw new Exception("Combined rule phrase lost the authored event or branches.");
            rootPicker.SelectedItem = rootPicker.Items.Cast<object>().Single(item => item.ToString()!.Contains(Short(timer)));
            await Task.Delay(50);
            if (!Equals(Steps()[0].Tag, timer))
                throw new Exception("Changing the rule did not navigate to the exact event.");
            await FitChecked(timer, branch, yes, end);
            Click(Steps().Single(button => Equals(button.Tag, yes)));
            await Task.Delay(50);
            if (!rootPicker.SelectedItem!.ToString()!.Contains(Short(timer)) || !Equals(Steps()[0].Tag, timer))
                throw new Exception("Shared downstream node switched away from the explicitly chosen event.");
            Click(edit);
            await Task.Delay(50);
            if (canvas.IsEffectivelyVisible || phrase.IsEffectivelyVisible ||
                !Find<ComboBox>(window, "GraphRuleRoot").SelectedItem!.ToString()!.Contains(Short(timer)))
                throw new Exception("Rule edit did not open the same authored event.");
            Find<ToggleButton>(window, "GraphStudioGraphToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            if (!canvas.IsEffectivelyVisible || !phrase.IsEffectivelyVisible || !Equals(Steps()[0].Tag, timer))
                throw new Exception("Returning to graph lost the combined rule.");
            Click(fit);
            await FitChecked(timer, branch, yes, end);
            CaptureTestWindow(window, "studio-graph-rule");
            Find<ToggleButton>(window, "GraphSidebarNavigationTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            Find<TextBox>(window, "FindGraphNodeText").Text = loose.ToString("D");
            await Task.Delay(80);
            window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, EditorLocalization.Get("GraphFindGo")))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            if (edit.IsEnabled || fit.IsEnabled || rootPicker.SelectedItem is not null || Steps().Length != 0 ||
                !original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Disconnected graph node was assigned a false rule or navigation changed authored logic.");
        }
        finally { window.Close(false); await opened; }
    }
}
