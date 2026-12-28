using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private GraphMiniMap? _miniMap;

    /// <summary>A small read-only map of the graph canvas and its current viewport.</summary>
    private Control CreateMiniMap()
    {
        _miniMap = new GraphMiniMap(this) { Name = "GraphMiniMap", Height = 126, ClipToBounds = true };
        ToolTip.SetTip(_miniMap, T("GraphMiniMapHelp"));
        _scroll.ScrollChanged += (_, _) => _miniMap.InvalidateVisual();
        return new Expander { Name = "GraphMiniMapSection", Header = T("GraphMiniMap"), Content = _miniMap,
            IsExpanded = false, HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Stretch };
    }

    /// <summary>Project the actual canvas geometry without modifying selection, nodes, zoom or history.</summary>
    private sealed class GraphMiniMap(GraphEditorWindow owner) : Control
    {
        private static readonly IBrush Background = new SolidColorBrush(Color.Parse("#1C212B"));
        private static readonly IBrush NodeFill = new SolidColorBrush(Color.Parse("#6B7F9D"));
        private static readonly IBrush ViewFill = new SolidColorBrush(Color.Parse("#225DCBFF"));
        private static readonly Pen ViewPen = new(Brushes.DeepSkyBlue, 1.5);
        private const double Padding = 5;
        private bool _dragging;

        private (double Scale, Point Origin) Projection()
        {
            double w = owner._canvas.Width, h = owner._canvas.Height;
            if (!(w > 0 && h > 0 && Bounds.Width > 2 * Padding && Bounds.Height > 2 * Padding))
                return (0, default);
            double scale = Math.Min((Bounds.Width - 2 * Padding) / w, (Bounds.Height - 2 * Padding) / h);
            return (scale, new Point((Bounds.Width - w * scale) / 2, (Bounds.Height - h * scale) / 2));
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            context.DrawRectangle(Background, null, new Rect(Bounds.Size));
            var (scale, origin) = Projection();
            if (!(scale > 0)) return;
            Rect Project(double x, double y, double w, double h, double minimum) =>
                new(origin.X + x * scale, origin.Y + y * scale,
                    Math.Max(minimum, w * scale), Math.Max(minimum, h * scale));
            foreach (var (id, card) in owner._cards)
                context.DrawRectangle(owner._selected == id || owner._groupNodes.Contains(id) ? Brushes.Gold : NodeFill,
                    null, Project(Canvas.GetLeft(card), Canvas.GetTop(card), card.Width, card.Height, 2));
            var viewport = owner._scroll.Viewport;
            var offset = owner._scroll.Offset;
            var area = Project(offset.X / owner._zoom, offset.Y / owner._zoom,
                Math.Min(owner._canvas.Width, viewport.Width / owner._zoom),
                Math.Min(owner._canvas.Height, viewport.Height / owner._zoom), 1);
            context.DrawRectangle(ViewFill, ViewPen, area);
        }

        /// <summary>Center the actual scroll viewport at a click or drag on the map, clamped to its extent.</summary>
        private void Navigate(Point point)
        {
            var (scale, origin) = Projection();
            if (!(scale > 0)) return;
            var view = owner._scroll.Viewport;
            var extent = owner._scroll.Extent;
            owner._scroll.Offset = new Vector(
                Math.Clamp((point.X - origin.X) * owner._zoom / scale - view.Width / 2, 0, Math.Max(0, extent.Width - view.Width)),
                Math.Clamp((point.Y - origin.Y) * owner._zoom / scale - view.Height / 2, 0, Math.Max(0, extent.Height - view.Height)));
            InvalidateVisual();
        }

        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            _dragging = true; e.Pointer.Capture(this); Navigate(e.GetPosition(this)); e.Handled = true;
        }

        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            if (!_dragging) return;
            Navigate(e.GetPosition(this)); e.Handled = true;
        }

        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if (!_dragging) return;
            _dragging = false; e.Pointer.Capture(null); e.Handled = true;
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            _dragging = false;
        }
    }
}
