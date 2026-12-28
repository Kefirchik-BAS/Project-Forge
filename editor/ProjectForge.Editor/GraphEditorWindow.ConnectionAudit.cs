using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record ConnectionAuditRow(Guid? Node, string Category, string Caption, string Detail)
    {
        public override string ToString() => Caption;
    }

    /// <summary>Review all structural issues and the compiler's first authoritative diagnostic without executing or saving.</summary>
    private async Task ShowConnectionAuditAsync()
    {
        var snapshot = _draft.Document;
        var rows = new List<ConnectionAuditRow>();
        string compiler;
        try
        {
            var compiled = _draft.Compile();
            ProjectAudioAssets.ValidateGraphClips(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_project.ProjectFilePath))!, compiled,
                SceneMaterials.AudioVoices(_scene.Entities, _project.Materials, compiled).Values.Select(v => v.AssetPath));
            compiler = T("GraphValid");
        }
        catch (GraphDiagnosticException error)
        {
            compiler = T("GraphAuditCompilerIssue");
            rows.Add(new(error.NodeId, "compiler", T("GraphAuditCompiler") + " · " + T("GraphDiagnostic_" + error.Code),
                DiagnosticText(error)));
        }
        catch (Exception error)
        {
            compiler = T("GraphAuditCompilerIssue");
            rows.Add(new(null, "compiler", T("GraphAuditCompiler") + " · " + error.Message, error.Message));
        }
        var structural = GraphConnectionAudit.Inspect(_draft);
        foreach (var issue in structural)
        {
            string category = issue.Type.ToString();
            string title = T("GraphAudit_" + category);
            var node = issue.Node is Guid id ? _draft.Find(id) : null;
            string targetLabel = node is null ? T("GraphAuditUnknownNode") :
                NodeLabel(node.NodeTypeId) + " [" + node.Id.ToString("D")[..8] + "]";
            string port = issue.Port is { Length: > 0 } ? " · " + PortLabel(issue.Port) : "";
            string scope = node is not null && _draft.FunctionScope(node.Id) is { } function ? " · " + function.Name : "";
            string detail = title + " · " + targetLabel + port + scope + "\n" +
                (issue.Node?.ToString("D") ?? "—") + (issue.Edge is Guid edge ? "\n" + edge.ToString("D") : "");
            rows.Add(new(issue.Node, category, title + " · " + targetLabel + port + scope, detail));
        }
        var dialog = new Window { Name = "GraphConnectionAuditWindow", Title = T("GraphAuditTitle"),
            Width = 820, Height = 535, MinWidth = 490, MinHeight = 340, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto,Auto") };
        var summary = new TextBlock { Name = "GraphAuditSummary", Text = compiler + "\n" +
            EditorLocalization.Format("GraphAuditCounts", snapshot.Nodes.Length, snapshot.Connections.Length, structural.Length),
            TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,0,0,8) };
        string[] categories = ["all", "compiler", "InvalidLink", "DuplicateOutput", "MissingOutput", "Unreachable"];
        var filter = new ComboBox { Name = "GraphAuditFilter", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = categories.Select(category => T(category switch
            {
                "all" => "GraphAuditAll", "compiler" => "GraphAuditCompiler", _ => "GraphAudit_" + category
            })).ToArray(), SelectedIndex = 0 };
        var list = new ListBox { Name = "GraphAuditFindings", Margin = new Thickness(0,8) };
        var detailText = new TextBlock { Name = "GraphAuditDetail", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4) };
        var go = MakeButton("GraphFindGo", () =>
        {
            if (list.SelectedItem is ConnectionAuditRow { Node: Guid id } && _draft.Find(id) is not null)
                dialog.Close(id);
        });
        go.Name = "GraphAuditGo";
        var actions = new WrapPanel { Children = { go, MakeButton("GraphTraceClose", () => dialog.Close()) } };
        void Sync()
        {
            var selected = list.SelectedItem as ConnectionAuditRow;
            go.IsEnabled = selected?.Node is Guid id && _draft.Find(id) is not null;
            detailText.Text = selected?.Detail ?? T("GraphAuditNoFindings");
        }
        void Filter()
        {
            string category = categories[Math.Max(0, filter.SelectedIndex)];
            var visible = rows.Where(row => category == "all" || row.Category == category).ToArray();
            list.ItemsSource = visible;
            list.SelectedIndex = visible.Length == 0 ? -1 : 0;
            Sync();
        }
        filter.SelectionChanged += (_, _) => Filter();
        list.SelectionChanged += (_, _) => Sync();
        list.DoubleTapped += (_, _) => { if (go.IsEnabled && list.SelectedItem is ConnectionAuditRow { Node: Guid id }) dialog.Close(id); };
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); } };
        Control[] controls = [summary, filter, list, detailText, actions];
        for (int i = 0; i < controls.Length; i++) { Grid.SetRow(controls[i], i); body.Children.Add(controls[i]); }
        dialog.Content = body;
        Filter();
        if (await dialog.ShowDialog<Guid?>(this) is Guid target &&
            ReferenceEquals(snapshot, _draft.Document) && _draft.Find(target) is not null)
        {
            _armed = null;
            FocusNode(target);
        }
    }
}
