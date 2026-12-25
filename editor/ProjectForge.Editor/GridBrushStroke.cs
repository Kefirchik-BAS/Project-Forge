namespace ProjectForge.Editor;

/// <summary>Collects unique grid cells in stroke order, connecting coalesced pointer events.</summary>
internal sealed class GridBrushStroke
{
    internal const int Limit = 256;
    private readonly List<(int X, int Y)> _cells = [];
    private readonly HashSet<(int X, int Y)> _seen = [];
    private (int X, int Y)? _last;

    internal IReadOnlyList<(int X, int Y)> Cells => _cells;
    internal bool Exceeded { get; private set; }

    /// <summary>Rasterizes an integer line; an oversized stroke becomes invalid, never partially committed.</summary>
    internal void Extend((int X, int Y) end)
    {
        if (Exceeded) return;
        var start = _last ?? end;
        long x = start.X, y = start.Y;
        var dx = Math.Abs((long)end.X - x);
        var dy = -Math.Abs((long)end.Y - y);
        var sx = x < end.X ? 1 : -1;
        var sy = y < end.Y ? 1 : -1;
        var error = dx + dy;
        while (true)
        {
            var cell = ((int)x, (int)y);
            if (!_seen.Contains(cell))
            {
                if (_cells.Count == Limit) { Exceeded = true; return; }
                _seen.Add(cell);
                _cells.Add(cell);
            }
            if (x == end.X && y == end.Y) break;
            var twice = 2 * error;
            if (twice >= dy) { error += dy; x += sx; }
            if (twice <= dx) { error += dx; y += sy; }
        }
        _last = end;
    }
}
