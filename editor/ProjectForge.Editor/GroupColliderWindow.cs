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

    internal GroupColliderWindow(int count, Func<GroupColliderRequest, CancellationToken, Task<GroupColliderReview>> inspect)
    {
        _inspect = inspect;
        Title=T("GroupColliderTitle");Width=920;Height=620;MinWidth=650;MinHeight=440;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("280,6,*"),RowSpacing=8,ColumnSpacing=5};
        var intro=new StackPanel{Spacing=5,Children={
            new TextBlock{Text=EditorLocalization.Format("GroupColliderCount",count),FontWeight=FontWeight.SemiBold},
            new TextBlock{Text=T("GroupColliderHelp"),TextWrapping=TextWrapping.Wrap}}};
        var header=StudioAssetCatalog.Surface(intro);Grid.SetColumnSpan(header,3);root.Children.Add(header);
        _mode.ItemsSource=new[]{T("GroupColliderFit"),T("GroupColliderFixed")};_mode.SelectedIndex=0;
        _layer.ItemsSource=Enumerable.Range(1,8).Select(i=>i.ToString(CultureInfo.InvariantCulture)).ToArray();_layer.SelectedIndex=0;
        _mode.HorizontalAlignment=_layer.HorizontalAlignment=HorizontalAlignment.Stretch;
        var fields=new StackPanel{Spacing=7};string[] labels=["GroupColliderModeLabel","GroupColliderWidthLabel","GroupColliderHeightLabel","ColliderLayer"];
        Control[] controls=[_mode,_width,_height,_layer];
        for(int i=0;i<controls.Length;i++){fields.Children.Add(new TextBlock{Text=T(labels[i]),TextWrapping=TextWrapping.Wrap});fields.Children.Add(controls[i]);}
        var left=StudioDialog.Section(T("GroupColliderTitle"),fields);Grid.SetRow(left,1);root.Children.Add(left);
        StudioDialog.Divider(root,1,1,"StudioGroupColliderDivider");
        _search.PlaceholderText=T("GroupColliderSearch");
        _filter.ItemsSource=new[]{T("GroupColliderAll"),T("GroupColliderNew"),T("GroupColliderExistingFilter"),T("GroupColliderBlocked")};_filter.SelectedIndex=0;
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
        if (_mode.SelectedIndex is < 0 or > 1 || _layer.SelectedIndex is < 0 or > 7) return null;
        if (_mode.SelectedIndex == 0) return new(true, 0, 0, _layer.SelectedIndex + 1);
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
        _width.IsEnabled = _height.IsEnabled = !_busy && _mode.SelectedIndex == 1;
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

    /// <summary>Inspect all targets once, retaining the exact complete result for confirmation.</summary>
    private async Task ReviewAsync()
    {
        if (_busy || Request() is not { } request) return;
        _busy = true; _review = null; Invalidate();
        _mode.IsEnabled = _layer.IsEnabled = false; _report.Text = T("ResourceLoading");
        try
        {
            var review = await _inspect(request, _stop.Token);
            if (_closed || Request() != request) return;
            _review = review;
            var rows=review.Rows.Select(RowText);
            _report.Text = EditorLocalization.Format("GroupColliderReviewCounts", review.Rows.Count(row => row.Box.HasValue),
                review.Rows.Count(row => row.Existing), review.Rows.Count(row => row.Blocked is not null)) + "\n\n" + string.Join("\n\n", rows);
            RefreshRows();
        }
        catch (Exception error) { if (!_closed) _report.Text = error.Message; }
        finally
        {
            _busy = false;
            if (!_closed)
            {
                _mode.IsEnabled = _layer.IsEnabled = true;
                _width.IsEnabled = _height.IsEnabled = _mode.SelectedIndex == 1;
                _reviewButton.IsEnabled = Request().HasValue; _apply.IsEnabled = _review is {CanApply:true} reviewed&&Request()==reviewed.Request;
            }
        }
    }

    /// <summary>Report exact reviewed local dimensions or the original reason why no collider is proposed.</summary>
    private static string RowText(GroupColliderRow row)=>row.Name+" · "+row.Id.ToString("D")+"\n"+
        (row.Blocked is {} reason?T(reason):row.Existing?T("GroupColliderExisting"):
            row.Box is {} shape?EditorLocalization.Format("GroupColliderDimensions",shape.Width,shape.Height,shape.Layer):T("GroupColliderInvalid"))+
        (row.Asset is {} path?" · "+path:"")+(row.Region is {} crop?$" [{crop.X},{crop.Y} {crop.Width}×{crop.Height}]":"");

    /// <summary>Filter only the review board. The complete request and blockers remain unchanged.</summary>
    private void RefreshRows()
    {
        string query=_search.Text?.Trim()??"";var previous=(_rows.SelectedItem as GroupColliderRow)?.Id;
        var all=_review?.Rows??[];
        var rows=all.Where(r=>_filter.SelectedIndex switch{1=>r.Box.HasValue,2=>r.Existing,3=>r.Blocked is not null,_=>true})
            .Where(r=>RowText(r).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
        _rows.ItemsSource=rows;_rows.SelectedItem=rows.FirstOrDefault(r=>r.Id==previous)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("GroupColliderShown",rows.Length,all.Length);RefreshSample();
    }

    /// <summary>Only a proposed local rectangle is drawn; existing or blocked geometry is not guessed.</summary>
    private void RefreshSample()=>_sample.Box=(_rows.SelectedItem as GroupColliderRow)?.Box;

    private sealed class ColliderSample:Control
    {
        private SceneBox2D? _box;
        internal SceneBox2D? Box{get=>_box;set{_box=value;InvalidateVisual();}}
        public override void Render(DrawingContext context)
        {
            base.Render(context);context.DrawRectangle(Brush.Parse("#171C25"),null,new Rect(Bounds.Size));
            if(_box is not {} box||Bounds.Width<12||Bounds.Height<12)return;
            double scale=Math.Min((Bounds.Width-12)/box.Width,(Bounds.Height-12)/box.Height);
            double w=box.Width*scale,h=box.Height*scale;
            var rect=new Rect((Bounds.Width-w)/2,(Bounds.Height-h)/2,w,h);
            context.DrawRectangle(Brush.Parse("#403ACDBD"),new Pen(Brushes.MediumTurquoise,2),rect);
            var center=rect.Center;var cross=new Pen(Brushes.MediumTurquoise,1);
            context.DrawLine(cross,new Point(center.X-5,center.Y),new Point(center.X+5,center.Y));
            context.DrawLine(cross,new Point(center.X,center.Y-5),new Point(center.X,center.Y+5));
        }
    }
}
