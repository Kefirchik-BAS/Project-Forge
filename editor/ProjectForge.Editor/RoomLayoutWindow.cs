using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Draft a real level perimeter. The preview and application share exactly the same wall rectangles.</summary>
internal sealed class RoomLayoutWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal RoomLayoutWindow(double centerX,double centerY,ForgeSceneEntity[] existing)
    {
        Title=T("RoomLayoutTitle");Width=1000;Height=690;MinWidth=730;MinHeight=485;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        TextBox Input(string name,double value)=>new(){Name=name,Text=value.ToString("0.########",CultureInfo.InvariantCulture),MaxLength=24};
        var cx=Input("RoomLayoutX",centerX);var cy=Input("RoomLayoutY",centerY);
        var width=Input("RoomLayoutWidth",320);var height=Input("RoomLayoutHeight",240);var thickness=Input("RoomLayoutThickness",24);
        var doorWidth=Input("RoomLayoutDoorWidth",64);var doorOffset=Input("RoomLayoutDoorOffset",0);
        var materials=RoomLayoutPlan.Materials();
        var material=new ComboBox{Name="RoomLayoutMaterial",HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0,ItemsSource=materials.Select(shape=>T(PrototypeShapeAsset.NameKey(shape))).ToArray()};
        var side=new ComboBox{Name="RoomLayoutOpening",HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=3,
            ItemsSource=new[]{T("RoomLayoutNone"),T("RoomLayoutTop"),T("RoomLayoutRight"),T("RoomLayoutBottom"),T("RoomLayoutLeft")}};
        var form=new StackPanel{Spacing=5};
        Control Row(string key,Control input)
        {
            var panel=new Grid{ColumnDefinitions=new("145,*"),ColumnSpacing=7};
            panel.Children.Add(new TextBlock{Text=T(key),TextWrapping=TextWrapping.Wrap,VerticalAlignment=VerticalAlignment.Center});
            Grid.SetColumn(input,1);panel.Children.Add(input);form.Children.Add(panel);return panel;
        }
        Row("GroupFormationCenterX",cx);Row("GroupFormationCenterY",cy);
        Row("RoomLayoutInnerWidth",width);Row("RoomLayoutInnerHeight",height);Row("RoomLayoutWallThickness",thickness);
        Row("RoomLayoutMaterialLabel",material);Row("RoomLayoutOpeningLabel",side);var dw=Row("RoomLayoutDoorWidthLabel",doorWidth);var dOffset=Row("RoomLayoutDoorOffsetLabel",doorOffset);
        var reset=new Button{Content=T("RoomLayoutResetCenter")};form.Children.Add(reset);
        var report=new TextBlock{Name="RoomLayoutReport",TextWrapping=TextWrapping.Wrap,FontSize=12};
        var list=new ListBox{Name="RoomLayoutWalls"};
        var origins=existing.Select(ForgeSceneTransform2D.Read).Where(p=>double.IsFinite(p.PositionX)&&double.IsFinite(p.PositionY))
            .Select(p=>new Point(p.PositionX,p.PositionY)).ToArray();
        var preview=new RoomSample{Name="RoomLayoutPreview",MinHeight=130,ClipToBounds=true,Origins=origins};
        var apply=new Button{Name="RoomLayoutApply",Content=T("RoomLayoutApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="RoomLayoutCancel",Content=T("Cancel"),IsCancel=true};
        RoomLayoutReview? current=null;
        string WallLabel(RoomWall wall)=>EditorLocalization.Format("RoomLayoutWallLabel",T(wall.Side),wall.Segment,wall.Bounds.Width,wall.Bounds.Height);
        list.ItemTemplate=new FuncDataTemplate<RoomWall>((wall,_)=>
        {
            if(wall is null)return null;
            return new StackPanel{Margin=new Thickness(3),Spacing=2,Children={
                new TextBlock{Text=WallLabel(wall),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=EditorLocalization.Format("RoomLayoutWallPosition",wall.Bounds.Center.X,wall.Bounds.Center.Y),FontSize=11}}};
        });
        static bool Read(TextBox input,out double number)=>double.TryParse(input.Text?.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&double.IsFinite(number);
        void Review()
        {
            var opening=(RoomOpening)side.SelectedIndex;dw.IsVisible=dOffset.IsVisible=opening!=RoomOpening.None;
            current=null;apply.IsEnabled=false;report.Text=T("RoomLayoutDimensionsInvalid");preview.Review=null;list.ItemsSource=Array.Empty<RoomWall>();
            double gap=64,offset=0;
            if(material.SelectedIndex<0||!Read(cx,out double x)||!Read(cy,out double y)||!Read(width,out double w)||!Read(height,out double h)||!Read(thickness,out double t)||
                (opening!=RoomOpening.None&&(!Read(doorWidth,out gap)||!Read(doorOffset,out offset))))return;
            current=RoomLayoutPlan.Review(new(x,y,w,h,t,opening,gap,offset,materials[material.SelectedIndex]),existing.Length);
            if(!current.CanApply){report.Text=T(current.Error!);return;}
            preview.Review=current;list.ItemsSource=current.Walls;list.SelectedIndex=0;
            var area=new Rect(x-w/2-t,y-h/2-t,w+2*t,h+2*t);
            var plannedWalls=current.Walls;
            int visible=origins.Count(point=>area.Contains(point)),overlap=origins.Count(point=>plannedWalls.Any(wall=>wall.Bounds.Contains(point)));
            report.Text=EditorLocalization.Format("RoomLayoutSummary",current.Walls.Length,w+2*t,h+2*t)+" · "+
                EditorLocalization.Format("RoomLayoutExisting",visible,overlap);
            apply.IsEnabled=true;
        }
        foreach(var input in new[]{cx,cy,width,height,thickness,doorWidth,doorOffset})input.TextChanged+=(_,_)=>Review();
        side.SelectionChanged+=(_,_)=>Review();material.SelectionChanged+=(_,_)=>Review();list.SelectionChanged+=(_,_)=>preview.Selected=list.SelectedItem as RoomWall;
        reset.Click+=(_,_)=>{cx.Text=centerX.ToString("0.########",CultureInfo.InvariantCulture);cy.Text=centerY.ToString("0.########",CultureInfo.InvariantCulture);};
        cancel.Click+=(_,_)=>Close(null);apply.Click+=(_,_)=>{if(current is {CanApply:true} approved)Close(approved);};
        var main=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("320,6,*"),RowSpacing=8,ColumnSpacing=6};
        var header=new TextBlock{Text=T("RoomLayoutHelp"),TextWrapping=TextWrapping.Wrap};
        Grid.SetColumnSpan(header,3);main.Children.Add(header);
        var left=StudioDialog.Section(T("RoomLayoutSettings"),new ScrollViewer{Content=form});Grid.SetRow(left,1);main.Children.Add(left);
        StudioDialog.Divider(main,1,1,"RoomLayoutDivider");
        var right=new Grid{RowDefinitions=new("Auto,1.3*,*"),RowSpacing=6,Children={report}};
        Grid.SetRow(preview,1);right.Children.Add(preview);Grid.SetRow(list,2);right.Children.Add(list);
        var review=StudioDialog.Section(T("RoomLayoutPreviewHeading"),right);Grid.SetColumn(review,2);Grid.SetRow(review,1);main.Children.Add(review);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);main.Children.Add(footer);Content=main;Review();
    }
    /// <summary>Render the exact room interior and independent wall rectangles, including the actual open doorway.</summary>
    private sealed class RoomSample:Control
    {
        private RoomLayoutReview? _review;private RoomWall? _selected;
        internal Point[] Origins{get;init;}=[];
        internal RoomLayoutReview? Review{get=>_review;set{_review=value;InvalidateVisual();}}
        internal RoomWall? Selected{get=>_selected;set{_selected=value;InvalidateVisual();}}
        public override void Render(DrawingContext context)
        {
            base.Render(context);context.DrawRectangle(Brush.Parse("#171C25"),null,new Rect(Bounds.Size));
            if(_review is not {CanApply:true} review||Bounds.Width<36||Bounds.Height<36)return;
            var r=review.Request;double scale=Math.Min((Bounds.Width-30)/(r.Width+2*r.Thickness),(Bounds.Height-30)/(r.Height+2*r.Thickness));
            Rect Map(Rect world)=>new((world.X-r.X)*scale+Bounds.Width/2,(world.Y-r.Y)*scale+Bounds.Height/2,
                world.Width*scale,world.Height*scale);
            context.DrawRectangle(Brush.Parse("#293242"),null,Map(new Rect(r.X-r.Width/2,r.Y-r.Height/2,r.Width,r.Height)));
            foreach(var wall in review.Walls)
            {
                bool active=Equals(wall,_selected);
                context.DrawRectangle(Brush.Parse(active?"#F5C47C":"#996E38"),new Pen(Brush.Parse("#FFC879"),active?2:1),Map(wall.Bounds));
            }
            var area=new Rect(r.X-r.Width/2-r.Thickness,r.Y-r.Height/2-r.Thickness,r.Width+2*r.Thickness,r.Height+2*r.Thickness);
            foreach(var origin in Origins.Where(point=>area.Contains(point)))
            {
                bool onWall=review.Walls.Any(wall=>wall.Bounds.Contains(origin));
                Point p=new((origin.X-r.X)*scale+Bounds.Width/2,(origin.Y-r.Y)*scale+Bounds.Height/2);
                context.DrawEllipse(onWall?Brush.Parse("#F28B82"):Brush.Parse("#69DBE8"),new Pen(Brushes.White,1),p,3.8,3.8);
            }
        }
    }
}
