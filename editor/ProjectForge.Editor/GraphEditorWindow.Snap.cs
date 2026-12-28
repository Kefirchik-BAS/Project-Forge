using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Controls.Shapes;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One drag's immutable alignment geometry; no graph edits or UI-dependent state.</summary>
internal sealed class GraphSnapSession(Rect moving, Rect[] stationary)
{
    internal readonly record struct AxisSnap(double Delta, double Guide, Rect Target);
    internal readonly record struct Result(Vector Offset, AxisSnap? Horizontal, AxisSnap? Vertical);

    /// <summary>Choose the closest matching left/center/right and top/center/bottom anchors independently.</summary>
    internal Result Align(Vector delta, double tolerance)
    {
        AxisSnap? x = null, y = null;
        double bestX = tolerance, bestY = tolerance;
        foreach (var target in stationary)
        {
            void Try(double difference, double guide, bool horizontal)
            {
                double distance = Math.Abs(difference);
                if (horizontal)
                {
                    if (distance > bestX || x is not null && distance == bestX) return;
                    bestX = distance; x = new(delta.X + difference, guide, target);
                }
                else
                {
                    if (distance > bestY || y is not null && distance == bestY) return;
                    bestY = distance; y = new(delta.Y + difference, guide, target);
                }
            }
            Try(target.Left - (moving.Left + delta.X), target.Left, true);
            Try(target.Center.X - (moving.Center.X + delta.X), target.Center.X, true);
            Try(target.Right - (moving.Right + delta.X), target.Right, true);
            Try(target.Top - (moving.Top + delta.Y), target.Top, false);
            Try(target.Center.Y - (moving.Center.Y + delta.Y), target.Center.Y, false);
            Try(target.Bottom - (moving.Bottom + delta.Y), target.Bottom, false);
        }
        return new(new Vector(x?.Delta ?? delta.X, y?.Delta ?? delta.Y), x, y);
    }

    /// <summary>Bounded guide segment joining the group envelope and the chosen stationary card.</summary>
    internal (Point Start, Point End) Guide(AxisSnap snap, Vector applied, bool horizontal)
    {
        var moved = new Rect(moving.X + applied.X, moving.Y + applied.Y, moving.Width, moving.Height);
        return horizontal
            ? (new Point(snap.Guide, Math.Min(moved.Top, snap.Target.Top)), new Point(snap.Guide, Math.Max(moved.Bottom, snap.Target.Bottom)))
            : (new Point(Math.Min(moved.Left, snap.Target.Left), snap.Guide), new Point(Math.Max(moved.Right, snap.Target.Right), snap.Guide));
    }
}

internal sealed partial class GraphEditorWindow
{
    private bool _magnetAlignment = true;
    private readonly Line _snapVerticalGuide = MakeSnapGuide("GraphSnapVerticalGuide");
    private readonly Line _snapHorizontalGuide = MakeSnapGuide("GraphSnapHorizontalGuide");

    private static Line MakeSnapGuide(string name) => new()
    {
        Name = name, Stroke = Brushes.DeepSkyBlue, StrokeThickness = 1.5, IsHitTestVisible = false,
        StrokeDashArray = new Avalonia.Collections.AvaloniaList<double>(5, 3)
    };

    /// <summary>Toggle this window's alignment assistance without modifying graph content or history.</summary>
    private CheckBox CreateSnapToggle()
    {
        var toggle = new CheckBox { Name = "GraphMagnetAlignment", Content = T("GraphMagnetAlignment"), IsChecked = _magnetAlignment };
        ToolTip.SetTip(toggle, T("GraphMagnetAlignmentHelp"));
        toggle.IsCheckedChanged += (_, _) => { _magnetAlignment = toggle.IsChecked == true; ClearSnapGuides(); };
        return toggle;
    }

    /// <summary>Collect card bounds once on press; subsequent pointer movements only compare immutable rectangles.</summary>
    private GraphSnapSession? CaptureSnapGeometry(GraphNode[] moving)
    {
        var ids = moving.Select(n => n.Id).ToHashSet();
        Rect CardBounds(Border card) => new(Canvas.GetLeft(card), Canvas.GetTop(card), card.Width, card.Height);
        var bounds = moving.Select(n => CardBounds(_cards[n.Id])).ToArray();
        if (bounds.Length == 0) return null;
        double left = bounds.Min(b => b.Left), top = bounds.Min(b => b.Top);
        var envelope = new Rect(left, top, bounds.Max(b => b.Right) - left, bounds.Max(b => b.Bottom) - top);
        return new GraphSnapSession(envelope,
            _draft.Document.Nodes.Where(n => !ids.Contains(n.Id)).Select(n => CardBounds(_cards[n.Id])).ToArray());
    }

    /// <summary>Show only the valid guides actually used by this preview; they never participate in hit testing.</summary>
    private void ShowSnapGuide(Line line, GraphSnapSession session, GraphSnapSession.AxisSnap? snap, Vector applied, bool horizontal)
    {
        if (snap is not { } target || Math.Abs(target.Delta - (horizontal ? applied.X : applied.Y)) > 1e-8)
        {
            _canvas.Children.Remove(line);
            return;
        }
        (line.StartPoint, line.EndPoint) = session.Guide(target, applied, horizontal);
        line.StrokeThickness = Math.Min(8, 1.5 / _zoom);
        if (!_canvas.Children.Contains(line)) _canvas.Children.Add(line);
    }

    /// <summary>Remove temporary guides on release, cancellation, or disabled alignment.</summary>
    private void ClearSnapGuides()
    {
        _canvas.Children.Remove(_snapVerticalGuide);
        _canvas.Children.Remove(_snapHorizontalGuide);
    }
}
