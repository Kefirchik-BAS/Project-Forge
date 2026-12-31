namespace ProjectForge.Editor;

/// <summary>Two-point scene sprite placement shapes; all use one shared atomic grid commit.</summary>
internal enum SceneStampShape { Rectangle, Outline, Line, Checkerboard }

/// <summary>Exact bounded cell selection. Oversized previews carry the count but never allocate the cells.</summary>
internal sealed record GridStampPlan(int Left,int Top,int Right,int Bottom,long Count,(int X,int Y)[] Cells)
{
    internal const int Limit=GridBrushStroke.Limit;
    internal bool Exceeded=>Count>Limit;

    /// <summary>Normalize reversed corners, preserve the line direction and count before allocating.</summary>
    internal static GridStampPlan Build(SceneStampShape shape,(int X,int Y) start,(int X,int Y) end)
    {
        int left=Math.Min(start.X,end.X),right=Math.Max(start.X,end.X),top=Math.Min(start.Y,end.Y),bottom=Math.Max(start.Y,end.Y);
        long width=(long)right-left+1,height=(long)bottom-top+1;
        long area=width>long.MaxValue/height?long.MaxValue:width*height;
        long count=shape switch
        {
            SceneStampShape.Outline when width>1&&height>1=>2*(width+height)-4,
            SceneStampShape.Line=>Math.Max(width,height),
            SceneStampShape.Checkerboard=>area/2+area%2,
            SceneStampShape.Rectangle or SceneStampShape.Outline=>area,
            _=>throw new ArgumentOutOfRangeException(nameof(shape))
        };
        if(count>Limit)return new(left,top,right,bottom,count,[]);
        if(shape==SceneStampShape.Line)
        {
            var line=new GridBrushStroke();line.Extend(start);line.Extend(end);
            return new(left,top,right,bottom,count,line.Cells.ToArray());
        }
        var cells=new List<(int X,int Y)>((int)count);
        for(long y=top;y<=bottom;y++)
        for(long x=left;x<=right;x++)
        {
            if(shape==SceneStampShape.Outline&&x!=left&&x!=right&&y!=top&&y!=bottom)continue;
            // Keep the first corner included, even when the user draws in a reversed direction.
            if(shape==SceneStampShape.Checkerboard&&((x-start.X+y-start.Y)&1)!=0)continue;
            cells.Add(((int)x,(int)y));
        }
        return new(left,top,right,bottom,count,cells.ToArray());
    }
}
