using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _groupDeletePending;

    /// <summary>Keep ordinary delete unchanged, but confirm exact group consequences before a single draft update.</summary>
    private async void DeleteSelectedNodes()
    {
        if (_saving || _groupDeletePending) return;
        if (_groupNodes.Count < 2)
        {
            if (_selected is Guid id) { _draft.Remove(id); _selected = null; _armed = null; Refresh(); }
            return;
        }
        _groupDeletePending = true;
        try
        {
            var ids = _groupNodes.ToHashSet();
            var plan = _draft.PrepareGroupDelete(ids);
            var dialog = new Window
            {
                Name = "GraphGroupDeleteWindow", Title = T("GraphGroupDeleteTitle"),
                Width = 760, Height = 560, MinWidth = 490, MinHeight = 370,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            var body = new Grid { Margin = new Thickness(14), RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), RowSpacing=8 };
            var details = new TextBlock { Text=EditorLocalization.Format("GraphGroupDeleteSummary",
                plan.Nodes.Length, plan.Incident.Length, plan.BoundaryCount, plan.NotesRemoved,
                plan.RegionsChanged, plan.RegionsRemoved), TextWrapping=TextWrapping.Wrap, FontWeight=FontWeight.SemiBold };
            var hint = new TextBlock { Text = T("GraphGroupDeleteHint"), TextWrapping = TextWrapping.Wrap };
            Grid.SetRow(hint,1);
            string Describe(Guid id) => _draft.Find(id) is GraphNode node ? NodeLabel(node.NodeTypeId) + " [" + id.ToString("D") + "]" : id.ToString("D");
            var list = new ListBox { Name="GraphGroupDeleteReview", ItemsSource = plan.Nodes
                .Select(node => T("GraphGroupDeleteNodeRow") + " " + Describe(node.Id))
                .Concat(plan.Incident.Select(edge => T(ids.Contains(edge.FromNodeId) && ids.Contains(edge.ToNodeId)
                    ? "GraphGroupDeleteInternalRow" : "GraphGroupDeleteBoundaryRow") + " " + Describe(edge.FromNodeId) +
                    " · " + edge.FromPortId + " → " + Describe(edge.ToNodeId) + " · " + edge.ToPortId))
                .ToArray() };
            // The horizontal scrollbar makes the complete UUID and both endpoints accessible.
            ScrollViewer.SetHorizontalScrollBarVisibility(list, Avalonia.Controls.Primitives.ScrollBarVisibility.Auto);
            Grid.SetRow(list,2);
            var cancel = new Button { Name="GraphGroupDeleteCancel", Content=T("GraphKeepEditing"), IsDefault=true, IsCancel=true };
            cancel.Click += (_,_) => dialog.Close(false);
            var remove = new Button { Name="GraphGroupDeleteConfirm", Content=T("GraphGroupDeleteTitle") };
            remove.Click += (_,_) => dialog.Close(true);
            var buttons = new WrapPanel { Children = { cancel, remove }, HorizontalAlignment=HorizontalAlignment.Right };
            Grid.SetRow(buttons,3);
            body.Children.Add(details); body.Children.Add(hint); body.Children.Add(list); body.Children.Add(buttons);
            dialog.Content=body; dialog.Opened += (_,_) => cancel.Focus();
            dialog.KeyDown += (_,e) => { if(e.Key==Key.Escape) { e.Handled=true;dialog.Close(false); } };
            if(await dialog.ShowDialog<bool>(this) && IsVisible && !_saving)
            {
                _draft.ApplyGroupDelete(plan,_groupNodes);
                _groupNodes.Clear();_selected=null;_armed=null;Refresh();
                _status.Text=EditorLocalization.Format("GraphGroupDeleteDone",plan.Nodes.Length);
            }
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
        finally{_groupDeletePending=false;}
    }
}
