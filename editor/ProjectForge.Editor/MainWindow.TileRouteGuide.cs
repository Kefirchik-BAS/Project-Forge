using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

/// <summary>One straight world-space run; a long cardinal corridor need not allocate one visual per cell.</summary>
internal readonly record struct TileRouteGuideSegment(Point From,Point To);

/// <summary>Immutable authoring-only navigation result shared by status and viewport rendering.</summary>
internal sealed record TileRouteGuideData(Point Start,Point Goal,TileNavigationStatus Status,int Steps,
    IReadOnlyList<TileRouteGuideSegment> Segments);

/// <summary>Single noninteractive viewport overlay; only visible straight runs and endpoint markers are painted.</summary>
internal sealed class TileRouteGuideCanvas(TileRouteGuideData data,Point offset,double zoom):Control
{
    private static readonly Pen PathPen=new(Brushes.MediumAquamarine,2.5);
    private static readonly Pen EndpointPen=new(Brushes.Black,1.5);
    internal TileRouteGuideData Data=>data;

    /// <summary>Project world coordinates using the editor camera, keeping stroke widths independent of zoom.</summary>
    private Point Screen(Point p)=>new(Bounds.Width/2+offset.X+p.X*zoom,Bounds.Height/2+offset.Y+p.Y*zoom);

    /// <summary>Reject straight runs wholly outside the viewport before passing them to the drawing context.</summary>
    private bool Visible(Point a,Point b)=>Math.Max(a.X,b.X)>=-8&&Math.Min(a.X,b.X)<=Bounds.Width+8&&
        Math.Max(a.Y,b.Y)>=-8&&Math.Min(a.Y,b.Y)<=Bounds.Height+8;

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        foreach(var run in data.Segments)
        {
            var a=Screen(run.From);var b=Screen(run.To);
            if(Visible(a,b))context.DrawLine(PathPen,a,b);
        }
        var start=Screen(data.Start);var goal=Screen(data.Goal);
        if(Visible(start,start))context.DrawEllipse(data.Status==TileNavigationStatus.BlockedStart?Brushes.IndianRed:Brushes.LimeGreen,
            EndpointPen,start,8,8);
        if(Visible(goal,goal))context.DrawEllipse(data.Status==TileNavigationStatus.Found?Brushes.Gold:Brushes.IndianRed,
            EndpointPen,goal,5,5);
    }
}

public partial class MainWindow
{
    private readonly record struct RouteGuideKey(SceneTileMap Map,Guid Entity,double X,double Y,int GoalX,int GoalY,int Padding);
    private RouteGuideKey? _routeGuideKey;
    private TileRouteGuideData? _routeGuideData;

    /// <summary>Use the exact authored map, selected identity, source position and query fields as a single-entry cache key.</summary>
    private TileRouteGuideData GetTileRouteGuide(ForgeSceneEntity entity,SceneTileMap map,SceneDecorBehaviour route)
    {
        var pose=ForgeSceneTransform2D.Read(entity);
        var key=new RouteGuideKey(map,entity.Id,pose.PositionX,pose.PositionY,route.TargetCellX,route.TargetCellY,route.Padding);
        if(_routeGuideKey==key&&_routeGuideData is not null)return _routeGuideData;
        var start=new Point(pose.PositionX,pose.PositionY);
        var goal=new Point((double)route.TargetCellX*map.CellSize,(double)route.TargetCellY*map.CellSize);
        var runs=new List<TileRouteGuideSegment>();
        var status=TileNavigationStatus.Unavailable;int steps=0;
        if(SceneTileNavigation.TryAround(map,start.X,start.Y,goal.X,goal.Y,route.Padding,out var query)&&
            SceneTileNavigation.TryFind(map,query,out var cells,out var info))
        {
            status=info.Status;
            if(status==TileNavigationStatus.Found&&cells.Length>0)
            {
                steps=cells.Length-1;
                Point World(TileNavigationCell c)=>new((double)c.X*map.CellSize,(double)c.Y*map.CellSize);
                var first=World(cells[0]);
                if(start!=first)runs.Add(new(start,first));
                if(cells.Length>1)
                {
                    var runStart=cells[0];var previous=cells[1];
                    var direction=(previous.X-runStart.X,previous.Y-runStart.Y);
                    for(int i=2;i<cells.Length;i++)
                    {
                        var next=cells[i];var nextDirection=(next.X-previous.X,next.Y-previous.Y);
                        if(nextDirection!=direction)
                        {
                            runs.Add(new(World(runStart),World(previous)));
                            runStart=previous;direction=nextDirection;
                        }
                        previous=next;
                    }
                    runs.Add(new(World(runStart),World(previous)));
                }
            }
        }
        _routeGuideKey=key;
        return _routeGuideData=new(start,goal,status,steps,Array.AsReadOnly(runs.ToArray()));
    }

    /// <summary>Show only the applied route of a visible, collider-free selected object. Hide during interactive drag.</summary>
    private void DrawTileRouteGuide(ForgeSceneEntity entity,SceneTileMap map)
    {
        if(DecorTileRouteGuide.IsChecked!=true||_dragEntityId.HasValue||_hiddenObjects.Contains(entity.Id)||
            SceneBox2D.Read(entity) is not null||ScenePlayer.Read(_currentScene).Id==entity.Id||
            SceneDecorBehaviour.Read(entity) is not {Mode:"tile_route"} route)return;
        var guide=GetTileRouteGuide(entity,map,route);
        SceneCanvas.Children.Add(new TileRouteGuideCanvas(guide,_cameraOffset,_cameraZoom)
        {
            Name="TileRouteViewportGuide",Width=SceneCanvas.Bounds.Width,Height=SceneCanvas.Bounds.Height,
            IsHitTestVisible=false,ClipToBounds=true
        });
    }

    /// <summary>Toggle this editor-only overlay without saving or changing the authored scene.</summary>
    private void OnDecorTileRouteGuideClick(object? sender,RoutedEventArgs args)=>RenderScene();
}
