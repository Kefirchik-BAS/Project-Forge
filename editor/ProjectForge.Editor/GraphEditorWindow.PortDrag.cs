using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record GraphPortButton(Guid Id, string Port, bool Output);
    private sealed class GraphPortDrag(IPointer pointer, GraphDocument document, Button button, GraphPortButton source,
        Point press, string? priorStatus)
    {
        public IPointer Pointer { get; } = pointer;
        public GraphDocument Document { get; } = document;
        public Button Button { get; } = button;
        public GraphPortButton Source { get; } = source;
        public Point Press { get; } = press;
        public string? PriorStatus { get; } = priorStatus;
        public GraphWire? Preview { get; set; }
    }

    private GraphPortDrag? _graphPortDrag;

    /// <summary>Locate the exact currently realized port button rather than inferring a port from its caption or card.</summary>
    private static Button? PortButtonFrom(object? hit) => (hit as Visual)?.GetSelfAndVisualAncestors()
        .OfType<Button>().FirstOrDefault(button => button.Tag is GraphPortButton);

    /// <summary>Claim a plain left press on a flow input or output. Distinguish a drag from an ordinary click in viewport units.</summary>
    private bool TryStartGraphPortDrag(PointerPressedEventArgs e)
    {
        if (_graphPortDrag is not null || _saving || _closePromptPending || _quickAddPending ||
            _groupDeletePending || _groupDisconnectPending || _variablePastePending ||
            e.KeyModifiers != KeyModifiers.None ||
            e.GetCurrentPoint(_scroll).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed ||
            PortButtonFrom(e.Source) is not { Tag: GraphPortButton port } button ||
            (!port.Output && port.Port != "in") ||
            !button.IsEnabled || !_cards.ContainsKey(port.Id)) return false;
        _graphPortDrag = new(e.Pointer, _draft.Document, button, port, e.GetPosition(_scroll), _status.Text);
        _canvasPointerBusy = true;
        _scroll.Focus();
        e.Pointer.Capture(_scroll);
        return true;
    }

    /// <summary>Show one passive transient route using the same port geometry as authored edges. Never edits the draft.</summary>
    private bool TryMoveGraphPortDrag(PointerEventArgs e)
    {
        if (_graphPortDrag is not { } drag || e.Pointer != drag.Pointer) return false;
        if (!ReferenceEquals(drag.Document, _draft.Document) || !_cards.TryGetValue(drag.Source.Id, out var from))
        { CancelGraphPortDrag(); return true; }
        var delta = e.GetPosition(_scroll) - drag.Press;
        if (drag.Preview is null && delta.X * delta.X + delta.Y * delta.Y < 25) return true;
        if (drag.Preview is null)
        {
            drag.Preview = new GraphWire(Brushes.Gold) { Name = "GraphPortDragPreview", IsHitTestVisible = false, StrokeThickness = 2.5 };
            _canvas.Children.Add(drag.Preview);
            _status.Text = T(drag.Source.Output ? "GraphPortDragHelp" : "GraphPortReverseDragHelp");
        }
        var anchor = PortAnchor(drag.Source.Id, drag.Source.Port, from);
        var start = new Point(Canvas.GetLeft(from) + anchor.X, Canvas.GetTop(from) + anchor.Y);
        var direction = GraphWire.Outward(anchor, from.Width, from.Height);
        var p = e.GetPosition(_canvas);
        var end = new Point(Math.Clamp(p.X, 0, _canvas.Width), Math.Clamp(p.Y, 0, _canvas.Height));
        // Keep the preview oriented from output toward input even when the user starts at the input.
        if (drag.Source.Output)
            drag.Preview.Update(start, end, direction, -direction, new Size(_canvas.Width, _canvas.Height), _curvedWires);
        else
            drag.Preview.Update(end, start, -direction, direction, new Size(_canvas.Width, _canvas.Height), _curvedWires);
        return true;
    }

    /// <summary>Remove temporary visuals and release ownership before any normal edit/modal. Capture loss is cancellation.</summary>
    private void CancelGraphPortDrag(bool release = true)
    {
        if (_graphPortDrag is not { } drag) return;
        _graphPortDrag = null;
        if (drag.Preview is not null) _canvas.Children.Remove(drag.Preview);
        _canvasPointerBusy = false;
        _status.Text = drag.PriorStatus;
        if (release && ReferenceEquals(drag.Pointer.Captured, _scroll)) drag.Pointer.Capture(null);
    }

    /// <summary>Resolve the release through an actual clipped viewport hit test. A click keeps ordinary arming;
    /// a drag takes the same typed, cycle-checked connection transaction or opens the existing connected palette.</summary>
    private bool TryFinishGraphPortDrag(PointerReleasedEventArgs e)
    {
        if (_graphPortDrag is not { } drag || e.Pointer != drag.Pointer) return false;
        if (e.InitialPressMouseButton != MouseButton.Left) return true;
        var hit = _scroll.InputHitTest(e.GetPosition(_scroll));
        var target = PortButtonFrom(hit);
        var point = e.GetPosition(_canvas);
        var delta = e.GetPosition(_scroll) - drag.Press;
        bool moved = drag.Preview is not null || delta.X * delta.X + delta.Y * delta.Y >= 25;
        bool current = ReferenceEquals(drag.Document, _draft.Document) && IsVisible && !_saving &&
            !_closePromptPending && _cards.ContainsKey(drag.Source.Id);
        CancelGraphPortDrag();
        if (!current) return true;
        if (!moved)
        {
            if (ReferenceEquals(target, drag.Button)) drag.Button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            return true;
        }
        if (target is { IsEnabled: true, Tag: GraphPortButton other } &&
            other.Id != drag.Source.Id && other.Output != drag.Source.Output)
        {
            var output = drag.Source.Output ? drag.Source : other;
            var input = drag.Source.Output ? other : drag.Source;
            if (input.Port != "in") return true;
            if (drag.Document.Connections.Any(edge => edge.FromNodeId == output.Id && edge.FromPortId == output.Port &&
                edge.ToNodeId == input.Id && edge.ToPortId == input.Port)) return true;
            TryEdit(() =>
            {
                _draft.Connect(output.Id, output.Port, input.Id);
                _groupNodes.Clear(); _selected = input.Id; _armed = null;
                Refresh(); _status.Text = T("GraphPortDragDone");
            });
        }
        else if (drag.Source.Output && (ReferenceEquals(hit, _canvas) || ReferenceEquals(hit, _canvasLayout)) &&
            point.X >= 0 && point.Y >= 0 && point.X <= _canvas.Width && point.Y <= _canvas.Height)
            _ = ShowQuickAddAsync(point.X - _originX, point.Y - _originY, (drag.Source.Id, drag.Source.Port));
        return true;
    }
}
