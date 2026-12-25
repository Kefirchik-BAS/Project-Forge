using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>A bounded visual asset browser: only one page of small thumbnails is owned at once.</summary>
internal sealed class TileAssetPaletteWindow : Window
{
    internal const int PageSize=24;
    private readonly string _directory;
    private readonly string[] _paths;
    private readonly TextBox _search;
    private readonly WrapPanel _tiles=new(){Orientation=Orientation.Horizontal};
    private readonly TextBlock _count=new(){VerticalAlignment=VerticalAlignment.Center};
    private readonly Button _previous=new(){Name="TilePalettePrevious",Content="←"},_next=new(){Name="TilePaletteNext",Content="→"};
    private readonly List<Bitmap> _thumbnails=[];
    private int _page;
    private static string T(string key)=>EditorLocalization.Get(key);

    internal TileAssetPaletteWindow(string directory,IEnumerable<string> paths,string? selected)
    {
        _directory=directory;
        _paths=paths.Where(ForgeSceneSprite2D.IsValidAssetPath).Distinct(StringComparer.Ordinal)
            .OrderBy(Path.GetFileName,StringComparer.OrdinalIgnoreCase).ThenBy(p=>p,StringComparer.Ordinal).ToArray();
        _page=Math.Max(0,Array.IndexOf(_paths,selected))/PageSize;
        Title=T("TileMapPalette");Width=700;Height=570;MinWidth=480;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search=new TextBox{Name="TilePaletteSearch",PlaceholderText=T("TilePaletteSearch"),MaxLength=128};
        var top=new StackPanel{Spacing=8,Children={_search}};
        var nav=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,Children={_previous,_count,_next}};
        top.Children.Add(nav);
        var cancel=new Button{Content=T("Cancel"),HorizontalAlignment=HorizontalAlignment.Right};
        cancel.Click+=(_,_)=>Close(null);
        var layout=new Grid{Margin=new Thickness(10),RowDefinitions=new RowDefinitions("Auto,*,Auto")};
        layout.Children.Add(top);
        var scroll=new ScrollViewer{Content=_tiles,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
        Grid.SetRow(scroll,1);layout.Children.Add(scroll);
        Grid.SetRow(cancel,2);layout.Children.Add(cancel);
        Content=layout;
        _search.TextChanged+=(_,_)=>{_page=0;Refresh();};
        _previous.Click+=(_,_)=>{_page=Math.Max(0,_page-1);Refresh();};
        _next.Click+=(_,_)=>{_page++;Refresh();};
        Closed+=(_,_)=>Clear();
        Refresh();
    }

    /// <summary>Filter by filename, preserving bounded paging and releasing prior thumbnail resources.</summary>
    private void Refresh()
    {
        Clear();
        string query=_search.Text?.Trim()??"";
        var filtered=_paths.Where(path=>Path.GetFileName(path).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
        int pages=Math.Max(1,(filtered.Length+PageSize-1)/PageSize);
        _page=Math.Clamp(_page,0,pages-1);
        _count.Text=EditorLocalization.Format("TilePaletteCount",filtered.Length,_page+1,pages);
        _previous.IsEnabled=_page>0;_next.IsEnabled=_page+1<pages;
        foreach(string path in filtered.Skip(_page*PageSize).Take(PageSize))
        {
            var thumbnail=LoadThumbnail(path);
            if(thumbnail is not null) _thumbnails.Add(thumbnail);
            var label=new TextBlock{Text=Path.GetFileName(path),FontSize=11,TextTrimming=TextTrimming.CharacterEllipsis,MaxWidth=94,
                HorizontalAlignment=HorizontalAlignment.Center};
            Control preview=thumbnail is not null
                ? new Image{Source=thumbnail,Width=56,Height=56,Stretch=Stretch.Uniform}
                : new TextBlock{Text="×",FontSize=32,Width=56,Height=56,Foreground=Brushes.IndianRed,TextAlignment=TextAlignment.Center};
            RenderOptions.SetBitmapInterpolationMode(preview,BitmapInterpolationMode.None);
            var button=new Button{Name="TilePaletteAsset",Tag=path,Width=104,Height=94,Margin=new Thickness(3),
                IsEnabled=thumbnail is not null,HorizontalContentAlignment=HorizontalAlignment.Center,
                Content=new StackPanel{Spacing=5,Children={preview,label}}};
            ToolTip.SetTip(button,path);
            button.Click+=(_,_)=>Close(path);
            _tiles.Children.Add(button);
        }
    }

    /// <summary>Decode a small thumbnail separately; browsing never consumes the scene's full-size bitmap cache.</summary>
    private Bitmap? LoadThumbnail(string asset)
    {
        try
        {
            string? path=ProjectSpritePath.Resolve(_directory,asset);
            if(path is null||new FileInfo(path).Length is <=0 or >64L*1024*1024) return null;
            int width,height;
            using(var codec=SKCodec.Create(path))
            {
                if(codec is null) return null;
                width=codec.Info.Width;height=codec.Info.Height;
            }
            if(width is <=0 or >8192||height is <=0 or >8192||(long)width*height>64_000_000) return null;
            using var stream=File.OpenRead(path);
            return width>=height?Bitmap.DecodeToWidth(stream,Math.Min(64,width)):Bitmap.DecodeToHeight(stream,Math.Min(64,height));
        }
        catch {return null;} // Unreadable/corrupt resources remain disabled; the palette can still browse the rest.
    }

    /// <summary>Release only the page currently owned by this modal browser.</summary>
    private void Clear()
    {
        _tiles.Children.Clear();
        foreach(var thumbnail in _thumbnails)thumbnail.Dispose();
        _thumbnails.Clear();
    }
}
