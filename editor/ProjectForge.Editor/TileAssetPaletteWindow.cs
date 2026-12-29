using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;
using System.Security.Cryptography;

namespace ProjectForge.Editor;

/// <summary>A bounded visual asset browser: only one page of small thumbnails is owned at once.</summary>
internal sealed class TileAssetPaletteWindow : Window
{
    internal const int PageSize=24;
    private readonly string _directory;
    private readonly string[] _paths;
    private readonly TextBox _search;
    private readonly WrapPanel _tiles=new(){Name="TilePaletteTiles",Orientation=Orientation.Horizontal};
    private readonly TextBlock _count=new(){VerticalAlignment=VerticalAlignment.Center};
    private readonly Button _previous=new(){Name="TilePalettePrevious",Content="←"},_next=new(){Name="TilePaletteNext",Content="→"};
    // At most the current page is retained. Large encoded files keep the original streaming path.
    private const int MaxReusableEncodedBytes=4*1024*1024;
    private sealed record PageThumbnail(Bitmap Bitmap,byte[]? Digest);
    private string[] _pagePaths=[];
    private PageThumbnail?[] _thumbnails=[];
#if FORGE_EDITOR_TEST
    private readonly bool _disableReuse=Environment.GetEnvironmentVariable("FORGE_DISABLE_TILE_PALETTE_THUMBNAIL_REUSE")=="1";
    internal int ThumbnailDecodeAttemptsForTests { get; private set; }
    internal int SearchRefreshesForTests { get; private set; }
    internal long SearchBytesForTests { get; private set; }
    internal long SearchTicksForTests { get; private set; }
    internal int PageOwnersForTests => _thumbnails.Count(item=>item is not null);
#endif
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
        _search.TextChanged+=(_,_)=>RefreshSearch();
        _previous.Click+=(_,_)=>{_page=Math.Max(0,_page-1);Refresh();};
        _next.Click+=(_,_)=>{_page++;Refresh();};
        Closed+=(_,_)=>Clear();
        Refresh();
    }

    /// <summary>Filter by filename, preserving bounded paging and releasing prior thumbnail resources.</summary>
    private void RefreshSearch()
    {
#if FORGE_EDITOR_TEST
        long before=GC.GetAllocatedBytesForCurrentThread(),tick=System.Diagnostics.Stopwatch.GetTimestamp();
#endif
        _page=0;
        Refresh(searchOnly:true);
#if FORGE_EDITOR_TEST
        SearchTicksForTests+=System.Diagnostics.Stopwatch.GetTimestamp()-tick;
        SearchBytesForTests+=GC.GetAllocatedBytesForCurrentThread()-before;
        SearchRefreshesForTests++;
#endif
    }

    /// <summary>Rebuild the same controls and preserve paging; only exact same-page search may reuse owned bitmap pixels.</summary>
    private void Refresh(bool searchOnly=false)
    {
        string query=_search.Text?.Trim()??"";
        var filtered=_paths.Where(path=>Path.GetFileName(path).Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
        int pages=Math.Max(1,(filtered.Length+PageSize-1)/PageSize);
        _page=Math.Clamp(_page,0,pages-1);
        _count.Text=EditorLocalization.Format("TilePaletteCount",filtered.Length,_page+1,pages);
        _previous.IsEnabled=_page>0;_next.IsEnabled=_page+1<pages;
        var paths=filtered.Skip(_page*PageSize).Take(PageSize).ToArray();
        bool retain=searchOnly&&paths.SequenceEqual(_pagePaths,StringComparer.Ordinal);
#if FORGE_EDITOR_TEST
        retain &= !_disableReuse;
#endif
        // Detach every old image before potentially disposing its bitmap. Controls, focus and scroll use the old rebuild path.
        _tiles.Children.Clear();
        if(!retain)
        {
            ReleasePage();
            _pagePaths=paths;
            _thumbnails=new PageThumbnail?[paths.Length];
        }
        for(int i=0;i<paths.Length;i++)
        {
            string path=paths[i];
            var thumbnail=RefreshThumbnail(path,i,retain);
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

    /// <summary>Refresh one page slot from one bounded encoded snapshot. Never retain failed or changed bytes.</summary>
    private Bitmap? RefreshThumbnail(string asset,int slot,bool retain)
    {
        var old=_thumbnails[slot];
        void ReleaseOld() { old?.Bitmap.Dispose(); _thumbnails[slot]=null; old=null; }
        try
        {
#if FORGE_EDITOR_TEST
            if(_disableReuse)
            {
                ReleaseOld();
                var legacy=LoadThumbnail(asset);
                if(legacy is not null)_thumbnails[slot]=new(legacy,null);
                return legacy;
            }
#endif
            string? path=ProjectSpritePath.Resolve(_directory,asset);
            if(path is null) { ReleaseOld(); return null; }
            long length=new FileInfo(path).Length;
            if(length<=0||length>SpriteImageValidation.MaxRuntimeFileBytes) { ReleaseOld(); return null; }
            if(length>MaxReusableEncodedBytes)
            {
                ReleaseOld();
                var streamed=LoadThumbnail(asset);
                if(streamed is not null)_thumbnails[slot]=new(streamed,null);
                return streamed;
            }
            // The common hit hashes a bounded open file using fixed scratch, not a full encoded allocation.
            if(retain&&old?.Digest is { } previous&&ExactThumbnailDigest(path,previous))
                return old.Bitmap;
            byte[] encoded=SpriteImageValidation.ReadBoundedEncoded(path,MaxReusableEncodedBytes);
            byte[] digest=SHA256.HashData(encoded);
            ReleaseOld();
            int width,height;
            using(var header=new MemoryStream(encoded,writable:false))
            using(var codec=SKCodec.Create(header))
            {
                if(codec is null)return null;
                width=codec.Info.Width;height=codec.Info.Height;
            }
            if(width is <=0 or >8192||height is <=0 or >8192||(long)width*height>64_000_000)return null;
            using var stream=new MemoryStream(encoded,writable:false);
            var thumbnail=DecodeThumbnail(stream,width,height);
            _thumbnails[slot]=new(thumbnail,digest);
            return thumbnail;
        }
        catch { ReleaseOld(); return null; }
    }

    /// <summary>Compare the exact byte stream, bounded even if an external writer grows the file during search.</summary>
    private static bool ExactThumbnailDigest(string path,byte[] previous)
    {
        using var input=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        long length=input.Length;
        if(length<=0||length>MaxReusableEncodedBytes)return false;
        using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        Span<byte> scratch=stackalloc byte[8192];
        long remaining=length;
        while(remaining>0)
        {
            int count=(int)Math.Min(scratch.Length,remaining);
            input.ReadExactly(scratch[..count]);
            hash.AppendData(scratch[..count]);
            remaining-=count;
        }
        if(input.ReadByte()!=-1||input.Length!=length)return false;
        Span<byte> digest=stackalloc byte[32];
        return hash.TryGetHashAndReset(digest,out int written)&&written==digest.Length&&digest.SequenceEqual(previous);
    }

    /// <summary>Use the exact original scaled decoder and track actual attempts in isolated tests.</summary>
    private Bitmap DecodeThumbnail(Stream stream,int width,int height)
    {
#if FORGE_EDITOR_TEST
        ThumbnailDecodeAttemptsForTests++;
#endif
        return width>=height?Bitmap.DecodeToWidth(stream,Math.Min(64,width)):Bitmap.DecodeToHeight(stream,Math.Min(64,height));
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
            return DecodeThumbnail(stream,width,height);
        }
        catch {return null;} // Unreadable/corrupt resources remain disabled; the palette can still browse the rest.
    }

    /// <summary>Release only the page currently owned by this modal browser.</summary>
    private void Clear()
    {
        _tiles.Children.Clear();
        ReleasePage();
    }

    /// <summary>Dispose every retained page owner exactly once after detaching controls.</summary>
    private void ReleasePage()
    {
        foreach(var thumbnail in _thumbnails)thumbnail?.Bitmap.Dispose();
        _thumbnails=[];
        _pagePaths=[];
    }
}
