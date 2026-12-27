namespace ProjectForge.Gameplay;

/// <summary>Signed integer cell identity, independent of rendering and physics units.</summary>
public readonly record struct NavigationCell(int X, int Y);

public enum GridPathStatus { Found, OutsideBounds, BlockedStart, BlockedGoal, Unreachable }

/// <summary>Shortest four-neighbour route including both endpoints; failures never expose a partial route.</summary>
public sealed record GridPathResult(GridPathStatus Status, NavigationCell[] Cells, int Explored);

/// <summary>Bounded deterministic uniform-cost grid search. No scene, assets, physics or external state is used.</summary>
public static class GridNavigation2D
{
    public const int MaxDimension = 128;
    public const int MaxCells = MaxDimension * MaxDimension;

    /// <summary>Find a shortest route in a caller-supplied row-major blocked mask. Ties use N, E, S, W order.</summary>
    public static GridPathResult Find(NavigationCell origin, int width, int height, ReadOnlySpan<bool> blocked,
        NavigationCell start, NavigationCell goal)
    {
        if (width is < 1 or > MaxDimension || height is < 1 or > MaxDimension ||
            (long)origin.X + width - 1 > int.MaxValue || (long)origin.Y + height - 1 > int.MaxValue ||
            blocked.Length != width * height)
            throw new ArgumentException("Navigation grid dimensions, origin or blocked mask are invalid.");
        int Index(NavigationCell cell)
        {
            long x = (long)cell.X - origin.X, y = (long)cell.Y - origin.Y;
            return x < 0 || x >= width || y < 0 || y >= height ? -1 : (int)(y * width + x);
        }
        int first = Index(start), last = Index(goal);
        if (first < 0 || last < 0) return new(GridPathStatus.OutsideBounds, [], 0);
        if (blocked[first]) return new(GridPathStatus.BlockedStart, [], 0);
        if (blocked[last]) return new(GridPathStatus.BlockedGoal, [], 0);
        if (first == last) return new(GridPathStatus.Found, [start], 1);
        int count = width * height;
        var parent = new int[count]; Array.Fill(parent, -1);
        var queue = new int[count]; int read = 0, write = 1;
        queue[0] = first; parent[first] = first;
        while (read < write && parent[last] < 0)
        {
            int current = queue[read++], x = current % width, y = current / width;
            for (int direction = 0; direction < 4; direction++)
            {
                int next = direction switch
                {
                    0 when y > 0 => current - width,
                    1 when x + 1 < width => current + 1,
                    2 when y + 1 < height => current + width,
                    3 when x > 0 => current - 1,
                    _ => -1
                };
                if (next < 0 || blocked[next] || parent[next] >= 0) continue;
                parent[next] = current;
                queue[write++] = next;
            }
        }
        if (parent[last] < 0) return new(GridPathStatus.Unreachable, [], read);
        int length = 1;
        for (int index = last; index != first; index = parent[index]) length++;
        var path = new NavigationCell[length];
        int cellIndex = last;
        for (int i = length - 1; i >= 0; i--)
        {
            path[i] = new(origin.X + cellIndex % width, origin.Y + cellIndex / width);
            cellIndex = parent[cellIndex];
        }
        return new(GridPathStatus.Found, path, read);
    }
}
