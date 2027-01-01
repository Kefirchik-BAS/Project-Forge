using Avalonia.Controls;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Directed reachability over authored connections only. Never executes logic or expands calls.</summary>
internal sealed record StudioFlowPath(HashSet<Guid> Nodes, HashSet<Guid> Edges)
{
    internal enum Direction { Before, After, Yes, No }

    /// <summary>Restrict only the first output. A cycle returning to the root cannot leak into its other branch.</summary>
    internal static StudioFlowPath Read(GraphDocument document, Guid root, Direction direction)
    {
        var path = new StudioFlowPath([], []);
        var valid = document.Nodes.Select(node => node.Id).ToHashSet();
        if (!valid.Contains(root)) return path;
        bool before = direction == Direction.Before;
        string? branch = direction switch { Direction.Yes => "true", Direction.No => "false", _ => null };
        var links = document.Connections.ToLookup(edge => before ? edge.ToNodeId : edge.FromNodeId);
        var queue = new Queue<Guid>();
        queue.Enqueue(root);
        path.Nodes.Add(root);
        while (queue.TryDequeue(out var current))
        {
            foreach (var edge in links[current])
            {
                if (current == root && branch != null && edge.FromPortId != branch) continue;
                var next = before ? edge.FromNodeId : edge.ToNodeId;
                if (!valid.Contains(next)) continue;
                path.Edges.Add(edge.Id);
                if (path.Nodes.Add(next)) queue.Enqueue(next);
            }
        }
        return path;
    }
}

internal sealed partial class GraphEditorWindow
{
    private readonly Button _flowButton = new() { Name="StudioFlowPathButton" };
    private Guid? _flowRoot;
    private StudioFlowPath.Direction _flowDirection;
    private GraphDocument? _flowSource;
    private StudioFlowPath? _flowPath;

    /// <summary>Keep the current path pinned when inspecting another node.</summary>
    private Button BuildFlowButton()
    {
        _flowButton.Content=T("StudioFlowMenu");
        _flowButton.Click+=(_,_)=>OpenFlowMenu();
        ToolTip.SetTip(_flowButton,T("StudioFlowHelp"));
        return _flowButton;
    }

    /// <summary>Offer only directions supported by the selected node's actual connections.</summary>
    private void OpenFlowMenu()
    {
        var menu = new ContextMenu();
        void Add(string key, Action action)
        {
            var item = new MenuItem { Name=key, Header=T(key) };
            item.Click+=(_,_)=>action();
            menu.Items.Add(item);
        }
        if (_variableFocusId.HasValue)
        {
            if(FocusedVariableCards().Length>0)Add("GraphDataFocusFit",()=>FrameCardSet(FocusedVariableCards()));
            Add("GraphDataFocusClear",ClearVariableFocus);
        }
        if (_flowRoot is Guid pinned && _flowPath is { } path)
        {
            Add("StudioFlowFit",()=>FrameCardSet(path.Nodes));
            Add("StudioFlowRoot",()=>{ if(_draft.Find(pinned)!=null) FocusNode(pinned); });
            Add("StudioFlowClear",()=>SetFlowPath(null,default));
        }
        if (_selected is Guid id)
        {
            var edges=_draft.Document.Connections;
            if(edges.Any(e=>e.ToNodeId==id))
                Add("StudioFlowBefore",()=>SetFlowPath(id,StudioFlowPath.Direction.Before));
            if(edges.Any(e=>e.FromNodeId==id))
                Add("StudioFlowAfter",()=>SetFlowPath(id,StudioFlowPath.Direction.After));
            if(edges.Any(e=>e.FromNodeId==id && e.FromPortId=="true"))
                Add("StudioFlowYes",()=>SetFlowPath(id,StudioFlowPath.Direction.Yes));
            if(edges.Any(e=>e.FromNodeId==id && e.FromPortId=="false"))
                Add("StudioFlowNo",()=>SetFlowPath(id,StudioFlowPath.Direction.No));
        }
        if(menu.Items.Count>0) menu.Open(_flowButton);
    }

    /// <summary>Change presentation only. Camera fitting is a separate explicit command.</summary>
    private void SetFlowPath(Guid? root, StudioFlowPath.Direction direction)
    {
        if(root.HasValue)
        {
            _variableFocusId=null;_variableFocusOwner=null;_variableFocusSource=null;_variableFocusRows.Clear();
        }
        _flowRoot=root;
        _flowDirection=direction;
        _flowSource=null;
        RefreshWireFocus();
    }

    /// <summary>Recompute once per draft revision and release stale paths on deletion or document switches.</summary>
    private void SyncFlowPath()
    {
        if (_flowRoot is Guid root && !ReferenceEquals(_flowSource,_draft.Document))
        {
            _flowSource=_draft.Document;
            _flowPath=StudioFlowPath.Read(_flowSource,root,_flowDirection);
            if(_flowPath.Edges.Count==0) _flowRoot=null;
        }
        if(_flowRoot is null) { _flowPath=null; _flowSource=null; }
        _flowButton.IsEnabled=_flowPath!=null || (_selected is Guid id &&
            _draft.Document.Connections.Any(e=>e.FromNodeId==id||e.ToNodeId==id));
        _flowButton.Content=_flowPath is null ? T("StudioFlowMenu") :
            T("StudioFlowMenu")+" · "+_flowPath.Nodes.Count;
        if(_flowPath is not null && _flowRoot is Guid pinned && _draft.Find(pinned) is { } anchor)
            ToolTip.SetTip(_flowButton,T("StudioFlow"+_flowDirection)+" · "+CardTitle(anchor)+"\n"+T("StudioFlowHelp"));
        else ToolTip.SetTip(_flowButton,T("StudioFlowHelp"));
        foreach(var (node,card) in _cards)
            card.Opacity=_flowPath==null || _flowPath.Nodes.Contains(node) || _selected==node || _groupNodes.Contains(node) ? 1 : .39;
    }
}
