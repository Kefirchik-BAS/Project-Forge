using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Review the exact local zone geometry and complete group outcome before a single Undo.</summary>
internal sealed class GroupTriggerZoneWindow : Window
{
    private readonly Func<GroupTriggerZoneRequest,CancellationToken,Task<GroupTriggerZoneReview>> _inspect;
    private readonly CancellationTokenSource _stop=new();
    private readonly ComboBox _scope=new(){Name="GroupZoneScope"};
    private readonly ComboBox _mode=new(){Name="GroupZoneMode"};
    private readonly TextBox _width=new(){Name="GroupZoneWidth",Text="64",MaxLength=16};
    private readonly TextBox _height=new(){Name="GroupZoneHeight",Text="64",MaxLength=16};
    private readonly TextBox _x=new(){Name="GroupZoneOffsetX",Text="0",MaxLength=16};
    private readonly TextBox _y=new(){Name="GroupZoneOffsetY",Text="0",MaxLength=16};
    private readonly ComboBox _layer=new(){Name="GroupZoneLayer"};
    private readonly CheckBox[] _filters=Enumerable.Range(1,8).Select(i=>new CheckBox{Name="GroupZoneFilter"+i,Content=i.ToString(CultureInfo.InvariantCulture),IsChecked=true}).ToArray();
    private readonly Button _reviewButton=new(){Name="GroupZoneReview"};
    private readonly Button _apply=new(){Name="GroupZoneApply",IsEnabled=false};
    private readonly ListBox _rows=new(){Name="GroupZoneRows"};
    private readonly TextBox _search=new(){Name="GroupZoneSearch",MaxLength=128};
    private readonly TextBlock _count=new(){Name="GroupZoneCount",TextWrapping=TextWrapping.Wrap};
    private readonly ZoneSample _sample=new(){Name="GroupZoneSample"};
    private readonly SelectableTextBlock _report=new(){Name="GroupZoneReport",TextWrapping=TextWrapping.Wrap};
    private GroupTriggerZoneReview? _review;
    private bool _busy,_closed;
    private static string T(string key)=>EditorLocalization.Get(key);
    private static string F(string key,params object[] values)=>EditorLocalization.Format(key,values);

    internal GroupTriggerZoneWindow(int count,Func<GroupTriggerZoneRequest,CancellationToken,Task<GroupTriggerZoneReview>> inspect,
        GroupColliderScope initialScope)
    {
        _inspect=inspect;
        Name="GroupTriggerZoneWindow";Title=T("GroupZoneTitle");Width=960;Height=690;MinWidth=650;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("280,6,*"),RowSpacing=8,ColumnSpacing=5};
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=F("GroupColliderCount",count),FontWeight=FontWeight.SemiBold},
            new TextBlock{Text=T("GroupZoneHelp"),TextWrapping=TextWrapping.Wrap}}});
        Grid.SetColumnSpan(header,3);root.Children.Add(header);
        _scope.ItemsSource=new[]{T("GroupZoneMissing"),T("GroupZoneExisting"),T("GroupZoneBoth")};_scope.SelectedIndex=(int)initialScope;
        _mode.ItemsSource=new[]{T("GroupColliderFit"),T("GroupZoneFitCollider"),T("GroupColliderFixed")};_mode.SelectedIndex=0;
        _layer.ItemsSource=Enumerable.Range(1,8).Select(i=>i.ToString(CultureInfo.InvariantCulture)).ToArray();_layer.SelectedIndex=0;
        _scope.HorizontalAlignment=_mode.HorizontalAlignment=_layer.HorizontalAlignment=HorizontalAlignment.Stretch;
        var fields=new StackPanel{Spacing=6};
        void Field(string title,Control control){fields.Children.Add(new TextBlock{Text=T(title),TextWrapping=TextWrapping.Wrap});fields.Children.Add(control);}
        Field("GroupColliderScopeLabel",_scope);Field("GroupColliderModeLabel",_mode);
        Field("GroupColliderWidthLabel",_width);Field("GroupColliderHeightLabel",_height);
        Field("GroupZoneNewOffsetX",_x);Field("GroupZoneNewOffsetY",_y);Field("GroupColliderNewLayer",_layer);
        var mask=new WrapPanel();foreach(var filter in _filters)mask.Children.Add(filter);
        Field("GroupZoneNewMask",mask);
        fields.Children.Add(new TextBlock{Text=T("GroupZonePreserveHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11});
        var left=StudioDialog.Section(T("RecipeEditSettings"),new ScrollViewer{Content=fields,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        Grid.SetRow(left,1);root.Children.Add(left);StudioDialog.Divider(root,1,1,"StudioGroupZoneDivider");
        _search.PlaceholderText=T("GroupColliderSearch");
        var reviewGrid=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=5,Children={_search}};
        var details=new Grid{ColumnDefinitions=new("1.45*,*"),ColumnSpacing=7,Children={_rows}};
        var drawing=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=4,Children={new TextBlock{
            Text=T("GroupZonePreview"),TextWrapping=TextWrapping.Wrap,FontSize=11}}};
        Grid.SetRow(_sample,1);drawing.Children.Add(_sample);Grid.SetColumn(drawing,1);details.Children.Add(drawing);
        Grid.SetRow(details,1);reviewGrid.Children.Add(details);Grid.SetRow(_count,2);reviewGrid.Children.Add(_count);
        var right=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=6,Children={StudioDialog.Section(T("GroupColliderResults"),reviewGrid)}};
        var summary=StudioAssetCatalog.Surface(new ScrollViewer{Content=_report,MaxHeight=120});Grid.SetRow(summary,1);right.Children.Add(summary);
        Grid.SetColumn(right,2);Grid.SetRow(right,1);root.Children.Add(right);
        _reviewButton.Content=T("GroupColliderReview");_apply.Content=T("GroupZoneApply");_apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupZoneCancel",Content=T("Cancel"),IsCancel=true};
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,_reviewButton,_apply}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);root.Children.Add(footer);Content=root;
        _rows.ItemTemplate=new FuncDataTemplate<GroupTriggerZoneRow>((row,_)=>{
            if(row is null)return null;
            var text=new TextBlock{Text=RowText(row),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)};
            if(row.Blocked is not null)text.Foreground=Brushes.Gold;return text;
        });
        _search.TextChanged+=(_,_)=>RefreshRows();_rows.SelectionChanged+=(_,_)=>_sample.Row=_rows.SelectedItem as GroupTriggerZoneRow;
        _scope.SelectionChanged+=(_,_)=>Invalidate();_mode.SelectionChanged+=(_,_)=>Invalidate();_layer.SelectionChanged+=(_,_)=>Invalidate();
        foreach(var field in new[]{_width,_height,_x,_y})field.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty)Invalidate();};
        foreach(var filter in _filters)filter.PropertyChanged+=(_,args)=>{if(args.Property==ToggleButton.IsCheckedProperty)Invalidate();};
        _reviewButton.Click+=async(_,_)=>await ReviewAsync();
        _apply.Click+=(_,_)=>{if(!_busy&&_review is {CanApply:true} review&&Request()==review.Request)Close(review);else Invalidate();};
        cancel.Click+=(_,_)=>Close();Closed+=(_,_)=>{_closed=true;_stop.Cancel();};
        Invalidate();
    }

    /// <summary>Re-read the visible values, not notification timing. Disabled creation-only settings are irrelevant.</summary>
    private GroupTriggerZoneRequest? Request()
    {
        if(_scope.SelectedIndex is <0 or >2||_mode.SelectedIndex is <0 or >2)return null;
        var scope=(GroupColliderScope)_scope.SelectedIndex;var mode=(GroupTriggerZoneSizeMode)_mode.SelectedIndex;
        static bool Number(TextBox field,out double value)=>double.TryParse(field.Text?.Trim().Replace(',', '.'),NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&double.IsFinite(value);
        double width=64,height=64,x=0,y=0;int layer=1,mask=255;
        if(mode==GroupTriggerZoneSizeMode.Fixed&&(!Number(_width,out width)||!Number(_height,out height)))return null;
        if(scope!=GroupColliderScope.Existing)
        {
            if(_layer.SelectedIndex is <0 or >7||!Number(_x,out x)||!Number(_y,out y))return null;
            layer=_layer.SelectedIndex+1;mask=0;
            for(int i=0;i<_filters.Length;i++)if(_filters[i].IsChecked==true)mask|=1<<i;
        }
        var request=new GroupTriggerZoneRequest(scope,mode,width,height,x,y,layer,mask);
        return request.IsValid?request:null;
    }

    private void UpdateFields()
    {
        _scope.IsEnabled=_mode.IsEnabled=!_busy;
        _width.IsEnabled=_height.IsEnabled=!_busy&&_mode.SelectedIndex==(int)GroupTriggerZoneSizeMode.Fixed;
        bool creating=!_busy&&_scope.SelectedIndex!=(int)GroupColliderScope.Existing;
        _x.IsEnabled=_y.IsEnabled=_layer.IsEnabled=creating;
        foreach(var filter in _filters)filter.IsEnabled=creating;
    }

    private void Invalidate()
    {
        var current=Request();UpdateFields();_reviewButton.IsEnabled=!_busy&&current.HasValue;
        if(_review is {} review&&current==review.Request){_apply.IsEnabled=!_busy&&review.CanApply;return;}
        _review=null;_apply.IsEnabled=false;RefreshRows();
        _report.Text=current.HasValue?T("GroupColliderReviewFirst"):T("GroupZoneInvalid");
    }

    private async Task ReviewAsync()
    {
        if(_busy||Request() is not {} request)return;
        _busy=true;_review=null;Invalidate();_report.Text=T("ResourceLoading");
        try
        {
            var review=await _inspect(request,_stop.Token);
            if(_closed||Request()!=request)return;
            _review=review;RefreshRows();
            _report.Text=F("GroupZoneSummary",review.Rows.Count(row=>row.Changed&&!row.Before.HasValue),
                review.Rows.Count(row=>row.Changed&&row.Before.HasValue),review.Rows.Count(row=>!row.Changed&&row.Blocked is null),
                review.Rows.Count(row=>row.Blocked is not null),review.Total,SceneTriggerZone2D.Limit)+
                (review.Error is {} error?"\n"+T(error):review.Rows.Any(row=>row.Blocked is not null)?"\n"+T("GroupZoneBlocked"):"");
        }
        catch(Exception error){if(!_closed)_report.Text=error.Message;}
        finally
        {
            _busy=false;
            if(!_closed){UpdateFields();_reviewButton.IsEnabled=Request().HasValue;_apply.IsEnabled=_review is {CanApply:true} review&&Request()==review.Request;}
        }
    }

    private static string Geometry(SceneTriggerZone2D zone)=>F("GroupZoneGeometry",zone.Width,zone.Height,zone.OffsetX,zone.OffsetY,zone.Layer,zone.CollidesWith);
    private static string RowText(GroupTriggerZoneRow row)=>row.Name+" · "+row.Id.ToString("D")+"\n"+
        (row.Blocked is {} reason?T(reason):row.Skipped?T("GroupZoneSkipped"):
        row.After is {} after?(row.Before is {} before?Geometry(before)+" → "+Geometry(after):Geometry(after))+
            (!row.Changed?" · "+T("GroupZoneUnchanged"):""):T("GroupZoneUnchanged"))+
        (row.Asset is {} asset?" · "+asset:"")+(row.Region is {} region?$" [{region.X},{region.Y} {region.Width}×{region.Height}]":"");

    private void RefreshRows()
    {
        string query=_search.Text?.Trim()??"";Guid? selected=(_rows.SelectedItem as GroupTriggerZoneRow)?.Id;
        var all=_review?.Rows??[];
        var rows=all.Where(row=>RowText(row).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
        _rows.ItemsSource=rows;_rows.SelectedItem=rows.FirstOrDefault(row=>row.Id==selected)??rows.FirstOrDefault();
        _count.Text=F("GroupColliderShown",rows.Length,all.Length);_sample.Row=_rows.SelectedItem as GroupTriggerZoneRow;
    }

    private sealed class ZoneSample:Control
    {
        private GroupTriggerZoneRow? _row;
        internal GroupTriggerZoneRow? Row{get=>_row;set{_row=value;InvalidateVisual();}}
        public override void Render(DrawingContext context)
        {
            base.Render(context);context.DrawRectangle(Brush.Parse("#171C25"),null,new Rect(Bounds.Size));
            if(_row is not {} row||row.After is not {} zone||Bounds.Width<16||Bounds.Height<16)return;
            double halfW=Math.Max(Math.Abs(zone.OffsetX)+zone.Width/2,row.Before is {} a?Math.Abs(a.OffsetX)+a.Width/2:0);
            double halfH=Math.Max(Math.Abs(zone.OffsetY)+zone.Height/2,row.Before is {} b?Math.Abs(b.OffsetY)+b.Height/2:0);
            double scale=Math.Min((Bounds.Width-16)/(2*halfW),(Bounds.Height-16)/(2*halfH));
            var center=new Point(Bounds.Width/2,Bounds.Height/2);
            Rect RectFor(SceneTriggerZone2D item)=>new(center.X+(item.OffsetX-item.Width/2)*scale,
                center.Y+(item.OffsetY-item.Height/2)*scale,item.Width*scale,item.Height*scale);
            context.DrawRectangle(Brush.Parse("#403ACDBD"),new Pen(Brushes.MediumTurquoise,2),RectFor(zone));
            if(row.Before is {} before)context.DrawRectangle(null,new Pen(Brush.Parse("#FFC275"),2),RectFor(before));
            var cross=new Pen(Brushes.MediumTurquoise,1);
            context.DrawLine(cross,new Point(center.X-5,center.Y),new Point(center.X+5,center.Y));
            context.DrawLine(cross,new Point(center.X,center.Y-5),new Point(center.X,center.Y+5));
        }
    }
}
