using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>One drawing surface for all cells, shared by the draft and the scene overlay.</summary>
internal sealed class MaskSurface : Control
{
    private readonly bool _draft;
    private readonly IBrush _fill;
    private readonly Pen _edge;
    private readonly Pen _grid = new(new SolidColorBrush(Color.Parse("#409EABC7")), 0.6);
    internal char[] Cells { get; set; }

    /// <summary>Receives the current mask without allocating a visual for each cell.</summary>
    internal MaskSurface(char[] cells, bool draft, bool trigger = false)
    {
        Cells = cells;
        _draft = draft;
        IsHitTestVisible = false;
        _fill = new SolidColorBrush(Color.Parse(draft ? "#883CE7C1" : trigger ? "#30FFB347" : "#2038FFD4"));
        _edge = new Pen(trigger ? Brushes.Orange : Brushes.Aquamarine, 1);
    }

    /// <summary>Fills horizontal runs and traces only exposed edges, including internal holes.</summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);
        int n = (int)Math.Sqrt(Cells.Length);
        double w = Bounds.Width / n, h = Bounds.Height / n;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            if (Cells[y * n + x] != '1') continue;
            int first = x;
            while (x + 1 < n && Cells[y * n + x + 1] == '1') x++;
            context.DrawRectangle(_fill, null, new Rect(first * w, y * h, (x + 1 - first) * w, h));
            if (_draft) continue;
            context.DrawLine(_edge, new(first * w, y * h), new(first * w, (y + 1) * h));
            context.DrawLine(_edge, new((x + 1) * w, y * h), new((x + 1) * w, (y + 1) * h));
            for (int i = first; i <= x; i++)
            {
                if (y == 0 || Cells[(y - 1) * n + i] == '0')
                    context.DrawLine(_edge, new(i * w, y * h), new((i + 1) * w, y * h));
                if (y == n - 1 || Cells[(y + 1) * n + i] == '0')
                    context.DrawLine(_edge, new(i * w, (y + 1) * h), new((i + 1) * w, (y + 1) * h));
            }
        }
        if (!_draft) return;
        for (int i = 1; i < n; i += 1)
        {
            if (w >= 6 || i % 4 == 0) context.DrawLine(_grid, new(i * w, 0), new(i * w, Bounds.Height));
            if (h >= 6 || i % 4 == 0) context.DrawLine(_grid, new(0, i * h), new(Bounds.Width, i * h));
        }
    }
}
