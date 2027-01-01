using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>One read-only, exact sprite snapshot for browsing, independent from the placement review.</summary>
internal sealed record SpriteBatchSelectionCard(SpriteBatchAsset Asset,Bitmap Thumbnail):IDisposable
{
    public void Dispose()=>Thumbnail.Dispose();
}

/// <summary>Debounce rapid browsing and serialize decoding; stale results never replace the selected sprite.</summary>
internal sealed class SpriteBatchSelectionPreview : UserControl,IDisposable
{
    private readonly Func<ProjectResourceEntry,CancellationToken,Task<SpriteBatchSelectionCard>> _inspect;
    private readonly SemaphoreSlim _oneRead=new(1,1);
    private readonly Image _image=new(){Name="BatchSpriteSelectionImage",Width=52,Height=52,Stretch=Stretch.Uniform,IsVisible=false};
    private readonly TextBlock _title=new(){Name="BatchSpriteSelectionTitle",FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap,MaxLines=2};
    private readonly TextBlock _info=new(){Name="BatchSpriteSelectionInfo",FontSize=11,TextTrimming=TextTrimming.CharacterEllipsis};
    private CancellationTokenSource? _pending;
    private SpriteBatchSelectionCard? _card;
    private ProjectResourceEntry? _selected;
    private bool _closed;
    internal SpriteBatchSelectionPreview(Func<ProjectResourceEntry,CancellationToken,Task<SpriteBatchSelectionCard>> inspect)
    {
        _inspect=inspect;Name="BatchSpriteSelectionPreview";
        var body=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=7,MinHeight=52,Children={_image}};
        var details=new StackPanel{Spacing=3,VerticalAlignment=VerticalAlignment.Center,Children={_title,_info}};
        Grid.SetColumn(details,1);body.Children.Add(details);
        Content=StudioAssetCatalog.Surface(body);
        Clear();
    }
    private void Clear()
    {
        _image.Source=null;_image.Tag=null;_image.IsVisible=false;
        _card?.Dispose();_card=null;_title.Text=EditorLocalization.Get("BatchSpriteSelectionEmpty");
        _info.Text="";ToolTip.SetTip(this,null);
    }
    /// <summary>Browsing never creates objects, changes the basket, invalidates a reviewed plan or caches source bytes.</summary>
    internal void Select(ProjectResourceEntry? entry)
    {
        if(_closed||_selected==entry)return;
        _selected=entry;_pending?.Cancel();_pending=null;Clear();
        if(entry is null)return;
        var request=new CancellationTokenSource();_pending=request;
        _title.Text=entry.Name;_info.Text=EditorLocalization.Get("ResourceLoading");
        ToolTip.SetTip(this,entry.RelativePath);
        _=ReadAsync(entry,request);
    }
    private async Task ReadAsync(ProjectResourceEntry entry,CancellationTokenSource request)
    {
        SpriteBatchSelectionCard? pending=null;
        try
        {
            await Task.Delay(130,request.Token);
            await _oneRead.WaitAsync(request.Token);
            try
            {
                request.Token.ThrowIfCancellationRequested();
                pending=await _inspect(entry,request.Token);
            }
            finally{_oneRead.Release();}
            if(_closed||!ReferenceEquals(_pending,request)||_selected!=entry||pending is null||pending.Asset.Entry!=entry)return;
            _title.Text=SpriteBatchLayout.NameStem(pending.Asset);
            _info.Text=EditorLocalization.Format("BatchSpriteSelectionSize",pending.Asset.Size.Width,pending.Asset.Size.Height);
            _image.Source=pending.Thumbnail;_image.Tag=entry.RelativePath;_image.IsVisible=true;
            _card=pending;pending=null;
        }
        catch(OperationCanceledException){}
        catch(Exception error)
        {
            if(!_closed&&ReferenceEquals(_pending,request))
            {
                _title.Text=entry.Name;_info.Text=EditorLocalization.Get("BatchSpriteSelectionUnavailable");
                ToolTip.SetTip(this,entry.RelativePath+"\n"+error.Message);
            }
        }
        finally
        {
            pending?.Dispose();
            if(ReferenceEquals(_pending,request))_pending=null;
            request.Dispose();
        }
    }
    public void Dispose()
    {
        if(_closed)return;_closed=true;_pending?.Cancel();_pending=null;Clear();
    }
}
