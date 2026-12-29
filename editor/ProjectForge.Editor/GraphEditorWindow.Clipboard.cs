using Avalonia;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    internal sealed record GraphClipboardState(Guid ProjectId, Guid SceneId, GraphNodeClipboard Clip, Rect Bounds);
    private readonly GraphSession? _clipboardSession;
    private GraphClipboardState? _localClipboard;

    /// <summary>Keep the last explicit copy only for this project's current graph-tab session.</summary>
    private GraphClipboardState? CurrentClipboard => _clipboardSession is null ? _localClipboard : _clipboardSession.Clipboard;

    /// <summary>Never retain clipboard data beyond the current graph editor session.</summary>
    private void SetClipboard(GraphClipboardState? value)
    {
        if (_clipboardSession is null) _localClipboard = value;
        else _clipboardSession.Clipboard = value;
    }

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
            var clipBounds = new Rect(minX, minY, bounds.Max(b => b.Right) - minX, bounds.Max(b => b.Bottom) - minY);
            SetClipboard(new(_project.ProjectId, _scene.SceneId, clip, clipBounds));
            _status.Text = EditorLocalization.Format(_clipboardSession is not null && clip.IsScenePortable()
                ? "GraphClipboardPortableCopied" : "GraphClipboardCopied", clip.Nodes.Length);
        }
        catch (InvalidOperationException)
        {
            SetClipboard(null);
            _status.Text = T("GraphClipboardUnavailable");
        }
    }

    /// <summary>Place one independent copy near the viewport centre; internal links and notes share a single Undo.</summary>
    private void PasteCanvasNodes()
    {
        if (CurrentClipboard is not { } captured || captured.ProjectId != _project.ProjectId)
        { _status.Text = T("GraphClipboardEmpty"); return; }
        bool acrossScene = captured.SceneId != _scene.SceneId;
        if (acrossScene && !captured.Clip.IsScenePortable())
        { _status.Text = T("GraphClipboardCrossDenied"); return; }
        var bounds = captured.Bounds;
        var x = (_scroll.Offset.X + _scroll.Viewport.Width / 2) / _zoom - _originX - bounds.Width / 2;
        var y = (_scroll.Offset.Y + _scroll.Viewport.Height / 2) / _zoom - _originY - bounds.Height / 2;
        var target = FindFreePosition(x, y, bounds.Width, bounds.Height);
        var ids = _draft.PasteNodeClipboard(captured.Clip, target.X - bounds.X, target.Y - bounds.Y, acrossScene);
        _groupNodes.Clear();
        if (ids.Length > 1) _groupNodes.UnionWith(ids);
        _selected = ids[0]; _armed = null; Refresh();
        if (ids.Length > 1) FrameSelectedNodes(); else FocusNode(ids[0]);
        _status.Text = EditorLocalization.Format("GraphGroupCopied", ids.Length);
    }
}
