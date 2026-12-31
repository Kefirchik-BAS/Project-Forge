using System.Globalization;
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
    internal Action<Dictionary<Guid,HudText>>? ChangeGroup { get; set; }
    private readonly HashSet<Guid> _group = new();
    private HudPlacement[] _moving = [];
    private Rect? _box;
    private bool _extend;
    internal bool Snap { get; set; }
    internal int SnapStep { get; set; } = 10;
    internal bool ShowAnchorGuides { get; set; } = true;
    private static readonly IBrush AnchorGuideBrush = new SolidColorBrush(Color.Parse("#D9AA56"));
    private static readonly Pen AnchorGuidePen = new(AnchorGuideBrush, 1);
    private static readonly IBrush SelectedBrush = Brush.Parse("#FFC678");
    private static readonly IBrush GroupBrush = Brush.Parse("#83CDBB");
    private static readonly IBrush MarqueeFill = Brush.Parse("#28FFC678");
    private static readonly IBrush BadgeBackground = Brush.Parse("#252D39");
    private static readonly Pen SelectionPen = new(SelectedBrush,1.5);
    private static readonly Pen GroupPen = new(GroupBrush,1);
    private static readonly Pen MarqueePen = new(SelectedBrush,1);
    internal Action? SelectionChanged { get; set; }
    internal bool GestureActive => _start.HasValue || _box.HasValue;

    /// <summary>Return only the current exact group, never stale IDs after list selection or removal.</summary>
    internal HashSet<Guid> LayoutSelection()
    {
        if (Selected?.Invoke() is not Guid lead || !_group.Contains(lead) || Document?.Invoke() is not { } document) return [];
        return document.Texts.Concat(document.Images).Concat(document.Meters).Concat(document.Buttons)
            .Where(item => _group.Contains(item.Id)).Select(item => item.Id).ToHashSet();
    }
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

    /// <summary>Resolve the actual screen anchor and the matching unrotated layout point after viewport clipping.</summary>
    internal static (Point Viewport, Point Element) AnchorGuide(HudPlacement placement, Size viewport)
    {
        bool right = placement.Element.Anchor is HudAnchor.TopRight or HudAnchor.BottomRight;
        bool bottom = placement.Element.Anchor is HudAnchor.BottomLeft or HudAnchor.BottomRight;
        bool center = placement.Element.Anchor == HudAnchor.Center;
        return (new Point(center ? viewport.Width / 2 : right ? viewport.Width : 0,
            center ? viewport.Height / 2 : bottom ? viewport.Height : 0),
            new Point(placement.X + (center ? placement.Width / 2 : right ? placement.Width : 0),
                placement.Y + (center ? placement.Height / 2 : bottom ? placement.Height : 0)));
    }

    /// <summary>Draw the exact anchor and its two layout insets without changing hit testing or HUD rendering.</summary>
    private void DrawAnchorGuide(DrawingContext context, HudPlacement placement)
    {
        var (origin, target) = AnchorGuide(placement, Bounds.Size);
        var corner = new Point(target.X, origin.Y);
        context.DrawLine(AnchorGuidePen, origin, corner);
        context.DrawLine(AnchorGuidePen, corner, target);
        // Keep the marker visible on the actual viewport boundary as well as centered anchors.
        double x = Math.Clamp(origin.X, 3, Math.Max(3, Bounds.Width - 3));
        double y = Math.Clamp(origin.Y, 3, Math.Max(3, Bounds.Height - 3));
        context.DrawRectangle(AnchorGuideBrush, null, new Rect(x - 3, y - 3, 6, 6));
    }

    /// <summary>Use the exact authored insets in logical HUD pixels, not the scaled viewport distances.</summary>
    internal static string AnchorBadgeText(HudText item)
    {
        string glyph = item.Anchor switch
        {
            HudAnchor.TopLeft => "↖", HudAnchor.TopRight => "↗",
            HudAnchor.BottomLeft => "↙", HudAnchor.BottomRight => "↘", _ => "⊙"
        };
        return EditorLocalization.Format("HudStudioAnchorBadge",glyph,
            item.OffsetX.ToString("0.##",CultureInfo.CurrentCulture),
            item.OffsetY.ToString("0.##",CultureInfo.CurrentCulture));
    }

    /// <summary>Place the readout next to the selected, rotated handles without covering them or leaving the real game preview.</summary>
    internal static Rect? AnchorBadgeBounds(HudPlacement placement, Size viewport, Size badge)
    {
        const double edge = 4, separation = 8;
        if(!double.IsFinite(viewport.Width) || !double.IsFinite(viewport.Height) ||
            !double.IsFinite(badge.Width) || !double.IsFinite(badge.Height) ||
            badge.Width <= 0 || badge.Height <= 0 ||
            viewport.Width < badge.Width + 2 * edge || viewport.Height < badge.Height + 2 * edge)
            return null;
        var points = Handles(Rectangle(placement),placement.Element.Rotation);
        double left = points.Min(p=>p.X), right = points.Max(p=>p.X);
        double top = points.Min(p=>p.Y), bottom = points.Max(p=>p.Y);
        double x = Math.Clamp(left,edge,viewport.Width-badge.Width-edge);
        double y = Math.Clamp(top,edge,viewport.Height-badge.Height-edge);
        Rect[] candidates =
        [
            new(x,bottom+separation,badge.Width,badge.Height),
            new(x,top-separation-badge.Height,badge.Width,badge.Height),
            new(right+separation,y,badge.Width,badge.Height),
            new(left-separation-badge.Width,y,badge.Width,badge.Height)
        ];
        foreach(var candidate in candidates)
            if(candidate.Left>=edge && candidate.Top>=edge &&
                candidate.Right<=viewport.Width-edge && candidate.Bottom<=viewport.Height-edge)
                return candidate;
        // A full-screen or oversized selection has no free space: the inspector is still available.
        return null;
    }

    /// <summary>Paint a non-interactive OD-011 anchor badge using the current selected element, including during drags.</summary>
    private void DrawAnchorBadge(DrawingContext context, HudPlacement placement)
    {
        var label = new FormattedText(AnchorBadgeText(placement.Element),CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,Typeface.Default,12,SelectedBrush);
        var size = new Size(Math.Ceiling(label.WidthIncludingTrailingWhitespace)+12,Math.Ceiling(label.Height)+8);
        if(AnchorBadgeBounds(placement,Bounds.Size,size) is not {} badge) return;
        context.DrawRectangle(BadgeBackground,AnchorGuidePen,badge,4,4);
        context.DrawText(label,new Point(badge.X+6,badge.Y+4));
    }

    /// <summary>Draw the lead in amber; distinguish the other selected objects and show their actual anchor readout.</summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        context.DrawRectangle(Brushes.Transparent, null, new Rect(Bounds.Size));
        var placements = Placements();
        if (_box is Rect area)
            context.DrawRectangle(MarqueeFill,MarqueePen,area);
        if (Selected?.Invoke() is not Guid lead || !_group.Contains(lead)) _group.Clear();
        foreach (var member in placements.Where(x => _group.Contains(x.Element.Id)))
        {
            var corners = Handles(Rectangle(member), member.Element.Rotation);
            for (int i = 0; i < 8; i += 2)
                context.DrawLine(GroupPen,corners[i],corners[(i+2)%8]);
        }
        var selected = placements.FirstOrDefault(p => p.Element.Id == Selected?.Invoke());
        if (selected.Element is null) return;
        if (ShowAnchorGuides) DrawAnchorGuide(context, selected);
        var points = Handles(Rectangle(selected), selected.Element.Rotation);
        for (int i = 0; i < 8; i++) context.DrawLine(SelectionPen,points[i],points[(i+1)%8]);
        context.DrawLine(SelectionPen,points[1],points[8]);
        foreach(var p in points) context.DrawRectangle(BadgeBackground,SelectionPen,new Rect(p.X-4,p.Y-4,8,8));
        if(ShowAnchorGuides)DrawAnchorBadge(context,selected);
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
        if (hit.Element is null || e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            _pointer = p; _box = new Rect(p,p);
            _extend = e.KeyModifiers.HasFlag(KeyModifiers.Shift);
            e.Pointer.Capture(this); e.Handled = true; SelectionChanged?.Invoke(); InvalidateVisual(); return;
        }
        if (Select?.Invoke(hit.Element.Id) != true) return;
        if (!_group.Contains(hit.Element.Id)) _group.Clear();
        placements = Placements();
        _moving = placements.Where(x => _group.Contains(x.Element.Id)).ToArray();
        var hitId = hit.Element.Id;
        hit = placements.FirstOrDefault(x => x.Element.Id == hitId);
        if (hit.Element is null) return;
        _start = hit; _pointer = p; _handle = handle;
        e.Pointer.Capture(this); e.Handled = true; SelectionChanged?.Invoke(); InvalidateVisual();
    }

    /// <summary>Convert screen-space edits back to the element's anchor-relative coordinates.</summary>
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if (_box.HasValue)
        {
            var end = e.GetPosition(this);
            _box = new Rect(Math.Min(end.X,_pointer.X), Math.Min(end.Y,_pointer.Y),
                Math.Abs(end.X-_pointer.X), Math.Abs(end.Y-_pointer.Y));
            InvalidateVisual(); return;
        }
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
                double step = Math.Max(1, SnapStep) * Scale;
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
            if (Snap)
            {
                double step = Math.Max(1, SnapStep) * Scale;
                w = Math.Max(32 * Scale, Math.Round(w / step) * step);
                h = Math.Max(16 * Scale, Math.Round(h / step) * step);
            }
            double cx = r.Center.X + (right ? 1 : left ? -1 : 0) * (w - r.Width) / 2;
            double cy = r.Center.Y + (bottom ? 1 : top ? -1 : 0) * (h - r.Height) / 2;
            var center = Rotate(new Point(cx, cy), r.Center, item.Rotation);
            x = center.X - w / 2; y = center.Y - h / 2;
        }
        if (_handle < 0 && _moving.Length > 1)
        {
            MoveGroup((x-r.X)/Scale, (y-r.Y)/Scale);
            InvalidateVisual(); return;
        }
        // Body movement is an offset-only edit. Keep the exact authored dimensions
        // rather than round-tripping logical pixels through the fractional preview scale.
        double width = _handle < 0 ? item.Width : Math.Clamp(w / Scale, 32, HudLayout.ReferenceWidth);
        double height = _handle < 0 ? item.Height : Math.Clamp(h / Scale, 16, HudLayout.ReferenceHeight);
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

    /// <summary>Intersect each member's allowed translation before applying anchor signs.</summary>
    private void MoveGroup(double dx, double dy)
    {
        foreach (var placement in _moving)
        {
            var item = placement.Element;
            var right = item.Anchor is HudAnchor.TopRight or HudAnchor.BottomRight;
            var bottom = item.Anchor is HudAnchor.BottomRight or HudAnchor.BottomLeft;
            var center = item.Anchor == HudAnchor.Center;
            var rect = Rectangle(placement);
            dx = Math.Clamp(dx, Math.Min(0,-rect.Left/Scale), Math.Max(0,(Bounds.Width-rect.Right)/Scale));
            dy = Math.Clamp(dy, Math.Min(0,-rect.Top/Scale), Math.Max(0,(Bounds.Height-rect.Bottom)/Scale));
            dx = Math.Clamp(dx, right ? item.OffsetX-960 : (center ? -960 : 0)-item.OffsetX,
                right ? item.OffsetX : 960-item.OffsetX);
            dy = Math.Clamp(dy, bottom ? item.OffsetY-540 : (center ? -540 : 0)-item.OffsetY,
                bottom ? item.OffsetY : 540-item.OffsetY);
        }
        ChangeGroup?.Invoke(_moving.Select(p => p.Element).ToDictionary(i => i.Id, i => i with
        {
            OffsetX = i.OffsetX + (i.Anchor is HudAnchor.TopRight or HudAnchor.BottomRight ? -dx : dx),
            OffsetY = i.OffsetY + (i.Anchor is HudAnchor.BottomLeft or HudAnchor.BottomRight ? -dy : dy)
        }));
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        if (_box is Rect area)
        {
            var hits = Placements().Where(p => area.Width > 2 && area.Height > 2 &&
                area.Contains(Rectangle(p).Center)).Select(p => p.Element.Id).ToArray();
            if (hits.Length == 0 || Select?.Invoke(hits[0]) == true)
            {
                if (!_extend) _group.Clear();
                _group.UnionWith(hits);
            }
            _box = null;
        }
        _moving = [];
        _start = null; e.Pointer.Capture(null); SelectionChanged?.Invoke(); InvalidateVisual(); base.OnPointerReleased(e);
    }

    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {
        _box = null; _moving = []; _start = null; SelectionChanged?.Invoke(); InvalidateVisual(); base.OnPointerCaptureLost(e);
    }
}
