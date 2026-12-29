using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal enum GraphGroupLayout
{
    Left, CenterX, Right, Top, CenterY, Bottom, EqualHorizontalGap, EqualVerticalGap
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Align or evenly space explicit cards using measured sizes and one history entry.
    /// Alignment keeps the orthogonal coordinate; spacing preserves the first and last card edges.</summary>
    internal bool LayoutGroup(IReadOnlySet<Guid> ids, IReadOnlyDictionary<Guid, (double Width, double Height)> sizes,
        GraphGroupLayout mode)
    {
        bool spaced = mode is GraphGroupLayout.EqualHorizontalGap or GraphGroupLayout.EqualVerticalGap;
        if (ids.Count < (spaced ? 3 : 2) || !Enum.IsDefined(mode))
            throw new InvalidOperationException(EditorLocalization.Get("GraphGroupLayoutSelection"));
        var selected = Document.Nodes.Where(node => ids.Contains(node.Id)).ToArray();
        if (selected.Length != ids.Count || selected.Any(node => !sizes.TryGetValue(node.Id, out var s) ||
            !double.IsFinite(s.Width) || !double.IsFinite(s.Height) || s.Width <= 0 || s.Height <= 0 ||
            !double.IsFinite(node.Position.X) || !double.IsFinite(node.Position.Y)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphGroupLayoutSelection"));
        bool horizontal = mode is GraphGroupLayout.Left or GraphGroupLayout.CenterX or GraphGroupLayout.Right or GraphGroupLayout.EqualHorizontalGap;
        double Start(GraphNode node) => horizontal ? node.Position.X : node.Position.Y;
        double Length(GraphNode node) => horizontal ? sizes[node.Id].Width : sizes[node.Id].Height;
        double min = selected.Min(Start), max = selected.Max(node => Start(node) + Length(node));
        var target = new Dictionary<Guid,double>();
        if (spaced)
        {
            // Stable ties follow authored order. Use actual dimensions, not equally spaced top-left points.
            var ordered = selected.OrderBy(Start).ToArray();
            double extent = Start(ordered[^1]) + Length(ordered[^1]) - min;
            double gap = (extent - ordered.Sum(Length)) / (ordered.Length - 1);
            if (!double.IsFinite(gap) || gap < 0)
                throw new InvalidOperationException(EditorLocalization.Get("GraphGroupLayoutNoSpace"));
            double position = min;
            for (int i = 0; i < ordered.Length; i++)
            {
                var node = ordered[i];
                target[node.Id] = i == ordered.Length - 1 ? Start(node) : position;
                position += Length(node) + gap;
            }
        }
        else
        {
            foreach (var node in selected)
                target[node.Id] = mode switch
                {
                    GraphGroupLayout.Left or GraphGroupLayout.Top => min,
                    GraphGroupLayout.CenterX or GraphGroupLayout.CenterY => min + (max - min - Length(node)) / 2,
                    _ => max - Length(node)
                };
        }
        if (target.Values.Any(value => !double.IsFinite(value) || value is < -100000 or > 100000))
            throw new InvalidOperationException(EditorLocalization.Get("GraphArrangeTooLarge"));
        var nodes = Document.Nodes.Select(node =>
        {
            if (!target.TryGetValue(node.Id, out double value) || Math.Abs(Start(node) - value) < 1e-8) return node;
            var position = horizontal ? node.Position with { X = value } : node.Position with { Y = value };
            return node with { Position = position };
        }).ToArray();
        if (nodes.SequenceEqual(Document.Nodes)) return false;
        Change(Document with { Nodes = nodes });
        return true;
    }

    /// <summary>Plan a row, column or table in graph coordinates without touching the draft.</summary>
    internal Dictionary<Guid, GraphPosition> PlanCardGrid(IReadOnlySet<Guid> ids,
        IReadOnlyDictionary<Guid, (double Width, double Height)> sizes, int columns, int gap)
    {
        var selected = Document.Nodes.Where(n => ids.Contains(n.Id)).ToArray();
        if (selected.Length != ids.Count || ids.Count < 2 || columns < 1 || columns > ids.Count ||
            gap is < 0 or > 1024 || selected.Any(n => !sizes.TryGetValue(n.Id, out var s) ||
                !double.IsFinite(s.Width) || !double.IsFinite(s.Height) || s.Width <= 0 || s.Height <= 0))
            throw new InvalidOperationException(EditorLocalization.Get("GraphGroupLayoutSelection"));
        var ordered = columns == ids.Count
            ? selected.OrderBy(n => n.Position.X).ThenBy(n => n.Position.Y).ToArray()
            : selected.OrderBy(n => n.Position.Y).ThenBy(n => n.Position.X).ToArray();
        var x = new double[columns];
        var y = new double[(ordered.Length + columns - 1) / columns];
        // Use the widest card in each column and the tallest in each row.
        for (int i = 0; i < ordered.Length; i++)
        {
            var size = sizes[ordered[i].Id];
            x[i % columns] = Math.Max(x[i % columns], size.Width);
            y[i / columns] = Math.Max(y[i / columns], size.Height);
        }
        static void SetStarts(double[] lengths, double start, int spacing)
        {
            for (int i = 0; i < lengths.Length; i++)
            {
                double next = start + lengths[i] + spacing;
                lengths[i] = start;
                start = next;
            }
        }
        SetStarts(x, selected.Min(n => n.Position.X), gap);
        SetStarts(y, selected.Min(n => n.Position.Y), gap);
        var plan = new Dictionary<Guid, GraphPosition>();
        for (int i = 0; i < ordered.Length; i++)
        {
            double left = x[i % columns], top = y[i / columns];
            if (!double.IsFinite(left) || !double.IsFinite(top) || Math.Abs(left) > 100000 || Math.Abs(top) > 100000)
                throw new InvalidOperationException(EditorLocalization.Get("GraphArrangeTooLarge"));
            plan.Add(ordered[i].Id, Position(left, top));
        }
        return plan;
    }

    /// <summary>Recompute against the current selection so a stale preview can never overwrite another edit.</summary>
    internal bool PackCards(IReadOnlySet<Guid> ids, IReadOnlyDictionary<Guid, (double Width, double Height)> sizes,
        int columns, int gap)
    {
        var plan = PlanCardGrid(ids, sizes, columns, gap);
        var nodes = Document.Nodes.Select(n => plan.TryGetValue(n.Id, out var pos) ? n with { Position = pos } : n).ToArray();
        if (nodes.SequenceEqual(Document.Nodes)) return false;
        Change(Document with { Nodes = nodes });
        return true;
    }
}
