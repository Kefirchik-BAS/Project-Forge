using ProjectForge.Gameplay;

internal static class GridNavigationSmoke
{
    /// <summary>Check signed coordinates, deterministic shortest routes, strict bounds, blocked endpoints and no diagonal shortcuts.</summary>
    internal static void Run()
    {
        var origin=new NavigationCell(-2,-2);
        var blocked=new bool[25];
        blocked[2*5+2]=true;
        var start=new NavigationCell(-1,0);var goal=new NavigationCell(1,0);
        var expected=new NavigationCell[]{start,new(-1,-1),new(0,-1),new(1,-1),goal};
        var route=GridNavigation2D.Find(origin,5,5,blocked,start,goal);
        if(route.Status!=GridPathStatus.Found||!route.Cells.SequenceEqual(expected)||route.Explored>25||
            !GridNavigation2D.Find(origin,5,5,blocked,start,goal).Cells.SequenceEqual(expected))
            throw new Exception("Grid navigation shortest deterministic route");
        if(GridNavigation2D.Find(origin,5,5,blocked,start,start).Cells.Single()!=start||
            GridNavigation2D.Find(origin,5,5,blocked,new(0,0),goal).Status!=GridPathStatus.BlockedStart||
            GridNavigation2D.Find(origin,5,5,blocked,start,new(0,0)).Status!=GridPathStatus.BlockedGoal||
            GridNavigation2D.Find(origin,5,5,blocked,start,new(3,0)).Status!=GridPathStatus.OutsideBounds)
            throw new Exception("Navigation endpoints");
        for(int y=0;y<5;y++)blocked[y*5+2]=true;
        var sealedRoute=GridNavigation2D.Find(origin,5,5,blocked,start,goal);
        if(sealedRoute.Status!=GridPathStatus.Unreachable||sealedRoute.Cells.Length!=0||sealedRoute.Explored!=10)
            throw new Exception("Navigation escaped bounded wall");
        var corner=GridNavigation2D.Find(new(0,0),2,2,new[]{false,true,true,false},new(0,0),new(1,1));
        if(corner.Status!=GridPathStatus.Unreachable)throw new Exception("Navigation cut diagonal corner");
        var large=GridNavigation2D.Find(new(-64,-64),128,128,new bool[GridNavigation2D.MaxCells],new(-64,-64),new(63,63));
        if(large.Cells.Length!=255||large.Cells.Zip(large.Cells.Skip(1),(a,b)=>Math.Abs(a.X-b.X)+Math.Abs(a.Y-b.Y)).Any(d=>d!=1))
            throw new Exception("Navigation maximum grid");
        var edge=GridNavigation2D.Find(new(int.MaxValue-1,int.MinValue),2,2,new bool[4],new(int.MaxValue,int.MinValue),new(int.MaxValue-1,int.MinValue+1));
        if(edge.Cells.Length!=3)throw new Exception("Navigation signed range edge");
        void Reject(Action action){try{action();throw new Exception("Invalid navigation grid accepted");}catch(ArgumentException){}}
        Reject(()=>GridNavigation2D.Find(new(int.MaxValue,0),2,2,new bool[4],new(0,0),new(0,0)));
        Reject(()=>GridNavigation2D.Find(new(0,0),129,1,new bool[129],new(0,0),new(0,0)));
        Reject(()=>GridNavigation2D.Find(new(0,0),2,2,new bool[3],new(0,0),new(0,0)));
        Console.WriteLine("Grid navigation 2D: shortest deterministic route, signed bounds, blocked endpoints, no diagonal corners and max grid PASS");
    }
}
