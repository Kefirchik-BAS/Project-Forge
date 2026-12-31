using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Review an exact sprite/material and its selected objects before a single authoring edit.</summary>
internal sealed class ResourceAssignmentWindow : Window
{
    internal ResourceAssignmentWindow(ResourceAssignmentReview review)
    {
        string T(string key) => EditorLocalization.Get(key);
        Title = T("ResourceAssignTitle"); Width=910;Height=620;MinWidth=650;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var source=new StackPanel{Spacing=6,Children={
            new SelectableTextBlock{Text=review.Entry.Name+" · "+review.Entry.RelativePath,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold},
            new TextBlock{Text=T(review.Material is null?"ResourceAssignSpriteHelp":"ResourceAssignMaterialHelp"),TextWrapping=TextWrapping.Wrap}}};
        AssignmentSpritePreview? spritePreview=null;
        if(review.Material is {} material)
        {
            source.Children.Add(new Border{Height=48,CornerRadius=new CornerRadius(4),
                Background=new SolidColorBrush(Color.Parse(material.Tint),material.Opacity/100d)});
            source.Children.Add(new TextBlock{Text=EditorLocalization.Format("GroupMaterialsPreview",material.Tint,material.Opacity,
                T(material.Blend==0?"MaterialNormal":"MaterialAdditive")),TextWrapping=TextWrapping.Wrap});
        }
        else if(review.ImageBytes is {} data&&review.Size is {} size)
        {
            using var stream=new MemoryStream(data,writable:false);
            var bitmap=new Bitmap(stream);
            spritePreview=new AssignmentSpritePreview(bitmap){Name="ResourceAssignImagePreview",Height=145};
            source.Children.Add(spritePreview);
            source.Children.Add(new TextBlock{Text=T("ResourceAssignPreviewRaw"),TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.8});
            source.Children.Add(new TextBlock{Text=$"{size.Width} × {size.Height}",HorizontalAlignment=HorizontalAlignment.Center});
            Closed+=(_,_)=>bitmap.Dispose();
        }
        var totals=new TextBlock{Name="ResourceAssignTotals",TextWrapping=TextWrapping.Wrap,
            Text=EditorLocalization.Format("ResourceAssignCounts",review.Rows.Count(row=>row.Changed),
                review.Rows.Count(row=>row.Blocked is not null),review.Rows.Length)};
        var search=new TextBox{Name="ResourceAssignSearch",PlaceholderText=T("ResourceAssignSearch"),MaxLength=128};
        var filter=new ComboBox{Name="ResourceAssignFilter",ItemsSource=new[]{T("ResourceAssignAll"),T("ResourceAssignChangedRows"),
            T("ResourceAssignBlockedRows"),T("ResourceAssignUnchanged")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var count=new TextBlock{Name="ResourceAssignCount",FontSize=11,Opacity=.8};
        var list=new ListBox{Name="ResourceAssignRows"};
        string State(ResourceAssignmentRow row)=>T(row.Blocked is not null?"ResourceAssignBlockedRows":row.Changed?"ResourceAssignChangedRows":"ResourceAssignUnchanged");
        IBrush ColorOf(ResourceAssignmentRow row)=>row.Blocked is not null?Brushes.Salmon:row.Changed?Brushes.LightGreen:Brushes.LightGray;
        list.ItemTemplate=new FuncDataTemplate<ResourceAssignmentRow>((row,_)=>row is null?null:new StackPanel{
            Margin=new Thickness(4),Spacing=3,Children={
                new TextBlock{Text=row.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=State(row),Foreground=ColorOf(row),FontSize=11,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=row.Id.ToString("D"),Opacity=.65,FontSize=10}}});
        var summary=new SelectableTextBlock{Name="ResourceAssignReport",TextWrapping=TextWrapping.Wrap};
        var selected=new TextBlock{Name="ResourceAssignSelected",FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var details=new StackPanel{Spacing=8,Children={StudioAssetCatalog.Surface(source),StudioAssetCatalog.Surface(summary)}};
        var cancel=new Button{Name="ResourceAssignCancel",Content=T("Cancel"),IsCancel=true};
        var apply=new Button{Name="ResourceAssignApply",Content=T("ResourceAssignApply"),IsEnabled=review.CanApply};
        apply.Classes.Add("primary");
        cancel.Click+=(_,_)=>Close(false);
        apply.Click+=(_,_)=>{if(review.CanApply)Close(true);};
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        var filters=new StackPanel{Spacing=5,Children={search,filter}};
        Content=StudioAssetCatalog.Build(this,Title,totals,search,filters,list,count,selected,details,footer,"StudioResourceAssign");
        void Selection()
        {
            if(list.SelectedItem is not ResourceAssignmentRow row){selected.Text=T("StudioNavigationChoose");summary.Text="";if(spritePreview is not null)spritePreview.Region=null;return;}
            if(spritePreview is not null)spritePreview.Region=row.Region;
            selected.Text=row.Name+" · "+row.Id.ToString("D");
            summary.Text=State(row)+"\n"+T("ResourceAssignPrevious")+": "+
                (row.Previous??T(review.Material is null?"NoSpriteAssigned":"MaterialUnassigned"))+
                (row.Region is {} r?$" [{r.X},{r.Y} {r.Width}×{r.Height}]":"")+"\n"+T("ResourceAssignProposed")+": "+review.Entry.RelativePath+
                (row.Blocked is {} reason?"\n"+T(reason):"");
            summary.Foreground=ColorOf(row);
        }
        void Refresh()
        {
            string query=search.Text?.Trim()??"";var previous=(list.SelectedItem as ResourceAssignmentRow)?.Id;
            var rows=review.Rows.Where(row=>filter.SelectedIndex switch{1=>row.Changed,2=>row.Blocked is not null,
                3=>!row.Changed&&row.Blocked is null,_=>true})
                .Where(row=>row.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||row.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase)||
                    (row.Previous??"").Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            list.ItemsSource=rows;list.SelectedItem=rows.FirstOrDefault(row=>row.Id==previous)??rows.FirstOrDefault();
            count.Text=EditorLocalization.Format("ResourceAssignShown",rows.Length,review.Rows.Length);Selection();
        }
        list.SelectionChanged+=(_,_)=>Selection();
        search.TextChanged+=(_,_)=>Refresh();
        filter.SelectionChanged+=(_,_)=>Refresh();
        Opened+=(_,_)=>search.Focus();
        Refresh();
    }

    /// <summary>Show the exact selected target region using the same atlas renderer, without claiming final scene appearance.</summary>
    private sealed class AssignmentSpritePreview(Bitmap bitmap):Control
    {
        private TileSourceRect? _region;
        internal TileSourceRect? Region{get=>_region;set{_region=value;InvalidateVisual();}}
        public override void Render(DrawingContext context)
        {
            base.Render(context);context.DrawRectangle(Brush.Parse("#171C25"),null,new Rect(Bounds.Size));
            if(Bounds.Width<=8||Bounds.Height<=8)return;
            double width=_region?.Width??bitmap.PixelSize.Width,height=_region?.Height??bitmap.PixelSize.Height;
            if(width<=0||height<=0)return;
            double scale=Math.Min((Bounds.Width-8)/width,(Bounds.Height-8)/height);
            double w=width*scale,h=height*scale;
            TileMapCanvas.DrawTile(context,bitmap,new Rect((Bounds.Width-w)/2,(Bounds.Height-h)/2,w,h),_region);
        }
    }
}
