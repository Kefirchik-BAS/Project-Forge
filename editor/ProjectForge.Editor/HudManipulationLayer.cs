using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Transparent authoring overlay for moving, resizing and rotating HUD elements.</summary>
internal sealed class HudManipulationLayer : Control
{
    internal Func<HudDocument>? Document { get; set; }
    internal Func<Guid?>? Selected { get; set; }
    internal Func<Guid, bool>? Select { get; set; }
    internal Action<HudText>? Change { get; set; }
    internal bool Snap { get; set; }
    private HudPlacement? _start;
    private Point _pointer;
    private int _handle = -1;

    /// <summary>Use the same reference scale as the HUD renderer.</summary>
    private double Scale => Math.Min(Bounds.Width / HudLayout.ReferenceWidth, Bounds.Height / HudLayout.ReferenceHeight);

    private HudPlacement[] Placements() => Document is { } read
        ? HudLayout.Arrange(read(), Bounds.Width, Bounds.Height) : [];

    private static Point Rotate(Point p, Point center, double degrees)
    {
        double a = degrees * Math.PI / 180, x = p.X - center.X, y = p.Y - center.Y;
        return new Point(center.X + x * Math.Cos(a) - y * Math.Sin(a), center.Y + x * Math.Sin(a) + y * Math.Cos(a));
    }

    private static Rect Rectangle(HudPlacement p) => new(p.X, p.Y, p.Width, p.Height);

    private static Point[] Handles(Rect r, double angle) =>
        new[] { r.TopLeft, new Point(r.Center.X, r.Top), r.TopRight, new Point(r.Right, r.Center.Y),
            r.BottomRight, new Point(r.Center.X, r.Bottom), r.BottomLeft, new Point(r.Left, r.Center.Y),
            new Point(r.Center.X, r.Top - 22) }.Select(p => Rotate(p, r.Center, angle)).ToArray();

    /// <summary>Draw handles only for the selected element.</summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        var selected = Placements().FirstOrDefault(p => p.Element.Id == Selected?.Invoke());
        if (selected.Element is null) return;
        var points = Handles(Rectangle(selected), selected.Element.Rotation);
        var pen = new Pen(Brushes.DeepSkyBlue, 1.5);
        for (int i = 0; i < 8; i++) context.DrawLine(pen, points[i], points[(i + 1) % 8]);
        context.DrawLine(pen, points[1], points[8]);
        foreach (var p in points) context.DrawRectangle(Brushes.White, pen, new Rect(p.X - 4, p.Y - 4, 8, 8));
    }

    private static double Distance(Point a, Point b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));

    /// <summary>Pick handles before bodies and prefer the topmost overlapping element.</summary>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Scale <= 0) return;
        var p = e.GetPosition(this);
        var placements = Placements();
        var current = placements.FirstOrDefault(x => x.Element.Id == Selected?.Invoke());
        int handle = current.Element is null ? -1 : Array.FindIndex(Handles(Rectangle(current), current.Element.Rotation), h => Distance(h, p) <= 9);
        var hit = handle >= 0 ? current : placements.Reverse().FirstOrDefault(x =>
            Rectangle(x).Contains(Rotate(p, Rectangle(x).Center, -x.Element.Rotation)));
        if (hit.Element is null || Select?.Invoke(hit.Element.Id) != true) return;
        _start = hit; _pointer = p; _handle = handle;
        e.Pointer.Capture(this); e.Handled = true; InvalidateVisual();
    }

    /// <summary>Convert screen-space edits back to the element's anchor-relative coordinates.</summary>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_start is not { } start || Scale <= 0) return;
        var p = e.GetPosition(this);
        var r = Rectangle(start);
        var item = start.Element;
        if (_handle == 8)
        {
            double angle = Math.Atan2(p.Y - r.Center.Y, p.X - r.Center.X) * 180 / Math.PI + 90;
            if (Snap || e.KeyModifiers.HasFlag(KeyModifiers.Shift)) angle = Math.Round(angle / 15) * 15;
            angle = (angle + 540) % 360 - 180;
            Change?.Invoke(item with { Rotation = angle });
            InvalidateVisual(); return;
        }
        double x = r.X, y = r.Y, w = r.Width, h = r.Height;
        if (_handle < 0)
        {
            x += p.X - _pointer.X; y += p.Y - _pointer.Y;
            if (Snap)
            {
                double step = 10 * Scale;
                x = Math.Round(x / step) * step; y = Math.Round(y / step) * step;
                foreach (double target in new[] { 0d, (Bounds.Width - w) / 2, Bounds.Width - w })
                    if (Math.Abs(x - target) < 7) x = target;
                foreach (double target in new[] { 0d, (Bounds.Height - h) / 2, Bounds.Height - h })
                    if (Math.Abs(y - target) < 7) y = target;
            }
        }
        else
        {
            var local = Rotate(p, r.Center, -item.Rotation);
            var initial = Rotate(_pointer, r.Center, -item.Rotation);
            bool left = _handle is 0 or 6 or 7, right = _handle is 2 or 3 or 4;
            bool top = _handle is 0 or 1 or 2, bottom = _handle is 4 or 5 or 6;
            double dx = local.X - initial.X, dy = local.Y - initial.Y;
            w = Math.Clamp(r.Width + (right ? dx : left ? -dx : 0), 32 * Scale, HudLayout.ReferenceWidth * Scale);
            h = Math.Clamp(r.Height + (bottom ? dy : top ? -dy : 0), 16 * Scale, HudLayout.ReferenceHeight * Scale);
            if (Snap) { w = Math.Max(32 * Scale, Math.Round(w / (10 * Scale)) * 10 * Scale);
                h = Math.Max(16 * Scale, Math.Round(h / (10 * Scale)) * 10 * Scale); }
            double cx = r.Center.X + (right ? 1 : left ? -1 : 0) * (w - r.Width) / 2;
            double cy = r.Center.Y + (bottom ? 1 : top ? -1 : 0) * (h - r.Height) / 2;
            var center = Rotate(new Point(cx, cy), r.Center, item.Rotation);
            x = center.X - w / 2; y = center.Y - h / 2;
        }
        double width = Math.Clamp(w / Scale, 32, HudLayout.ReferenceWidth);
        double height = Math.Clamp(h / Scale, 16, HudLayout.ReferenceHeight);
        x = Math.Clamp(x, 0, Math.Max(0, Bounds.Width - width * Scale));
        y = Math.Clamp(y, 0, Math.Max(0, Bounds.Height - height * Scale));
        double ox = item.Anchor switch
        {
            HudAnchor.TopRight or HudAnchor.BottomRight => (Bounds.Width - x - width * Scale) / Scale,
            HudAnchor.Center => (x - (Bounds.Width - width * Scale) / 2) / Scale,
            _ => x / Scale
        };
        double oy = item.Anchor switch
        {
            HudAnchor.BottomLeft or HudAnchor.BottomRight => (Bounds.Height - y - height * Scale) / Scale,
            HudAnchor.Center => (y - (Bounds.Height - height * Scale) / 2) / Scale,
            _ => y / Scale
        };
        Change?.Invoke(item with { Width = width, Height = height,
            OffsetX = Math.Clamp(ox, item.Anchor == HudAnchor.Center ? -960 : 0, 960),
            OffsetY = Math.Clamp(oy, item.Anchor == HudAnchor.Center ? -540 : 0, 540) });
        InvalidateVisual();
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        _start = null; e.Pointer.Capture(null); InvalidateVisual(); base.OnPointerReleased(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _start = null; InvalidateVisual(); base.OnPointerCaptureLost(e);
    }
}
