namespace ProjectForge.Editor;

/// <summary>Independent tile editing tools; brush remains a sampled freehand path.</summary>
internal enum TileMapPaintMode { Brush, Line, Outline, Rectangle, Flood, Copy, Stamp, Route, AutoTerrain, CopyAll }

/// <summary>One pointer gesture over a fixed page; all shapes are bounded and committed atomically.</summary>
internal sealed class TileMapPaintStroke(TileMapPaintMode mode,(int X,int Y) origin,TileMapDraft draft,int layer)
{
    internal const int Limit=TileMapEditorWindow.Columns*TileMapEditorWindow.Rows;
    private readonly GridBrushStroke _brush=new();
    private (int X,int Y)? _start;
    internal IReadOnlyList<(int X,int Y)> Cells { get; private set; }=[];
    internal bool Exceeded => _brush.Exceeded;

    /// <summary>Recompute the live shape from the initial cell, or accumulate freehand samples.</summary>
    internal void Extend((int X,int Y) end)
    {
        if(mode==TileMapPaintMode.Route||!InPage(end)) return;
        bool first=_start is null;
        _start??=end;
        var start=_start.Value;
        if(mode is TileMapPaintMode.Brush or TileMapPaintMode.AutoTerrain)
        {
            _brush.Extend(end);Cells=_brush.Cells;return;
        }
        if(mode==TileMapPaintMode.Flood)
        {
            if(first) Cells=Flood(start);
            return;
        }
        if(mode==TileMapPaintMode.Line)
        {
            var line=new GridBrushStroke();line.Extend(start);line.Extend(end);
            Cells=line.Cells;return;
        }
        int left=Math.Min(start.X,end.X),right=Math.Max(start.X,end.X),
            top=Math.Min(start.Y,end.Y),bottom=Math.Max(start.Y,end.Y);
        var cells=new List<(int X,int Y)>();
        for(int y=top;y<=bottom;y++)
        for(int x=left;x<=right;x++)
            if(mode==TileMapPaintMode.Rectangle||x==left||x==right||y==top||y==bottom) cells.Add((x,y));
        Cells=cells;
    }

    /// <summary>Four-neighbor fill matches texture, source region, orientation and solidity, and cannot escape the current page or layer.</summary>
    private (int X,int Y)[] Flood((int X,int Y) start)
    {
        var match=draft.ValueAt(start,layer);
        var result=new List<(int X,int Y)>();
        var seen=new HashSet<(int X,int Y)>{start};
        var waiting=new Queue<(int X,int Y)>();
        waiting.Enqueue(start);
        while(waiting.TryDequeue(out var cell))
        {
            var tile=draft.ValueAt(cell,layer);
            if(tile?.AssetPath!=match?.AssetPath||tile?.Solid!=match?.Solid||tile?.Region!=match?.Region||tile?.Orientation!=match?.Orientation||tile?.AutoTerrain!=match?.AutoTerrain) continue;
            result.Add(cell);
            foreach(var next in new[]{(cell.X-1,cell.Y),(cell.X+1,cell.Y),(cell.X,cell.Y-1),(cell.X,cell.Y+1)})
                if(InPage(next)&&seen.Add(next)) waiting.Enqueue(next);
        }
        return result.ToArray();
    }

    /// <summary>The visible page is the explicit finite editing boundary, including signed coordinates.</summary>
    private bool InPage((int X,int Y) cell) => cell.X>=origin.X&&cell.X<(long)origin.X+TileMapEditorWindow.Columns&&
        cell.Y>=origin.Y&&cell.Y<(long)origin.Y+TileMapEditorWindow.Rows;
}
