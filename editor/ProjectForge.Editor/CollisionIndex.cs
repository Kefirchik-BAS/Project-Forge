using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Static bounding volume hierarchy for the current preview's filtered obstacle pieces.</summary>
internal sealed class CollisionIndex
{
    private readonly WorldBox[] _items;
    private readonly int _first, _end;
    private readonly double _left, _top, _right, _bottom;
    private readonly CollisionIndex? _a, _b;

    /// <summary>Owns a sorted copy so authored layer order never changes.</summary>
    internal CollisionIndex(WorldBox[] items) : this(items.ToArray(), 0, items.Length) { }

    /// <summary>Splits the longest extent at its median, bounding recursion even for coincident centers.</summary>
    private CollisionIndex(WorldBox[] items, int first, int end)
    {
        _items = items;
        _first = first;
        _end = end;
        _left = _top = double.PositiveInfinity;
        _right = _bottom = double.NegativeInfinity;
        for (int i = first; i < end; i++)
        {
            var box = items[i];
            var w = Math.Abs(box.U.X) * box.HalfX + Math.Abs(box.V.X) * box.HalfY;
            var h = Math.Abs(box.U.Y) * box.HalfX + Math.Abs(box.V.Y) * box.HalfY;
            _left = Math.Min(_left, box.Center.X - w);
            _right = Math.Max(_right, box.Center.X + w);
            _top = Math.Min(_top, box.Center.Y - h);
            _bottom = Math.Max(_bottom, box.Center.Y + h);
        }
        if (end - first <= 8) return;
        bool horizontal = _right - _left >= _bottom - _top;
        Array.Sort(items, first, end - first, Comparer<WorldBox>.Create((x,y) => horizontal
            ? x.Center.X.CompareTo(y.Center.X) : x.Center.Y.CompareTo(y.Center.Y)));
        var mid = first + (end - first) / 2;
        _a = new(items, first, mid);
        _b = new(items, mid, end);
    }

    /// <summary>Checks an oriented part against the index without allocating candidate arrays.</summary>
    internal bool HasOverlap(WorldBox piece, Vector origin)
    {
        var center = piece.Center + origin;
        var r = piece.HalfX + piece.HalfY;
        if (center.X + r < _left || center.X - r > _right ||
            center.Y + r < _top || center.Y - r > _bottom) return false;
        if (_a != null && _b != null)
            return _a.HasOverlap(piece, origin) || _b.HasOverlap(piece, origin);
        for (int i = _first; i < _end; i++)
            if (piece.Overlaps(_items[i], origin)) return true;
        return false;
    }

    /// <summary>Rejects whole subtrees outside the swept bounds before testing oriented rectangles.</summary>
    internal void FindHit(WorldBox piece, Vector origin, Vector velocity, ref double time, ref Vector normal, bool positiveOverlap=false)
    {
        var center = piece.Center + origin;
        var end = center + velocity * time;
        var r = piece.HalfX + piece.HalfY + 1e-8;
        if (Math.Max(center.X, end.X) + r < _left || Math.Min(center.X, end.X) - r > _right ||
            Math.Max(center.Y, end.Y) + r < _top || Math.Min(center.Y, end.Y) - r > _bottom) return;
        if (_a != null && _b != null)
        {
            _a.FindHit(piece, origin, velocity, ref time, ref normal, positiveOverlap);
            _b.FindHit(piece, origin, velocity, ref time, ref normal, positiveOverlap);
            return;
        }
        for (int i = _first; i < _end; i++)
            if (piece.Sweep(_items[i], origin, velocity, out var hit, out var axis, positiveOverlap) && hit < time)
            {
                time = Math.Max(0, hit);
                normal = axis;
            }
    }
}
