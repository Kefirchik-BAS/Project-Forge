using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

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

    internal TileAtlasWindow(string directory,string source,Bitmap bitmap)
    {
        Title=T("TileAtlasTitle");Width=580;Height=520;MinWidth=460;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var dimension=new TextBlock{Text=Path.GetFileName(source)+" · "+bitmap.PixelSize.Width+" × "+bitmap.PixelSize.Height,TextWrapping=TextWrapping.Wrap};
        var toolbar=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={
            new TextBlock{Text=T("SheetColumns"),VerticalAlignment=VerticalAlignment.Center},_columns,
            new TextBlock{Text=T("SheetRows"),VerticalAlignment=VerticalAlignment.Center},_rows}};
        _preview=new AtlasPreview(bitmap,()=>TryGrid(bitmap,out int columns,out int rows)?(columns,rows):(0,0))
            {Name="TileAtlasPreview",MinHeight=160};
        RenderOptions.SetBitmapInterpolationMode(_preview,BitmapInterpolationMode.None);
        var cancel=new Button{Content=T("Cancel")};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,
            Children={_create,cancel}};
        var header=new StackPanel{Spacing=8,Children={dimension,toolbar}};
        var footer=new StackPanel{Spacing=8,Children={_status,new TextBlock{Text=T("TileAtlasPersist"),TextWrapping=TextWrapping.Wrap},buttons}};
        var layout=new Grid{Margin=new Thickness(10),RowDefinitions=new RowDefinitions("Auto,*,Auto")};
        layout.Children.Add(header);Grid.SetRow(_preview,1);layout.Children.Add(_preview);Grid.SetRow(footer,2);layout.Children.Add(footer);
        Content=layout;
        _columns.TextChanged+=(_,_)=>Refresh(bitmap);
        _rows.TextChanged+=(_,_)=>Refresh(bitmap);
        cancel.Click+=(_,_)=>Close(null);
        _create.Click+=(_,_)=>
        {
            if(!TryGrid(bitmap,out int columns,out int rows)) return;
            try { Close(SpriteSheetImporter.Extract(directory,source,columns,rows,Limit)); }
            catch(Exception error){_status.Text=T("SheetImportError")+": "+error.Message;}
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
        _status.Text=valid?EditorLocalization.Format("TileAtlasDimensions",columns*rows,bitmap.PixelSize.Width/columns,bitmap.PixelSize.Height/rows):T("TileAtlasGridError");
        _preview.InvalidateVisual();
    }

    /// <summary>Scale to fit and overlay the exact atlas partition without distorting its aspect.</summary>
    private sealed class AtlasPreview(Bitmap bitmap,Func<(int Columns,int Rows)> grid):Control
    {
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            if(Bounds.Width<=0||Bounds.Height<=0) return;
            double scale=Math.Min(Bounds.Width/bitmap.PixelSize.Width,Bounds.Height/bitmap.PixelSize.Height);
            double width=bitmap.PixelSize.Width*scale,height=bitmap.PixelSize.Height*scale;
            var dest=new Rect((Bounds.Width-width)/2,(Bounds.Height-height)/2,width,height);
            context.DrawRectangle(Brushes.Black,null,dest);
            context.DrawImage(bitmap,dest);
            var (columns,rows)=grid();
            if(columns<=0||rows<=0) return;
            var shadow=new Pen(Brushes.Black,3);var line=new Pen(Brushes.White,1);
            void GridLine(Point a,Point b){context.DrawLine(shadow,a,b);context.DrawLine(line,a,b);}
            for(int x=1;x<columns;x++) GridLine(new Point(dest.X+x*width/columns,dest.Y),new Point(dest.X+x*width/columns,dest.Bottom));
            for(int y=1;y<rows;y++) GridLine(new Point(dest.X,dest.Y+y*height/rows),new Point(dest.Right,dest.Y+y*height/rows));
        }
    }
}
