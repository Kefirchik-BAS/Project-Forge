using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private readonly HashSet<Guid> _groupNodes = new();
    private bool _canvasPointerBusy;

    /// <summary>Use viewport coordinates for panning and document coordinates for picking.</summary>
    private void InstallGraphGestures()
    {
        Point anchor = default;
        Vector offset = default;
        bool pan = false;
        Border? box = null;
        Guid[] prior = [];
        void Finish()
        {
            if (box is not null) _canvas.Children.Remove(box);
            box = null;
            pan = false;
            _canvasPointerBusy = false;
        }
        _scroll.AddHandler(InputElement.PointerWheelChangedEvent, (_, e) =>
        {
            if (_graphPortDrag is not null) { e.Handled = true; return; }
            if (e.Delta.Y == 0 || pan || box is not null || ! _canvas.IsPointerOver) return;
            var point = e.GetPosition(_scroll);
            var cursor = new Vector(point.X, point.Y);
            var world = (_scroll.Offset + cursor) / _zoom;
            SetGraphZoom(_zoom * Math.Pow(1.15, e.Delta.Y));
            _scroll.Offset = world * _zoom - cursor;
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        _scroll.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (_canvasPointerBusy || pan || box is not null) return;
            if (TryStartGraphPortDrag(e)) { e.Handled = true; return; }
            var buttons = e.GetCurrentPoint(_scroll).Properties;
            if (buttons.IsRightButtonPressed && (e.Source == _canvas || e.Source == _canvasLayout))
            {
                var point = e.GetPosition(_canvas);
                _scroll.Focus();
                e.Handled = true;
                // Only an exposed wire can be picked; cards keep their ordinary input and overlapping routes are not guessed.
                GraphConnection? wire = null;
                if (e.KeyModifiers == KeyModifiers.None)
                {
                    foreach (var line in _lines)
                    {
                        if (line.Tag is not GraphConnection edge || !line.HitRoute(point, 6 / _zoom)) continue;
                        if (wire is not null) { _status.Text = T("GraphWirePickAmbiguous"); return; }
                        wire = edge;
                    }
                }
                _ = ShowQuickAddAsync(point.X - _originX, point.Y - _originY, wireEdge: wire);
                return;
            }
            if (buttons.IsMiddleButtonPressed)
            {
                pan = true;
                offset = _scroll.Offset;
                anchor = e.GetPosition(_scroll);
            }
            else if (buttons.IsLeftButtonPressed && (e.Source == _canvas || e.Source == _canvasLayout))
            {
                _scroll.Focus();
                anchor = e.GetPosition(_canvas);
                prior = e.KeyModifiers.HasFlag(KeyModifiers.Shift)
                    ? _groupNodes.Concat(_selected is Guid id ? new[] { id } : Array.Empty<Guid>()).Distinct().ToArray() : [];
                box = new Border { Background = new SolidColorBrush(Color.Parse("#335DCBFF")),
                    BorderBrush = Brushes.DeepSkyBlue, BorderThickness = new Thickness(1), IsHitTestVisible = false };
                _canvas.Children.Add(box);
            }
            else return;
            _canvasPointerBusy = true;
            e.Pointer.Capture(_scroll);
            e.Handled = true;
        }, RoutingStrategies.Tunnel);
        _scroll.PointerMoved += (_, e) =>
        {
            if (TryMoveGraphPortDrag(e)) { e.Handled = true; return; }
            if (pan) _scroll.Offset = offset + (anchor - e.GetPosition(_scroll));
            else if (box is not null)
            {
                var p = e.GetPosition(_canvas);
                Canvas.SetLeft(box, Math.Min(anchor.X,p.X));
                Canvas.SetTop(box, Math.Min(anchor.Y,p.Y));
                box.Width = Math.Abs(p.X-anchor.X);
                box.Height = Math.Abs(p.Y-anchor.Y);
            }
            else return;
            e.Handled = true;
        };
        _scroll.PointerReleased += (_, e) =>
        {
            if (TryFinishGraphPortDrag(e)) { e.Handled = true; return; }
            if (!pan && box is null) return;
            if (box is not null)
            {
                _groupNodes.Clear();
                _groupNodes.UnionWith(prior);
                if (box.Width > 2 && box.Height > 2)
                {
                    var area = new Rect(Canvas.GetLeft(box), Canvas.GetTop(box), box.Width, box.Height);
                    foreach (var (id, card) in _cards)
                        if (area.Intersects(card.Bounds)) _groupNodes.Add(id);
                }
                _selected = _groupNodes.Count == 0 ? null : _groupNodes.First();
                _armed = null;
                ShowGraphSidebar(GraphSidebarSection.Properties);
                RefreshSelection();
                RefreshInspector();
                _status.Text = T("GraphGroupHelp") + " · " + _groupNodes.Count;
            }
            Finish();
            e.Pointer.Capture(null);
            e.Handled = true;
        };
        _scroll.PointerCaptureLost += (_, e) =>
        {
            if (e.Source != _scroll) return;
            CancelGraphPortDrag(release: false);
            Finish();
        };
        AddHandler(InputElement.KeyDownEvent, (_, e) =>
        {
            if (e.Key == Key.Escape && _graphPortDrag is not null)
            { CancelGraphPortDrag(); e.Handled = true; }
        }, RoutingStrategies.Tunnel);
    }
}