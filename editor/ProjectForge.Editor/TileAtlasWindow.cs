using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

internal sealed record TileAtlasResult(string[]? Files,TileSourceRect? Region);

/// <summary>Cut a chosen uniform atlas into project-local PNG resources; the source is never changed.</summary>
internal sealed class TileAtlasWindow : Window
{
    internal const int Limit=256;
    private static string T(string key)=>EditorLocalization.Get(key);
    private readonly TextBox _columns=new(){Name="TileAtlasColumns",Text="2",Width=66,MaxLength=3};
    private readonly TextBox _rows=new(){Name="TileAtlasRows",Text="2",Width=66,MaxLength=3};
    private readonly TextBlock _status=new(){Name="TileAtlasStatus",TextWrapping=TextWrapping.Wrap};
    private readonly Button _create=new(){Name="TileAtlasCreate",Content=T("TileAtlasCreate")};
    private readonly AtlasPreview _preview;
    private readonly Button _select=new(){Name="TileAtlasSelectRegion",Content=T("TileAtlasSelectRegion")};
    private (int X,int Y) _selected;

    internal TileAtlasWindow(string directory,string source,Bitmap bitmap,TileSourceRect? previous=null,bool selectionOnly=false)
    {
        Title=T(selectionOnly?"SpriteRegionSelect":"TileAtlasTitle");Width=580;Height=520;MinWidth=460;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        if(previous is {} region&&region.TryGetGrid(bitmap.PixelSize,out var grid))
        {
            _columns.Text=grid.Columns.ToString();_rows.Text=grid.Rows.ToString();
            _selected=(grid.Column,grid.Row);
        }
        var dimension=new TextBlock{Text=Path.GetFileName(source)+" · "+bitmap.PixelSize.Width+" × "+bitmap.PixelSize.Height,TextWrapping=TextWrapping.Wrap};
        var toolbar=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={
            new TextBlock{Text=T("SheetColumns"),VerticalAlignment=VerticalAlignment.Center},_columns,
            new TextBlock{Text=T("SheetRows"),VerticalAlignment=VerticalAlignment.Center},_rows}};
        _preview=new AtlasPreview(bitmap,()=>TryGrid(bitmap,out int columns,out int rows)?(columns,rows):(0,0),()=>_selected,cell=>{_selected=cell;Refresh(bitmap);})
            {Name="TileAtlasPreview",MinHeight=160};
        RenderOptions.SetBitmapInterpolationMode(_preview,BitmapInterpolationMode.None);
        _create.IsVisible=!selectionOnly;
        var cancel=new Button{Content=T("Cancel")};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,
            Children={_select,_create,cancel}};
        var header=new StackPanel{Spacing=8,Children={dimension,toolbar}};
        var footer=new StackPanel{Spacing=8,Children={_status,new TextBlock{Text=T(selectionOnly?"SpriteRegionAtlasHint":"TileAtlasPersist"),TextWrapping=TextWrapping.Wrap},buttons}};
        var layout=new Grid{Margin=new Thickness(10),RowDefinitions=new RowDefinitions("Auto,*,Auto")};
        layout.Children.Add(header);Grid.SetRow(_preview,1);layout.Children.Add(_preview);Grid.SetRow(footer,2);layout.Children.Add(footer);
        Content=layout;
        _columns.TextChanged+=(_,_)=>Refresh(bitmap);
        _rows.TextChanged+=(_,_)=>Refresh(bitmap);
        cancel.Click+=(_,_)=>Close(null);
        _create.Click+=(_,_)=>
        {
            if(selectionOnly||!TryGrid(bitmap,out int columns,out int rows)) return;
            try { Close(new TileAtlasResult(SpriteSheetImporter.Extract(directory,source,columns,rows,Limit),null)); }
            catch(Exception error){_status.Text=T("SheetImportError")+": "+error.Message;}
        };
        _select.Click+=(_,_)=>
        {
            if(TryGrid(bitmap,out int columns,out int rows))
                Close(new TileAtlasResult(null,TileSourceRect.FromGrid(bitmap.PixelSize,columns,rows,_selected.X,_selected.Y)));
        };
        Refresh(bitmap);
    }

    /// <summary>Only a bounded evenly divisible grid is a valid atlas.</summary>
    private bool TryGrid(Bitmap bitmap,out int columns,out int rows)
    {
        bool a=int.TryParse(_columns.Text,out columns),b=int.TryParse(_rows.Text,out rows);
        return a&&b&&SpriteSheetImporter.IsValidGrid(bitmap.PixelSize,columns,rows,Limit);
    }

    /// <summary>Show count and exact pixel cell dimensions before any files are created.</summary>
    private void Refresh(Bitmap bitmap)
    {
        bool valid=TryGrid(bitmap,out int columns,out int rows);
        _create.IsEnabled=valid;
        _select.IsEnabled=valid;
        if(valid) _selected=(Math.Clamp(_selected.X,0,columns-1),Math.Clamp(_selected.Y,0,rows-1));
        _status.Text=valid?EditorLocalization.Format("TileAtlasDimensions",columns*rows,bitmap.PixelSize.Width/columns,bitmap.PixelSize.Height/rows)+" · "+EditorLocalization.Format("TileAtlasSelected",_selected.X+1,_selected.Y+1):T("TileAtlasGridError");
        _preview.InvalidateVisual();
    }

    /// <summary>Scale to fit and overlay the exact atlas partition without distorting its aspect.</summary>
    private sealed class AtlasPreview(Bitmap bitmap,Func<(int Columns,int Rows)> grid,Func<(int X,int Y)> selected,Action<(int X,int Y)> select):Control
    {
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            if(Bounds.Width<=0||Bounds.Height<=0) return;
            var dest=ImageBounds();
            double width=dest.Width,height=dest.Height;
            context.DrawRectangle(Brushes.Black,null,dest);
            context.DrawImage(bitmap,dest);
            var (columns,rows)=grid();
            if(columns<=0||rows<=0) return;
            var cell=selected();
            var highlight=new Rect(dest.X+cell.X*width/columns,dest.Y+cell.Y*height/rows,width/columns,height/rows);
            context.DrawRectangle(new SolidColorBrush(Color.Parse("#407DE4FF")),new Pen(Brushes.Cyan,3),highlight);
            var shadow=new Pen(Brushes.Black,3);var line=new Pen(Brushes.White,1);
            void GridLine(Point a,Point b){context.DrawLine(shadow,a,b);context.DrawLine(line,a,b);}
            for(int x=1;x<columns;x++) GridLine(new Point(dest.X+x*width/columns,dest.Y),new Point(dest.X+x*width/columns,dest.Bottom));
            for(int y=1;y<rows;y++) GridLine(new Point(dest.X,dest.Y+y*height/rows),new Point(dest.Right,dest.Y+y*height/rows));
        }

        /// <summary>Map the undistorted grid to the preview's local coordinates.</summary>
        private Rect ImageBounds()
        {
            double scale=Math.Min(Bounds.Width/bitmap.PixelSize.Width,Bounds.Height/bitmap.PixelSize.Height);
            double width=bitmap.PixelSize.Width*scale,height=bitmap.PixelSize.Height*scale;
            return new Rect((Bounds.Width-width)/2,(Bounds.Height-height)/2,width,height);
        }

        /// <summary>Pick exactly one visible source cell, excluding the letterbox.</summary>
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            var (columns,rows)=grid();var dest=ImageBounds();var p=e.GetPosition(this);
            if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed||columns<=0||rows<=0||
                dest.Width<=0||dest.Height<=0||!dest.Contains(p)||p.X>=dest.Right||p.Y>=dest.Bottom) return;
            select(((int)((p.X-dest.X)*columns/dest.Width),(int)((p.Y-dest.Y)*rows/dest.Height)));
            e.Handled=true;
        }
    }
}
