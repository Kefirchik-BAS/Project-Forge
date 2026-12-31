using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Review exact existing collision contours before changing the group's local geometry.</summary>
internal sealed class GroupColliderGeometryWindow:Window
{
    internal GroupColliderGeometryWindow(ForgeSceneEntity[] selected,IReadOnlySet<Guid> hidden)
    {
        string T(string key)=>EditorLocalization.Get(key);
        Title=T("GroupGeometryTitle");Name="GroupColliderGeometryWindow";Width=820;Height=585;MinWidth=580;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(14),RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=8};
        root.Children.Add(new TextBlock{Text=T("GroupGeometryHelp"),TextWrapping=TextWrapping.Wrap,FontSize=12});
        var columns=new Grid{ColumnDefinitions=new ColumnDefinitions("260,6,*"),ColumnSpacing=5};
        columns.ColumnDefinitions[0].MinWidth=190;columns.ColumnDefinitions[2].MinWidth=290;
        StudioDialog.Divider(columns,1,0,"GroupGeometryDivider");Grid.SetRow(columns,1);root.Children.Add(columns);
        var settings=new StackPanel{Spacing=8};
        ComboBox Mode(string name,string label,string absolute,string relative)
        {
            settings.Children.Add(new TextBlock{Text=T(label),FontWeight=FontWeight.SemiBold});
            var field=new ComboBox{Name=name,ItemsSource=new[]{T(absolute),T(relative)},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
            settings.Children.Add(field);return field;
        }
        TextBox Number(string name,string key)
        {
            settings.Children.Add(new TextBlock{Text=T(key),FontSize=12});
            var field=new TextBox{Name=name,PlaceholderText=T("GroupGeometryKeep"),MaxLength=24};
            settings.Children.Add(field);return field;
        }
        var sizeMode=Mode("GroupGeometrySizeMode","GroupGeometrySize","GroupGeometryAbsolute","GroupGeometryPercent");
        var width=Number("GroupGeometryWidth","GroupGeometryWidth");var height=Number("GroupGeometryHeight","GroupGeometryHeight");
        var offsetMode=Mode("GroupGeometryOffsetMode","GroupGeometryOffset","GroupGeometryAbsolute","GroupGeometryDelta");
        var x=Number("GroupGeometryX","GroupGeometryX");var y=Number("GroupGeometryY","GroupGeometryY");
        var reset=new Button{Name="GroupGeometryReset",Content=T("GroupGeometryReset"),HorizontalAlignment=HorizontalAlignment.Stretch};
        settings.Children.Add(reset);
        columns.Children.Add(StudioDialog.Section(T("GroupGeometrySettings"),new ScrollViewer{Content=settings,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled}));
        var search=new TextBox{Name="GroupGeometrySearch",PlaceholderText=T("GroupGeometrySearch")};
        var rows=new ListBox{Name="GroupGeometryRows",ItemTemplate=new FuncDataTemplate<GroupColliderCopyRow>((row,_)=>row is null?null:Card(row))};
        var list=new Grid{RowDefinitions=new RowDefinitions("Auto,*"),RowSpacing=5};list.Children.Add(search);
        Grid.SetRow(rows,1);list.Children.Add(rows);var section=StudioDialog.Section(T("GroupGeometryPreview"),list);
        Grid.SetColumn(section,2);columns.Children.Add(section);
        var status=new TextBlock{Name="GroupGeometryStatus",TextWrapping=TextWrapping.Wrap};
        var apply=new Button{Name="GroupGeometryApply",Content=T("GroupGeometryApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupGeometryCancel",Content=T("Cancel"),IsCancel=true};
        var action=new StackPanel{Spacing=5,Children={status,new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={apply,cancel}}}};
        Grid.SetRow(action,2);root.Children.Add(action);Content=root;
        GroupColliderGeometryReview? review=null;
        string Shape(SceneBox2D? value)=>value is {} p?EditorLocalization.Format("GroupGeometryDimensions",
            p.Width.ToString("G15",CultureInfo.InvariantCulture),p.Height.ToString("G15",CultureInfo.InvariantCulture),
            p.OffsetX.ToString("G15",CultureInfo.InvariantCulture),p.OffsetY.ToString("G15",CultureInfo.InvariantCulture)):"—";
        Control Card(GroupColliderCopyRow row)
        {
            var panel=new StackPanel{Spacing=3,Margin=new Thickness(3)};
            panel.Children.Add(new TextBlock{Text=row.Name+" · "+row.Id.ToString("N")[..8],FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap});
            panel.Children.Add(new TextBlock{Text=row.Blocked is string error?T(error):row.Changed?
                Shape(row.Before)+"\n→ "+Shape(row.After):Shape(row.Before)+" · "+T("GroupGeometryKeep"),
                FontSize=11,TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse(row.Blocked is not null?"#FFA78F":row.Changed?"#A4D7B3":"#BDC8D8")});
            if(row.Changed&&row.Before is {} before&&row.After is {} after)
            {
                double scale=Math.Min(66/Math.Max(before.Width,after.Width),40/Math.Max(before.Height,after.Height));
                Control Mask(SceneBox2D shape)=>new Border{Width=76,Height=46,Background=Brush.Parse("#191E27"),Child=
                    new MaskSurface(shape.Mask?.ToCharArray()??new string('1',256).ToCharArray(),draft:false)
                    {Width=Math.Max(1,shape.Width*scale),Height=Math.Max(1,shape.Height*scale),HorizontalAlignment=HorizontalAlignment.Center,
                        VerticalAlignment=VerticalAlignment.Center}};
                panel.Children.Add(new StackPanel{Spacing=4,Orientation=Orientation.Horizontal,Children={Mask(before),
                    new TextBlock{Text="→",VerticalAlignment=VerticalAlignment.Center},Mask(after)}});
            }
            return panel;
        }
        double? Read(TextBox field)
        {
            string value=field.Text?.Trim()??"";
            if(value.Length==0)return null;
            if((double.TryParse(value,NumberStyles.Float,CultureInfo.CurrentCulture,out double result)||
                double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out result))&&double.IsFinite(result))return result;
            throw new InvalidDataException(T("GroupGeometryInvalid"));
        }
        void Filter()
        {
            string q=search.Text?.Trim()??"";
            rows.ItemsSource=review?.Rows.Where(row=>(row.Name+" "+row.Id.ToString("D")+" "+(row.Blocked is string k?T(k):Shape(row.Before)))
                .Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray()??[];
        }
        void Refresh()
        {
            try
            {
                review=GroupColliderGeometryPlan.Review(selected,new(sizeMode.SelectedIndex==1,offsetMode.SelectedIndex==1,
                    Read(width),Read(height),Read(x),Read(y)),hidden);
                status.Text=EditorLocalization.Format("GroupGeometrySummary",review.Changes.Count,review.Skipped);
                apply.IsEnabled=review.Changes.Count>0;Filter();
            }
            catch(Exception error)
            {review=null;rows.ItemsSource=Array.Empty<GroupColliderCopyRow>();apply.IsEnabled=false;status.Text=error.Message;}
        }
        foreach(var field in new[]{width,height,x,y})field.TextChanged+=(_,_)=>Refresh();
        sizeMode.SelectionChanged+=(_,_)=>Refresh();offsetMode.SelectionChanged+=(_,_)=>Refresh();
        search.TextChanged+=(_,_)=>Filter();
        reset.Click+=(_,_)=>{width.Text=height.Text=x.Text=y.Text="";Refresh();};
        apply.Click+=(_,_)=>{if(review is {Changes.Count:>0})Close(review.Changes);};
        cancel.Click+=(_,_)=>Close(null);Refresh();
    }
}
