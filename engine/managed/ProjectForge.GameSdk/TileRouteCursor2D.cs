namespace ProjectForge.GameSdk;

/// <summary>Read-only waypoint in world units, including the authored cell identity.</summary>
public readonly record struct TileNavigationWaypoint2D(TileNavigationCell Cell,double X,double Y);

/// <summary>
/// A copied, validated route with an observed-position cursor. Plans at most one cardinal segment per call.
/// It does not write an entity transform, resolve collisions, or infer that a proposed move was applied.
/// </summary>
public sealed class TileRouteCursor2D
{
    private readonly TileNavigationCell[] _cells;
    private readonly int _cellSize;
    private int _next;
    private const double ArrivalEpsilon=1e-6;

    private TileRouteCursor2D(TileNavigationCell[] cells,int cellSize)
    { _cells=cells;_cellSize=cellSize; }

    /// <summary>Number of cells in the copied path, including its initial and final cells.</summary>
    public int Count=>_cells.Length;

    /// <summary>Number of waypoints confirmed by the caller's observed positions.</summary>
    public int ReachedCount=>_next;

    /// <summary>True only after the actual reported position reaches the final waypoint.</summary>
    public bool IsComplete=>_next==_cells.Length;

    /// <summary>Current cell centre, or null once the entire route is confirmed.</summary>
    public TileNavigationWaypoint2D? NextWaypoint=>IsComplete?null:Waypoint(_cells[_next]);

    /// <summary>Reset the traversal cursor without changing the route.</summary>
    public void Reset()=>_next=0;

    /// <summary>Copy a complete successful SDK route; reject inconsistent counts, invalid centres, loops and non-cardinal hops.</summary>
    public static bool TryCreate(ReadOnlySpan<TileNavigationCell> path,in TileNavigationInfo info,out TileRouteCursor2D? cursor)
    {
        cursor=null;
        if(info.Status!=TileNavigationStatus.Found||info.CellSize is <8 or >256||
            path.Length is <1 or >TileNavigationQuery2D.MaxCells||info.RequiredCount!=path.Length)return false;
        var seen=new HashSet<TileNavigationCell>();
        for(int i=0;i<path.Length;i++)
        {
            var c=path[i];
            if((Math.Abs((long)c.X)+.5)*info.CellSize>10000||
                (Math.Abs((long)c.Y)+.5)*info.CellSize>10000||!seen.Add(c))return false;
            if(i>0&&Math.Abs((long)c.X-path[i-1].X)+Math.Abs((long)c.Y-path[i-1].Y)!=1)return false;
        }
        cursor=new(path.ToArray(),info.CellSize);
        return true;
    }

    /// <summary>
    /// Plan a transform preserving rotation and scale, moving no farther than maxDistance.
    /// The observed centre must be in the current or preceding path cell. A failed or unapplied
    /// movement never consumes its target. After the last observed centre, complete is true and the pose is unchanged.
    /// </summary>
    public bool TryPlanStep(in Transform2D observed,double maxDistance,out Transform2D proposed,out bool complete)
    {
        proposed=observed;complete=false;
        if(!observed.IsValid||!double.IsFinite(maxDistance)||maxDistance<=0)return false;
        var cell=new TileNavigationCell((int)Math.Floor(observed.X/_cellSize+.5),(int)Math.Floor(observed.Y/_cellSize+.5));
        if(IsComplete)
        {
            if(cell!=_cells[^1])return false;
            complete=true;return true;
        }
        if(cell!=_cells[_next]&&(_next==0||cell!=_cells[_next-1]))return false;
        var target=Waypoint(_cells[_next]);
        double dx=target.X-observed.X,dy=target.Y-observed.Y;
        double distance=Math.Sqrt(dx*dx+dy*dy);
        // Consume only an already observed centre, never a merely proposed position.
        if(distance<=ArrivalEpsilon)
        {
            _next++;
            if(IsComplete){complete=true;return true;}
            target=Waypoint(_cells[_next]);
            dx=target.X-observed.X;dy=target.Y-observed.Y;
            distance=Math.Sqrt(dx*dx+dy*dy);
        }
        double fraction=Math.Min(1,maxDistance/distance);
        proposed=observed with{X=fraction==1?target.X:observed.X+dx*fraction,
            Y=fraction==1?target.Y:observed.Y+dy*fraction};
        return true;
    }

    /// <summary>Convert a validated signed tile coordinate to its exact centre.</summary>
    private TileNavigationWaypoint2D Waypoint(TileNavigationCell cell)=>
        new(cell,(double)cell.X*_cellSize,(double)cell.Y*_cellSize);
}
