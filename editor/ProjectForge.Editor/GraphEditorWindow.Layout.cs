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

    // On narrow cards put the continuation below the label, leaving both controls clickable.
    private const double PlusSpace=26, SideBySideWidth=88;
    private static void PlacePortControl(Control control,Rect rect)
    {
        if(control is Grid pair)
        {
            bool stack=rect.Width<SideBySideWidth;
            pair.ColumnDefinitions=new ColumnDefinitions(stack?"*":"*,26");
            pair.RowDefinitions=new RowDefinitions(stack?"*,26":"*");
            Grid.SetRow(pair.Children[1],stack?1:0);
            Grid.SetColumn(pair.Children[1],stack?0:1);
            pair.Children[1].Margin=stack?new Thickness(0,2,0,0):new Thickness(2,0,0,0);
        }
        PlaceControl(control,rect);
    }

    /// <summary>Allocate separate rows for title, summary and ports on each side.</summary>
    private CardLayout MeasureCard(GraphNode node, double width, double requestedHeight)
    {
        const double pad = 8, gap = 5;
        var ports = _workspace.Layout(node.NodeTypeId).Select(p => p.Split(':')).ToArray();
        var definitions=GraphNodeTypes.Ports(node.NodeTypeId);
        double PortHeight(string id,double span)
        {
            bool plus=definitions.Any(p=>p.Id==id&&p.Direction=="output"&&p.DataType=="Flow");
            bool stack=plus&&span<SideBySideWidth;
            double labelWidth=span-10-(plus&&!stack?PlusSpace:0);
            return Math.Max(26,TextHeight(CardPortLabel(node,id),labelWidth,11)+10)+(stack?PlusSpace:0);
        }
        var boxes = new Dictionary<string, Rect>();
        var anchors = new Dictionary<string, Point>();
        double y = pad;
        double Horizontal(string side, double start)
        {
            var group = ports.Where(p => p[1] == side).ToArray();
            if (group.Length == 0) return 0;
            double cell = (width - 2 * pad - gap * (group.Length - 1)) / group.Length;
            double height = group.Max(p => PortHeight(p[0],cell));
            for (int i = 0; i < group.Length; i++)
            {
                double x = pad + i * (cell + gap);
                boxes[group[i][0]] = new Rect(x, start, cell, height);
                anchors[group[i][0]] = new Point(x + cell / 2, side == "top" ? 0 : start + height + pad);
            }
            return height + gap;
        }
        y += Horizontal("top", y);
        // The title grid reserves a separate 20px glyph column and 4px margins.
        double titleHeight = Math.Max(TextHeight(CardTitle(node), width - 2 * pad - 28 - (HasInlineText(node) || HasEditableNumber(node) ? 26 : 0), 14, true),
            TextHeight("■", 20, 14, true)) + 8;
        var title = new Rect(pad, y, width - 2 * pad, titleHeight);
        y += titleHeight + gap;
        double summaryHeight = TextHeight(CardSummary(node), width - 2 * pad, 11) + 4;
        var summary = new Rect(pad, y, width - 2 * pad, summaryHeight);
        y += summaryHeight + gap;
        var left = ports.Where(p => p[1] == "left").ToArray();
        var right = ports.Where(p => p[1] == "right").ToArray();
        double column = (width - 2 * pad - gap) / 2;
        for (int i = 0; i < Math.Max(left.Length, right.Length); i++)
        {
            double height = 0;
            if (i < left.Length) height = PortHeight(left[i][0],column);
            if (i < right.Length) height = Math.Max(height, PortHeight(right[i][0],column));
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

    /// <summary>Find a bounded, non-overlapping insertion slot using actual existing card bounds.</summary>
    private GraphPosition FindFreePosition(double preferredX,double preferredY,double width,double height)
    {
        const double gap=24, limit=100000;
        var existing=_draft.Document.Nodes.Select(node=>
        {
            var layout=_nodeLayouts.GetValueOrDefault(node.Id);
            return new Rect(node.Position.X,node.Position.Y,layout?.Width??NodeWidth(node.NodeTypeId,node.Id),
                layout?.Height??NodeHeight(node.NodeTypeId,node.Id));
        }).ToArray();
        double x=Math.Clamp(preferredX,-limit,limit),y=Math.Clamp(preferredY,-limit,limit);
        bool Clear(double candidateX,double candidateY) => existing.All(rect=>
            candidateX>=rect.Right+gap || candidateX+width+gap<=rect.X ||
            candidateY>=rect.Bottom+gap || candidateY+height+gap<=rect.Y);
        if(Clear(x,y))return new() {X=x,Y=y};
        var blockers=existing.Where(rect=>x<rect.Right+gap && x+width+gap>rect.X).ToArray();
        // Sweep across each intersecting interval at most once in either direction.
        double down=y,up=y;
        foreach(var rect in blockers.OrderBy(rect=>rect.Y))
            if(down<rect.Bottom+gap && down+height+gap>rect.Y)down=rect.Bottom+gap;
        foreach(var rect in blockers.OrderByDescending(rect=>rect.Bottom))
            if(up<rect.Bottom+gap && up+height+gap>rect.Y)up=rect.Y-height-gap;
        if(down<=limit && Clear(x,down))return new(){X=x,Y=down};
        if(up>=-limit && Clear(x,up))return new(){X=x,Y=up};
        double right=existing.Max(rect=>rect.Right)+gap,left=existing.Min(rect=>rect.X)-width-gap;
        if(right<=limit && Clear(right,y))return new(){X=right,Y=y};
        if(left>=-limit && Clear(left,y))return new(){X=left,Y=y};
        throw new InvalidOperationException(T("GraphPlacementUnavailable"));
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
        for (int i = 0; i < ports.Length; i++) PlacePortControl(content.Children[i + 2], layout.Ports[ports[i].Id]);
        ApplyOverviewTitle(content,layout);
        return layout.Height;
    }

    /// <summary>Combine the title and summary space at overview zoom. Port anchors and authored sizes stay fixed.</summary>
    private void ApplyOverviewTitle(Canvas content, CardLayout layout)
    {
        if (content.Children[0] is not Border { Child: Grid title } header ||
            title.Children[1] is not TextBlock label) return;
        bool overview = _zoom < .7;
        content.Children[1].IsVisible = !overview;
        if (title.Children.Count > 2) title.Children[2].IsVisible = !overview;
        var area = overview ? new Rect(layout.Title.X, layout.Title.Y, layout.Title.Width,
            layout.Summary.Bottom-layout.Title.Y) : layout.Title;
        PlaceControl(header,area);
        label.FontSize = overview ? Math.Clamp(12 / _zoom, 17, 29) : 14;
        label.MaxLines = overview ? Math.Max(1,(int)((area.Height-8)/(label.FontSize*1.35))) : 0;
        label.TextTrimming = overview ? TextTrimming.CharacterEllipsis : TextTrimming.None;
        label.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
        title.Children[0].VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center;
    }

    /// <summary>Position a control within the card's measured layout.</summary>
    private static void PlaceControl(Control control, Rect rect)
    {
        control.Width = rect.Width; control.Height = rect.Height;
        Canvas.SetLeft(control, rect.X); Canvas.SetTop(control, rect.Y);
    }
}
