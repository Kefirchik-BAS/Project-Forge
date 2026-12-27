using ProjectForge.GameSdk;

namespace ProjectForge.ManagedRuntime;

/// <summary>Lifecycle of a non-physical object following a single authored tile route.</summary>
public enum TileRouteTravelState
{
    /// <summary>No query has been made yet.</summary>
    Pending,
    /// <summary>A complete path is being traversed.</summary>
    Moving,
    /// <summary>The destination was observed at its cell centre.</summary>
    Arrived,
    /// <summary>No valid complete route is available; the object's pose is unchanged.</summary>
    NoRoute,
    /// <summary>The observed position or writable transform became unavailable during travel.</summary>
    Interrupted
}

/// <summary>Snapshot of the actual route cursor; contains no handles, path arrays or mutable runtime state.</summary>
public readonly record struct TileRouteTravelSnapshot(TileRouteTravelState State,TileNavigationStatus PathStatus,
    int Reached,int Count,TileNavigationCell? NextCell,bool Returning);

/// <summary>Engine-provided fixed-tick movement of a free, non-player, collider-free entity along authored tile centres.</summary>
public sealed class TileRouteDecoration : GameBehaviour
{
    private readonly TileNavigationCell _target;
    private readonly int _cellSize,_padding;
    private readonly double _speed;
    private readonly bool _roundTrip;
    private TileRouteCursor2D? _forward,_backward,_cursor;

    /// <summary>Create an immutable goal and bounded search configuration. Does not read the scene or move an entity.</summary>
    public TileRouteDecoration(TileNavigationCell target,int cellSize,int padding,double speed,bool roundTrip)
    {
        if(cellSize is <8 or >256||padding is <0 or >16||!double.IsFinite(speed)||speed is <1 or >1000)
            throw new ArgumentOutOfRangeException(nameof(speed),"Invalid tile route configuration.");
        _target=target;_cellSize=cellSize;_padding=padding;_speed=speed;_roundTrip=roundTrip;
    }

    /// <summary>Current observed travel state; a legitimate blocked path is not a script exception.</summary>
    public TileRouteTravelState State {get;private set;}

    /// <summary>Last completed navigation query status, or Unavailable when it could not be completed.</summary>
    public TileNavigationStatus PathStatus {get;private set;}

    /// <summary>Inspect confirmed progress and next cell without advancing the route or reading the world.</summary>
    public TileRouteTravelSnapshot InspectTravel()=>new(State,PathStatus,_cursor?.ReachedCount??0,_cursor?.Count??0,
        _cursor?.NextWaypoint?.Cell,_backward is not null&&ReferenceEquals(_cursor,_backward));

    /// <summary>Build a single bounded outbound route from the actual initial entity pose.</summary>
    protected override void OnStart()
    {
        State=TileRouteTravelState.NoRoute;PathStatus=TileNavigationStatus.Unavailable;
        if(!Entity.TryGet(out Transform2D pose)||!pose.IsValid)return;
        if(!ValidCell(_target)){PathStatus=TileNavigationStatus.BlockedGoal;return;}
        var start=new TileNavigationCell((int)Math.Floor(pose.X/_cellSize+.5),(int)Math.Floor(pose.Y/_cellSize+.5));
        if(!ValidCell(start)){PathStatus=TileNavigationStatus.BlockedStart;return;}
        int left=Math.Min(start.X,_target.X)-_padding,top=Math.Min(start.Y,_target.Y)-_padding;
        var query=new TileNavigationQuery2D(new(left,top),Math.Max(start.X,_target.X)-left+_padding+1,
            Math.Max(start.Y,_target.Y)-top+_padding+1,start,_target);
        if(!query.IsValid)return;
        // First query reports the exact full capacity. Completed misses require no allocation.
        bool completed=World.TryFindTilePath2D(query,Span<TileNavigationCell>.Empty,out var info);
        PathStatus=info.Status;
        if(completed||info.Status!=TileNavigationStatus.Found||info.CellSize!=_cellSize||
            info.RequiredCount is <1 or >TileNavigationQuery2D.MaxCells)return;
        var path=new TileNavigationCell[info.RequiredCount];
        if(!World.TryFindTilePath2D(query,path,out info)||info.CellSize!=_cellSize||
            !TileRouteCursor2D.TryCreate(path,info,out _forward)||_forward is null)
        {PathStatus=TileNavigationStatus.Unavailable;return;}
        if(_roundTrip&&path.Length>1)
        {
            Array.Reverse(path);
            if(!TileRouteCursor2D.TryCreate(path,info,out _backward)){PathStatus=TileNavigationStatus.Unavailable;return;}
        }
        _cursor=_forward;State=TileRouteTravelState.Moving;
    }

    /// <summary>Move only a free writable transform, one observed cardinal waypoint at a time.</summary>
    protected override void OnFixedUpdate(float fixedDeltaSeconds)
    {
        if(State!=TileRouteTravelState.Moving||_cursor is null)return;
        if(!Entity.TryGet(out Transform2D pose)||!_cursor.TryPlanStep(pose,_speed*fixedDeltaSeconds,out var next,out bool complete))
        {State=TileRouteTravelState.Interrupted;return;}
        if(complete)
        {
            if(_backward is null){State=TileRouteTravelState.Arrived;return;}
            _cursor=ReferenceEquals(_cursor,_forward)?_backward:_forward;
            _cursor!.Reset();return;
        }
        if(next!=pose&&!Entity.TrySet(next))State=TileRouteTravelState.Interrupted;
    }

    /// <summary>Cell edges must fit the authored world boundary, matching the map contract.</summary>
    private bool ValidCell(TileNavigationCell cell)=>(Math.Abs((long)cell.X)+.5)*_cellSize<=10000&&
        (Math.Abs((long)cell.Y)+.5)*_cellSize<=10000;
}
