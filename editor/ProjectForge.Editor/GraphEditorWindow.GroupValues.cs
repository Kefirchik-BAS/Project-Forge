using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record GroupValueDisplay(Guid Node, string Caption, string Detail)
    {
        public override string ToString() => Caption;
    }

    /// <summary>Show a reviewed batch-edit action alongside group movement and duplication.</summary>
    private void BuildGroupValueTools()
    {
        if (_draft.GroupValueTargets(_groupNodes).Length == 0)
        {
            _inspector.Children.Add(Label(T("GraphGroupValueUnavailable")));
            return;
        }
        var open = MakeButton("GraphGroupValueTitle", async () => await ShowGroupValueEditAsync());
        open.Name = "GraphGroupValueButton";
        _inspector.Children.Add(open);
    }

    /// <summary>Preview exact old/new constants for the explicit group before making one undoable edit.</summary>
    private async Task ShowGroupValueEditAsync()
    {
        var ids = _groupNodes.ToHashSet();
        var nodes = _draft.GroupValueTargets(ids);
        if (nodes.Length == 0) return;
        var original = _draft.Document;
        bool message = nodes[0].NodeTypeId is GraphNodeTypes.Message or GraphNodeTypes.MessageInt;
        string Read(GraphNode node) => message ? SceneGraphDraft.ReadValue(node, "text") :
            SceneGraphDraft.TryReadInlineLiteral(node, out int value) ? value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
        var literals = nodes.Select(Read).Distinct().ToArray();
        var dialog = new Window { Name = "GraphGroupValueWindow", Title = T("GraphGroupValueTitle"),
            Width = 790, Height = 555, MinWidth = 500, MinHeight = 375, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto,Auto") };
        var hint = new TextBlock { Text = NodeLabel(nodes[0].NodeTypeId) + " · " +
            EditorLocalization.Format("GraphGroupSelected", nodes.Length) + "\n" + T("GraphGroupValueHint"), TextWrapping = TextWrapping.Wrap };
        var modes = new ComboBox { Name = "GraphGroupValueMode", ItemsSource = new[] { T("GraphGroupValueSet"), T("GraphGroupValueAdd") },
            SelectedIndex = 0, IsVisible = !message, HorizontalAlignment = HorizontalAlignment.Stretch, Margin = new Thickness(0,7) };
        var input = new TextBox { Name = "GraphGroupValueInput", MaxLength = message ? 300 : 11,
            Text = literals.Length == 1 ? literals[0] : "", PlaceholderText = literals.Length > 1 ? T("GraphGroupValueMixed") : T("GraphGroupValueSet"),
            AcceptsReturn = message, TextWrapping = message ? TextWrapping.Wrap : TextWrapping.NoWrap,
            MinHeight = message ? 65 : 32 };
        var list = new ListBox { Name = "GraphGroupValuePreviewList", Margin = new Thickness(0,8) };
        var detail = new TextBlock { Name = "GraphGroupValueDetail", TextWrapping = TextWrapping.Wrap };
        GraphGroupValueEdit? review = null;
        string? reviewedInput = null; int reviewedMode = -1;
        bool MatchesReview() => review is not null && reviewedInput == (input.Text ?? "") && reviewedMode == modes.SelectedIndex;
        var apply = MakeButton("GraphApply", () =>
        {
            if (MatchesReview() && review!.Changed > 0) dialog.Close(review);
        });
        apply.Name = "GraphGroupValueApply"; apply.IsEnabled = false;
        string Short(string value) => value.Length > 72 ? value[..72].Replace('\r',' ').Replace('\n',' ') + "…" : value.Replace('\r',' ').Replace('\n',' ');
        void Preview()
        {
            review = null;
            apply.IsEnabled = false;
            list.ItemsSource = Array.Empty<GroupValueDisplay>();
            try
            {
                if (!ReferenceEquals(original, _draft.Document) || !ids.SetEquals(_groupNodes))
                    throw new InvalidOperationException(T("GraphInlineLiteralStale"));
                string raw = input.Text ?? ""; int mode = modes.SelectedIndex;
                var prepared = _draft.PrepareGroupValueEdit(ids, raw, !message && mode == 1);
                var rows = prepared.Rows.Select(row =>
                {
                    var node = _draft.Find(row.Node)!;
                    string target = Summary(node);
                    return new GroupValueDisplay(row.Node, "[" + row.Node.ToString("D")[..8] + "] " + Short(row.Before) + " → " + Short(row.After),
                        row.Node.ToString("D") + "\n" + target + "\n" + row.Before + " → " + row.After);
                }).ToArray();
                review = prepared; reviewedInput = raw; reviewedMode = mode;
                list.ItemsSource = rows;
                list.SelectedIndex = rows.Length == 0 ? -1 : 0;
                detail.Text = EditorLocalization.Format("GraphGroupValueCount", prepared.Changed, rows.Length) + "\n" + (rows.FirstOrDefault()?.Detail ?? "");
                apply.IsEnabled = prepared.Changed > 0;
            }
            catch (OverflowException) { detail.Text = T("GraphIntInvalid"); }
            catch (Exception error) { detail.Text = error.Message; }
        }
        void Invalidate()
        {
            if (MatchesReview()) return; // A delayed same-value UI event must not discard the displayed review.
            review = null; apply.IsEnabled = false;
            list.ItemsSource = Array.Empty<GroupValueDisplay>();
            detail.Text = T("GraphGroupValueReview");
        }
        input.TextChanged += (_, _) => Invalidate();
        modes.SelectionChanged += (_, _) => Invalidate();
        list.SelectionChanged += (_, _) =>
        {
            if (review is not null && list.SelectedItem is GroupValueDisplay selected)
                detail.Text = EditorLocalization.Format("GraphGroupValueCount", review.Changed, review.Rows.Length) + "\n" + selected.Detail;
        };
        var preview = MakeButton("GraphGroupValueReview", Preview); preview.Name = "GraphGroupValuePreview";
        var actions = new WrapPanel { Children = { preview, apply, MakeButton("GraphTraceClose", () => dialog.Close()) } };
        dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(); } };
        Control[] controls = [hint, modes, input, list, detail, actions];
        for (int i = 0; i < controls.Length; i++) { Grid.SetRow(controls[i], i); body.Children.Add(controls[i]); }
        dialog.Content = body;
        Invalidate();
        if (await dialog.ShowDialog<GraphGroupValueEdit?>(this) is { } accepted && ids.SetEquals(_groupNodes))
            TryEdit(() =>
            {
                if (_draft.ApplyGroupValueEdit(accepted, ids))
                {
                    Refresh();
                    _status.Text = EditorLocalization.Format("GraphGroupValueCount", accepted.Changed, accepted.Rows.Length);
                }
            });
    }
}
