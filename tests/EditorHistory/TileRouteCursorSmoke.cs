using ProjectForge.GameSdk;

/// <summary>Portable checks for a copied, observation-driven waypoint cursor independent of scene/physics state.</summary>
internal static class TileRouteCursorSmoke
{
    internal static void Run()
    {
        TileNavigationCell[] path=[new(-1,0),new(-1,-1),new(0,-1),new(1,-1),new(1,0)];
        var info=new TileNavigationInfo(TileNavigationStatus.Found,32,path.Length,8);
        if(!TileRouteCursor2D.TryCreate(path,info,out var created)||created is null)
            throw new Exception("Valid path cursor");
        var cursor=created;path[1]=new(999,999);
        var pose=new Transform2D(-32,0,45,2,1);
        if(cursor.Count!=5||cursor.ReachedCount!=0||cursor.NextWaypoint?.Cell!=new TileNavigationCell(-1,0))
            throw new Exception("Initial route cursor");
        if(cursor.TryPlanStep(pose,0,out var rejected,out _)||rejected!=pose||cursor.ReachedCount!=0||
            cursor.TryPlanStep(pose with{X=1000},20,out _,out _))
            throw new Exception("Invalid route observations consumed a waypoint");
        if(!cursor.TryPlanStep(pose,10,out var proposed,out var done)||done||proposed.X!=-32||proposed.Y!=-10||
            proposed.RotationDegrees!=45||proposed.ScaleX!=2||cursor.ReachedCount!=1)
            throw new Exception("Distance-bounded waypoint proposal");
        // Requesting the same step again without applying it cannot skip the waypoint.
        if(!cursor.TryPlanStep(pose,10,out var retry,out done)||retry!=proposed||done||cursor.ReachedCount!=1)
            throw new Exception("Unapplied move consumed waypoint");
        pose=proposed;
        if(!cursor.TryPlanStep(pose,1000,out proposed,out done)||done||proposed.X!=-32||proposed.Y!=-32||cursor.ReachedCount!=1)
            throw new Exception("Overshoot or skipped corner");
        pose=proposed;
        if(!cursor.TryPlanStep(pose,1000,out proposed,out done)||done||proposed.X!=0||proposed.Y!=-32||cursor.ReachedCount!=2)
            throw new Exception("Copied route lost cardinal waypoints");
        pose=proposed;
        if(!cursor.TryPlanStep(pose,1000,out proposed,out done)||done||proposed.X!=32||proposed.Y!=-32)
            throw new Exception("Third waypoint");
        pose=proposed;
        if(!cursor.TryPlanStep(pose,1000,out proposed,out done)||done||proposed.X!=32||proposed.Y!=0||cursor.IsComplete)
            throw new Exception("Unobserved final move marked complete");
        pose=proposed;
        if(!cursor.TryPlanStep(pose,1000,out proposed,out done)||!done||!cursor.IsComplete||proposed!=pose||cursor.NextWaypoint is not null)
            throw new Exception("Observed final waypoint");
        cursor.Reset();if(cursor.IsComplete||cursor.ReachedCount!=0||cursor.NextWaypoint?.Cell!=new TileNavigationCell(-1,0))
            throw new Exception("Route reset");
        var singleton=new[]{new TileNavigationCell(0,0)};
        if(!TileRouteCursor2D.TryCreate(singleton,info with{RequiredCount=1},out var one)||one is null||
            !one.TryPlanStep(new(1,0,0,1,1),2,out var first,out done)||done||first.X!=0||
            !one.TryPlanStep(first,2,out _,out done)||!done)
            throw new Exception("One-cell route");
        foreach(var malformed in new TileNavigationCell[][]{[],[new(0,0),new(1,1)],[new(0,0),new(1,0),new(0,0)],[new(int.MaxValue,0)]})
        {
            if(TileRouteCursor2D.TryCreate(malformed,info with{RequiredCount=malformed.Length},out var invalid)||invalid is not null)
                throw new Exception("Malformed path cursor");
        }
        if(TileRouteCursor2D.TryCreate(singleton,info with{RequiredCount=2},out _)||
            TileRouteCursor2D.TryCreate(singleton,info with{RequiredCount=1,Status=TileNavigationStatus.Unreachable},out _)||
            TileRouteCursor2D.TryCreate(singleton,info with{RequiredCount=1,CellSize=0},out _))
            throw new Exception("Malformed route metadata");
        Console.WriteLine("Tile route cursor: copied waypoints, observed progress, no overshoot, no corner skipping, signed cells PASS");
    }
}
