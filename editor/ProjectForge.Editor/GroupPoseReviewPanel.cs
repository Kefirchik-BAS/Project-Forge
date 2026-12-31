using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Read-only comparison of exact authored 2D transforms. Positions in the chart are centers, not object bounds.</summary>
internal sealed class GroupPoseReviewPanel : Grid
{
    internal sealed record Row(Guid Id,string Name,ForgeTransform2D Before,ForgeTransform2D? After)
    {
        internal bool Changed=>After is {} pose&&Before!=pose;
    }

    private readonly TextBox _search=new(){PlaceholderText=EditorLocalization.Get("GroupGeometrySearch")};
    private readonly TextBlock _count=new(){TextWrapping=TextWrapping.Wrap,FontSize=12};
    private readonly ListBox _list;
    private readonly PoseChart _chart;
    private Row[] _rows=[];
    private bool _valid;

    internal GroupPoseReviewPanel(string prefix,(double X,double Y)? pivot=null)
    {
        RowDefinitions=new("Auto,Auto,Auto,Auto,*");RowSpacing=5;
        _search.Name=prefix+"Search";_count.Name=prefix+"Count";
        _chart=new PoseChart(pivot){Name=prefix+"Chart",Height=145,ClipToBounds=true};
        _list=new ListBox{Name=prefix+"Rows",ItemTemplate=new FuncDataTemplate<Row>((row,_)=>row is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=row.Name+" · "+row.Id.ToString("N")[..8],FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=Describe(row.Before)+(row.Changed&&row.After is {} pose?"\n→ "+Describe(pose):""),
                    TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Brush.Parse(row.Changed?"#A4D7B3":"#BDC8D8")}
            }})};
        Children.Add(_chart);
        var legend=new TextBlock{Text=EditorLocalization.Get(pivot.HasValue?"GroupPosePivotLegend":"GroupPoseLegend"),TextWrapping=TextWrapping.Wrap,FontSize=11};
        SetRow(legend,1);Children.Add(legend);SetRow(_search,2);Children.Add(_search);
        SetRow(_count,3);Children.Add(_count);SetRow(_list,4);Children.Add(_list);
        _search.TextChanged+=(_,_)=>Filter();
        _list.SelectionChanged+=(_,_)=>_chart.Select((_list.SelectedItem as Row)?.Id);
    }

    private static string N(double value)=>value.ToString("R",CultureInfo.InvariantCulture);
    private static string Describe(ForgeTransform2D pose)=>EditorLocalization.Format("GroupVariationPose",
        N(pose.PositionX),N(pose.PositionY),N(pose.RotationDegrees),N(pose.ScaleX),N(pose.ScaleY));

    /// <summary>A null plan means invalid inputs; never display a partially valid result as a committed preview.</summary>
    internal void Update(GroupTransformTarget[] targets,IReadOnlyDictionary<Guid,ForgeTransform2D>? plan)
    {
        _valid=plan is not null;
        _rows=targets.Select(t=>new Row(t.Id,t.Name,t.Pose,plan is null?null:plan.TryGetValue(t.Id,out var next)?next:t.Pose)).ToArray();
        _chart.Update(_rows);
        Filter();
    }

    private void Filter()
    {
        string query=_search.Text?.Trim()??"";
        var id=(_list.SelectedItem as Row)?.Id;
        var filtered=_rows.Where(r=>(r.Name+" "+r.Id.ToString("D")).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
        var shown=filtered.Take(512).ToArray();
        _list.ItemsSource=shown;_list.SelectedItem=shown.FirstOrDefault(r=>r.Id==id);
        _count.Text=_valid?EditorLocalization.Format("GroupPoseReviewCount",_rows.Count(r=>r.Changed),shown.Length,filtered.Length,_rows.Length):
            EditorLocalization.Get("GroupPoseInvalidReview");
    }

    /// <summary>Draw without allocating one visual per object; selection outlines one exact UUID in both states.</summary>
    private sealed class PoseChart((double X,double Y)? pivot):Control
    {
        private Row[] _rows=[];
        private Guid? _selected;
        internal void Update(Row[] rows){_rows=rows;InvalidateVisual();}
        internal void Select(Guid? id){_selected=id;InvalidateVisual();}
        public override void Render(DrawingContext dc)
        {
            base.Render(dc);
            var bounds=new Rect(Bounds.Size);dc.DrawRectangle(Brush.Parse("#191E27"),null,bounds);
            if(_rows.Length==0||bounds.Width<=35||bounds.Height<=35)return;
            double minX=double.PositiveInfinity,maxX=double.NegativeInfinity,minY=double.PositiveInfinity,maxY=double.NegativeInfinity;
            void Include(ForgeTransform2D pose)
            {
                minX=Math.Min(minX,pose.PositionX);maxX=Math.Max(maxX,pose.PositionX);
                minY=Math.Min(minY,pose.PositionY);maxY=Math.Max(maxY,pose.PositionY);
            }
            foreach(var row in _rows){Include(row.Before);if(row.After is {} after)Include(after);}
            if(pivot is {} center){minX=Math.Min(minX,center.X);maxX=Math.Max(maxX,center.X);minY=Math.Min(minY,center.Y);maxY=Math.Max(maxY,center.Y);}
            double fit=Math.Min((bounds.Width-28)/Math.Max(1,maxX-minX),(bounds.Height-28)/Math.Max(1,maxY-minY));
            Point At(double x,double y)=>new(bounds.Width/2+(x-(minX/2+maxX/2))*fit,
                bounds.Height/2+(y-(minY/2+maxY/2))*fit);
            var original=Brush.Parse("#FFC070");var proposed=Brush.Parse("#80D6BD");var outline=new Pen(Brushes.White,1.4);
            var line=new Pen(Brush.Parse("#53766B"),1);var pivotPen=new Pen(Brush.Parse("#B5BEDE"),1.2);
            var originalRay=new Pen(original,1);var proposedRay=new Pen(proposed,1);
            var originalSelected=new Pen(original,1.7);var proposedSelected=new Pen(proposed,1.7);
            void Marker(ForgeTransform2D pose,IBrush brush,IPen ray,IPen selectedRay,bool selected)
            {
                var point=At(pose.PositionX,pose.PositionY);
                dc.DrawEllipse(brush,selected?outline:null,point,selected?4:2.5,selected?4:2.5);
                double angle=Math.IEEERemainder(pose.RotationDegrees,360)*Math.PI/180;
                dc.DrawLine(selected?selectedRay:ray,point,new Point(point.X+7*Math.Cos(angle),point.Y+7*Math.Sin(angle)));
            }
            if(pivot is {} p)
            {
                var at=At(p.X,p.Y);
                dc.DrawLine(pivotPen,new Point(at.X-6,at.Y),new Point(at.X+6,at.Y));
                dc.DrawLine(pivotPen,new Point(at.X,at.Y-6),new Point(at.X,at.Y+6));
            }
            foreach(var row in _rows)
            {
                if(row.Changed&&row.After is {} next)
                    dc.DrawLine(line,At(row.Before.PositionX,row.Before.PositionY),At(next.PositionX,next.PositionY));
                Marker(row.Before,original,originalRay,originalSelected,row.Id==_selected);
                if(row.Changed&&row.After is {} pose)Marker(pose,proposed,proposedRay,proposedSelected,row.Id==_selected);
            }
        }
    }
}
