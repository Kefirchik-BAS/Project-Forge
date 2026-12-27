using ProjectForge.GameSdk;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Adapter from the immutable authored map to the deterministic, bounded navigation solver.</summary>
internal static class SceneTileNavigation
{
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
