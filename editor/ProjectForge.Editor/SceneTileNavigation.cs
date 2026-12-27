using ProjectForge.GameSdk;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Adapter from the immutable authored map to the deterministic, bounded navigation solver.</summary>
internal static class SceneTileNavigation
{
    /// <summary>Build a bounded query around two world points. Centres are signed grid indices; ties go to the right/bottom cell.</summary>
    internal static bool TryAround(SceneTileMap map,double ax,double ay,double bx,double by,int padding,out TileNavigationQuery2D query)
    {
        query=default;
        if(padding is <0 or >16||!ValidPosition(ax)||!ValidPosition(ay)||!ValidPosition(bx)||!ValidPosition(by))return false;
        int Cell(double coordinate)=>(int)Math.Floor(coordinate/map.CellSize+0.5);
        var a=new TileNavigationCell(Cell(ax),Cell(ay));var b=new TileNavigationCell(Cell(bx),Cell(by));
        int left=Math.Min(a.X,b.X)-padding,top=Math.Min(a.Y,b.Y)-padding;
        query=new(new(left,top),Math.Max(a.X,b.X)-left+padding+1,Math.Max(a.Y,b.Y)-top+padding+1,a,b);
        if(query.IsValid)return true;
        query=default;return false;
    }

    /// <summary>Reject non-finite or out-of-world positions before integer conversion.</summary>
    private static bool ValidPosition(double value)=>double.IsFinite(value)&&Math.Abs(value)<=10000;

    internal static bool TryFind(SceneTileMap map,in TileNavigationQuery2D query,out TileNavigationCell[] cells,out TileNavigationInfo info)
    {
        cells=[];info=default;
        if(!query.IsValid)return false;
        var blocked=new bool[query.Width*query.Height];
        for(int y=0;y<query.Height;y++)for(int x=0;x<query.Width;x++)
        {
            int wx=query.Origin.X+x,wy=query.Origin.Y+y;
            blocked[y*query.Width+x]=!SceneTileMap.ValidCell(map.CellSize,wx,wy)||map.IsSolidCell(wx,wy);
        }
        var result=GridNavigation2D.Find(new(query.Origin.X,query.Origin.Y),query.Width,query.Height,blocked,
            new(query.Start.X,query.Start.Y),new(query.Goal.X,query.Goal.Y));
        cells=result.Cells.Select(c=>new TileNavigationCell(c.X,c.Y)).ToArray();
        var status=result.Status switch
        {
            GridPathStatus.Found=>TileNavigationStatus.Found,
            GridPathStatus.OutsideBounds=>TileNavigationStatus.OutsideBounds,
            GridPathStatus.BlockedStart=>TileNavigationStatus.BlockedStart,
            GridPathStatus.BlockedGoal=>TileNavigationStatus.BlockedGoal,
            _=>TileNavigationStatus.Unreachable
        };
        info=new(status,map.CellSize,cells.Length,result.Explored);
        return true;
    }
}
