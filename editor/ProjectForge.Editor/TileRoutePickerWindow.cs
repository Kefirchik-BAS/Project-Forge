using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

/// <summary>Read-only map picker for an object's authored goal cell. No tile or scene edit is possible here.</summary>
internal sealed class TileRoutePickerWindow : Window
{
    internal const int Columns=24,Rows=18,PixelCell=26;
    private readonly SceneTileMap _map;
    private readonly ForgeTransform2D _source;
    private readonly int _padding,_maxCell;
    private readonly ProjectBitmapCache _cache;
    private readonly PickerSurface _surface;
    private readonly TextBlock _status=new(){Name="RoutePickStatus",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _page=new(){Name="RoutePickPage",VerticalAlignment=VerticalAlignment.Center};
    private readonly Button _choose;
    private readonly TileNavigationCell _start;
    private TileNavigationCell _goal,_origin;
    private TileNavigationCell[] _path=[];
    private HashSet<TileNavigationCell> _pathCells=[];
    private TileNavigationInfo _info;

    /// <summary>Create a fixed-start route preview from the current immutable scene map and draft inspector values.</summary>
    internal TileRoutePickerWindow(SceneTileMap map,string directory,ForgeTransform2D source,TileNavigationCell initialGoal,int padding)
    {
        if(padding is <0 or >16||!double.IsFinite(source.PositionX)||!double.IsFinite(source.PositionY))
            throw new ArgumentOutOfRangeException(nameof(padding),"Invalid route picker configuration.");
        _map=map;_source=source;_padding=padding;_maxCell=(int)Math.Floor(10000d/map.CellSize-.5);
        _cache=new(directory,64L*1024*1024);
        int Cell(double v)=>(int)Math.Clamp(Math.Floor(v/map.CellSize+.5),-10000,10000);
        _start=new(Cell(source.PositionX),Cell(source.PositionY));
        _goal=SceneTileMap.ValidCell(map.CellSize,initialGoal.X,initialGoal.Y)?initialGoal:
            SceneTileMap.ValidCell(map.CellSize,_start.X,_start.Y)?_start:new(0,0);
        Title=T("RoutePickTitle");Width=760;Height=690;MinWidth=480;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _surface=new PickerSurface(this){Name="RoutePickSurface",Width=Columns*PixelCell,Height=Rows*PixelCell,
            HorizontalAlignment=HorizontalAlignment.Left,VerticalAlignment=VerticalAlignment.Top,ClipToBounds=true};
        var toolbar=new WrapPanel{Orientation=Orientation.Horizontal};
        void Add(Button button){button.Margin=new Thickness(3);toolbar.Children.Add(button);}
        Add(Button("RoutePickLeft","TileMapLeft",()=>Pan(-Columns/2,0)));
        Add(Button("RoutePickRight","TileMapRight",()=>Pan(Columns/2,0)));
        Add(Button("RoutePickUp","TileMapUp",()=>Pan(0,-Rows/2)));
        Add(Button("RoutePickDown","TileMapDown",()=>Pan(0,Rows/2)));
        Add(Button("RoutePickStart","RoutePickStart",()=>Center(_start)));
        Add(Button("RoutePickGoal","RoutePickGoal",()=>Center(_goal)));
        _page.Margin=new Thickness(6,3);toolbar.Children.Add(_page);
        var hint=new TextBlock{Text=T("RoutePickHint"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(3)};
        var header=new StackPanel{Spacing=4,Children={hint,toolbar}};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8};
        _choose=Button("RoutePickChoose","RoutePickChoose",()=>Close(_goal));
        actions.Children.Add(_choose);actions.Children.Add(Button("RoutePickCancel","Cancel",()=>Close(null)));
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new RowDefinitions("Auto,*,Auto,Auto"),RowSpacing=8};
        grid.Children.Add(header);
        var scroll=new ScrollViewer{Content=_surface,HorizontalScrollBarVisibility=ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
        Grid.SetRow(scroll,1);grid.Children.Add(scroll);
        Grid.SetRow(_status,2);grid.Children.Add(_status);
        Grid.SetRow(actions,3);grid.Children.Add(actions);
        Content=grid;
        Closed+=(_,_)=>_cache.Dispose();
        Center(_start);RefreshRoute();
    }

    /// <summary>Current draft values are exposed only as immutable copies for the inspector and tests.</summary>
    internal TileNavigationCell Goal=>_goal;
    internal TileNavigationCell PageOrigin=>_origin;
    internal TileNavigationInfo RouteInfo=>_info;

    /// <summary>Localize a label without any scene or asset lookup.</summary>
    private static string T(string key)=>EditorLocalization.Get(key);

    /// <summary>Construct an accessible named command for the fixed read-only picker.</summary>
    private static Button Button(string name,string key,Action action)
    {
        var button=new Button{Name=name,Content=T(key)};
        button.Click+=(_,_)=>action();return button;
    }

    /// <summary>Move the page without changing either the selected goal or the full route query.</summary>
    private void Pan(int dx,int dy)=>SetPage(_origin.X+dx,_origin.Y+dy);
    private void Center(TileNavigationCell cell)=>SetPage(cell.X-Columns/2,cell.Y-Rows/2);
    private void SetPage(int x,int y)
    {
        _origin=new(Math.Clamp(x,-_maxCell,_maxCell-Columns+1),Math.Clamp(y,-_maxCell,_maxCell-Rows+1));
        _page.Text=EditorLocalization.Format("RoutePickPage",_origin.X,_origin.Y,_origin.X+Columns-1,_origin.Y+Rows-1);
        _surface.InvalidateVisual();
    }

    /// <summary>Accept only a real map cell from the bounded page; choosing a blocked cell is allowed for future map edits.</summary>
    private void SelectGoal(TileNavigationCell cell)
    {
        if(!SceneTileMap.ValidCell(_map.CellSize,cell.X,cell.Y)||cell==_goal)return;
        _goal=cell;RefreshRoute();
    }

    /// <summary>Calculate the same bounded full scene query as authored movement, independent of the current view page.</summary>
    private void RefreshRoute()
    {
        _path=[];_pathCells=[];_info=default;
        if(SceneTileNavigation.TryAround(_map,_source.PositionX,_source.PositionY,
            _goal.X*_map.CellSize,_goal.Y*_map.CellSize,_padding,out var query)&&
            SceneTileNavigation.TryFind(_map,query,out var cells,out _info))
        {
            _path=cells;_pathCells=cells.ToHashSet();
        }
        string message=_info.Status==TileNavigationStatus.Found
            ?EditorLocalization.Format("RoutePickFound",Math.Max(0,_path.Length-1))
            :T(_info.Status switch
            {
                TileNavigationStatus.BlockedStart=>"ScriptRouteBlockedStart",
                TileNavigationStatus.BlockedGoal=>"ScriptRouteBlockedGoal",
                TileNavigationStatus.Unreachable=>"ScriptRouteUnreachable",
                TileNavigationStatus.OutsideBounds=>"ScriptRouteOutside",
                _=>"ScriptRouteUnavailable"
            });
        _status.Text=EditorLocalization.Format("RoutePickStatus",_start.X,_start.Y,_goal.X,_goal.Y,message);
        _choose.IsEnabled=SceneTileMap.ValidCell(_map.CellSize,_goal.X,_goal.Y);
        _surface.InvalidateVisual();
    }

    /// <summary>Read-only schematic and existing project tiles. Drawing never invokes the route solver or changes data.</summary>
    private sealed class PickerSurface(TileRoutePickerWindow owner):Control
    {
        private static readonly IBrush Background=new SolidColorBrush(Color.Parse("#171C25"));
        private static readonly IBrush Outside=new SolidColorBrush(Color.Parse("#252A31"));
        private static readonly IBrush PathTint=new SolidColorBrush(Color.Parse("#626CDABF"));
        private static readonly Pen GridPen=new(new SolidColorBrush(Color.Parse("#455263")),1);
        private static readonly Pen SolidPen=new(Brushes.IndianRed,2);
        private static readonly Pen RoutePen=new(Brushes.MediumAquamarine,3);
        private bool OnPage(TileNavigationCell c)=>c.X>=owner._origin.X&&c.X<owner._origin.X+Columns&&
            c.Y>=owner._origin.Y&&c.Y<owner._origin.Y+Rows;
        private Rect Rectangle(TileNavigationCell c)=>new((c.X-owner._origin.X)*PixelCell,(c.Y-owner._origin.Y)*PixelCell,PixelCell,PixelCell);
        private Point Center(TileNavigationCell c)=>Rectangle(c).Center;

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            context.DrawRectangle(Background,null,new Rect(Bounds.Size));
            int size=owner._map.CellSize;var origin=owner._origin;
            var world=new Rect((origin.X-.5)*size,(origin.Y-.5)*size,Columns*size,Rows*size);
            foreach(var tile in owner._map.Visible(world).OrderBy(t=>t.Layer))
            {
                var cell=new TileNavigationCell(tile.X,tile.Y);
                if(OnPage(cell))TileMapCanvas.DrawTile(context,owner._cache.Get(tile.AssetPath),Rectangle(cell),tile.Region,tile.Orientation);
            }
            for(int y=0;y<Rows;y++)for(int x=0;x<Columns;x++)
            {
                var cell=new TileNavigationCell(origin.X+x,origin.Y+y);
                var rect=Rectangle(cell);
                if(!SceneTileMap.ValidCell(size,cell.X,cell.Y))context.DrawRectangle(Outside,null,rect);
                if(owner._pathCells.Contains(cell))context.DrawRectangle(PathTint,null,rect.Deflate(2));
                context.DrawRectangle(null,GridPen,rect);
                if(owner._map.IsSolidCell(cell.X,cell.Y))context.DrawRectangle(null,SolidPen,rect.Deflate(2));
            }
            for(int i=1;i<owner._path.Length;i++)
                if(OnPage(owner._path[i-1])||OnPage(owner._path[i]))
                    context.DrawLine(RoutePen,Center(owner._path[i-1]),Center(owner._path[i]));
            if(OnPage(owner._start))
                context.DrawEllipse(owner._info.Status==TileNavigationStatus.BlockedStart?Brushes.IndianRed:Brushes.LimeGreen,null,Center(owner._start),8,8);
            if(OnPage(owner._goal))
                context.DrawEllipse(owner._info.Status==TileNavigationStatus.Found?Brushes.Gold:Brushes.IndianRed,null,Center(owner._goal),5,5);
        }

        /// <summary>Convert the left-click position to a signed tile coordinate; all other pointer actions are ignored.</summary>
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            var position=e.GetPosition(this);
            if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed||position.X<0||position.Y<0||
                position.X>=Columns*PixelCell||position.Y>=Rows*PixelCell)return;
            owner.SelectGoal(new(owner._origin.X+(int)(position.X/PixelCell),owner._origin.Y+(int)(position.Y/PixelCell)));
            e.Handled=true;
        }
    }
}
