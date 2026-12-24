namespace ProjectForge.Editor;

/// <summary>Draft-only operations. Values double as localization keys.</summary>
internal enum MaskOperation
{
    CleanSpecks, FillHoles, KeepLargest, GrowShape, ShrinkShape, FlipHorizontal, FlipVertical, InvertCells
}

internal static class MaskOperations
{
    /// <summary>Reads an immutable source so every cell in one stroke uses the same neighborhood.</summary>
    internal static char[] Apply(char[] source, MaskOperation operation)
    {
        if (source.Length is not (256 or 1024 or 4096 or 16384))
            throw new ArgumentException("Unsupported mask size.", nameof(source));
        int n = (int)Math.Sqrt(source.Length);
        if (operation is MaskOperation.CleanSpecks or MaskOperation.FillHoles or MaskOperation.KeepLargest)
            return Regions(source, n, operation);
        var output = new char[source.Length];
        for (int i = 0; i < source.Length; i++)
        {
            int x = i % n, y = i / n;
            if (operation == MaskOperation.FlipHorizontal) output[i] = source[y * n + n - 1 - x];
            else if (operation == MaskOperation.FlipVertical) output[i] = source[(n - 1 - y) * n + x];
            else if (operation == MaskOperation.InvertCells) output[i] = source[i] == '1' ? '0' : '1';
            else
            {
                bool grow = operation == MaskOperation.GrowShape;
                bool solid = !grow;
                for (int j = y - 1; j <= y + 1; j++)
                for (int k = x - 1; k <= x + 1; k++)
                {
                    bool occupied = j >= 0 && k >= 0 && j < n && k < n && source[j * n + k] == '1';
                    solid = grow ? solid || occupied : solid && occupied;
                }
                output[i] = solid ? '1' : '0';
            }
        }
        return output;
    }

    /// <summary>Flood fills without recursion. Diagonal transparency stays open, solid islands share edges.</summary>
    private static char[] Regions(char[] source, int n, MaskOperation operation)
    {
        bool holes = operation == MaskOperation.FillHoles;
        bool largest = operation == MaskOperation.KeepLargest;
        var target = holes ? '0' : '1';
        var result = largest ? new string('0', source.Length).ToCharArray() : (char[])source.Clone();
        var seen = new bool[source.Length];
        var queue = new int[source.Length];
        int[] best = [];
        for (int start = 0; start < source.Length; start++)
        {
            if (seen[start] || source[start] != target) continue;
            bool boundary = false;
            queue[0] = start;
            seen[start] = true;
            int count = 1;
            for (int head = 0; head < count; head++)
            {
                int x = queue[head] % n, y = queue[head] / n;
                boundary |= x == 0 || y == 0 || x == n - 1 || y == n - 1;
                for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (!holes && dx != 0 && dy != 0) continue;
                    int col = x + dx, row = y + dy;
                    if (col < 0 || row < 0 || col >= n || row >= n) continue;
                    int next = row * n + col;
                    if (seen[next] || source[next] != target) continue;
                    seen[next] = true;
                    queue[count++] = next;
                }
            }
            if (largest)
            {
                if (count > best.Length) best = queue[..count];
            }
            else if (holes ? !boundary : count <= 3)
                for (int j = 0; j < count; j++) result[queue[j]] = holes ? '1' : '0';
        }
        foreach (var index in best) result[index] = '1';
        return result;
    }
}
