using ProjectForge.Editor;

internal static class GridBrushSmoke
{
    /// <summary>Verifies direction, deduplication, event gaps and the hard atomic edit bound.</summary>
    internal static void Run()
    {
        var stroke = new GridBrushStroke();
        stroke.Extend((-2, -2));
        stroke.Extend((2, 2));
        if (!stroke.Cells.SequenceEqual(new[] { (-2, -2), (-1, -1), (0, 0), (1, 1), (2, 2) }))
            throw new Exception("Grid brush diagonal gap");
        stroke.Extend((-2, -2));
        if (stroke.Cells.Count != 5) throw new Exception("Grid brush retraced duplicates");
        stroke.Extend((-2, 1));
        if (!stroke.Cells.Skip(5).SequenceEqual(new[] { (-2, -1), (-2, 0), (-2, 1) }))
            throw new Exception("Grid brush vertical ordering");
        var bounded = new GridBrushStroke();
        bounded.Extend((0, 0));
        bounded.Extend((255, 0));
        if (bounded.Exceeded || bounded.Cells.Count != GridBrushStroke.Limit)
            throw new Exception("Grid brush exact limit");
        bounded.Extend((0, 0));
        if (bounded.Exceeded) throw new Exception("Grid brush retrace limit");
        bounded.Extend((-1, 0));
        bounded.Extend((int.MaxValue, int.MinValue));
        if (!bounded.Exceeded || bounded.Cells.Count != GridBrushStroke.Limit)
            throw new Exception("Grid brush overflow must stop");
        var extreme = new GridBrushStroke();
        extreme.Extend((int.MinValue, int.MaxValue));
        extreme.Extend((int.MaxValue, int.MinValue));
        if (!extreme.Exceeded || extreme.Cells.Count != GridBrushStroke.Limit)
            throw new Exception("Grid brush overflow arithmetic");
    }
}
