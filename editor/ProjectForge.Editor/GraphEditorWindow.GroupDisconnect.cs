using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _groupDisconnectPending;

    /// <summary>Review link-only graph restructuring before applying one reversible edit.</summary>
    private async void ReviewGroupDisconnect()
    {
        if (_saving || _groupDisconnectPending) return;
        _groupDisconnectPending = true;
        try
        {
            var plan = _draft.PrepareGroupDisconnect(_groupNodes);
            var modal = new Window
            {
                Name = "GraphGroupDisconnectWindow", Title = T("GraphGroupDisconnectTitle"),
                Width = 760, Height = 470, MinWidth = 490, MinHeight = 350,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var body = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*,Auto"), RowSpacing = 8 };
            var hint = new TextBlock { Text = T("GraphGroupDisconnectHint"), TextWrapping = TextWrapping.Wrap };
            var mode = new ComboBox
            {
                Name = "GraphGroupDisconnectMode",
                ItemsSource = new[] { "Boundary", "Internal", "All" }.Select(m => T("GraphGroupDisconnect" + m)).ToArray(),
                SelectedIndex = plan.Boundary.Length > 0 ? 0 : 1, HorizontalAlignment = HorizontalAlignment.Stretch
            };
            var count = new TextBlock { Name = "GraphGroupDisconnectSummary", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
            var list = new ListBox
            {
                Name = "GraphGroupDisconnectReview",
                ItemTemplate = new FuncDataTemplate<string>((row, _) => new TextBlock
                {
                    Text = row, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(3, 5)
                })
            };
            ScrollViewer.SetHorizontalScrollBarVisibility(list, Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled);
            var cancel = new Button { Name = "GraphGroupDisconnectCancel", Content = T("GraphKeepEditing"), IsDefault = true, IsCancel = true };
            var apply = new Button { Name = "GraphGroupDisconnectConfirm", Content = T("GraphGroupDisconnectApply") };
            cancel.Click += (_, _) => modal.Close(false);
            GraphGroupDisconnectMode shownMode = (GraphGroupDisconnectMode)mode.SelectedIndex;
            GraphGroupDisconnectMode? appliedMode = null;
            string Describe(Guid id) => plan.Source.Nodes.FirstOrDefault(n => n.Id == id) is GraphNode node
                ? NodeLabel(node.NodeTypeId) + " [" + id.ToString("D") + "]" : id.ToString("D");
            void RefreshReview()
            {
                shownMode = (GraphGroupDisconnectMode)mode.SelectedIndex;
                var links = plan.Links(shownMode);
                count.Text = EditorLocalization.Format("GraphGroupDisconnectSummary", plan.Selected.Length, links.Length,
                    plan.Boundary.Length, plan.Internal.Length);
                list.ItemsSource = links.Select(edge => Describe(edge.FromNodeId) + " · " + edge.FromPortId +
                    " → " + Describe(edge.ToNodeId) + " · " + edge.ToPortId).ToArray();
                apply.IsEnabled = links.Length != 0;
            }
            mode.SelectionChanged += (_, _) => { if (mode.SelectedIndex >= 0) RefreshReview(); else apply.IsEnabled = false; };
            apply.Click += (_, _) =>
            {
                if (mode.SelectedIndex == (int)shownMode && plan.Links(shownMode).Length != 0)
                {
                    appliedMode = shownMode;
                    modal.Close(true);
                }
            };
            var buttons = new WrapPanel { Children = { cancel, apply }, HorizontalAlignment = HorizontalAlignment.Right };
            Grid.SetRow(mode, 1); Grid.SetRow(count, 2); Grid.SetRow(list, 3); Grid.SetRow(buttons, 4);
            body.Children.Add(hint); body.Children.Add(mode); body.Children.Add(count); body.Children.Add(list); body.Children.Add(buttons);
            modal.Content = body; RefreshReview();
            modal.Opened += (_, _) => cancel.Focus();
            modal.KeyDown += (_, e) => { if (e.Key == Key.Escape) { e.Handled = true; modal.Close(false); } };
            if (await modal.ShowDialog<bool>(this) && IsVisible && !_saving && appliedMode is { } reviewedMode)
            {
                var removed = _draft.ApplyGroupDisconnect(plan, _groupNodes, reviewedMode);
                _armed = null; Refresh();
                _status.Text = EditorLocalization.Format("GraphGroupDisconnectDone", removed);
            }
        }
        catch (InvalidOperationException error) { _status.Text = error.Message; }
        finally { _groupDisconnectPending = false; }
    }
}
