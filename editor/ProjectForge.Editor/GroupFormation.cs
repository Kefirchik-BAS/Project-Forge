using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

internal enum GroupFormationKind { Line, Grid, Arc }
internal enum GroupFormationOrder { Scene, X, Y, Name }
internal enum GroupFormationFacing { Preserve, Outward, Tangent }

/// <summary>Arrange existing objects only: center, spacing or radius, angle, order and optional arc facing.</summary>
internal sealed record GroupFormationRequest(GroupFormationKind Kind,GroupFormationOrder Order,GroupFormationFacing Facing,
    double X,double Y,double StepX,double StepY,int Columns,double Radius,double Angle,double Sweep);

internal sealed record GroupFormationRow(int Index,Guid Id,string Name,ForgeTransform2D Before,ForgeTransform2D? After,string? Blocked)
{
    internal bool Changed=>Blocked is null&&After is {} pose&&Before!=pose;
}
internal sealed record GroupFormationReview(GroupFormationRequest Request,GroupFormationRow[] Rows,Dictionary<Guid,ForgeTransform2D> Changes)
{
    internal bool CanApply=>Changes.Count>0&&Rows.All(row=>row.Blocked is null);
}

/// <summary>Deterministic line, grid and radial arrangements of independent scene-local object origins.</summary>
internal static class GroupFormationPlan
{
    internal static GroupFormationReview Review(GroupVariationTarget[] targets,GroupFormationRequest request)
    {
        if(targets.Length is <2 or >GroupVariationPlan.Limit||targets.Select(row=>row.Id).Distinct().Count()!=targets.Length||
            !Enum.IsDefined(request.Kind)||!Enum.IsDefined(request.Order)||!Enum.IsDefined(request.Facing)||
            !double.IsFinite(request.X)||!double.IsFinite(request.Y)||Math.Abs(request.X)>10000||Math.Abs(request.Y)>10000||
            !double.IsFinite(request.Angle)||Math.Abs(request.Angle)>360||
            (request.Kind!=GroupFormationKind.Arc&&(!double.IsFinite(request.StepX)||request.StepX is <.1 or >20000))||
            (request.Kind==GroupFormationKind.Grid&&(!double.IsFinite(request.StepY)||request.StepY is <.1 or >20000||request.Columns<1||request.Columns>targets.Length))||
            (request.Kind==GroupFormationKind.Arc&&(!double.IsFinite(request.Radius)||request.Radius is <.1 or >20000||
                !double.IsFinite(request.Sweep)||request.Sweep is <1 or >360)))
            throw new InvalidDataException(EditorLocalization.Get("GroupFormationInvalid"));
        IEnumerable<GroupVariationTarget> ordered=request.Order switch
        {
            GroupFormationOrder.X=>targets.OrderBy(e=>e.Before.PositionX).ThenBy(e=>e.Before.PositionY).ThenBy(e=>e.Id),
            GroupFormationOrder.Y=>targets.OrderBy(e=>e.Before.PositionY).ThenBy(e=>e.Before.PositionX).ThenBy(e=>e.Id),
            GroupFormationOrder.Name=>targets.OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).ThenBy(e=>e.Id),
            _=>targets
        };
        var array=ordered.ToArray();var rows=new List<GroupFormationRow>(array.Length);var changes=new Dictionary<Guid,ForgeTransform2D>();
        static double Clean(double value)=>Math.Abs(value)<1e-12?0:value;
        static (double Cos,double Sin) Direction(double degrees)=>(Clean(Math.Cos(degrees*Math.PI/180)),Clean(Math.Sin(degrees*Math.PI/180)));
        var (cos,sin)=Direction(request.Angle);
        int columns=request.Kind==GroupFormationKind.Grid?request.Columns:array.Length;
        int height=(array.Length+columns-1)/columns;
        for(int i=0;i<array.Length;i++)
        {
            var target=array[i];var before=target.Before;string? blocked=target.Blocked;ForgeTransform2D? after=null;
            if(blocked is null)
            {
                double x,y,rotation=before.RotationDegrees;
                if(request.Kind==GroupFormationKind.Arc)
                {
                    double degrees=request.Angle+request.Sweep*i/(request.Sweep==360?array.Length:array.Length-1);
                    var (cx,sy)=Direction(degrees);x=cx*request.Radius;y=sy*request.Radius;
                    if(request.Facing!=GroupFormationFacing.Preserve)rotation=degrees+(request.Facing==GroupFormationFacing.Tangent?90:0);
                }
                else
                {
                    double localX=(i%columns-(columns-1)/2d)*request.StepX;
                    double localY=request.Kind==GroupFormationKind.Grid?(i/columns-(height-1)/2d)*request.StepY:0;
                    x=localX*cos-localY*sin;y=localX*sin+localY*cos;
                }
                var pose=before with{PositionX=request.X+x,PositionY=request.Y+y,RotationDegrees=rotation};
                if(!InspectorTransformRules.IsValid(pose))blocked="GroupVariationBounds";
                else{after=pose;if(pose!=before)changes.Add(target.Id,pose);}
            }
            rows.Add(new(i+1,target.Id,target.Name,before,after,blocked));
        }
        // An incomplete formation must never be applied to only part of the selected group.
        if(rows.Any(row=>row.Blocked is not null))changes.Clear();
        return new(request,rows.ToArray(),changes);
    }
}

/// <summary>Interactive, read-only formation review, with a plan view and exact positions before commit.</summary>
internal sealed class GroupFormationWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal GroupFormationWindow(GroupVariationTarget[] targets)
    {
        Title=T("GroupFormationTitle");Width=1000;Height=690;MinWidth=720;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        ComboBox Pick(string name,string[] items)=>new(){Name=name,ItemsSource=items,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        TextBox Input(string name,double value)=>new(){Name=name,Text=value.ToString("0.########",CultureInfo.InvariantCulture),MaxLength=18};
        var kind=Pick("GroupFormationKind",[T("GroupFormationLine"),T("GroupFormationGrid"),T("GroupFormationArc")]);
        var order=Pick("GroupFormationOrder",[T("GroupFormationSceneOrder"),T("GroupFormationXOrder"),T("GroupFormationYOrder"),T("GroupFormationNameOrder")]);
        var facing=Pick("GroupFormationFacing",[T("GroupFormationPreserve"),T("GroupFormationOutward"),T("GroupFormationTangent")]);
        var cx=Input("GroupFormationX",targets.Average(row=>row.Before.PositionX));var cy=Input("GroupFormationY",targets.Average(row=>row.Before.PositionY));
        var sx=Input("GroupFormationStepX",64);var sy=Input("GroupFormationStepY",64);var cols=Input("GroupFormationColumns",Math.Min(3,targets.Length));
        var radius=Input("GroupFormationRadius",128);var angle=Input("GroupFormationAngle",0);var sweep=Input("GroupFormationSweep",360);
        var form=new StackPanel{Spacing=5};
        Control Row(string key,Control input)
        {
            var panel=new Grid{ColumnDefinitions=new("145,*"),ColumnSpacing=7};
            var label=new TextBlock{Text=T(key),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center};
            panel.Children.Add(label);Grid.SetColumn(input,1);panel.Children.Add(input);form.Children.Add(panel);return panel;
        }
        Row("GroupFormationKindLabel",kind);Row("GroupFormationOrderLabel",order);Row("GroupFormationCenterX",cx);Row("GroupFormationCenterY",cy);
        var stepX=Row("GroupFormationSpacingX",sx);var stepY=Row("GroupFormationSpacingY",sy);var columns=Row("GroupFormationColumnsLabel",cols);
        var radiusRow=Row("GroupFormationRadiusLabel",radius);Row("GroupFormationAngleLabel",angle);var sweepRow=Row("GroupFormationSweepLabel",sweep);
        var facingRow=Row("GroupFormationFacingLabel",facing);
        var center=new Button{Content=T("GroupFormationCenterReset")};form.Children.Add(center);
        var search=new TextBox{Name="GroupFormationSearch",PlaceholderText=T("StudioIdentitySearchHint"),MaxLength=180};
        var list=new ListBox{Name="GroupFormationRows"};var preview=new FormationSample{Name="GroupFormationPreview",MinHeight=130};
        var summary=new TextBlock{Name="GroupFormationSummary",TextWrapping=TextWrapping.Wrap,FontSize=12};
        var details=new TextBlock{Name="GroupFormationDetails",TextWrapping=TextWrapping.Wrap,FontSize=12};
        var apply=new Button{Name="GroupFormationApply",Content=T("GroupFormationApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupFormationCancel",Content=T("Cancel"),IsCancel=true};
        GroupFormationReview? current=null;
        string Describe(GroupFormationRow row)=>row.Blocked is {} error?T(error):row.After is {} pose?
            EditorLocalization.Format("GroupFormationPose",pose.PositionX,pose.PositionY,pose.RotationDegrees):"";
        list.ItemTemplate=new FuncDataTemplate<GroupFormationRow>((row,_)=>
        {
            if(row is null)return null;
            var caption=new TextBlock{Text=Describe(row),TextWrapping=TextWrapping.Wrap,FontSize=11};
            if(row.Blocked is not null)caption.Foreground=Brushes.Gold;
            return new StackPanel{Margin=new Thickness(3),Spacing=2,Children={
                new TextBlock{Text=row.Index+". "+row.Name+" · "+row.Id,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold},caption}};
        });
        void Select()
        {
            var row=list.SelectedItem as GroupFormationRow;preview.Selected=row?.Id;
            details.Text=row is null?"":EditorLocalization.Format("GroupFormationBefore",row.Before.PositionX,row.Before.PositionY,row.Before.RotationDegrees)+"\n"+Describe(row);
        }
        void Filter()
        {
            var all=current?.Rows??[];string query=search.Text?.Trim()??"";Guid? old=(list.SelectedItem as GroupFormationRow)?.Id;
            var rows=all.Where(r=>r.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||r.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            list.ItemsSource=rows;list.SelectedItem=rows.FirstOrDefault(r=>r.Id==old)??rows.FirstOrDefault();
            Select();
        }
        static bool Number(TextBox input,out double value)=>double.TryParse(input.Text?.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
        void Review()
        {
            var mode=(GroupFormationKind)kind.SelectedIndex;
            stepX.IsVisible=mode!=GroupFormationKind.Arc;stepY.IsVisible=columns.IsVisible=mode==GroupFormationKind.Grid;
            radiusRow.IsVisible=sweepRow.IsVisible=facingRow.IsVisible=mode==GroupFormationKind.Arc;
            current=null;apply.IsEnabled=false;summary.Text=T("GroupFormationInvalid");preview.Rows=[];Filter();
            double dx=64,dy=64,r=128,arc=360;int count=1;
            if(!Number(cx,out double x)||!Number(cy,out double y)||!Number(angle,out double degrees)||
                (mode!=GroupFormationKind.Arc&&!Number(sx,out dx))||
                (mode==GroupFormationKind.Grid&&(!Number(sy,out dy)||!int.TryParse(cols.Text,NumberStyles.None,CultureInfo.InvariantCulture,out count)))||
                (mode==GroupFormationKind.Arc&&(!Number(radius,out r)||!Number(sweep,out arc))))return;
            try
            {
                current=GroupFormationPlan.Review(targets,new(mode,(GroupFormationOrder)order.SelectedIndex,(GroupFormationFacing)facing.SelectedIndex,x,y,dx,dy,count,r,degrees,arc));
                preview.Rows=current.Rows;Filter();
                summary.Text=EditorLocalization.Format("GroupFormationCount",current.Rows.Count(row=>row.Changed),targets.Length,current.Rows.Count(row=>row.Blocked is not null));
                if(current.Rows.Any(row=>row.Blocked is not null))summary.Text+=" · "+T("GroupFormationBlocked");
                apply.IsEnabled=current.CanApply;
            }
            catch(InvalidDataException ex){summary.Text=ex.Message;}
        }
        foreach(var input in new[]{cx,cy,sx,sy,cols,radius,angle,sweep})input.TextChanged+=(_,_)=>Review();
        foreach(var picker in new[]{kind,order,facing})picker.SelectionChanged+=(_,_)=>Review();
        center.Click+=(_,_)=>{cx.Text=targets.Average(row=>row.Before.PositionX).ToString("0.########",CultureInfo.InvariantCulture);
            cy.Text=targets.Average(row=>row.Before.PositionY).ToString("0.########",CultureInfo.InvariantCulture);};
        search.TextChanged+=(_,_)=>Filter();list.SelectionChanged+=(_,_)=>Select();
        cancel.Click+=(_,_)=>Close(null);apply.Click+=(_,_)=>{if(current is {CanApply:true} approved)Close(approved);};
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("325,6,*"),RowSpacing=8,ColumnSpacing=6};
        grid.ColumnDefinitions[0].MinWidth=260;grid.ColumnDefinitions[2].MinWidth=300;
        var help=new TextBlock{Text=T("GroupFormationHelp"),TextWrapping=TextWrapping.Wrap};Grid.SetColumnSpan(help,3);grid.Children.Add(help);
        var left=StudioDialog.Section(T("GroupFormationTitle"),new ScrollViewer{Content=form});Grid.SetRow(left,1);grid.Children.Add(left);
        StudioDialog.Divider(grid,1,1,"GroupFormationDivider");
        var right=new Grid{RowDefinitions=new("Auto,1.1*,Auto,*,Auto"),RowSpacing=5,Children={summary}};
        Grid.SetRow(preview,1);right.Children.Add(preview);Grid.SetRow(search,2);right.Children.Add(search);
        Grid.SetRow(list,3);right.Children.Add(list);Grid.SetRow(details,4);right.Children.Add(details);
        var section=StudioDialog.Section(T("GroupFormationPreviewLabel"),right);Grid.SetColumn(section,2);Grid.SetRow(section,1);grid.Children.Add(section);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);grid.Children.Add(footer);Content=grid;Review();
    }

    /// <summary>Draw actual before and projected origin positions on the same fit-to-view plan.</summary>
    private sealed class FormationSample:Control
    {
        private GroupFormationRow[] _rows=[];private Guid? _selected;
        internal GroupFormationRow[] Rows{get=>_rows;set{_rows=value;InvalidateVisual();}}
        internal Guid? Selected{get=>_selected;set{_selected=value;InvalidateVisual();}}
        public override void Render(DrawingContext context)
        {
            base.Render(context);context.DrawRectangle(Brush.Parse("#171C25"),null,new Rect(Bounds.Size));
            if(_rows.Length==0||Bounds.Width<30||Bounds.Height<30)return;
            var all=_rows.SelectMany(row=>row.After is {} pose?new[]{row.Before,pose}:new[]{row.Before}).ToArray();
            double minX=all.Min(p=>p.PositionX),maxX=all.Max(p=>p.PositionX),minY=all.Min(p=>p.PositionY),maxY=all.Max(p=>p.PositionY);
            double scale=Math.Min((Bounds.Width-28)/Math.Max(1,maxX-minX),(Bounds.Height-28)/Math.Max(1,maxY-minY));
            Point At(ForgeTransform2D p)=>new(Bounds.Width/2+(p.PositionX-(minX+maxX)/2)*scale,Bounds.Height/2+(p.PositionY-(minY+maxY)/2)*scale);
            var trail=new Pen(Brush.Parse("#53606F"),1);var old=new Pen(Brush.Parse("#718094"),1.2);
            foreach(var row in _rows)
            {
                var before=At(row.Before);context.DrawLine(old,new Point(before.X-3,before.Y-3),new Point(before.X+3,before.Y+3));
                context.DrawLine(old,new Point(before.X-3,before.Y+3),new Point(before.X+3,before.Y-3));
                if(row.After is {} pose)context.DrawLine(trail,before,At(pose));
            }
            foreach(var row in _rows.Where(row=>row.After.HasValue))
            {
                var p=At(row.After!.Value);bool selected=row.Id==_selected;
                context.DrawEllipse(selected?Brushes.Gold:Brushes.Goldenrod,selected?new Pen(Brushes.White,1.5):null,p,selected?6:3.5,selected?6:3.5);
            }
        }
    }
}
