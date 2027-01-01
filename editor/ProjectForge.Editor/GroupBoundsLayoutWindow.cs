using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Explicit source and operation, with a complete read-only review and a separate commit.</summary>
internal sealed class GroupBoundsLayoutWindow:Window
{
    private readonly Func<GroupBoundsRequest,CancellationToken,Task<GroupBoundsReview>> _inspect;
    private readonly CancellationTokenSource _stop=new();
    private readonly ComboBox _source=new(){Name="GroupBoundsSource"};
    private readonly ComboBox _operation=new(){Name="GroupBoundsOperation"};
    private readonly TextBox _search=new(){Name="GroupBoundsSearch",MaxLength=128};
    private readonly ComboBox _filter=new(){Name="GroupBoundsFilter"};
    private readonly ListBox _rows=new(){Name="GroupBoundsRows"};
    private readonly TextBlock _count=new(){Name="GroupBoundsShown",FontSize=11};
    private readonly TextBlock _details=new(){Name="GroupBoundsDetails",TextWrapping=TextWrapping.Wrap,FontSize=11};
    private readonly TextBlock _status=new(){Name="GroupBoundsStatus",TextWrapping=TextWrapping.Wrap};
    private readonly BoundsChart _chart=new(){Name="GroupBoundsChart"};
    private readonly Button _reviewButton=new(){Name="GroupBoundsReview"};
    private readonly Button _apply=new(){Name="GroupBoundsApply",IsEnabled=false};
    private GroupBoundsReview? _review;
    private bool _busy,_closed;
    private static string T(string key)=>EditorLocalization.Get(key);
    private static string N(double value)=>value.ToString("G15",CultureInfo.InvariantCulture);

    internal GroupBoundsLayoutWindow(int count,GroupBoundsSource initialSource,Func<GroupBoundsRequest,CancellationToken,Task<GroupBoundsReview>> inspect)
    {
        _inspect=inspect;
        Name="GroupBoundsLayoutWindow";Title=T("GroupBoundsLayoutTitle");Width=1060;Height=650;MinWidth=720;MinHeight=460;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("260,6,*"),RowSpacing=8,ColumnSpacing=6};
        var intro=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=EditorLocalization.Format("GroupBoundsCount",count),FontWeight=FontWeight.SemiBold},
            new TextBlock{Text=T("GroupBoundsHelp"),TextWrapping=TextWrapping.Wrap,FontSize=12}}});
        Grid.SetColumnSpan(intro,3);root.Children.Add(intro);
        _source.ItemsSource=new[]{T("GroupBoundsSprite"),T("GroupBoundsCollider")};_source.SelectedIndex=(int)initialSource;
        _operation.ItemsSource=new[]{T("GroupBoundsLeft"),T("GroupBoundsCenterX"),T("GroupBoundsRight"),T("GroupBoundsTop"),
            T("GroupBoundsCenterY"),T("GroupBoundsBottom"),T("GroupBoundsGapX"),T("GroupBoundsGapY")};_operation.SelectedIndex=0;
        _source.HorizontalAlignment=_operation.HorizontalAlignment=HorizontalAlignment.Stretch;
        var fields=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=T("GroupBoundsSourceLabel"),FontWeight=FontWeight.SemiBold},_source,
            new TextBlock{Text=T("GroupBoundsSourceHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11},
            new TextBlock{Text=T("GroupBoundsOperationLabel"),FontWeight=FontWeight.SemiBold},_operation,
            new TextBlock{Text=T("GroupBoundsOperationHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11}}};
        var left=StudioDialog.Section(T("GroupBoundsSettings"),new ScrollViewer{Content=fields,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        Grid.SetRow(left,1);root.Children.Add(left);StudioDialog.Divider(root,1,1,"GroupBoundsDivider");
        _search.PlaceholderText=T("GroupBoundsSearch");
        _filter.ItemsSource=new[]{T("GroupColliderAll"),T("GroupBoundsChanged"),T("GroupColliderBlocked")};_filter.SelectedIndex=0;
        var list=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5,Children={_search}};
        Grid.SetRow(_filter,1);list.Children.Add(_filter);Grid.SetRow(_rows,2);list.Children.Add(_rows);
        Grid.SetRow(_count,3);list.Children.Add(_count);
        _rows.ItemTemplate=new FuncDataTemplate<GroupBoundsRow>((row,_)=>row is null?null:
            new TextBlock{Text=Describe(row),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4),FontSize=12,
                Foreground=Brush.Parse(row.Blocked is not null?"#FFA78F":row.Changed?"#A4D7B3":"#BDC8D8")});
        var preview=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=5,Children={
            new TextBlock{Text=T("GroupBoundsPreviewHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11}}};
        Grid.SetRow(_chart,1);preview.Children.Add(_chart);Grid.SetRow(_details,2);preview.Children.Add(_details);
        var right=new Grid{ColumnDefinitions=new("1*,1.25*"),ColumnSpacing=8,Children={StudioDialog.Section(T("GroupBoundsTargets"),list)}};
        var chartSection=StudioDialog.Section(T("GroupBoundsPreview"),preview);
        Grid.SetColumn(chartSection,1);right.Children.Add(chartSection);Grid.SetColumn(right,2);Grid.SetRow(right,1);root.Children.Add(right);
        _reviewButton.Content=T("GroupBoundsReview");_apply.Content=T("GroupBoundsApply");_apply.Classes.Add("primary");
        var cancel=new Button{Name="GroupBoundsCancel",Content=T("Cancel"),IsCancel=true};
        var bottom=new StackPanel{Spacing=6,Children={_status,new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,
            Children={cancel,_reviewButton,_apply}}}};
        Grid.SetColumnSpan(bottom,3);Grid.SetRow(bottom,2);root.Children.Add(bottom);Content=root;
        _source.SelectionChanged+=(_,_)=>Invalidate();_operation.SelectionChanged+=(_,_)=>Invalidate();
        _search.TextChanged+=(_,_)=>Filter();_filter.SelectionChanged+=(_,_)=>Filter();_rows.SelectionChanged+=(_,_)=>Select();
        _reviewButton.Click+=async(_,_)=>await ReviewAsync();
        cancel.Click+=(_,_)=>Close(null);
        _apply.Click+=(_,_)=>{if(!_busy&&_review is {CanApply:true} review&&Request()==review.Request)Close(review);};
        Closed+=(_,_)=>{_closed=true;_stop.Cancel();};
        Invalidate();
    }

    /// <summary>Read the current actual selection; equivalent late ComboBox notifications retain a valid review.</summary>
    private GroupBoundsRequest? Request()=>_source.SelectedIndex is >=0 and <=1&&_operation.SelectedIndex is >=0 and <=7
        ?new((GroupBoundsSource)_source.SelectedIndex,(GroupBoundsOperation)_operation.SelectedIndex):null;

    private void Invalidate()
    {
        var request=Request();
        _source.IsEnabled=_operation.IsEnabled=!_busy;
        _reviewButton.IsEnabled=!_busy&&request is not null;
        if(_review is {} review&&request==review.Request)
        {_apply.IsEnabled=!_busy&&review.CanApply;return;}
        _review=null;_apply.IsEnabled=false;_status.Text=T("GroupBoundsReviewFirst");Filter();
    }

    /// <summary>Read and prepare all sources for this exact request; cancellation/changed inputs cannot reuse an old result.</summary>
    private async Task ReviewAsync()
    {
        if(_busy||Request() is not {} request)return;
        _busy=true;_review=null;Invalidate();_status.Text=T("ResourceLoading");
        try
        {
            var review=await _inspect(request,_stop.Token);
            if(_closed||Request()!=request)return;
            _review=review;Filter();
            string counts=EditorLocalization.Format("GroupBoundsSummary",review.Rows.Count(r=>r.Changed),
                review.Rows.Count(r=>r.Blocked is not null),review.Rows.Length);
            _status.Text=counts+(review.Error is {} problem?"\n"+T(problem):review.Gap is {} gap?
                "\n"+EditorLocalization.Format("GroupBoundsGapResult",N(gap)):"");
        }
        catch(Exception error){if(!_closed)_status.Text=error.Message;}
        finally
        {
            _busy=false;
            if(!_closed)
            {_source.IsEnabled=_operation.IsEnabled=true;_reviewButton.IsEnabled=Request() is not null;
                _apply.IsEnabled=_review is {CanApply:true} review&&review.Request==Request();}
        }
    }

    private static string FormatBounds(GroupWorldBounds? bounds)=>bounds is {} b?$"[{N(b.Left)}, {N(b.Top)}] – [{N(b.Right)}, {N(b.Bottom)}]":"—";

    /// <summary>Show real source/crop, world envelope and origin coordinates, never a generic object marker.</summary>
    private static string Describe(GroupBoundsRow row)
    {
        var t=row.Target;
        string crop=t.Region is {} r?$" [{r.X},{r.Y} {r.Width}×{r.Height}]":"";
        string text=t.Name+" · "+t.Id.ToString("D")+(t.Asset is {} asset?"\n"+asset+crop:"")+"\n"+FormatBounds(t.Bounds);
        if(row.Blocked is {} error)return text+"\n"+T(error);
        return row.After is {} pose?text+" → "+FormatBounds(row.AfterBounds)+"\n"+
            EditorLocalization.Format("GroupBoundsOrigin",N(t.Before.PositionX),N(t.Before.PositionY),N(pose.PositionX),N(pose.PositionY)):text;
    }

    private void Filter()
    {
        string q=_search.Text?.Trim()??"";var previous=(_rows.SelectedItem as GroupBoundsRow)?.Target.Id;
        var all=_review?.Rows??[];
        var rows=all.Where(r=>_filter.SelectedIndex switch{1=>r.Changed,2=>r.Blocked is not null,_=>true})
            .Where(r=>Describe(r).Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray();
        _rows.ItemsSource=rows;_rows.SelectedItem=rows.FirstOrDefault(r=>r.Target.Id==previous)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("GroupColliderShown",rows.Length,all.Length);
        // Filtering the list never hides an obstacle or changes the actual reviewed geometries in the diagram.
        _chart.Rows=all;Select();
    }
    private void Select()
    {
        var row=_rows.SelectedItem as GroupBoundsRow;_chart.Selected=row?.Target.Id;_details.Text=row is null?"":Describe(row);
    }

    /// <summary>Draw complete before/after envelopes at a common world scale; the selected row is outlined more strongly.</summary>
    private sealed class BoundsChart:Control
    {
        private GroupBoundsRow[] _rows=[];
        private Guid? _selected;
        internal GroupBoundsRow[] Rows{get=>_rows;set{_rows=value;InvalidateVisual();}}
        internal Guid? Selected{get=>_selected;set{_selected=value;InvalidateVisual();}}
        public override void Render(DrawingContext dc)
        {
            base.Render(dc);dc.DrawRectangle(Brush.Parse("#171C25"),null,new Rect(Bounds.Size));
            if(Bounds.Width<60||Bounds.Height<28)return;
            var all=_rows.SelectMany(r=>new[]{r.Target.Bounds,r.AfterBounds}).Where(b=>b?.IsValid==true).Select(b=>b!.Value).ToArray();
            if(all.Length==0)return;
            double left=all.Min(b=>b.Left),top=all.Min(b=>b.Top),w=all.Max(b=>b.Right)-left,h=all.Max(b=>b.Bottom)-top;
            double scale=Math.Min((Bounds.Width/2-16)/w,(Bounds.Height-16)/h);
            double originX=(Bounds.Width/2-w*scale)/2,originY=(Bounds.Height-h*scale)/2;
            if(!double.IsFinite(scale)||scale<=0)return;
            Rect Project(GroupWorldBounds b,bool after)=>new(originX+(b.Left-left)*scale+(after?Bounds.Width/2:0),
                originY+(b.Top-top)*scale,b.Width*scale,b.Height*scale);
            dc.DrawLine(new Pen(Brush.Parse("#303947"),1),new Point(Bounds.Width/2,4),new Point(Bounds.Width/2,Bounds.Height-4));
            foreach(var row in _rows.OrderBy(r=>r.Target.Id==_selected))
            {
                double thickness=row.Target.Id==_selected?3:1.3;
                if(row.Target.Bounds is {} before&&before.IsValid)
                    dc.DrawRectangle(Brush.Parse("#25FFC275"),new Pen(Brush.Parse("#FFC275"),thickness),Project(before,false));
                if(row.AfterBounds is {} after&&after.IsValid)
                    dc.DrawRectangle(Brush.Parse("#273ACDBD"),new Pen(Brushes.MediumTurquoise,thickness),Project(after,true));
            }
        }
    }
}
