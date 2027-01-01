using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Single undoable authoring edit; the dialog never changes the scene or starts the solver.</summary>
internal sealed class DistanceJointWindow : Window
{
    internal sealed record Result(SceneDistanceJoint2D? Value);
    private sealed record Choice(Guid Id, string Name) { public override string ToString() => Name; }

    /// <summary>Edits one joint, selecting only compatible scene-local bodies. Catalog presets fix the joint kind and require an explicit new target.</summary>
    internal DistanceJointWindow(ForgeSceneEntity source, ForgeSceneEntity[] entities, bool? presetSpring = null)
    {
        Title = T("JointHeader") + " · " + source.Name;
        Width = 920; Height = 650; MinWidth = 660; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var current = SceneDistanceJoint2D.Read(source);
        var targets = entities.Where(e => SceneDistanceJoint2D.Compatible(source,e))
            .Select(e => new Choice(e.Id,e.Name + " (" + e.Id.ToString("N")[..8] + ")" + (e.Enabled ? "" : " · " + T("JointDisabled")))).ToArray();
        var selected = current?.Target;
        var selector = new ComboBox { Name = "JointTarget", ItemsSource = targets, HorizontalAlignment = HorizontalAlignment.Stretch,
            SelectedIndex = selected.HasValue ? Array.FindIndex(targets, c => c.Id == selected) :
                presetSpring is null && targets.Length > 0 ? 0 : -1 };
        var body = new StackPanel { Spacing = 8 };
        body.Children.Add(StudioDialog.Section(T("JointTargetLabel"),selector));
        var ax = Input("JointAnchorX",current?.AnchorX ?? 0); var ay = Input("JointAnchorY",current?.AnchorY ?? 0);
        var bx = Input("JointTargetX",current?.TargetAnchorX ?? 0); var by = Input("JointTargetY",current?.TargetAnchorY ?? 0);
        var anchors=new StackPanel{Spacing=5,Children={Label(T("JointAnchor")),Pair(ax,ay),
            Label(T("JointTargetAnchor")),Pair(bx,by)}};
        body.Children.Add(StudioDialog.Section(T("StudioJointAnchors"),anchors));
        var length = Input("JointLength",current?.Length ?? InitialLength());
        var lengthControl=new StackPanel{Spacing=5,Children={length}};
        var fit = new Button { Content = T("JointUseDistance"), Name = "JointUseDistance", IsEnabled = selector.SelectedItem is Choice };
        fit.Click += (_, _) =>
        {
            if (selector.SelectedItem is Choice choice && Read(ax,out var x) && Read(ay,out var y) &&
                Read(bx,out var tx) && Read(by,out var ty))
            {
                var a = Anchor(ForgeSceneTransform2D.Read(source),x,y);
                var b = Anchor(ForgeSceneTransform2D.Read(entities.Single(e => e.Id == choice.Id)),tx,ty);
                length.Text = Math.Clamp(Math.Sqrt(Math.Pow(b.X-a.X,2)+Math.Pow(b.Y-a.Y,2)),1,50000)
                    .ToString("0.###",CultureInfo.InvariantCulture);
            }
        };
        lengthControl.Children.Add(fit);body.Children.Add(StudioDialog.Section(T("JointLengthLabel"),lengthControl));
        var spring = new CheckBox { Content = T("JointSpring"), Name = "JointSpring",
            IsChecked = presetSpring ?? current?.Spring ?? false, IsEnabled = presetSpring is null };
        var hertz = Input("JointHertz",current?.Hertz ?? 4); var damping = Input("JointDamping",current?.Damping ?? .7);
        var settings=new StackPanel{Spacing=5,Children={spring}};
        // Rigid presets cannot change dormant spring tuning; retain it exactly for future inspector use.
        if (presetSpring != false)
        { settings.Children.Add(Label(T("JointSpringSettings"))); settings.Children.Add(Pair(hertz,damping)); }
        var collision = new CheckBox { Content = T("JointCollide"), Name = "JointCollide", IsChecked = current?.CollideConnected ?? false };
        settings.Children.Add(collision);body.Children.Add(StudioDialog.Section(T("StudioJointProperties"),settings));
        var status = Label(targets.Length == 0 ? T("JointNoTargets") :
            selector.SelectedItem is null ? T("PresetJointSelectTarget") : ""); status.Foreground = Brushes.Gold;
        var schematic=new Canvas{Name="StudioJointDiagram",Width=340,Height=210,Background=Brush.Parse("#141B26"),ClipToBounds=true};
        var selectedLabel=new TextBlock{Name="StudioJointSelected",TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
        var valuesLabel=new TextBlock{Name="StudioJointDistances",TextWrapping=TextWrapping.Wrap};
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        var apply = new Button { Name = "JointApply", Content = T("JointApply"), IsEnabled = selector.SelectedItem is Choice, Margin = new Thickness(0,0,6,6) };
        /// <summary>Clear obsolete validation feedback when the author corrects a draft or chooses another target.</summary>
        void RefreshStatus()
        {
            apply.IsEnabled = fit.IsEnabled = selector.SelectedItem is Choice;
            status.Text = selector.SelectedItem is not null ? "" : T(targets.Length == 0 ? "JointNoTargets" : "PresetJointSelectTarget");
            RefreshDiagram();
        }
        selector.SelectionChanged += (_, _) => RefreshStatus();
        foreach (var field in new[] { ax, ay, bx, by, length, hertz, damping })
            field.TextChanged += (_, _) => RefreshStatus();
        spring.IsCheckedChanged += (_, _) => RefreshStatus();
        collision.IsCheckedChanged += (_, _) => RefreshStatus();
        var ready=new Button{Name="JointReadyProfiles",Content=T("ReadyJointOpen"),HorizontalAlignment=HorizontalAlignment.Stretch};
        bool readyBusy=false;
        ReadyJointShelfWindow.Draft Draft()=>new(selector.SelectedItem is Choice target?$"{target.Name} · {target.Id:D}":"",ax.Text,ay.Text,bx.Text,by.Text,length.Text,
            presetSpring??(spring.IsChecked==true),hertz.Text,damping.Text,collision.IsChecked==true);
        ready.Click+=async (_,_)=>{
            if(readyBusy||!IsVisible||selector.SelectedItem is not Choice target)return;
            if(!Read(ax,out var x)||!Read(ay,out var y)||!Read(bx,out var tx)||!Read(by,out var ty)||
                Math.Abs(x)>50000||Math.Abs(y)>50000||Math.Abs(tx)>50000||Math.Abs(ty)>50000)
            {status.Text=T("ReadyJointInvalidAnchors");return;}
            var a=Anchor(ForgeSceneTransform2D.Read(source),x,y);
            var b=Anchor(ForgeSceneTransform2D.Read(entities.Single(e=>e.Id==target.Id)),tx,ty);
            double distance=Math.Sqrt((b.X-a.X)*(b.X-a.X)+(b.Y-a.Y)*(b.Y-a.Y));
            if(!double.IsFinite(distance)){status.Text=T("ReadyJointInvalidAnchors");return;}
            var before=Draft();readyBusy=true;ready.IsEnabled=false;
            try
            {
                var chosen=await new ReadyJointShelfWindow(before,presetSpring,distance).ShowDialog<ReadyJointProfiles.Entry?>(this);
                if(chosen is null||!IsVisible||selector.SelectedItem is not Choice now||now.Id!=target.Id||Draft()!=before||
                    presetSpring.HasValue&&chosen.Spring!=presetSpring.Value||chosen.LengthAt(distance) is not double rest)return;
                // Only disclosed draft fields change. Rigid profiles preserve dormant tuning and existing explicit parent Apply owns the transaction.
                if(presetSpring is null)spring.IsChecked=chosen.Spring;
                length.Text=ReadyJointProfiles.Number(rest);
                if(chosen.Hertz is double hz)hertz.Text=ReadyJointProfiles.Number(hz);
                if(chosen.Damping is double damp)damping.Text=ReadyJointProfiles.Number(damp);
                RefreshStatus();
            }
            finally{readyBusy=false;ready.IsEnabled=selector.SelectedItem is Choice;}
        };
        ready.IsEnabled=selector.SelectedItem is Choice;
        selector.SelectionChanged+=(_,_)=>ready.IsEnabled=!readyBusy&&selector.SelectedItem is Choice;
        settings.Children.Add(ready);
        apply.Click += (_, _) =>
        {
            if (selector.SelectedItem is not Choice target || !Read(ax,out var x) || !Read(ay,out var y) ||
                !Read(bx,out var tx) || !Read(by,out var ty) || !Read(length,out var l))
            { status.Text = T("JointInvalid"); return; }
            double hz = current?.Hertz ?? 4, damp = current?.Damping ?? .7;
            if (presetSpring != false && (!Read(hertz,out hz) || !Read(damping,out damp)))
            { status.Text = T("JointInvalid"); return; }
            var value = new SceneDistanceJoint2D(target.Id,x,y,tx,ty,l,presetSpring ?? (spring.IsChecked == true),hz,damp,collision.IsChecked == true);
            if (!value.IsValid) { status.Text = T("JointInvalid"); return; }
            Close(new Result(value));
        };
        var remove = new Button { Content = T("JointRemove"), Name = "JointRemove", IsEnabled = presetSpring is null && current.HasValue, IsVisible = presetSpring is null, Margin = new Thickness(0,0,6,6) };
        remove.Click += (_, _) => { if (presetSpring is null && current.HasValue) Close(new Result(null)); };
        var cancel = new Button { Content = T("JointCancel"), Name = "JointCancel" };
        cancel.Click += (_, _) => Close(null);
        apply.Classes.Add("primary");
        buttons.HorizontalAlignment=HorizontalAlignment.Right;buttons.Children.Add(remove);buttons.Children.Add(cancel);buttons.Children.Add(apply);
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        layout.Children.Add(StudioAssetCatalog.Surface(Label(T("JointHelp"))));
        var work=new Grid{ColumnDefinitions=new("*,6,320"),ColumnSpacing=6};
        work.ColumnDefinitions[0].MinWidth=215;work.ColumnDefinitions[2].MinWidth=265;
        var center=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=6};
        center.Children.Add(StudioAssetCatalog.Surface(selectedLabel));
        var preview=new Viewbox{Stretch=Stretch.Uniform,Child=schematic};
        var display=StudioAssetCatalog.Surface(preview);Grid.SetRow(display,1);center.Children.Add(display);
        var summary=StudioAssetCatalog.Surface(valuesLabel);Grid.SetRow(summary,2);center.Children.Add(summary);
        work.Children.Add(center);StudioDialog.Divider(work,1,0,"StudioJointDivider");
        var inspector=new ScrollViewer{Name="StudioJointInspector",Content=body,
            VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
        Grid.SetColumn(inspector,2);work.Children.Add(inspector);Grid.SetRow(work,1);layout.Children.Add(work);
        var footer=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6,Children={status}};
        Grid.SetColumn(buttons,1);footer.Children.Add(buttons);Grid.SetRow(footer,2);layout.Children.Add(footer);
        Content=layout;
        RefreshDiagram();

        /// <summary>Show the actual authored world origins and anchors, fit to a fixed logical canvas. Never run or mutate the solver.</summary>
        void RefreshDiagram()
        {
            schematic.Children.Clear();
            selectedLabel.Text=source.Name+" · "+source.Id.ToString("D");
            valuesLabel.Text=T("StudioJointDiagramHelp");
            if(selector.SelectedItem is not Choice choice||
                !Read(ax,out var x)||!Read(ay,out var y)||!Read(bx,out var tx)||!Read(by,out var ty)||
                Math.Abs(x)>50000||Math.Abs(y)>50000||Math.Abs(tx)>50000||Math.Abs(ty)>50000)return;
            var target=entities.Single(e=>e.Id==choice.Id);
            var first=ForgeSceneTransform2D.Read(source);var second=ForgeSceneTransform2D.Read(target);
            Point a=Anchor(first,x,y),b=Anchor(second,tx,ty);
            Point ao=new(first.PositionX,first.PositionY),bo=new(second.PositionX,second.PositionY);
            var points=new[]{a,b,ao,bo};
            if(points.Any(p=>!double.IsFinite(p.X)||!double.IsFinite(p.Y)))return;
            double left=points.Min(p=>p.X),right=points.Max(p=>p.X),top=points.Min(p=>p.Y),bottom=points.Max(p=>p.Y);
            double width=right-left,height=bottom-top;
            if(!double.IsFinite(width)||!double.IsFinite(height))return;
            double scale=Math.Min(264/Math.Max(width,1),144/Math.Max(height,1));
            Point At(Point p)=>new(170+(p.X-left-width*.5)*scale,105+(p.Y-top-height*.5)*scale);
            void Line(Point p,Point q,IBrush brush,double weight)
            {
                var from=At(p);var to=At(q);
                schematic.Children.Add(new Avalonia.Controls.Shapes.Line{
                    StartPoint=from,EndPoint=to,Stroke=brush,StrokeThickness=weight,IsHitTestVisible=false});
            }
            void PointMark(Point p,IBrush color,bool anchor)
            {
                var at=At(p);double size=anchor?9:15;
                var marker=new Border{Width=size,Height=size,CornerRadius=new CornerRadius(anchor?size*.5:2),
                    BorderBrush=color,BorderThickness=new Thickness(2),Background=anchor?color:Brushes.Transparent,IsHitTestVisible=false};
                Canvas.SetLeft(marker,at.X-size/2);Canvas.SetTop(marker,at.Y-size/2);schematic.Children.Add(marker);
            }
            var amber=Brush.Parse("#FFC574");var blue=Brush.Parse("#58CFE5");
            Line(ao,a,amber,1);Line(bo,b,blue,1);Line(a,b,Brushes.LightGray,2);
            PointMark(ao,amber,false);PointMark(bo,blue,false);PointMark(a,amber,true);PointMark(b,blue,true);
            selectedLabel.Text=source.Name+" → "+target.Name+"\n"+source.Id.ToString("D")+" → "+target.Id.ToString("D");
            double distance=Math.Sqrt((b.X-a.X)*(b.X-a.X)+(b.Y-a.Y)*(b.Y-a.Y));
            valuesLabel.Text=double.IsFinite(distance)?EditorLocalization.Format("StudioJointDistance",distance.ToString("0.###",CultureInfo.CurrentCulture),
                Read(length,out var rest)&&rest is >=1 and <=50000?rest.ToString("0.###",CultureInfo.CurrentCulture):"—")+"\n"+T("StudioJointDiagramHelp"):T("StudioJointDiagramHelp");
        }

        /// <summary>Uses the currently selected pair's origin distance for a sensible initial rest length.</summary>
        double InitialLength()
        {
            if (selector.SelectedItem is not Choice choice) return 100;
            var a = ForgeSceneTransform2D.Read(source); var b = ForgeSceneTransform2D.Read(entities.Single(e => e.Id == choice.Id));
            return Math.Clamp(Math.Sqrt(Math.Pow(b.PositionX-a.PositionX,2)+Math.Pow(b.PositionY-a.PositionY,2)),1,50000);
        }
    }

    /// <summary>Converts a body-origin-local unscaled anchor to the authored world coordinates.</summary>
    internal static Point Anchor(ForgeTransform2D pose, double x, double y)
    {
        double angle = (pose.RotationDegrees % 360) * Math.PI / 180;
        return new Point(pose.PositionX + x*Math.Cos(angle)-y*Math.Sin(angle),pose.PositionY + x*Math.Sin(angle)+y*Math.Cos(angle));
    }

    /// <summary>Parses either common decimal separator without accepting arbitrary text.</summary>
    private static bool Read(TextBox box,out double value) => double.TryParse(box.Text?.Trim().Replace(',','.'),NumberStyles.Float,
        CultureInfo.InvariantCulture,out value) && double.IsFinite(value);
    /// <summary>Sets a compact editable number field.</summary>
    private static TextBox Input(string name,double value) => new() { Name = name, Text = value.ToString("R",CultureInfo.InvariantCulture), MaxLength = 32 };
    /// <summary>Places two fields on an equal-width row.</summary>
    private static Grid Pair(Control first,Control second)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
        grid.Children.Add(first); grid.Children.Add(second); Grid.SetColumn(second,1); return grid;
    }
    /// <summary>Wraps explanatory text in the property dialog.</summary>
    private static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
    /// <summary>Resolves the current editor language.</summary>
    private static string T(string key) => EditorLocalization.Get(key);
}
