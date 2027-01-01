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
            Width = 970, Height = 550, MinWidth = 640, MinHeight = 390, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("*,6,*"),RowSpacing=8,ColumnSpacing=5};
        var summary = new TextBlock { Name = "GraphAuditSummary", Text = compiler + "\n" +
            EditorLocalization.Format("GraphAuditCounts", snapshot.Nodes.Length, snapshot.Connections.Length, structural.Length),
            TextWrapping = TextWrapping.Wrap };
        string[] categories = ["all", "compiler", "InvalidLink", "DuplicateOutput", "MissingOutput", "Unreachable"];
        var filter = new ComboBox { Name = "GraphAuditFilter", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = categories.Select(category => T(category switch
            {
                "all" => "GraphAuditAll", "compiler" => "GraphAuditCompiler", _ => "GraphAudit_" + category
            })).ToArray(), SelectedIndex = 0 };
        var search=new TextBox{Name="GraphAuditSearch",PlaceholderText=T("GraphAuditSearchHint"),MaxLength=220};
        var count=new TextBlock{Name="GraphAuditCount",FontSize=11};
        var list = new ListBox { Name = "GraphAuditFindings",
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<ConnectionAuditRow>((row,_)=>row is null?null:
                new StackPanel{Spacing=3,Children={
                    new TextBlock{Text=row.Caption,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                    new TextBlock{Text=row.Node?.ToString("D")??"",FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap}
                }}) };
        var detailText = new TextBlock { Name = "GraphAuditDetail", TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0,4) };
        var go = MakeButton("GraphFindGo", () =>
        {
            if (list.SelectedItem is ConnectionAuditRow { Node: Guid id } && _draft.Find(id) is not null)
                dialog.Close(id);
        });
        go.Name = "GraphAuditGo";
        var actions = new WrapPanel { HorizontalAlignment=HorizontalAlignment.Right,Children = { go, MakeButton("GraphTraceClose", () => dialog.Close()) } };
        void Sync()
        {
            var selected = list.SelectedItem as ConnectionAuditRow;
            go.IsEnabled = selected?.Node is Guid id && _draft.Find(id) is not null;
            detailText.Text = selected?.Detail ?? T(list.Items.Count==0?"GraphAuditNoFindings":"GraphAuditSelectFinding");
        }
        void Filter()
        {
            string category = categories[Math.Max(0, filter.SelectedIndex)];
            var previous=list.SelectedItem as ConnectionAuditRow;
            string[] words=(search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            var visible = rows.Where(row => (category == "all" || row.Category == category)&&
                words.All(word=>(row.Caption+" "+row.Detail+" "+row.Category+" "+row.Node?.ToString("D")).Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
            list.ItemsSource = visible;
            list.SelectedItem = visible.Length == 1 ? visible[0] : visible.FirstOrDefault(row => ReferenceEquals(row, previous));
            count.Text=EditorLocalization.Format("PrefabReviewShown",visible.Length,rows.Count);
            Sync();
        }
        filter.SelectionChanged += (_, _) => Filter();
        search.TextChanged+=(_,_)=>Filter();
        list.SelectionChanged += (_, _) => Sync();
        list.DoubleTapped += (_, _) => { if (go.IsEnabled && list.SelectedItem is ConnectionAuditRow { Node: Guid id }) dialog.Close(id); };
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); } };
        var headline=StudioAssetCatalog.Surface(summary);Grid.SetColumnSpan(headline,3);body.Children.Add(headline);
        var board=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5,Children={search}};
        Grid.SetRow(filter,1);board.Children.Add(filter);Grid.SetRow(list,2);board.Children.Add(list);Grid.SetRow(count,3);board.Children.Add(count);
        var panel=StudioDialog.Section(T("GraphAuditFindingsHeading"),board);Grid.SetRow(panel,1);body.Children.Add(panel);
        StudioDialog.Divider(body,1,1,"GraphAuditDivider");
        var review=StudioDialog.Section(T("GraphAuditDetailHeading"),new ScrollViewer{Content=detailText});
        Grid.SetRow(review,1);Grid.SetColumn(review,2);body.Children.Add(review);
        Grid.SetRow(actions,2);Grid.SetColumnSpan(actions,3);body.Children.Add(actions);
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
