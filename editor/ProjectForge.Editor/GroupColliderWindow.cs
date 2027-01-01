using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Review exact existing/missing colliders and local box dimensions before committing one group edit.</summary>
internal sealed class GroupColliderWindow : Window
{
    private readonly Func<GroupColliderRequest, CancellationToken, Task<GroupColliderReview>> _inspect;
    private readonly CancellationTokenSource _stop = new();
    private readonly ComboBox _scope = new() { Name = "GroupColliderScope", SelectedIndex = 0 };
    private readonly ComboBox _mode = new() { Name = "GroupColliderMode", SelectedIndex = 0 };
    private readonly TextBox _width = new() { Name = "GroupColliderWidth", Text = "64", MaxLength = 16 };
    private readonly TextBox _height = new() { Name = "GroupColliderHeight", Text = "36", MaxLength = 16 };
    private readonly ComboBox _layer = new() { Name = "GroupColliderLayer", SelectedIndex = 0 };
    private readonly Button _reviewButton = new() { Name = "GroupColliderReview" };
    private readonly Button _apply = new() { Name = "GroupColliderApply", IsEnabled = false };
    private readonly TextBox _search=new(){Name="GroupColliderSearch",MaxLength=128};
    private readonly ComboBox _filter=new(){Name="GroupColliderFilter",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly ListBox _rows=new(){Name="GroupColliderRows"};
    private readonly TextBlock _count=new(){Name="GroupColliderShown",Opacity=.8,FontSize=11};
    private readonly ColliderSample _sample=new(){Name="GroupColliderSample"};
    private readonly SelectableTextBlock _report = new() { Name = "GroupColliderReport", TextWrapping = TextWrapping.Wrap };
    private GroupColliderReview? _review;
    private bool _busy, _closed;
    private static string T(string key) => EditorLocalization.Get(key);

    internal GroupColliderWindow(int count, Func<GroupColliderRequest, CancellationToken, Task<GroupColliderReview>> inspect,
        GroupColliderScope initialScope=GroupColliderScope.Missing)
    {
        _inspect = inspect;
        Title=T("GroupColliderTitle");Width=960;Height=670;MinWidth=650;MinHeight=470;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("280,6,*"),RowSpacing=8,ColumnSpacing=5};
        var intro=new StackPanel{Spacing=5,Children={
            new TextBlock{Text=EditorLocalization.Format("GroupColliderCount",count),FontWeight=FontWeight.SemiBold},
            new TextBlock{Text=T("GroupColliderHelp"),TextWrapping=TextWrapping.Wrap}}};
        var header=StudioAssetCatalog.Surface(intro);Grid.SetColumnSpan(header,3);root.Children.Add(header);
        _scope.ItemsSource=new[]{T("GroupColliderScopeMissing"),T("GroupColliderScopeExisting"),T("GroupColliderScopeBoth")};
        _scope.SelectedIndex=(int)initialScope;
        _mode.ItemsSource=new[]{T("GroupColliderFit"),T("GroupColliderFixed")};_mode.SelectedIndex=0;
        _layer.ItemsSource=Enumerable.Range(1,8).Select(i=>i.ToString(CultureInfo.InvariantCulture)).ToArray();_layer.SelectedIndex=0;
        _scope.HorizontalAlignment=_mode.HorizontalAlignment=_layer.HorizontalAlignment=HorizontalAlignment.Stretch;
        var fields=new StackPanel{Spacing=7};string[] labels=["GroupColliderScopeLabel","GroupColliderModeLabel","GroupColliderWidthLabel","GroupColliderHeightLabel","GroupColliderNewLayer"];
        Control[] controls=[_scope,_mode,_width,_height,_layer];
        for(int i=0;i<controls.Length;i++){fields.Children.Add(new TextBlock{Text=T(labels[i]),TextWrapping=TextWrapping.Wrap});fields.Children.Add(controls[i]);}
        fields.Children.Add(new TextBlock{Text=T("GroupColliderRefitHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11});
        var left=StudioDialog.Section(T("GroupColliderTitle"),new ScrollViewer{Content=fields,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});Grid.SetRow(left,1);root.Children.Add(left);
        StudioDialog.Divider(root,1,1,"StudioGroupColliderDivider");
        _search.PlaceholderText=T("GroupColliderSearch");
        _filter.ItemsSource=new[]{T("GroupColliderAll"),T("GroupColliderNew"),T("GroupColliderExistingFilter"),T("GroupColliderBlocked"),T("GroupColliderRefitFilter")};_filter.SelectedIndex=0;
        var preview=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5,Children={_search}};
        Grid.SetRow(_filter,1);preview.Children.Add(_filter);
        // Keep the reviewed row and its geometry visible side by side even at compact window height.
        var details=new Grid{ColumnDefinitions=new("1.3*,*"),ColumnSpacing=7,Children={_rows}};
        var drawing=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=4,Children={new TextBlock{
            Text=T("GroupColliderPreview"),TextWrapping=TextWrapping.Wrap,FontSize=11}}};
        Grid.SetRow(_sample,1);drawing.Children.Add(_sample);Grid.SetColumn(drawing,1);details.Children.Add(drawing);
        Grid.SetRow(details,2);preview.Children.Add(details);Grid.SetRow(_count,3);preview.Children.Add(_count);
        var right=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=6,Children={StudioDialog.Section(T("GroupColliderResults"),preview)}};
        var summary=StudioAssetCatalog.Surface(new ScrollViewer{Content=_report,MaxHeight=120});Grid.SetRow(summary,1);right.Children.Add(summary);
        Grid.SetColumn(right,2);Grid.SetRow(right,1);root.Children.Add(right);
        _reviewButton.Content=T("GroupColliderReview");_apply.Content=T("GroupColliderApply");_apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupColliderCancel",Content=T("Cancel"),IsCancel=true};
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,_reviewButton,_apply}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);root.Children.Add(footer);Content=root;
        _rows.ItemTemplate=new FuncDataTemplate<GroupColliderRow>((row,_)=>row is null?null:new TextBlock{Text=RowText(row),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
        _search.TextChanged+=(_,_)=>RefreshRows();_filter.SelectionChanged+=(_,_)=>RefreshRows();_rows.SelectionChanged+=(_,_)=>RefreshSample();
        _scope.SelectionChanged+=(_,_)=>{if(_scope.SelectedIndex!=0)_mode.SelectedIndex=0;Invalidate();};
        _mode.SelectionChanged += (_, _) => Invalidate();
        _width.TextChanged += (_, _) => Invalidate(); _height.TextChanged += (_, _) => Invalidate();
        _layer.SelectionChanged += (_, _) => Invalidate();
        _reviewButton.Click += async (_, _) => await ReviewAsync();
        _apply.Click += (_, _) =>
        {
            if (!_busy && _review is { CanApply: true } reviewed && Request() == reviewed.Request) Close(reviewed);
        };
        cancel.Click += (_, _) => Close();
        Closed += (_, _) => { _closed = true; _stop.Cancel(); };
        Invalidate();
    }

    /// <summary>Read raw input at confirmation; fixed local dimensions accept either decimal separator.</summary>
    private GroupColliderRequest? Request()
    {
        if (_scope.SelectedIndex is <0 or >2 || _mode.SelectedIndex is < 0 or > 1 || _layer.SelectedIndex is < 0 or > 7) return null;
        var scope=(GroupColliderScope)_scope.SelectedIndex;
        if (_mode.SelectedIndex == 0 || scope!=GroupColliderScope.Missing)
            return new(true,0,0,scope==GroupColliderScope.Existing?1:_layer.SelectedIndex+1,scope);
        static bool Number(string? text, out double value) => double.TryParse(text?.Trim().Replace(',', '.'),
            NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
        if (!Number(_width.Text, out double w) || !Number(_height.Text, out double h)) return null;
        var request = new GroupColliderRequest(false, w, h, _layer.SelectedIndex + 1);
        return request.IsValid ? request : null;
    }

    /// <summary>Clear the review whenever the actual request changes, not for late equivalent notifications.</summary>
    private void Invalidate()
    {
        var current = Request();
        UpdateFields();
        _reviewButton.IsEnabled = !_busy && current.HasValue;
        // Avalonia can deliver TextChanged/SelectionChanged after a completed review. The visible
        // parsed values, not notification timing, determine whether the review is still current.
        if (_review is { } reviewed && current == reviewed.Request)
        {
            _apply.IsEnabled = !_busy && reviewed.CanApply;
            return;
        }
        _review = null; _apply.IsEnabled = false;RefreshRows();
        _report.Text = current.HasValue ? T("GroupColliderReviewFirst") : T("GroupColliderInvalid");
    }

    /// <summary>Only new shapes use a layer or fixed dimensions. Existing shapes always preserve their authored filter.</summary>
    private void UpdateFields()
    {
        bool missing=_scope.SelectedIndex==0;
        _scope.IsEnabled=!_busy;_mode.IsEnabled=!_busy&&missing;
        _layer.IsEnabled=!_busy&&_scope.SelectedIndex!=(int)GroupColliderScope.Existing;
        _width.IsEnabled=_height.IsEnabled=!_busy&&missing&&_mode.SelectedIndex==1;
        _apply.Content=T(missing?"GroupColliderApply":"GroupColliderRefitApply");
    }

    /// <summary>Inspect all targets once, retaining the exact complete result for confirmation.</summary>
    private async Task ReviewAsync()
    {
        if (_busy || Request() is not { } request) return;
        _busy = true; _review = null; Invalidate();
        UpdateFields(); _report.Text = T("ResourceLoading");
        try
        {
            var review = await _inspect(request, _stop.Token);
            if (_closed || Request() != request) return;
            _review = review;
            var rows=review.Rows.Select(RowText);
            string summary=request.Scope==GroupColliderScope.Missing
                ?EditorLocalization.Format("GroupColliderReviewCounts",review.Rows.Count(row=>row.Box.HasValue),
                    review.Rows.Count(row=>row.Existing),review.Rows.Count(row=>row.Blocked is not null))
                :EditorLocalization.Format("GroupColliderRefitCounts",review.Rows.Count(row=>row.Box.HasValue&&!row.Existing),
                    review.Rows.Count(row=>row.Box.HasValue&&row.Existing),review.Rows.Count(row=>row.Box is null&&row.Blocked is null),
                    review.Rows.Count(row=>row.Blocked is not null));
            _report.Text=summary+"\n\n"+string.Join("\n\n",rows);
            RefreshRows();
        }
        catch (Exception error) { if (!_closed) _report.Text = error.Message; }
        finally
        {
            _busy = false;
            if (!_closed)
            {
                UpdateFields();
                _reviewButton.IsEnabled = Request().HasValue; _apply.IsEnabled = _review is {CanApply:true} reviewed&&Request()==reviewed.Request;
            }
        }
    }

    /// <summary>Report exact reviewed local dimensions plus separate old geometry and unchanged collision filtering.</summary>
    private static string RowText(GroupColliderRow row)=>row.Name+" · "+row.Id.ToString("D")+"\n"+
        (row.Blocked is {} reason?T(reason):row.Box is {} shape
            ?row.Previous is {} before
                ?EditorLocalization.Format("GroupColliderRefitGeometry",before.Width,before.Height,before.OffsetX,before.OffsetY,
                    shape.Width,shape.Height,shape.Layer,shape.CollidesWith)
                :EditorLocalization.Format("GroupColliderDimensions",shape.Width,shape.Height,shape.Layer)
            :row.Existing?T("GroupColliderExisting"):T("GroupColliderRefitSkipped"))+
        (row.Asset is {} path?" · "+path:"")+(row.Region is {} crop?$" [{crop.X},{crop.Y} {crop.Width}×{crop.Height}]":"");

    /// <summary>Filter only the review board. The complete request and blockers remain unchanged.</summary>
    private void RefreshRows()
    {
        string query=_search.Text?.Trim()??"";var previous=(_rows.SelectedItem as GroupColliderRow)?.Id;
        var all=_review?.Rows??[];
        var rows=all.Where(r=>_filter.SelectedIndex switch{1=>r.Box.HasValue&&!r.Existing,2=>r.Existing&&!r.Box.HasValue,3=>r.Blocked is not null,4=>r.Existing&&r.Box.HasValue,_=>true})
            .Where(r=>RowText(r).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
        _rows.ItemsSource=rows;_rows.SelectedItem=rows.FirstOrDefault(r=>r.Id==previous)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("GroupColliderShown",rows.Length,all.Length);RefreshSample();
    }

    /// <summary>Draw reviewed contours in the same scale; old contour is amber and new rectangle teal.</summary>
    private void RefreshSample()=>_sample.Row=_rows.SelectedItem as GroupColliderRow;

    private sealed class ColliderSample:Control
    {
        private GroupColliderRow? _row;
        internal GroupColliderRow? Row{get=>_row;set{_row=value;InvalidateVisual();}}
        public override void Render(DrawingContext context)
        {
            base.Render(context);context.DrawRectangle(Brush.Parse("#171C25"),null,new Rect(Bounds.Size));
            if(_row is not {} row||row.Box is not {} box||Bounds.Width<16||Bounds.Height<16)return;
            var old=row.Previous;
            double halfW=Math.Max(box.Width/2,old is {} beforeW?Math.Abs(beforeW.OffsetX)+beforeW.Width/2:0);
            double halfH=Math.Max(box.Height/2,old is {} beforeH?Math.Abs(beforeH.OffsetY)+beforeH.Height/2:0);
            double scale=Math.Min((Bounds.Width-16)/(2*halfW),(Bounds.Height-16)/(2*halfH));
            var center=new Point(Bounds.Width/2,Bounds.Height/2);
            Rect Geometry(SceneBox2D shape)=>new(center.X+(shape.OffsetX-shape.Width/2)*scale,
                center.Y+(shape.OffsetY-shape.Height/2)*scale,shape.Width*scale,shape.Height*scale);
            context.DrawRectangle(Brush.Parse("#403ACDBD"),new Pen(Brushes.MediumTurquoise,2),Geometry(box));
            if(old is {} before)context.DrawRectangle(null,new Pen(Brush.Parse("#FFC275"),2),Geometry(before));
            var cross=new Pen(Brushes.MediumTurquoise,1);
            context.DrawLine(cross,new Point(center.X-5,center.Y),new Point(center.X+5,center.Y));
            context.DrawLine(cross,new Point(center.X,center.Y-5),new Point(center.X,center.Y+5));
        }
    }
}
