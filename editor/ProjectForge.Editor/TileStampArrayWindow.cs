using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Repeat one complete stamp on a non-overlapping rectangular grid in signed cell coordinates.</summary>
internal sealed record TileStampArrayRequest(int Layer,int Size,int X,int Y,int Columns,int Rows,int StepX,int StepY,
    bool Holes,bool Overwrite,long Revision);
internal sealed record TileStampArrayChange(TileCell? Before,TileCell? After,bool Direct)
{
    internal TileCell Cell=>After??Before!;
}
internal sealed record TileStampArrayReview(TileStampArrayRequest Request,(int X,int Y)[] Anchors,TileStampArrayChange[] Changes,
    int Replaced,int Erased,int NeighborUpdates,int ResultCells,string? Error)
{
    internal bool CanApply=>Error is null&&Changes.Length>0;
}

/// <summary>Bound footprint work, reject overlapping copies and validate every destination before editing any cell.</summary>
internal static class TileStampArrayPlan
{
    internal const int MaximumCopies=128,MaximumSlots=65536;
    internal static (int X,int Y)[] Anchors(TileMapStamp stamp,TileStampArrayRequest request)
    {
        if(request.Layer is <0 or >=SceneTileMap.LayerCount||!stamp.Fits((0,0),request.Size)||
            request.Columns is <1 or >MaximumCopies||request.Rows is <1 or >MaximumCopies||
            (long)request.Columns*request.Rows>MaximumCopies||
            (long)stamp.Tiles.Count*request.Columns*request.Rows>SceneTileMap.MaxCells||
            (long)stamp.Width*stamp.Height*(stamp.AllLayers?SceneTileMap.LayerCount:1)*request.Columns*request.Rows>MaximumSlots)
            throw new InvalidDataException(EditorLocalization.Get("TileStampArrayLimit"));
        if((request.Columns>1&&Math.Abs((long)request.StepX)<stamp.Width)||
            (request.Rows>1&&Math.Abs((long)request.StepY)<stamp.Height))
            throw new InvalidDataException(EditorLocalization.Get("TileStampArrayOverlap"));
        var result=new List<(int X,int Y)>();
        for(int row=0;row<request.Rows;row++)for(int col=0;col<request.Columns;col++)
        {
            long x=(long)request.X+(long)col*request.StepX,y=(long)request.Y+(long)row*request.StepY;
            if(x is <int.MinValue or >int.MaxValue||y is <int.MinValue or >int.MaxValue||
                x+stamp.Width-1>int.MaxValue||y+stamp.Height-1>int.MaxValue||
                !SceneTileMap.ValidCell(request.Size,(int)x,(int)y)||
                !SceneTileMap.ValidCell(request.Size,(int)(x+stamp.Width-1),(int)(y+stamp.Height-1)))
                throw new InvalidDataException(EditorLocalization.Get("TileStampArrayOutside"));
            result.Add(((int)x,(int)y));
        }
        return result.ToArray();
    }
}

/// <summary>Review exact changes, including overwrites, erased holes and auto-terrain neighbors, before applying once.</summary>
internal sealed class TileStampArrayWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal TileStampArrayWindow(TileMapDraft draft,TileMapStamp stamp,int size,int selectedLayer,bool initialHoles,int x,int y)
    {
        long revision=draft.Revision;
        Title=T("TileStampArrayTitle");Name="TileStampArrayWindow";Width=890;Height=620;MinWidth=650;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        TextBox Input(string name,int value)=>new(){Name=name,Text=value.ToString(CultureInfo.InvariantCulture),MaxLength=11,
            HorizontalAlignment=HorizontalAlignment.Stretch};
        var sx=Input("TileStampArrayX",x);var sy=Input("TileStampArrayY",y);
        var cols=Input("TileStampArrayColumns",2);var rows=Input("TileStampArrayRows",2);
        var dx=Input("TileStampArrayStepX",stamp.Width);var dy=Input("TileStampArrayStepY",stamp.Height);
        var layer=new ComboBox{Name="TileStampArrayLayer",ItemsSource=stamp.AllLayers?[T("TileOverviewAll")]:
            Enumerable.Range(0,SceneTileMap.LayerCount).Select(i=>T("TileMapVisualLayer"+i)).ToArray(),
            SelectedIndex=stamp.AllLayers?0:Math.Clamp(selectedLayer,0,SceneTileMap.LayerCount-1),IsEnabled=!stamp.AllLayers};
        var holes=new CheckBox{Name="TileStampArrayHoles",Content=T("TileStampArrayHoles"),IsChecked=initialHoles};
        var overwrite=new CheckBox{Name="TileStampArrayOverwrite",Content=T("TileStampArrayOverwrite"),IsChecked=false};
        var compact=new Button{Name="TileStampArrayCompact",Content=T("TileStampArrayCompact")};
        var preview=new Button{Name="TileStampArrayReview",Content=T("TileStampArrayReview")};
        var status=new TextBlock{Name="TileStampArrayStatus",TextWrapping=TextWrapping.Wrap,FontSize=12};
        var summary=new TextBlock{Name="TileStampArraySummary",TextWrapping=TextWrapping.Wrap,FontSize=12};
        var search=new TextBox{Name="TileStampArraySearch",PlaceholderText=T("TileOrientationSearch"),MaxLength=160};
        TileStampArrayReview? shown=null;
        string Path(TileCell? cell)=>cell is null?"—":cell.AssetPath;
        var list=new ListBox{Name="TileStampArrayChanges",ItemTemplate=new FuncDataTemplate<TileStampArrayChange>((change,_)=>change is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=T("TileMapVisualLayer"+change.Cell.Layer)+" · "+change.Cell.X+", "+change.Cell.Y+" · "+
                    T(!change.Direct?"TileStampArrayNeighbor":change.Before is null?"TileStampArrayNew":change.After is null?"TileStampArrayErase":"TileStampArrayReplace"),
                    TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=Path(change.Before)+" → "+Path(change.After),TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.8}}})};
        var map=new ArrayPreview(stamp,()=>shown){Name="TileStampArrayPreview",MinHeight=130,MaxHeight=180};
        var apply=new Button{Name="TileStampArrayApply",Content=T("TileStampArrayApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close(null);
        int Read(TextBox field)=>int.TryParse(field.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)?value:
            throw new InvalidDataException(T("TileStampArrayInvalid"));
        TileStampArrayRequest Request()=>new(stamp.AllLayers?0:layer.SelectedIndex,size,Read(sx),Read(sy),
            Read(cols),Read(rows),Read(dx),Read(dy),holes.IsChecked==true,overwrite.IsChecked==true,revision);
        void Filter()
        {
            string q=search.Text?.Trim()??"";
            list.ItemsSource=shown?.Changes.Where(row=>(row.Cell.X+", "+row.Cell.Y+" "+T("TileMapVisualLayer"+row.Cell.Layer)+" "+
                Path(row.Before)+" "+Path(row.After)).Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray()??[];
        }
        void InvalidateReview()
        {
            shown=null;apply.IsEnabled=false;summary.Text="";status.Foreground=Brushes.Gold;
            status.Text=T("TileStampArrayDirty");Filter();map.InvalidateVisual();
        }
        // TextChanged can be delivered after the initial layout. Preserve an exact review when
        // the current request has not actually changed, including queued initialization events.
        void OnSettingsChanged()
        {
            try{if(shown is {} review&&review.Request==Request())return;}
            catch(InvalidDataException){}
            InvalidateReview();
        }
        void Review()
        {
            try
            {
                var review=draft.ReviewStampArray(stamp,Request());shown=review;
                summary.Text=EditorLocalization.Format("TileStampArraySummary",review.Anchors.Length,review.Changes.Length,
                    review.Replaced,review.Erased,review.NeighborUpdates,review.ResultCells,SceneTileMap.MaxCells);
                status.Text=review.Error is {} error?T(error):T("TileStampArrayReady");
                status.Foreground=review.CanApply?Brushes.White:Brushes.Gold;apply.IsEnabled=review.CanApply;
                Filter();map.InvalidateVisual();
            }
            catch(InvalidDataException error){InvalidateReview();status.Text=error.Message;}
        }
        foreach(var field in new[]{sx,sy,cols,rows,dx,dy})field.TextChanged+=(_,_)=>OnSettingsChanged();
        layer.SelectionChanged+=(_,_)=>OnSettingsChanged();holes.IsCheckedChanged+=(_,_)=>OnSettingsChanged();
        overwrite.IsCheckedChanged+=(_,_)=>OnSettingsChanged();search.TextChanged+=(_,_)=>Filter();
        compact.Click+=(_,_)=>{dx.Text=stamp.Width.ToString(CultureInfo.InvariantCulture);dy.Text=stamp.Height.ToString(CultureInfo.InvariantCulture);};
        preview.Click+=(_,_)=>Review();
        apply.Click+=(_,_)=>{try{if(shown is {CanApply:true} review&&review.Request==Request())Close(review);else Review();}
            catch(InvalidDataException error){InvalidateReview();status.Text=error.Message;}};
        var fields=new Grid{ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto,Auto"),ColumnSpacing=6,RowSpacing=5};
        void Field(string label,Control input,int row,int column)
        {
            var field=new StackPanel{Spacing=3,Children={new TextBlock{Text=T(label),FontSize=11},input}};
            Grid.SetRow(field,row);Grid.SetColumn(field,column);fields.Children.Add(field);
        }
        Field("TileStampArrayX",sx,0,0);Field("TileStampArrayY",sy,0,1);
        Field("TileStampArrayColumns",cols,1,0);Field("TileStampArrayRows",rows,1,1);
        Field("TileStampArrayStepX",dx,2,0);Field("TileStampArrayStepY",dy,2,1);
        var settings=new StackPanel{Spacing=6,Children={new TextBlock{Text=EditorLocalization.Format("TileStampSize",stamp.Width,stamp.Height,stamp.Tiles.Count),TextWrapping=TextWrapping.Wrap},
            fields,compact,new TextBlock{Text=T("TileMapVisualLayer"),FontSize=12},layer,holes,overwrite,preview,summary,status}};
        var result=new Grid{RowDefinitions=new("Auto,Auto,*"),RowSpacing=5,Children={map}};
        Grid.SetRow(search,1);result.Children.Add(search);Grid.SetRow(list,2);result.Children.Add(list);
        var layout=new Grid{Margin=new Thickness(12),ColumnDefinitions=new("310,6,*"),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8,ColumnSpacing=6};
        layout.ColumnDefinitions[0].MinWidth=240;
        var help=new TextBlock{Text=T("TileStampArrayHelp"),TextWrapping=TextWrapping.Wrap};Grid.SetColumnSpan(help,3);layout.Children.Add(help);
        var left=StudioDialog.Section(T("TileStampArrayTitle"),new ScrollViewer{Content=settings});Grid.SetRow(left,1);layout.Children.Add(left);
        StudioDialog.Divider(layout,1,1,"TileStampArrayDivider");
        var right=StudioDialog.Section(T("TileStampArrayPreviewTitle"),result);Grid.SetRow(right,1);Grid.SetColumn(right,2);layout.Children.Add(right);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};
        Grid.SetRow(actions,2);Grid.SetColumnSpan(actions,3);layout.Children.Add(actions);Content=layout;Review();
    }

    /// <summary>Exact signed destination footprints, with amber overlays for existing cells to be replaced or erased.</summary>
    private sealed class ArrayPreview(TileMapStamp stamp,Func<TileStampArrayReview?> review):Control
    {
        public override void Render(DrawingContext context)
        {
            base.Render(context);if(review() is not {} plan||plan.Anchors.Length==0)return;
            int x0=plan.Anchors.Min(a=>a.X),y0=plan.Anchors.Min(a=>a.Y);
            int w=plan.Anchors.Max(a=>a.X)+stamp.Width-x0,h=plan.Anchors.Max(a=>a.Y)+stamp.Height-y0;
            double scale=Math.Min((Bounds.Width-10)/w,(Bounds.Height-10)/h);
            if(!double.IsFinite(scale)||scale<=0)return;
            double ox=(Bounds.Width-w*scale)/2,oy=(Bounds.Height-h*scale)/2;
            var edge=new Pen(Brushes.MediumAquamarine,1);
            var fill=new SolidColorBrush(Color.Parse("#263FD9DB"));
            foreach(var a in plan.Anchors)
                context.DrawRectangle(fill,edge,new Rect(ox+(a.X-x0)*scale,oy+(a.Y-y0)*scale,stamp.Width*scale,stamp.Height*scale));
            // Bounded by actual changed cells, not by the full sparse world.
            foreach(var cell in plan.Changes.Where(c=>c.Direct&&c.Before is not null).Select(c=>c.Cell))
                context.DrawRectangle(Brushes.Orange,null,new Rect(ox+(cell.X-x0)*scale,oy+(cell.Y-y0)*scale,Math.Max(1,scale),Math.Max(1,scale)));
        }
    }
}
