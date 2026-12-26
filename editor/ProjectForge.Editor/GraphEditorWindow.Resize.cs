using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Resize an individual card from its edges without changing graph execution data.</summary>
    private void InstallNodeResize(Border card, Canvas content, GraphNode node)
    {
        const double grip = 8;
        var origin = new Point();
        double initialWidth = 0, initialHeight = 0, left = 0, top = 0;
        bool west = false, east = false, north = false, south = false, resizing = false;
        (bool W, bool E, bool N, bool S) Edges(Point p) =>
            (p.X <= grip, p.X >= card.Width - grip, p.Y <= grip, p.Y >= card.Height - grip);
        Cursor? CursorFor((bool W, bool E, bool N, bool S) edge) =>
            (edge.W || edge.E) && (edge.N || edge.S)
                ? new Cursor(edge.W == edge.N ? StandardCursorType.TopLeftCorner : StandardCursorType.TopRightCorner)
                : edge.W || edge.E ? new Cursor(StandardCursorType.SizeWestEast)
                : edge.N || edge.S ? new Cursor(StandardCursorType.SizeNorthSouth) : null;

        card.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (!e.GetCurrentPoint(card).Properties.IsLeftButtonPressed) return;
            var edge = Edges(e.GetPosition(card));
            if (!(edge.W || edge.E || edge.N || edge.S)) return;
            (west, east, north, south) = edge;
            origin = e.GetPosition(_canvas);
            initialWidth = card.Width; initialHeight = card.Height;
            left = Canvas.GetLeft(card); top = Canvas.GetTop(card);
            resizing = true; _selected = node.Id;
            RefreshSelection(); RefreshInspector();
            e.Pointer.Capture(card); e.Handled = true;
        }, RoutingStrategies.Tunnel);
        card.AddHandler(InputElement.PointerMovedEvent, (_, e) =>
        {
            if (!resizing) { card.Cursor = CursorFor(Edges(e.GetPosition(card))); return; }
            var delta = e.GetPosition(_canvas) - origin;
            double width = Math.Clamp(initialWidth + (east ? delta.X : west ? -delta.X : 0), 210, 800);
            double minHeight = NodeHeight(node.NodeTypeId, node.Id);
            // The port layout determines the minimum height even when the current card is larger.
            int rows = Math.Max(_workspace.Layout(node.NodeTypeId).Count(p => p.EndsWith(":left", StringComparison.Ordinal)),
                _workspace.Layout(node.NodeTypeId).Count(p => p.EndsWith(":right", StringComparison.Ordinal)));
            minHeight = Math.Max(142, 100 + 24 * rows);
            double height = Math.Clamp(initialHeight + (south ? delta.Y : north ? -delta.Y : 0), minHeight, 800);
            card.Width = width; card.Height = height;
            Canvas.SetLeft(card, west ? left + initialWidth - width : left);
            Canvas.SetTop(card, north ? top + initialHeight - height : top);
            content.RenderTransformOrigin = new RelativePoint(0, 0, RelativeUnit.Relative);
            content.RenderTransform = new ScaleTransform((width - 4) / (initialWidth - 4), (height - 4) / (initialHeight - 4));
            DrawEdges(); e.Handled = true;
        }, RoutingStrategies.Tunnel);
        card.AddHandler(InputElement.PointerReleasedEvent, (_, e) =>
        {
            if (!resizing) return;
            resizing = false; e.Pointer.Capture(null); card.Cursor = null;
            var style = _workspace.Style(node.NodeTypeId, node.Id) with { Width = card.Width, Height = card.Height };
            var updated = _workspace with { NodeOverrides = new(_workspace.NodeOverrides) { [node.Id] = style } };
            try { updated.Save(); _workspace = updated; }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { _status.Text = ex.Message; }
            // Moving the north or west edge also changes the node's graph position.
            double x = Canvas.GetLeft(card) - _originX, y = Canvas.GetTop(card) - _originY;
            if (x != node.Position.X || y != node.Position.Y) _draft.Move(node.Id, x, y);
            Refresh(); e.Handled = true;
        }, RoutingStrategies.Tunnel);
        card.PointerCaptureLost += (_, _) =>
        {
            if (!resizing) return;
            resizing = false;
            card.Width = initialWidth; card.Height = initialHeight;
            Canvas.SetLeft(card, left); Canvas.SetTop(card, top);
            content.RenderTransform = null; card.Cursor = null; DrawEdges();
        };
        card.PointerExited += (_, _) => { if (!resizing) card.Cursor = null; };
    }
}
