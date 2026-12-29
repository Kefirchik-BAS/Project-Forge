using Avalonia;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private GraphNodeClipboard? _nodeClipboard;
    private Rect _clipboardBounds;

    /// <summary>Freeze exact selected card values and their current measured bounds without editing the graph.</summary>
    private void CopyCanvasNodes()
    {
        var selected = _groupNodes.Count > 1 ? _groupNodes.ToArray() : _selected is Guid id ? [id] : [];
        try
        {
            var clip = _draft.CaptureNodeClipboard(selected);
            var bounds = clip.Nodes.Select(n =>
            {
                var layout = _nodeLayouts[n.Id];
                return new Rect(n.Position.X, n.Position.Y, layout.Width, layout.Height);
            }).ToArray();
            double minX = bounds.Min(b => b.X), minY = bounds.Min(b => b.Y);
            _clipboardBounds = new Rect(minX, minY, bounds.Max(b => b.Right) - minX, bounds.Max(b => b.Bottom) - minY);
            _nodeClipboard = clip;
            _status.Text = EditorLocalization.Format("GraphClipboardCopied", clip.Nodes.Length);
        }
        catch (InvalidOperationException)
        {
            _nodeClipboard = null;
            _status.Text = T("GraphClipboardUnavailable");
        }
    }

    /// <summary>Place one independent copy near the viewport centre; internal links and notes share a single Undo.</summary>
    private void PasteCanvasNodes()
    {
        if (_nodeClipboard is not { } clip) { _status.Text = T("GraphClipboardEmpty"); return; }
        var x = (_scroll.Offset.X + _scroll.Viewport.Width / 2) / _zoom - _originX - _clipboardBounds.Width / 2;
        var y = (_scroll.Offset.Y + _scroll.Viewport.Height / 2) / _zoom - _originY - _clipboardBounds.Height / 2;
        var target = FindFreePosition(x, y, _clipboardBounds.Width, _clipboardBounds.Height);
        var ids = _draft.PasteNodeClipboard(clip, target.X - _clipboardBounds.X, target.Y - _clipboardBounds.Y);
        _groupNodes.Clear();
        if (ids.Length > 1) _groupNodes.UnionWith(ids);
        _selected = ids[0]; _armed = null; Refresh();
        if (ids.Length > 1) FrameSelectedNodes(); else FocusNode(ids[0]);
        _status.Text = EditorLocalization.Format("GraphGroupCopied", ids.Length);
    }
}
