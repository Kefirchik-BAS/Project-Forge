using ProjectForge.Editor;

internal static class GridBrushSmoke
{
    /// <summary>Verifies direction, deduplication, event gaps and the hard atomic edit bound.</summary>
    internal static void Run()
    {
        var rectangle=GridStampPlan.Build(SceneStampShape.Rectangle,(3,4),(1,2));
        var outline=GridStampPlan.Build(SceneStampShape.Outline,(3,4),(1,2));
        var checker=GridStampPlan.Build(SceneStampShape.Checkerboard,(3,4),(0,2));
        var line=GridStampPlan.Build(SceneStampShape.Line,(3,4),(1,2));
        if(rectangle.Count!=9||rectangle.Cells.Length!=9||outline.Count!=8||outline.Cells.Contains((2,3))||
            checker.Count!=6||checker.Cells.Length!=6||!checker.Cells.Contains((3,4))||
            line.Count!=3||!line.Cells.SequenceEqual(new[]{(3,4),(2,3),(1,2)}))
            throw new Exception("Two-point stamp cells or counts differ from the selected shape.");
        var tooLarge=GridStampPlan.Build(SceneStampShape.Rectangle,(int.MinValue,int.MinValue),(int.MaxValue,int.MaxValue));
        var largeLine=GridStampPlan.Build(SceneStampShape.Line,(0,0),(256,0));
        var exactLine=GridStampPlan.Build(SceneStampShape.Line,(0,0),(255,0));
        var thinOutline=GridStampPlan.Build(SceneStampShape.Outline,(int.MaxValue,2),(int.MaxValue,4));
        if(!tooLarge.Exceeded||tooLarge.Cells.Length!=0||!largeLine.Exceeded||largeLine.Cells.Length!=0||
            exactLine.Exceeded||exactLine.Cells.Length!=256||thinOutline.Count!=3||thinOutline.Cells.Length!=3)
            throw new Exception("Two-point stamp bounds or atomic limit failed.");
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
