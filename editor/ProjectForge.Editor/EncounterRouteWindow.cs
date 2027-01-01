using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.ManagedRuntime;

namespace ProjectForge.Editor;

/// <summary>Immutable route draft. An empty route restores the original straight-line patrol.</summary>
internal sealed record EncounterRouteChoice(string Route,bool PingPong);

/// <summary>Local route editor; accepting the window only changes the inspector draft, never the scene.</summary>
internal sealed class EncounterRouteWindow : Window
{
    private readonly double _originX,_originY;
    private readonly List<EncounterPatrolPoint> _points=[];
    private readonly ListBox _list=new(){Name="EncounterRoutePoints",MinHeight=128};
    private readonly TextBox _x=new(){Name="EncounterRouteX",MaxLength=5,Width=86};
    private readonly TextBox _y=new(){Name="EncounterRouteY",MaxLength=5,Width=86};
    private readonly ComboBox _mode;
    private readonly ComboBox _zoom;
    private readonly TextBlock _status=new(){Name="EncounterRouteStatus",TextWrapping=TextWrapping.Wrap};
    private readonly Button _add,_update,_remove,_up,_down,_apply;
    private readonly RouteSurface _surface;
    private bool _refreshing;

    internal EncounterRouteWindow(ForgeTransform2D origin,string route,bool pingPong,double fallbackDistance)
    {
        if(!double.IsFinite(origin.PositionX)||!double.IsFinite(origin.PositionY)||
            !double.IsFinite(fallbackDistance)||fallbackDistance is <1 or >500)
            throw new ArgumentOutOfRangeException(nameof(origin));
        _originX=origin.PositionX;_originY=origin.PositionY;
        if(route.Length>0)
        {
            if(!EncounterPatrolRoute.TryParse(route,out var points))throw new InvalidDataException(T("DecorRouteInvalid"));
            _points.AddRange(points);
        }
        else _points.Add(new((int)Math.Clamp(Math.Round(fallbackDistance),1,500),0));
        Title=T("DecorRouteTitle");Width=850;Height=590;MinWidth=650;MinHeight=480;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _mode=new ComboBox{Name="EncounterRouteMode",ItemsSource=new[]{T("DecorRouteLoop"),T("DecorRoutePingPong")},SelectedIndex=route.Length==0||pingPong?1:0};
        _zoom=new ComboBox{Name="EncounterRouteZoom",ItemsSource=new[]{"±125","±250","±500"},SelectedIndex=InitialZoom()};
        _surface=new RouteSurface(this){Name="EncounterRouteSurface",MinWidth=270,MinHeight=270,ClipToBounds=true};
        _add=ActionButton("EncounterRouteAdd","DecorRouteAdd",()=>EditPoint(false));
        _update=ActionButton("EncounterRouteUpdate","DecorRouteUpdate",()=>EditPoint(true));
        _remove=ActionButton("EncounterRouteRemove","DecorRouteRemove",()=>Remove());
        _up=ActionButton("EncounterRouteUp","DecorRouteUp",()=>Reorder(-1));
        _down=ActionButton("EncounterRouteDown","DecorRouteDown",()=>Reorder(1));
        _apply=ActionButton("EncounterRouteApply","DecorRouteUse",()=>Accept());
        var header=new StackPanel{Spacing=5,Children={
            new TextBlock{Text=T("DecorRouteTitle"),FontSize=19,FontWeight=FontWeight.SemiBold},
            new TextBlock{Text=T("DecorRouteHint"),TextWrapping=TextWrapping.Wrap}}};
        var toolbar=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={
            new TextBlock{Text=T("DecorRouteMode"),VerticalAlignment=VerticalAlignment.Center},_mode,
            new TextBlock{Text=T("DecorRouteScale"),VerticalAlignment=VerticalAlignment.Center},_zoom}};
        var coordinates=new StackPanel{Orientation=Orientation.Horizontal,Spacing=5,Children={
            new TextBlock{Text="X",VerticalAlignment=VerticalAlignment.Center},_x,
            new TextBlock{Text="Y",VerticalAlignment=VerticalAlignment.Center},_y}};
        var editActions=new WrapPanel{Orientation=Orientation.Horizontal,Children={_add,_update,_remove,ActionButton("EncounterRouteResetInput","DecorRouteResetInput",LoadSelection)}};
        var orderActions=new WrapPanel{Orientation=Orientation.Horizontal,Children={_up,_down}};
        var left=new StackPanel{Spacing=7,Children={
            new TextBlock{Text=T("DecorRouteOrigin"),TextWrapping=TextWrapping.Wrap},_list,coordinates,editActions,orderActions,
            new TextBlock{Text=T("DecorRouteLimit"),TextWrapping=TextWrapping.Wrap},_status}};
        var split=new Grid{ColumnDefinitions=new("280,*"),ColumnSpacing=12};
        var scroll=new ScrollViewer{Content=left,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        split.Children.Add(scroll);Grid.SetColumn(_surface,1);split.Children.Add(_surface);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={
            ActionButton("EncounterRouteStraight","DecorRouteStraight",()=>Close(new EncounterRouteChoice("",false))),
            ActionButton("EncounterRouteCancel","Cancel",()=>Close(null)),_apply}};
        var grid=new Grid{Margin=new Thickness(14),RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(header);Grid.SetRow(toolbar,1);grid.Children.Add(toolbar);
        Grid.SetRow(split,2);grid.Children.Add(split);Grid.SetRow(actions,3);grid.Children.Add(actions);
        Content=grid;
        _list.SelectionChanged+=(_,_)=>{if(!_refreshing)LoadSelection();};
        _x.TextChanged+=(_,_)=>{if(!_refreshing)UpdateCommands();};
        _y.TextChanged+=(_,_)=>{if(!_refreshing)UpdateCommands();};
        _mode.SelectionChanged+=(_,_)=>_surface.InvalidateVisual();
        _zoom.SelectionChanged+=(_,_)=>_surface.InvalidateVisual();
        Refresh(0);
    }

    private static string T(string key)=>EditorLocalization.Get(key);
    private static Button ActionButton(string name,string key,Action action)
    {
        var b=new Button{Name=name,Content=T(key),Margin=new Thickness(2)};
        b.Click+=(_,_)=>action();return b;
    }
    private int InitialZoom()
    {
        double largest=_points.Select(p=>Math.Max(Math.Abs(p.X),Math.Abs(p.Y))).DefaultIfEmpty(0).Max();
        return largest<=120?0:largest<=240?1:2;
    }
    private double Radius=>_zoom.SelectedIndex switch{0=>125,1=>250,_=>500};
    private bool PingPong=>_mode.SelectedIndex==1;
    private EncounterPatrolPoint? InputPoint()
    {
        if(!int.TryParse(_x.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out int x)||
            !int.TryParse(_y.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out int y))return null;
        return new(x,y);
    }
    private static string Encode(IEnumerable<EncounterPatrolPoint> points)=>string.Join(";",points.Select(p=>
        FormattableString.Invariant($"{p.X},{p.Y}")));
    private static bool Valid(IReadOnlyList<EncounterPatrolPoint> points)=>
        EncounterPatrolRoute.TryParse(Encode(points),out _);
    private List<EncounterPatrolPoint>? Edited(bool replace)
    {
        if(InputPoint() is not {} point)return null;
        var candidate=_points.ToList();
        if(replace)
        {
            int index=_list.SelectedIndex;if(index<0||index>=candidate.Count)return null;
            candidate[index]=point;
        }
        else{if(candidate.Count>=8)return null;candidate.Add(point);}
        return Valid(candidate)?candidate:null;
    }
    private List<EncounterPatrolPoint>? Reordered(int delta)
    {
        int i=_list.SelectedIndex,j=i+delta;
        if(i<0||j<0||i>=_points.Count||j>=_points.Count)return null;
        var copy=_points.ToList();(copy[i],copy[j])=(copy[j],copy[i]);return Valid(copy)?copy:null;
    }
    private void EditPoint(bool replace)
    {
        if(Edited(replace) is not {} updated)return;
        int target=replace?_list.SelectedIndex:updated.Count-1;
        Replace(updated,target);
    }
    private void Remove()
    {
        int index=_list.SelectedIndex;if(index<0||index>=_points.Count||_points.Count<=1)return;
        var copy=_points.ToList();copy.RemoveAt(index);if(!Valid(copy))return;
        Replace(copy,Math.Min(index,copy.Count-1));
    }
    private void Reorder(int delta)
    {
        if(Reordered(delta) is {} next)Replace(next,_list.SelectedIndex+delta);
    }
    private void Replace(List<EncounterPatrolPoint> points,int selection)
    {
        _points.Clear();_points.AddRange(points);
        if(InitialZoom()>_zoom.SelectedIndex)_zoom.SelectedIndex=InitialZoom();
        Refresh(selection);
    }
    private void Refresh(int selection)
    {
        _refreshing=true;
        _list.ItemsSource=_points.Select((p,i)=>EditorLocalization.Format("DecorRoutePoint",i+1,p.X,p.Y)).ToArray();
        _list.SelectedIndex=Math.Clamp(selection,0,_points.Count-1);
        _refreshing=false;LoadSelection();
    }
    private void LoadSelection()
    {
        _refreshing=true;
        if(_list.SelectedIndex>=0&&_list.SelectedIndex<_points.Count)
        {
            var p=_points[_list.SelectedIndex];
            _x.Text=p.X.ToString(CultureInfo.CurrentCulture);_y.Text=p.Y.ToString(CultureInfo.CurrentCulture);
        }
        _refreshing=false;UpdateCommands();
    }
    private bool Clipped(EncounterPatrolPoint p)=>_originX+p.X is <-10000 or >10000||_originY+p.Y is <-10000 or >10000;
    private Point Actual(EncounterPatrolPoint p)=>new(Math.Clamp(_originX+p.X,-10000,10000)-_originX,
        Math.Clamp(_originY+p.Y,-10000,10000)-_originY);
    private bool CanRemove()
    {
        int i=_list.SelectedIndex;
        if(i<0||i>=_points.Count||_points.Count<=1)return false;
        var copy=_points.ToList();copy.RemoveAt(i);return Valid(copy);
    }
    private void UpdateCommands()
    {
        _add.IsEnabled=Edited(false) is not null;
        _update.IsEnabled=Edited(true) is not null;
        _remove.IsEnabled=CanRemove();_up.IsEnabled=Reordered(-1) is not null;_down.IsEnabled=Reordered(1) is not null;
        bool dirty=_list.SelectedIndex>=0&&_list.SelectedIndex<_points.Count&&InputPoint()!=_points[_list.SelectedIndex];
        _apply.IsEnabled=Valid(_points)&&!dirty;
        _status.Text=EditorLocalization.Format("DecorRouteCount",_points.Count)+
            (dirty?"\n"+T("DecorRoutePending"):"")+
            (_points.Any(Clipped)?"\n"+T("DecorRouteClipped"):"");
        _surface.InvalidateVisual();
    }
    private void Accept()
    {
        if(_apply.IsEnabled&&Valid(_points))Close(new EncounterRouteChoice(Encode(_points),PingPong));
    }

    /// <summary>A click selects an existing marker or fills a new offset and commits a valid waypoint to the local draft.</summary>
    private void ClickPoint(Point screen,Size size)
    {
        var center=new Point(size.Width/2,size.Height/2);double scale=RouteSurface.Scale(size,Radius);
        if(scale<=0)return;
        for(int i=0;i<_points.Count;i++)
        {
            var p=Actual(_points[i]);var marker=new Point(center.X+p.X*scale,center.Y+p.Y*scale);
            if(Math.Abs(marker.X-screen.X)<=10&&Math.Abs(marker.Y-screen.Y)<=10){_list.SelectedIndex=i;return;}
        }
        double x=(screen.X-center.X)/scale,y=(screen.Y-center.Y)/scale;
        if(x*x+y*y>500d*500d)return;
        _x.Text=((int)Math.Round(x)).ToString(CultureInfo.CurrentCulture);
        _y.Text=((int)Math.Round(y)).ToString(CultureInfo.CurrentCulture);
        // Keep invalid coordinates as a visible draft, rather than silently clamping authored data.
        if(Edited(false) is {} next)Replace(next,next.Count-1);
    }

    private sealed class RouteSurface(EncounterRouteWindow owner):Control
    {
        private static readonly IBrush Background=Brush.Parse("#171B23");
        private static readonly IPen GridPen=new Pen(Brush.Parse("#303945"),1);
        private static readonly IPen AxisPen=new Pen(Brush.Parse("#586574"),1);
        private static readonly IPen RoutePen=new Pen(Brush.Parse("#E5AC58"),2.5);
        private static readonly IPen ReturnPen=new Pen(Brush.Parse("#80B8D7"),1.5);
        private static readonly IBrush Selected=Brush.Parse("#F4C66D");
        private static readonly IBrush Label=Brush.Parse("#E4EAF0");
        internal static double Scale(Size size,double radius)=>Math.Max(0,Math.Min(size.Width,size.Height)/2-26)/radius;
        public override void Render(DrawingContext context)
        {
            base.Render(context);context.DrawRectangle(Background,null,new Rect(Bounds.Size));
            var center=new Point(Bounds.Width/2,Bounds.Height/2);
            double radius=owner.Radius,scale=Scale(Bounds.Size,radius);
            if(scale<=0)return;
            Point Screen(Point p)=>new(center.X+p.X*scale,center.Y+p.Y*scale);
            double step=radius/5;
            for(int i=-5;i<=5;i++)
            {
                double offset=i*step;
                context.DrawLine(i==0?AxisPen:GridPen,Screen(new(offset,-radius)),Screen(new(offset,radius)));
                context.DrawLine(i==0?AxisPen:GridPen,Screen(new(-radius,offset)),Screen(new(radius,offset)));
            }
            if(radius==500)context.DrawEllipse(null,AxisPen,center,500*scale,500*scale);
            var positions=owner._points.Select(p=>Screen(owner.Actual(p))).ToArray();
            Point prev=center;
            foreach(var pos in positions){context.DrawLine(RoutePen,prev,pos);prev=pos;}
            if(!owner.PingPong&&positions.Length>0)context.DrawLine(ReturnPen,prev,center);
            context.DrawEllipse(Brushes.MediumSeaGreen,null,center,7,7);
            LabelAt(context,"0",center);
            for(int i=0;i<positions.Length;i++)
            {
                var pos=positions[i];
                context.DrawEllipse(i==owner._list.SelectedIndex?Selected:Label,null,pos,i==owner._list.SelectedIndex?7:5,i==owner._list.SelectedIndex?7:5);
                LabelAt(context,(i+1).ToString(CultureInfo.CurrentCulture),pos);
            }
        }
        private static void LabelAt(DrawingContext context,string value,Point point)=>
            context.DrawText(new FormattedText(value,CultureInfo.CurrentCulture,FlowDirection.LeftToRight,Typeface.Default,12,Label),new Point(point.X+9,point.Y-14));
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)return;
            owner.ClickPoint(e.GetPosition(this),Bounds.Size);e.Handled=true;
        }
    }
}
