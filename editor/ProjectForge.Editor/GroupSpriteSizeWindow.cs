using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Review the nominal size of every selected static sprite in world units, without writing the scene.</summary>
internal sealed class GroupSpriteSizeWindow:Window
{
    private readonly GroupSpriteSizeTarget[] _targets;
    private readonly ComboBox _mode=new(){Name="GroupSpriteSizeMode"};
    private readonly TextBox _width=new(){Name="GroupSpriteSizeWidth",Text="64",MaxLength=24};
    private readonly TextBox _height=new(){Name="GroupSpriteSizeHeight",Text="64",MaxLength=24};
    private readonly CheckBox _natural=new(){Name="GroupSpriteSizeOriginal"};
    private readonly TextBox _search=new(){Name="GroupSpriteSizeSearch",MaxLength=128};
    private readonly ComboBox _filter=new(){Name="GroupSpriteSizeFilter"};
    private readonly ListBox _rows=new(){Name="GroupSpriteSizeRows"};
    private readonly TextBlock _count=new(){Name="GroupSpriteSizeShown",FontSize=11};
    private readonly TextBlock _details=new(){Name="GroupSpriteSizeDetails",TextWrapping=TextWrapping.Wrap,FontSize=11};
    private readonly TextBlock _status=new(){Name="GroupSpriteSizeStatus",TextWrapping=TextWrapping.Wrap};
    private readonly SizeSample _sample=new(){Name="GroupSpriteSizeSample"};
    private readonly Button _apply=new(){Name="GroupSpriteSizeApply",IsEnabled=false};
    private GroupSpriteSizeReview? _review;
    private bool _refreshing;
    private static string T(string key)=>EditorLocalization.Get(key);
    private static string N(double value)=>value.ToString("G15",CultureInfo.InvariantCulture);

    internal GroupSpriteSizeWindow(GroupSpriteSizeTarget[] targets)
    {
        _targets=targets;
        Name="GroupSpriteSizeWindow";Title=T("GroupSpriteSizeTitle");Width=960;Height=620;MinWidth=650;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("260,6,*"),RowSpacing=8,ColumnSpacing=6};
        var intro=StudioAssetCatalog.Surface(new TextBlock{Text=T("GroupSpriteSizeHelp"),TextWrapping=TextWrapping.Wrap});
        Grid.SetColumnSpan(intro,3);root.Children.Add(intro);
        _mode.ItemsSource=new[]{T("GroupSpriteSizeModeWidth"),T("GroupSpriteSizeModeHeight"),T("GroupSpriteSizeModeFit"),T("GroupSpriteSizeModeExact")};
        _mode.SelectedIndex=0;_mode.HorizontalAlignment=HorizontalAlignment.Stretch;
        _natural.Content=T("GroupSpriteSizeOriginal");
        var fields=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=T("GroupSpriteSizeModeLabel"),FontWeight=FontWeight.SemiBold},_mode,
            new TextBlock{Text=T("GroupSpriteSizeWidth")},_width,
            new TextBlock{Text=T("GroupSpriteSizeHeight")},_height,_natural,
            new TextBlock{Text=T("GroupSpriteSizeAspectHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11},
            new TextBlock{Text=T("GroupSpriteSizePhysicsHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11}}};
        var left=StudioDialog.Section(T("GroupSpriteSizeSettings"),new ScrollViewer{Content=fields,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        Grid.SetRow(left,1);root.Children.Add(left);StudioDialog.Divider(root,1,1,"GroupSpriteSizeDivider");

        _search.PlaceholderText=T("GroupSpriteSizeSearch");
        _filter.ItemsSource=new[]{T("GroupColliderAll"),T("GroupSpriteSizeChanged"),T("GroupColliderBlocked")};_filter.SelectedIndex=0;
        var list=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5,Children={_search}};
        Grid.SetRow(_filter,1);list.Children.Add(_filter);Grid.SetRow(_rows,2);list.Children.Add(_rows);
        Grid.SetRow(_count,3);list.Children.Add(_count);
        _rows.ItemTemplate=new FuncDataTemplate<GroupSpriteSizeRow>((row,_)=>row is null?null:
            new TextBlock{Text=Describe(row),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4),FontSize=12,
                Foreground=Brush.Parse(row.Blocked is not null?"#FFA78F":row.Changed?"#A4D7B3":"#BDC8D8")});
        var samplePane=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=5,Children={
            new TextBlock{Text=T("GroupSpriteSizePreviewHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11}}};
        Grid.SetRow(_sample,1);samplePane.Children.Add(_sample);Grid.SetRow(_details,2);samplePane.Children.Add(_details);
        var right=new Grid{ColumnDefinitions=new("1.2*,*"),ColumnSpacing=8,Children={StudioDialog.Section(T("GroupSpriteSizeTargets"),list)}};
        var sampleSection=StudioDialog.Section(T("GroupSpriteSizePreview"),samplePane);
        Grid.SetColumn(sampleSection,1);right.Children.Add(sampleSection);Grid.SetColumn(right,2);Grid.SetRow(right,1);root.Children.Add(right);
        _apply.Content=T("GroupSpriteSizeApply");_apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupSpriteSizeCancel",Content=T("Cancel"),IsCancel=true};
        var bottom=new StackPanel{Spacing=6,Children={_status,new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_apply}}}};
        Grid.SetColumnSpan(bottom,3);Grid.SetRow(bottom,2);root.Children.Add(bottom);Content=root;
        _mode.SelectionChanged+=(_,_)=>Refresh();
        _width.TextChanged+=(_,_)=>Refresh();_height.TextChanged+=(_,_)=>Refresh();
        _natural.IsCheckedChanged+=(_,_)=>Refresh();
        _search.TextChanged+=(_,_)=>Filter();_filter.SelectionChanged+=(_,_)=>Filter();
        _rows.SelectionChanged+=(_,_)=>Select();
        cancel.Click+=(_,_)=>Close(null);
        _apply.Click+=(_,_)=>{
            if(_review is {CanApply:true} review&&Request()==review.Request)Close(review);
            else Refresh(); // A late text notification must refresh the visible plan, never confirm a stale request.
        };
        Refresh();
    }

    /// <summary>Ignore inactive inputs; require finite positive numbers in active fields and compare the actual request again on Apply.</summary>
    private GroupSpriteSizeRequest? Request()
    {
        if(_mode.SelectedIndex is <0 or >3)return null;
        static bool Read(TextBox box,out double number)=>double.TryParse(box.Text?.Trim().Replace(',','.'),
            NumberStyles.Float,CultureInfo.InvariantCulture,out number)&&double.IsFinite(number);
        var mode=(GroupSpriteSizeMode)_mode.SelectedIndex;double w=0,h=0;
        if(mode!=GroupSpriteSizeMode.Height&&!Read(_width,out w)||mode!=GroupSpriteSizeMode.Width&&!Read(_height,out h))return null;
        var request=new GroupSpriteSizeRequest(mode,w,h,mode!=GroupSpriteSizeMode.Exact&&_natural.IsChecked==true);
        return request.IsValid?request:null;
    }

    private static string Dimensions(Size? size)=>size is {} z?N(z.Width)+" × "+N(z.Height):"—";

    /// <summary>Expose exact UUID, actual source rectangle and before/after sizes and scales.</summary>
    private static string Describe(GroupSpriteSizeRow row)
    {
        var t=row.Target;
        string crop=t.Region is {} r?$" [{r.X},{r.Y} {r.Width}×{r.Height}]":"";
        string before=Dimensions(row.BeforeSize);
        string line=row.Blocked is {} error?T(error):row.After is {} after
            ?EditorLocalization.Format("GroupSpriteSizeRow",before,Dimensions(row.AfterSize),N(after.ScaleX),N(after.ScaleY))
            :T("GroupSpriteSizeInvalid");
        return t.Name+" · "+t.Id.ToString("D")+"\n"+(t.Asset??"—")+crop+"\n"+line;
    }

    /// <summary>Recalculate every row from immutable prepared source snapshots; never retain an applicable stale draft.</summary>
    private void Refresh()
    {
        if(_refreshing)return;_refreshing=true;
        try
        {
            _width.IsEnabled=_mode.SelectedIndex!=(int)GroupSpriteSizeMode.Height;
            _height.IsEnabled=_mode.SelectedIndex!=(int)GroupSpriteSizeMode.Width;
            _natural.IsEnabled=_mode.SelectedIndex!=(int)GroupSpriteSizeMode.Exact;
            _review=Request() is {} request?GroupSpriteSizePlan.Review(_targets,request):null;
            _apply.IsEnabled=_review?.CanApply==true;
            _status.Text=_review is {} valid?EditorLocalization.Format("GroupSpriteSizeSummary",valid.Rows.Count(r=>r.Changed),
                valid.Rows.Count(r=>r.Blocked is null&&!r.Changed),valid.Rows.Count(r=>r.Blocked is not null)):T("GroupSpriteSizeInvalid");
        }
        catch(InvalidDataException error){_review=null;_apply.IsEnabled=false;_status.Text=error.Message;}
        finally{_refreshing=false;}
        Filter();
    }

    private void Filter()
    {
        string q=_search.Text?.Trim()??"";var previous=(_rows.SelectedItem as GroupSpriteSizeRow)?.Target.Id;
        var all=_review?.Rows??[];
        var rows=all.Where(r=>_filter.SelectedIndex switch{1=>r.Changed,2=>r.Blocked is not null,_=>true})
            .Where(r=>Describe(r).Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
        _rows.ItemsSource=rows;_rows.SelectedItem=rows.FirstOrDefault(r=>r.Target.Id==previous)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("GroupColliderShown",rows.Length,all.Length);Select();
    }
    private void Select()
    {
        var row=_rows.SelectedItem as GroupSpriteSizeRow;_sample.Row=row;
        _details.Text=row is null?"":Describe(row);
    }

    /// <summary>Draw nominal before/after extents side by side at the same scale; no camera/rotation or alpha contour is implied.</summary>
    private sealed class SizeSample:Control
    {
        private GroupSpriteSizeRow? _row;
        internal GroupSpriteSizeRow? Row{get=>_row;set{_row=value;InvalidateVisual();}}
        public override void Render(DrawingContext dc)
        {
            base.Render(dc);dc.DrawRectangle(Brush.Parse("#171C25"),null,new Rect(Bounds.Size));
            if(_row is not {} row||row.Blocked is not null||row.BeforeSize is not {} before||row.AfterSize is not {} after||
                Bounds.Width<40||Bounds.Height<28)return;
            double largestW=Math.Max(before.Width,after.Width),largestH=Math.Max(before.Height,after.Height);
            if(largestW<=0||largestH<=0)return;
            double scale=Math.Min((Bounds.Width/2-14)/largestW,(Bounds.Height-14)/largestH);
            Rect Box(Size size,double x)=>new(x-size.Width*scale/2,Bounds.Height/2-size.Height*scale/2,size.Width*scale,size.Height*scale);
            dc.DrawRectangle(Brush.Parse("#35FFC275"),new Pen(Brush.Parse("#FFC275"),2),Box(before,Bounds.Width*.25));
            dc.DrawRectangle(Brush.Parse("#403ACDBD"),new Pen(Brushes.MediumTurquoise,2),Box(after,Bounds.Width*.75));
            dc.DrawLine(new Pen(Brush.Parse("#303947"),1),new Point(Bounds.Width/2,4),new Point(Bounds.Width/2,Bounds.Height-4));
        }
    }
}
