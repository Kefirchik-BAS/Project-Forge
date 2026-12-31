using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Retained graph connection. Geometry is refreshed only when its visible endpoints or style change.</summary>
internal sealed class GraphWire(IBrush stroke) : Control
{
    internal IBrush Stroke { get; } = stroke;
    private double _strokeThickness = 2.5;
    private static readonly Pen FocusBacking = new(Brush.Parse("#121820"), 7);
    private Pen _pen = new(stroke, 2.5);
    internal double StrokeThickness
    {
        get => _strokeThickness;
        set { if (_strokeThickness != value) { _strokeThickness = value; _pen = new Pen(Stroke, value); InvalidateVisual(); } }
    }
    internal Point StartPoint { get; private set; }
    internal Point EndPoint { get; private set; }
    internal Point FirstHandle { get; private set; }
    internal Point SecondHandle { get; private set; }
    internal bool Curved { get; private set; }
    private bool _ready;
    internal (Point Tip, Point Left, Point Right)? Arrow { get; private set; }

    /// <summary>Cache the chevron at t=1/2 using the cubic tangent. Short links and cusps stay clear.</summary>
    private void UpdateArrow(Point a, Point b, Point c, Point d)
    {
        Arrow=null;
        Vector chord=d-a;
        if (chord.X*chord.X+chord.Y*chord.Y<36*36) return;
        Vector tangent=(d-a)+(c-b);
        double length=Math.Sqrt(tangent.X*tangent.X+tangent.Y*tangent.Y);
        if(length<1)return;
        var direction=tangent*(1/length);
        var normal=new Vector(-direction.Y,direction.X);
        var center=new Point((a.X+3*b.X+3*c.X+d.X)/8,(a.Y+3*b.Y+3*c.Y+d.Y)/8);
        var tail=center-direction*5;
        Arrow=(center+direction*5,tail+normal*5,tail-normal*5);
    }
    private StreamGeometry? _geometry;
    private Point _localStart, _localEnd;

    /// <summary>Follow the actual port side, including user-customized top/bottom ports and resized cards.</summary>
    internal static Vector Outward(Point anchor, double width, double height) =>
        anchor.X <= 1e-6 ? new(-1, 0) : anchor.X >= width - 1e-6 ? new(1, 0) :
        anchor.Y <= 1e-6 ? new(0, -1) : anchor.Y >= height - 1e-6 ? new(0, 1) : new(1, 0);

    /// <summary>Bound cubic handles by distance and the reachable canvas, not card order.</summary>
    internal void Update(Point start, Point end, Vector from, Vector to, Size canvas, bool curved)
    {
        double reach = Math.Clamp((Math.Abs(end.X - start.X) + Math.Abs(end.Y - start.Y)) * 0.38, 24, 160);
        Point Handle(Point anchor, Vector direction) => new(
            Math.Clamp(anchor.X + direction.X * reach, Math.Min(anchor.X, 4), Math.Max(anchor.X, canvas.Width - 4)),
            Math.Clamp(anchor.Y + direction.Y * reach, Math.Min(anchor.Y, 4), Math.Max(anchor.Y, canvas.Height - 4)));
        Point first = curved ? Handle(start, from) : start, second = curved ? Handle(end, to) : end;
        if (_ready && StartPoint == start && EndPoint == end && FirstHandle == first && SecondHandle == second && Curved == curved) return;
        _ready = true; StartPoint = start; EndPoint = end; FirstHandle = first; SecondHandle = second; Curved = curved;
        // Bounding rectangle includes the Bezier control polygon and selected-wire stroke allowance.
        const double padding = 10;
        double left = Math.Min(Math.Min(start.X, end.X), Math.Min(first.X, second.X)) - padding;
        double top = Math.Min(Math.Min(start.Y, end.Y), Math.Min(first.Y, second.Y)) - padding;
        double right = Math.Max(Math.Max(start.X, end.X), Math.Max(first.X, second.X)) + padding;
        double bottom = Math.Max(Math.Max(start.Y, end.Y), Math.Max(first.Y, second.Y)) + padding;
        Canvas.SetLeft(this, left); Canvas.SetTop(this, top); Width = right - left; Height = bottom - top;
        var origin = new Vector(left, top);
        _localStart = start - origin; _localEnd = end - origin;
        UpdateArrow(_localStart,first-origin,second-origin,_localEnd);
        _geometry = null;
        if (curved)
        {
            var geometry = new StreamGeometry();
            using (var path = geometry.Open())
            {
                path.BeginFigure(_localStart, false);
                path.CubicBezierTo(first - origin, second - origin, _localEnd, true);
                path.EndFigure(false);
            }
            _geometry = geometry;
        }
        InvalidateVisual();
    }

    /// <summary>Pick the rendered route, never its entire bounding rectangle. Radius is in canvas units.</summary>
    internal bool HitRoute(Point point, double radius)
    {
        if (!_ready || !double.IsFinite(radius) || radius <= 0 || !double.IsFinite(point.X) || !double.IsFinite(point.Y)) return false;
        double left = Canvas.GetLeft(this), top = Canvas.GetTop(this);
        if (point.X < left-radius || point.Y < top-radius || point.X > left+Width+radius || point.Y > top+Height+radius) return false;
        Point local = point - new Vector(left, top);
        if (_geometry is not null) return _geometry.StrokeContains(new Pen(Stroke, radius * 2), local);
        Vector delta = _localEnd - _localStart, offset = local - _localStart;
        double length = delta.X * delta.X + delta.Y * delta.Y;
        double t = length > 0 ? Math.Clamp((offset.X*delta.X + offset.Y*delta.Y)/length, 0, 1) : 0;
        Vector distance = offset - delta*t;
        return distance.X*distance.X + distance.Y*distance.Y <= radius*radius;
    }

    /// <summary>Draw a smooth flow link or compact straight link with unchanged selection and branch styling.</summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (!_ready) return;
        // Separate emphasized connections from crossings without rebuilding cached geometry.
        if (_strokeThickness >= 3.5)
        {
            if (_geometry is not null) context.DrawGeometry(null, FocusBacking, _geometry);
            else context.DrawLine(FocusBacking, _localStart, _localEnd);
        }
        if (_geometry is not null) context.DrawGeometry(null, _pen, _geometry);
        else context.DrawLine(_pen, _localStart, _localEnd);
        if(Arrow is { } mark)
        {
            context.DrawLine(_pen,mark.Left,mark.Tip);
            context.DrawLine(_pen,mark.Right,mark.Tip);
        }
    }
}
