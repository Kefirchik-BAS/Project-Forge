using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record CardLayout(double Width, double Height, Rect Title, Rect Summary,
        Dictionary<string, Rect> Ports, Dictionary<string, Point> Anchors);

    private readonly Dictionary<Guid, CardLayout> _nodeLayouts = new();

    /// <summary>Measure wrapped text before placing any ports or allocating the card height.</summary>
    private static double TextHeight(string text, double width, double size, bool bold = false)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap,
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal };
        block.Measure(new Size(Math.Max(12, width), double.PositiveInfinity));
        return Math.Ceiling(block.DesiredSize.Height);
    }

    /// <summary>Allocate separate rows for title, summary and ports on each side.</summary>
    private CardLayout MeasureCard(GraphNode node, double width, double requestedHeight)
    {
        const double pad = 8, gap = 5;
        var ports = _workspace.Layout(node.NodeTypeId).Select(p => p.Split(':')).ToArray();
        var boxes = new Dictionary<string, Rect>();
        var anchors = new Dictionary<string, Point>();
        double y = pad;
        double Horizontal(string side, double start)
        {
            var group = ports.Where(p => p[1] == side).ToArray();
            if (group.Length == 0) return 0;
            double cell = (width - 2 * pad - gap * (group.Length - 1)) / group.Length;
            double height = group.Max(p => TextHeight(PortLabel(p[0]), cell - 8, 11) + 10);
            for (int i = 0; i < group.Length; i++)
            {
                double x = pad + i * (cell + gap);
                boxes[group[i][0]] = new Rect(x, start, cell, height);
                anchors[group[i][0]] = new Point(x + cell / 2, side == "top" ? 0 : start + height + pad);
            }
            return height + gap;
        }
        y += Horizontal("top", y);
        double titleHeight = TextHeight(NodeLabel(node.NodeTypeId), width - 2 * pad, 14, true) + 8;
        var title = new Rect(pad, y, width - 2 * pad, titleHeight);
        y += titleHeight + gap;
        double summaryHeight = TextHeight(Summary(node), width - 2 * pad, 11) + 4;
        var summary = new Rect(pad, y, width - 2 * pad, summaryHeight);
        y += summaryHeight + gap;
        var left = ports.Where(p => p[1] == "left").ToArray();
        var right = ports.Where(p => p[1] == "right").ToArray();
        double column = (width - 2 * pad - gap) / 2;
        for (int i = 0; i < Math.Max(left.Length, right.Length); i++)
        {
            double height = 0;
            if (i < left.Length) height = TextHeight(PortLabel(left[i][0]), column - 8, 11) + 10;
            if (i < right.Length) height = Math.Max(height, TextHeight(PortLabel(right[i][0]), column - 8, 11) + 10);
            void Place(string id, double x, bool isLeft)
            {
                boxes[id] = new Rect(x, y, column, height);
                anchors[id] = new Point(isLeft ? 0 : width, y + height / 2);
            }
            if (i < left.Length) Place(left[i][0], pad, true);
            if (i < right.Length) Place(right[i][0], pad + column + gap, false);
            y += height + gap;
        }
        double bottomHeight = Horizontal("bottom", 0);
        double total = Math.Max(requestedHeight, y + bottomHeight + pad);
        foreach (var port in ports.Where(p => p[1] == "bottom"))
        {
            var r = boxes[port[0]];
            boxes[port[0]] = new Rect(r.X, total - bottomHeight - pad, r.Width, r.Height);
            anchors[port[0]] = new Point(r.Center.X, total);
        }
        return new CardLayout(width, total, title, summary, boxes, anchors);
    }

    /// <summary>Keep connection endpoints aligned with the visible card during a resize.</summary>
    private Point PortAnchor(Guid node, string port, Border card)
    {
        if (!_nodeLayouts.TryGetValue(node, out var layout) || !layout.Anchors.TryGetValue(port, out var point))
            return new Point(card.Width, card.Height / 2);
        return new Point(point.X * card.Width / layout.Width, point.Y * card.Height / layout.Height);
    }

    /// <summary>Reflow existing controls during a resize without replacing the captured card.</summary>
    private double ReflowCard(Canvas content, GraphNode node, double width, double height)
    {
        var layout = MeasureCard(node, width, height);
        _nodeLayouts[node.Id] = layout;
        content.Width = width - 4; content.Height = layout.Height - 4;
        PlaceControl(content.Children[0], layout.Title);
        PlaceControl(content.Children[1], layout.Summary);
        var ports = GraphNodeTypes.Ports(node.NodeTypeId);
        for (int i = 0; i < ports.Length; i++) PlaceControl(content.Children[i + 2], layout.Ports[ports[i].Id]);
        return layout.Height;
    }

    /// <summary>Position a control within the card's measured layout.</summary>
    private static void PlaceControl(Control control, Rect rect)
    {
        control.Width = rect.Width; control.Height = rect.Height;
        Canvas.SetLeft(control, rect.X); Canvas.SetTop(control, rect.Y);
    }
}
