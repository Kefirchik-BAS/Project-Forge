using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>One authored object origin and its exact selection identity; not a collision or visual outline.</summary>
internal sealed record SceneOverviewPoint(Guid Id,string Name,Point Origin,bool Hidden,bool Locked,bool Enabled,bool Collider,bool Player,bool Camera);
internal sealed record SceneOverviewTileRegion(Rect Bounds,int Count,int Solid);
internal sealed record SceneOverviewChoice(Point Center,Guid? SelectId,Guid[]? SelectIds=null,Rect? FitBounds=null,ViewportBookmark? Bookmark=null);
internal sealed record SceneOverviewSnapshot(SceneOverviewPoint[] Points,SceneOverviewTileRegion[] Tiles,Rect World,Rect Viewport);

/// <summary>Project the current scene without decoding sprites or changing its entity or tile history.</summary>
internal static class SceneOverviewPlan
{
    internal static SceneOverviewSnapshot Build(ForgeSceneManifest scene,IReadOnlySet<Guid> hidden,IReadOnlySet<Guid> locked,Rect viewport)
    {
        var player=ScenePlayer.Read(scene).Id;var camera=SceneCamera.Read(scene).Target;
        var points=scene.Entities.Select(e=>
        {
            var pose=ForgeSceneTransform2D.Read(e);
            return new SceneOverviewPoint(e.Id,e.Name,new Point(pose.PositionX,pose.PositionY),hidden.Contains(e.Id),locked.Contains(e.Id),
                e.Enabled,SceneBox2D.Read(e).HasValue,e.Id==player,e.Id==camera);
        }).Where(p=>double.IsFinite(p.Origin.X)&&double.IsFinite(p.Origin.Y)).ToArray();
        var tileMap=SceneTileMap.Read(scene);
        // Summaries preserve occupied bounds and counts. Coarsen highly dispersed maps so drawing stays bounded.
        const int maximumRegions=2048;
        int span=SceneTileMap.ChunkSize;
        IGrouping<(int X,int Y),TileCell>[] groups;
        do
        {
            int size=span;
            groups=tileMap.Cells.GroupBy(c=>(X:(int)Math.Floor((double)c.X/size),Y:(int)Math.Floor((double)c.Y/size))).ToArray();
            span*=2;
        }while(groups.Length>maximumRegions);
        var regions=groups.Select(group=>
        {
            var cells=group.ToArray();var bounds=cells.Select(tileMap.BoundsOf).ToArray();
            double left=bounds.Min(b=>b.Left),top=bounds.Min(b=>b.Top),right=bounds.Max(b=>b.Right),bottom=bounds.Max(b=>b.Bottom);
            return new SceneOverviewTileRegion(new Rect(left,top,right-left,bottom-top),cells.Length,cells.Count(c=>c.Solid));
        }).ToArray();
        var positions=points.Select(p=>p.Origin).Concat(regions.SelectMany(r=>new[]{r.Bounds.TopLeft,r.Bounds.BottomRight})).ToArray();
        Rect world;
        if(positions.Length==0)world=viewport;
        else
        {
            double left=positions.Min(p=>p.X)-64,top=positions.Min(p=>p.Y)-64,right=positions.Max(p=>p.X)+64,bottom=positions.Max(p=>p.Y)+64;
            world=new Rect(left,top,right-left,bottom-top);
        }
        if(!double.IsFinite(world.X)||!double.IsFinite(world.Y)||!double.IsFinite(world.Width)||!double.IsFinite(world.Height)||world.Width<=0||world.Height<=0)
            world=new Rect(-64,-64,128,128);
        return new(points,regions,world,viewport);
    }
}

/// <summary>Reversible world-to-map transform used for painting and hit-testing.</summary>
internal readonly record struct SceneOverviewProjection(Rect World,Rect Area,double Scale)
{
    /// <summary>Fit whole content with a fixed screen margin and independent aspect ratio.</summary>
    internal static SceneOverviewProjection Fit(Rect world,Size size)
    {
        double scale=Math.Min(Math.Max(1,size.Width-24)/world.Width,Math.Max(1,size.Height-24)/world.Height);
        return new(world,new Rect((size.Width-world.Width*scale)/2,(size.Height-world.Height*scale)/2,world.Width*scale,world.Height*scale),scale);
    }
    /// <summary>Project an authored world origin into the map's drawable rectangle.</summary>
    internal Point ToMap(Point p)=>new(Area.X+(p.X-World.X)*Scale,Area.Y+(p.Y-World.Y)*Scale);
    /// <summary>Project a world-space extent with the same scale used for object origins.</summary>
    internal Rect ToMap(Rect r)=>new(ToMap(r.TopLeft),new Size(r.Width*Scale,r.Height*Scale));
    /// <summary>Reject clicks in letterbox padding and invert the map projection otherwise.</summary>
    internal Point? ToWorld(Point p)=>Area.Contains(p)?new Point(World.X+(p.X-Area.X)/Scale,World.Y+(p.Y-Area.Y)/Scale):null;
}

/// <summary>Map the tile regions, object origins, current view and explicitly reviewed destination.</summary>
internal sealed class SceneOverviewMap:Control
{
    private static readonly IBrush TileSolid=Brush.Parse("#475867"),TileVisual=Brush.Parse("#314858"),ViewFill=Brush.Parse("#1650C8DE"),
        Muted=Brush.Parse("#78818E"),PlayerColor=Brush.Parse("#78D6A4"),CameraColor=Brush.Parse("#BBA5F2"),
        ColliderColor=Brush.Parse("#FFC879"),ObjectColor=Brush.Parse("#DCE5F0");
    private static readonly Pen TileEdge=new(Brush.Parse("#647C8E"),.7),ViewEdge=new(Brush.Parse("#68D6E7"),1.5),
        SelectionEdge=new(Brush.Parse("#72DBF0"),2),TargetEdge=new(ColliderColor,2);
    private readonly SceneOverviewSnapshot _snapshot;
    private SceneOverviewPoint[] _points=[];
    private HashSet<Guid> _regionIds=[];
    private Rect? _region,_draftRegion;
    private IPointer? _dragPointer;private Point? _dragStart;private SceneOverviewProjection _dragProjection;
    private bool _regionMode;
    internal bool RegionMode
    {
        get=>_regionMode;
        set{if(_regionMode==value)return;_regionMode=value;CancelDrag();}
    }
    private Guid? _selected;
    private Point? _target;
    internal Action<Point,Guid?>? Chosen;
    internal Action<Rect>? RegionChosen;
    internal SceneOverviewMap(SceneOverviewSnapshot snapshot){_snapshot=snapshot;ClipToBounds=true;MinHeight=160;}
    internal SceneOverviewProjection Projection=>SceneOverviewProjection.Fit(_snapshot.World,Bounds.Size);
    /// <summary>Replace only the filtered presentation and pending destination.</summary>
    internal void Update(SceneOverviewPoint[] points,Guid? selected,Point? target,Rect? region=null,Guid[]? regionIds=null)
    {_points=points;_selected=selected;_target=target;_region=region;_regionIds=(regionIds??[]).ToHashSet();InvalidateVisual();}
    /// <summary>Draw bounded tile regions, origins, current view and pending destination without image decodes.</summary>
    public override void Render(DrawingContext context)
    {
        base.Render(context);context.DrawRectangle(Brush.Parse("#171C25"),null,new Rect(Bounds.Size));
        if(Bounds.Width<24||Bounds.Height<24)return;
        var map=Projection;
        context.DrawRectangle(Brush.Parse("#202A38"),new Pen(Brush.Parse("#495669"),1),map.Area);
        using var clip=context.PushClip(map.Area);
        foreach(var region in _snapshot.Tiles)
        {
            var rect=map.ToMap(region.Bounds);
            context.DrawRectangle(region.Solid>0?TileSolid:TileVisual,TileEdge,rect);
        }
        var view=map.ToMap(_snapshot.Viewport);
        context.DrawRectangle(ViewFill,ViewEdge,view);
        if((_draftRegion??_region) is {} reviewedRegion)
            context.DrawRectangle(Brush.Parse("#30FFC879"),TargetEdge,map.ToMap(reviewedRegion));
        foreach(var p in _points)
        {
            var position=map.ToMap(p.Origin);bool selected=p.Id==_selected||_regionIds.Contains(p.Id);
            IBrush brush=p.Hidden||!p.Enabled?Muted:p.Player?PlayerColor:p.Camera?CameraColor:p.Collider?ColliderColor:ObjectColor;
            context.DrawEllipse(brush,selected?SelectionEdge:null,position,selected?6:3,selected?6:3);
        }
        if(_target is {} target)
        {
            var p=map.ToMap(target);var pen=TargetEdge;
            context.DrawLine(pen,new Point(p.X-8,p.Y),new Point(p.X+8,p.Y));
            context.DrawLine(pen,new Point(p.X,p.Y-8),new Point(p.X,p.Y+8));
        }
    }
    /// <summary>A click chooses the nearest shown origin, or an exact free point inside the map.</summary>
    internal void Choose(Point screen)
    {
        var map=Projection;
        if(map.ToWorld(screen) is not {} world)return;
        var nearest=_points.Select(p=>
        {
            var delta=map.ToMap(p.Origin)-screen;
            return (Point:p,Distance:delta.X*delta.X+delta.Y*delta.Y);
        }).Where(item=>item.Distance<=81).OrderBy(item=>item.Distance).FirstOrDefault();
        if(nearest.Point is {} selected)Chosen?.Invoke(selected.Origin,selected.Id);
        else Chosen?.Invoke(world,null);
    }
    /// <summary>Convert a dragged map rectangle to an exact bounded world region.</summary>
    private static Rect? GetRegion(SceneOverviewProjection map,Point start,Point end)
    {
        if(map.ToWorld(start) is not {} a)return null;
        end=new Point(Math.Clamp(end.X,map.Area.Left,map.Area.Right),Math.Clamp(end.Y,map.Area.Top,map.Area.Bottom));
        if(Math.Abs(end.X-start.X)<3||Math.Abs(end.Y-start.Y)<3)return null;
        var b=new Point(map.World.X+(end.X-map.Area.X)/map.Scale,map.World.Y+(end.Y-map.Area.Y)/map.Scale);
        return new Rect(Math.Min(a.X,b.X),Math.Min(a.Y,b.Y),Math.Abs(a.X-b.X),Math.Abs(a.Y-b.Y));
    }
    /// <summary>Choose the same region that pointer release reviews; no scene data is edited.</summary>
    internal void ChooseRegion(Point start,Point end)
    {if(RegionMode&&GetRegion(Projection,start,end) is {} region)RegionChosen?.Invoke(region);}
    /// <summary>Cancel a transient drag without modifying the already reviewed region.</summary>
    private void CancelDrag()
    {
        var pointer=_dragPointer;_dragPointer=null;_dragStart=null;_draftRegion=null;
        if(pointer?.Captured==this)pointer.Capture(null);InvalidateVisual();
    }
    /// <summary>Point mode is ordinary navigation; region mode captures only a map-local drag.</summary>
    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)return;
        var point=e.GetPosition(this);
        if(!RegionMode){Choose(point);e.Handled=true;return;}
        if(Projection.ToWorld(point) is null)return;
        CancelDrag();_dragStart=point;_dragProjection=Projection;_dragPointer=e.Pointer;e.Pointer.Capture(this);e.Handled=true;
    }
    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);
        if(_dragStart is not {} start||e.Pointer!=_dragPointer)return;
        if(Projection!=_dragProjection){CancelDrag();return;}
        _draftRegion=GetRegion(_dragProjection,start,e.GetPosition(this));InvalidateVisual();e.Handled=true;
    }
    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if(_dragStart is not {} start||e.Pointer!=_dragPointer)return;
        var end=e.GetPosition(this);bool valid=Projection==_dragProjection;
        CancelDrag();if(valid)ChooseRegion(start,end);e.Handled=true;
    }
    protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
    {base.OnPointerCaptureLost(e);CancelDrag();}

}

/// <summary>Inspect the whole 2D scene; choose navigation only, never unhide, unlock or edit objects.</summary>
internal sealed class SceneOverviewWindow:Window
{
    private readonly SceneOverviewSnapshot _snapshot;
    private readonly SceneOverviewMap _map;
    private readonly TextBox _search=new(){Name="SceneOverviewSearch",MaxLength=256};
    private readonly ComboBox _filter=new(){Name="SceneOverviewFilter",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly ListBox _list=new(){Name="SceneOverviewObjects"};
    private readonly TextBlock _count=new(){Name="SceneOverviewCount",TextWrapping=TextWrapping.Wrap,FontSize=11};
    private readonly TextBlock _destination=new(){Name="SceneOverviewDestination",TextWrapping=TextWrapping.Wrap};
    private readonly CheckBox _regionMode=new(){Name="SceneOverviewRegionMode",IsChecked=false};
    private const int RegionSelectionLimit=256;
    private readonly Button _fit=new(){Name="SceneOverviewFit",IsEnabled=false,MinWidth=128};
    private readonly Button _move=new(){Name="SceneOverviewMove",IsEnabled=false};
    private readonly Button _select=new(){Name="SceneOverviewSelect",IsEnabled=false};
    private SceneOverviewPoint[] _visible=[];
    private Point? _target;
    private Guid? _id;
    private Rect? _region;
    private Guid[] _regionIds=[];
    private string _shownQuery="";
    private int _shownFilter;
    private bool _refreshing;
    private static string T(string key)=>EditorLocalization.Get(key);
    internal SceneOverviewWindow(SceneOverviewSnapshot snapshot,Guid? selected,ViewportBookmark[]? bookmarks=null,bool bookmarksUnavailable=false)
    {
        _snapshot=snapshot;_map=new(snapshot){Name="SceneOverviewMap"};Title=T("SceneOverviewTitle");
        Width=1000;Height=690;MinWidth=720;MinHeight=490;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search.PlaceholderText=T("SceneOverviewSearchHint");
        _filter.ItemsSource=new[]{"SceneOverviewAll","SceneOverviewVisible","SceneOverviewHidden","SceneOverviewDisabled","SceneOverviewColliders"}.Select(T).ToArray();
        _filter.SelectedIndex=0;
        _list.ItemTemplate=new FuncDataTemplate<SceneOverviewPoint>((p,_)=>
        {
            if(p is null)return null;
            return new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=p.Name,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold},
                new TextBlock{Text=EditorLocalization.Format("SceneOverviewPosition",p.Origin.X,p.Origin.Y)+" · "+State(p),FontSize=11,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=p.Id.ToString("D"),FontSize=10,Opacity=.7,TextWrapping=TextWrapping.Wrap}}};
        });
        // Coordinates are independent from object filters and remain drafts until their explicit navigation command.
        var cx=new TextBox{Name="SceneOverviewExactX",Text=snapshot.Viewport.Center.X.ToString("0.########",CultureInfo.InvariantCulture),MaxLength=24};
        var cy=new TextBox{Name="SceneOverviewExactY",Text=snapshot.Viewport.Center.Y.ToString("0.########",CultureInfo.InvariantCulture),MaxLength=24};
        var exact=new Button{Name="SceneOverviewExactGo",Content=T("SceneOverviewExactGo")};
        var exactStatus=new TextBlock{Name="SceneOverviewExactStatus",TextWrapping=TextWrapping.Wrap,FontSize=11};
        bool TryExact(out Point point)
        {
            point=default;
            bool Parse(string? input,out double number)=>double.TryParse(input?.Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&
                double.IsFinite(number)&&Math.Abs(number)<=ViewportBookmarkStore.MaxCenter;
            if(!Parse(cx.Text,out var x)||!Parse(cy.Text,out var y))return false;
            point=new Point(x,y);return true;
        }
        void ReviewExact()
        {
            exact.IsEnabled=TryExact(out var point);
            exactStatus.Text=exact.IsEnabled?(snapshot.World.Contains(point)?T("SceneOverviewExactHint"):T("SceneOverviewExactOutside")):T("SceneOverviewExactInvalid");
        }
        cx.TextChanged+=(_,_)=>ReviewExact();cy.TextChanged+=(_,_)=>ReviewExact();
        exact.Click+=(_,_)=>{if(TryExact(out var point))Close(new SceneOverviewChoice(point,null));};
        var coordinateRow=new Grid{ColumnDefinitions=new("Auto,*,Auto,*"),ColumnSpacing=5};
        coordinateRow.Children.Add(new TextBlock{Text="X",VerticalAlignment=VerticalAlignment.Center});
        Grid.SetColumn(cx,1);coordinateRow.Children.Add(cx);
        var ylabel=new TextBlock{Text="Y",VerticalAlignment=VerticalAlignment.Center};Grid.SetColumn(ylabel,2);coordinateRow.Children.Add(ylabel);
        Grid.SetColumn(cy,3);coordinateRow.Children.Add(cy);
        var bookmarkRows=bookmarks??[];
        var bookmarkList=new ComboBox{Name="SceneOverviewBookmarks",ItemsSource=bookmarkRows,HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=bookmarkRows.Length>0?0:-1};
        var bookmarkGo=new Button{Name="SceneOverviewBookmarkGo",Content=T("ViewportBookmarkGo")};
        var bookmarkInfo=new TextBlock{Name="SceneOverviewBookmarkInfo",TextWrapping=TextWrapping.Wrap,FontSize=11};
        void ReviewBookmark()
        {
            bookmarkGo.IsEnabled=bookmarkList.SelectedItem is ViewportBookmark b&&bookmarkRows.Contains(b);
            bookmarkInfo.Text=bookmarkList.SelectedItem is ViewportBookmark view?EditorLocalization.Format("ViewportBookmarkPosition",view.CenterX,view.CenterY,view.Zoom*100):
                T(bookmarksUnavailable?"ViewportBookmarkInvalid":"ViewportBookmarkEmpty");
        }
        bookmarkList.SelectionChanged+=(_,_)=>ReviewBookmark();
        bookmarkGo.Click+=(_,_)=>{if(bookmarkList.SelectedItem is ViewportBookmark b&&bookmarkRows.Contains(b))
            Close(new SceneOverviewChoice(new Point(b.CenterX,b.CenterY),null,Bookmark:b));};
        var navigation=new Expander{Name="SceneOverviewExactNavigation",Header=T("SceneOverviewExactNavigation"),
            IsExpanded=false,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch,
            Content=new StackPanel{Spacing=5,Children={coordinateRow,exactStatus,exact,
                new TextBlock{Text=T("SceneOverviewSavedViews"),FontWeight=FontWeight.SemiBold},bookmarkList,bookmarkInfo,bookmarkGo}}};
        ReviewExact();ReviewBookmark();
        var objects=new Grid{RowDefinitions=new("Auto,Auto,Auto,*,Auto"),RowSpacing=5,Children={_search}};
        Grid.SetRow(_filter,1);objects.Children.Add(_filter);Grid.SetRow(navigation,2);objects.Children.Add(navigation);
        Grid.SetRow(_list,3);objects.Children.Add(_list);Grid.SetRow(_count,4);objects.Children.Add(_count);
        var mapBody=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=6};
        _regionMode.Content=T("SceneOverviewRegionMode");
        ToolTip.SetTip(_regionMode,T("SceneOverviewRegionHelp"));
        mapBody.Children.Add(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=T("SceneOverviewLegend")+(snapshot.World.Intersects(snapshot.Viewport)?"":"\n"+T("SceneOverviewOutsideView")),FontSize=11,TextWrapping=TextWrapping.Wrap},
            _regionMode}});
        Grid.SetRow(_map,1);mapBody.Children.Add(_map);Grid.SetRow(_destination,2);mapBody.Children.Add(_destination);
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("326,6,*"),RowSpacing=8,ColumnSpacing=6};
        var help=new TextBlock{Text=T("SceneOverviewHelp"),TextWrapping=TextWrapping.Wrap};Grid.SetColumnSpan(help,3);root.Children.Add(help);
        var left=StudioDialog.Section(T("SceneOverviewObjectsTitle"),objects);Grid.SetRow(left,1);root.Children.Add(left);
        StudioDialog.Divider(root,1,1,"SceneOverviewDivider");
        var right=StudioDialog.Section(T("SceneOverviewMapTitle"),mapBody);Grid.SetRow(right,1);Grid.SetColumn(right,2);root.Children.Add(right);
        _fit.Content=T("SceneOverviewFitScene");ToolTip.SetTip(_fit,T("SceneOverviewFitHelp"));
        _move.Content=T("SceneOverviewMove");_move.Classes.Add("primary");_select.Content=T("SceneOverviewSelect");
        var cancel=new Button{Name="SceneOverviewCancel",Content=T("Cancel"),IsCancel=true};
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,_fit,_select,_move}};
        Grid.SetColumnSpan(footer,3);Grid.SetRow(footer,2);root.Children.Add(footer);Content=root;
        _search.TextChanged+=(_,_)=>Filter();_filter.SelectionChanged+=(_,_)=>Filter();
        _list.SelectionChanged+=(_,_)=>{
            if(_refreshing||_list.SelectedItem is not SceneOverviewPoint p)return;
            if(_regionMode.IsChecked==true)
            {
                _regionMode.IsChecked=false;_refreshing=true;
                try{_list.SelectedItem=p;}finally{_refreshing=false;}
            }
            SetTarget(p.Origin,p.Id);
        };
        _map.Chosen=(point,id)=>{_refreshing=true;try{_list.SelectedItem=id.HasValue?_visible.FirstOrDefault(p=>p.Id==id):null;}finally{_refreshing=false;}SetTarget(point,id);};
        _regionMode.IsCheckedChanged+=(_,_)=>{
            _map.RegionMode=_regionMode.IsChecked==true;
            _region=null;_regionIds=[];_target=null;_id=null;_refreshing=true;
            try{_list.SelectedItem=null;}finally{_refreshing=false;}RefreshTarget();
        };
        _map.RegionChosen=region=>{
            _region=region;_target=region.Center;_id=null;_refreshing=true;
            try{_list.SelectedItem=null;}finally{_refreshing=false;}
            ReviewRegion();RefreshTarget();
        };
        bool CurrentFilter()=>_shownQuery==(_search.Text?.Trim()??"")&&_shownFilter==_filter.SelectedIndex;
        cancel.Click+=(_,_)=>Close(null);
        _fit.Click+=(_,_)=>{
            if(!CurrentFilter()){Filter();return;}
            var bounds=_region??_snapshot.World;
            Close(new SceneOverviewChoice(bounds.Center,null,FitBounds:bounds));
        };
        _move.Click+=(_,_)=>{if(!CurrentFilter()){Filter();return;}if(_target is {} point)Close(new SceneOverviewChoice(point,null));};
        _select.Click+=(_,_)=>{
            if(!CurrentFilter()){Filter();return;}
            if(_target is not {} point)return;
            if(_region.HasValue&&_regionIds.Length is >=1 and <=RegionSelectionLimit)Close(new SceneOverviewChoice(point,null,_regionIds.ToArray()));
            else if(_id is {} id&&_visible.Any(p=>p.Id==id))Close(new SceneOverviewChoice(point,id));
        };
        Filter();
        if(selected is {} chosen&&_visible.FirstOrDefault(p=>p.Id==chosen) is {} item)_list.SelectedItem=item;
    }
    /// <summary>Combine state indicators without hiding overlapping states such as locked and disabled.</summary>
    private static string State(SceneOverviewPoint p)
    {
        var states=new List<string>();
        if(p.Hidden)states.Add(T("SceneOverviewHidden"));if(p.Locked)states.Add(T("SceneOverviewLocked"));
        if(!p.Enabled)states.Add(T("SceneOverviewDisabled"));if(p.Collider)states.Add(T("SceneOverviewCollider"));
        if(p.Player)states.Add(T("SceneOverviewPlayer"));if(p.Camera)states.Add(T("SceneOverviewCamera"));
        return states.Count==0?T("SceneOverviewNormal"):string.Join(" · ",states);
    }
    /// <summary>Search exact IDs or names and filter the displayed points; total map extent stays fixed.</summary>
    private void Filter()
    {
        string query=_search.Text?.Trim()??"";_shownQuery=query;_shownFilter=_filter.SelectedIndex;
        _visible=_snapshot.Points.Where(p=>(query.Length==0||p.Name.Contains(query,StringComparison.CurrentCultureIgnoreCase)||p.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase))&&
            (_filter.SelectedIndex switch{1=>p.Enabled&&!p.Hidden,2=>p.Hidden,3=>!p.Enabled,4=>p.Collider,_=>true})).ToArray();
        _refreshing=true;
        try{_list.ItemsSource=_visible;_list.SelectedItem=_id is {} id?_visible.FirstOrDefault(p=>p.Id==id):null;}
        finally{_refreshing=false;}
        if(_id.HasValue&&_list.SelectedItem is null){_target=null;_id=null;}
        _count.Text=EditorLocalization.Format("SceneOverviewCount",_visible.Length,_snapshot.Points.Length,_snapshot.Tiles.Sum(r=>r.Count));
        ReviewRegion();RefreshTarget();
    }
    /// <summary>Store a pending destination and optional precise identity in the dialog only.</summary>
    private void SetTarget(Point point,Guid? id)
    {_target=point;_id=id;_region=null;_regionIds=[];RefreshTarget();}
    /// <summary>Only shown exact origins inside the reviewed region become candidate selection IDs.</summary>
    private void ReviewRegion()
    {_regionIds=_region is {} area?_visible.Where(p=>area.Contains(p.Origin)).Select(p=>p.Id).ToArray():[];}
    /// <summary>Synchronize explicit navigation buttons and the crosshair with the valid pending choice.</summary>
    private void RefreshTarget()
    {
        var item=_id is {} id?_visible.FirstOrDefault(p=>p.Id==id):null;
        _move.IsEnabled=_target.HasValue;
        _fit.IsEnabled=true;_fit.Content=T(_region.HasValue?"SceneOverviewFitRegion":"SceneOverviewFitScene");
        _select.IsEnabled=_target.HasValue&&(_region.HasValue?_regionIds.Length is >=1 and <=RegionSelectionLimit:item is not null);
        _select.Content=_region.HasValue?EditorLocalization.Format("SceneOverviewSelectRegion",_regionIds.Length):T("SceneOverviewSelect");
        if(_region is {} region)
        {
            var selectedIds=_regionIds.ToHashSet();
            int protectedCount=_visible.Count(p=>selectedIds.Contains(p.Id)&&(p.Hidden||p.Locked));
            _destination.Text=EditorLocalization.Format("SceneOverviewRegionDetails",region.Width,region.Height,region.Center.X,region.Center.Y,_regionIds.Length,protectedCount)+
                (_regionIds.Length>RegionSelectionLimit?" · "+T("SceneOverviewRegionLimit"):"");
        }
        else _destination.Text=_target is {} p?EditorLocalization.Format("SceneOverviewTarget",p.X,p.Y)+(item is null?"":" · "+item.Name):
            T(_regionMode.IsChecked==true?"SceneOverviewRegionHelp":"SceneOverviewNoTarget");
        _map.Update(_visible,_id,_target,_region,_regionIds);
    }
}
