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

    internal static bool TryFind(SceneTileMap map,in TileNavigationQuery2D query,out TileNavigationCell[] cells,out TileNavigationInfo info,
        IEnumerable<WorldBox>? staticParts=null)
    {
        cells=[];info=default;
        if(!query.IsValid)return false;
        var blocked=new bool[query.Width*query.Height];
        for(int y=0;y<query.Height;y++)for(int x=0;x<query.Width;x++)
        {
            int wx=query.Origin.X+x,wy=query.Origin.Y+y;
            blocked[y*query.Width+x]=!SceneTileMap.ValidCell(map.CellSize,wx,wy)||map.IsSolidCell(wx,wy);
        }
        // Mark every cell touching a static collider part's world AABB. This deliberately
        // over-blocks rotated shapes and narrow passages: a free cell is safe for a point route,
        // including the first/last segment within that cell. Difference-grid rasterization avoids
        // a per-cell scan of every wall, while the existing solver retains all of its limits.
        if(staticParts is not null)
        {
            const int maxParts=65536;
            int width=query.Width,height=query.Height,stride=width+1,size=map.CellSize,count=0;
            var diff=new int[stride*(height+1)];
            foreach(var part in staticParts)
            {
                if(++count>maxParts)return false;
                double rx=Math.Abs(part.U.X)*part.HalfX+Math.Abs(part.V.X)*part.HalfY;
                double ry=Math.Abs(part.U.Y)*part.HalfX+Math.Abs(part.V.Y)*part.HalfY;
                double left=(part.Center.X-rx)/size-.5-query.Origin.X,right=(part.Center.X+rx)/size+.5-query.Origin.X;
                double top=(part.Center.Y-ry)/size-.5-query.Origin.Y,bottom=(part.Center.Y+ry)/size+.5-query.Origin.Y;
                if(!double.IsFinite(left)||!double.IsFinite(right)||!double.IsFinite(top)||!double.IsFinite(bottom))return false;
                if(right<0||left>width-1||bottom<0||top>height-1)continue;
                int x0=(int)Math.Ceiling(Math.Max(0,left)),x1=(int)Math.Floor(Math.Min(width-1,right));
                int y0=(int)Math.Ceiling(Math.Max(0,top)),y1=(int)Math.Floor(Math.Min(height-1,bottom));
                if(x0>x1||y0>y1)continue;
                diff[y0*stride+x0]++;diff[y0*stride+x1+1]--;
                diff[(y1+1)*stride+x0]--;diff[(y1+1)*stride+x1+1]++;
            }
            for(int y=0;y<height;y++)for(int x=0;x<width;x++)
            {
                int i=y*stride+x;
                diff[i]+=(x>0?diff[i-1]:0)+(y>0?diff[i-stride]:0)-(x>0&&y>0?diff[i-stride-1]:0);
                if(diff[i]>0)blocked[y*width+x]=true;
            }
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
