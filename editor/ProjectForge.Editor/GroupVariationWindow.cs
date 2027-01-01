using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Review reproducible variation of independent authored poses, with an exact center diagram and detailed rows.</summary>
internal sealed class GroupVariationWindow:Window
{
    internal GroupVariationWindow(GroupVariationTarget[] targets)
    {
        string T(string key)=>EditorLocalization.Get(key);
        Title=T("GroupVariationTitle");Name="GroupVariationWindow";Width=820;Height=630;MinWidth=590;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(14),RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=8};
        root.Children.Add(new TextBlock{Text=T("GroupVariationHelp"),TextWrapping=TextWrapping.Wrap,FontSize=12});
        var columns=new Grid{ColumnDefinitions=new ColumnDefinitions("270,6,*"),ColumnSpacing=5};
        columns.ColumnDefinitions[0].MinWidth=205;columns.ColumnDefinitions[2].MinWidth=285;
        StudioDialog.Divider(columns,1,0,"GroupVariationDivider");Grid.SetRow(columns,1);root.Children.Add(columns);
        var settings=new StackPanel{Spacing=6};
        TextBox Input(string name,string label,string initial="0")
        {
            settings.Children.Add(new TextBlock{Text=T(label),FontSize=12});
            var field=new TextBox{Name=name,Text=initial,MaxLength=24};settings.Children.Add(field);return field;
        }
        var x=Input("GroupVariationX","GroupVariationX");var y=Input("GroupVariationY","GroupVariationY");
        var angle=Input("GroupVariationAngle","GroupVariationAngle");var scale=Input("GroupVariationScale","GroupVariationScale");
        var seed=Input("GroupVariationSeed","ObjectArraySeedLabel","1");seed.MaxLength=10;
        var next=new Button{Name="GroupVariationNext",Content=T("ObjectArraySeedNext"),HorizontalAlignment=HorizontalAlignment.Stretch};
        settings.Children.Add(next);
        var presets=new WrapPanel{Children={
            new Button{Name="GroupVariationDecor",Content=T("GroupVariationDecor")},
            new Button{Name="GroupVariationScatter",Content=T("GroupVariationScatter")},
            new Button{Name="GroupVariationReset",Content=T("GroupGeometryReset")}
        }};
        settings.Children.Add(new TextBlock{Text=T("GroupVariationPresets"),FontWeight=FontWeight.SemiBold});
        settings.Children.Add(presets);
        columns.Children.Add(StudioDialog.Section(T("GroupVariationSettings"),new ScrollViewer{Content=settings,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled}));
        var chart=new Canvas{Name="GroupVariationChart",Width=250,Height=130,Background=Brush.Parse("#191E27"),IsHitTestVisible=false,ClipToBounds=true};
        var search=new TextBox{Name="GroupVariationSearch",PlaceholderText=T("GroupGeometrySearch")};
        var listbox=new ListBox{Name="GroupVariationRows",ItemTemplate=new FuncDataTemplate<GroupVariationRow>((row,_)=>row is null?null:
            new StackPanel{Margin=new Thickness(3),Spacing=3,Children={
                new TextBlock{Text=row.Name+" · "+row.Id.ToString("N")[..8],FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=row.Blocked is string key?T(key):row.Changed&&row.After is {} pose?
                    Describe(row.Before)+"\n→ "+Describe(pose):Describe(row.Before),
                    TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Brush.Parse(row.Blocked is not null?"#FFA78F":row.Changed?"#A4D7B3":"#BDC8D8")}
            }})};
        var preview=new Grid{RowDefinitions=new RowDefinitions("Auto,Auto,Auto,*"),RowSpacing=5};
        preview.Children.Add(chart);
        var legend=new TextBlock{Text=T("GroupVariationLegend"),TextWrapping=TextWrapping.Wrap,FontSize=11};
        Grid.SetRow(legend,1);preview.Children.Add(legend);Grid.SetRow(search,2);preview.Children.Add(search);
        Grid.SetRow(listbox,3);preview.Children.Add(listbox);
        var section=StudioDialog.Section(T("GroupVariationPreview"),preview);Grid.SetColumn(section,2);columns.Children.Add(section);
        var status=new TextBlock{Name="GroupVariationStatus",TextWrapping=TextWrapping.Wrap};
        var apply=new Button{Name="GroupVariationApply",Content=T("GroupVariationApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupVariationCancel",Content=T("Cancel"),IsCancel=true};
        var footer=new StackPanel{Spacing=5,Children={status,new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={apply,cancel}}}};
        Grid.SetRow(footer,2);root.Children.Add(footer);Content=root;
        GroupVariationReview? review=null;
        string N(double value)=>value.ToString("G15",CultureInfo.InvariantCulture);
        string Describe(ForgeTransform2D pose)=>EditorLocalization.Format("GroupVariationPose",N(pose.PositionX),N(pose.PositionY),
            N(pose.RotationDegrees),N(pose.ScaleX),N(pose.ScaleY));
        double Read(TextBox field)
        {
            string value=field.Text?.Trim()??"";
            if(value.Length==0)return 0;
            if((double.TryParse(value,NumberStyles.Float,CultureInfo.CurrentCulture,out double result)||
                double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out result))&&double.IsFinite(result))return result;
            throw new InvalidDataException(T("GroupVariationInvalid"));
        }
        void Filter()
        {
            string q=search.Text?.Trim()??"";
            listbox.ItemsSource=review?.Rows.Where(row=>(row.Name+" "+row.Id.ToString("D")+" "+(row.Blocked is string key?T(key):""))
                .Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray()??[];
        }
        void Chart()
        {
            chart.Children.Clear();if(review is null)return;
            var poses=review.Rows.SelectMany(row=>row.After is {} pose?new[]{row.Before,pose}:new[]{row.Before}).ToArray();
            if(poses.Length==0)return;
            double minX=poses.Min(p=>p.PositionX),maxX=poses.Max(p=>p.PositionX),minY=poses.Min(p=>p.PositionY),maxY=poses.Max(p=>p.PositionY);
            double scaleFit=Math.Min(220/Math.Max(1,maxX-minX),100/Math.Max(1,maxY-minY));
            Point At(ForgeTransform2D pose)=>new(125+(pose.PositionX-(minX+maxX)/2)*scaleFit,65+(pose.PositionY-(minY+maxY)/2)*scaleFit);
            void Dot(Point p,string color,double size)
            {
                var dot=new Ellipse{Width=size,Height=size,Fill=Brush.Parse(color)};
                Canvas.SetLeft(dot,p.X-size/2);Canvas.SetTop(dot,p.Y-size/2);chart.Children.Add(dot);
            }
            foreach(var row in review.Rows)
            {
                var from=At(row.Before);Dot(from,row.Blocked is null?"#FFC070":"#7C8798",6);
                if(row.Changed&&row.After is {} pose)
                {
                    var to=At(pose);var line=new Line{StartPoint=from,EndPoint=to,Stroke=Brush.Parse("#53766B"),StrokeThickness=1};
                    chart.Children.Add(line);Dot(to,"#80D6BD",5);
                }
            }
        }
        void Refresh()
        {
            try
            {
                if(!uint.TryParse(seed.Text,NumberStyles.None,CultureInfo.InvariantCulture,out uint variant))
                    throw new InvalidDataException(T("GroupVariationInvalid"));
                review=GroupVariationPlan.Review(targets,new(variant,Read(x),Read(y),Read(angle),Read(scale)));
                status.Text=EditorLocalization.Format("GroupVariationSummary",review.Changes.Count,review.Skipped);
                apply.IsEnabled=review.Changes.Count>0;Filter();Chart();
            }
            catch(Exception error)
            {review=null;listbox.ItemsSource=Array.Empty<GroupVariationRow>();chart.Children.Clear();apply.IsEnabled=false;status.Text=error.Message;}
        }
        // Keep the displayed rows and the accepted preview on the same input revision.
        bool changingPreset=false;
        foreach(var field in new[]{x,y,angle,scale,seed})
            field.PropertyChanged+=(_,change)=>{if(!changingPreset&&change.Property==TextBox.TextProperty)Refresh();};
        void Preset(string distance,string rotation,string size)
        {
            changingPreset=true;
            try{x.Text=y.Text=distance;angle.Text=rotation;scale.Text=size;}
            finally{changingPreset=false;}
            Refresh();
        }
        next.Click+=(_,_)=>seed.Text=uint.TryParse(seed.Text,out uint v)?unchecked(v+1u).ToString(CultureInfo.InvariantCulture):"1";
        ((Button)presets.Children[0]).Click+=(_,_)=>Preset("0","15","15");
        ((Button)presets.Children[1]).Click+=(_,_)=>Preset("12","8","10");
        ((Button)presets.Children[2]).Click+=(_,_)=>Preset("0","0","0");
        search.TextChanged+=(_,_)=>Filter();
        apply.Click+=(_,_)=>{if(review is {Changes.Count:>0})Close(review.Changes);};
        cancel.Click+=(_,_)=>Close(null);Refresh();
    }
}
