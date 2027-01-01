using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Read the exact raw draft; preservation includes invalid and non-canonical strings.</summary>
    private SpritePresentationPresets.Draft SpriteShelfDraft()=>new(SpriteOpacityInput.Text,SpriteParallaxXInput.Text,
        SpriteParallaxYInput.Text,SpriteRenderLayerInput.Text,SpriteSortOffsetInput.Text,SpriteMirrorXInput.IsChecked,
        SpriteMirrorYInput.IsChecked,SpriteTintInput.Text,SpriteBlendInput.SelectedIndex);

    /// <summary>Populate the inspector only. The existing apply action owns validation, detach and one undo.</summary>
    private void SetSpriteShelfDraft(SpritePresentationPresets.Draft value)
    {
        if(SpriteOpacityInput.Text!=value.Opacity)SpriteOpacityInput.Text=value.Opacity;
        if(SpriteParallaxXInput.Text!=value.X)SpriteParallaxXInput.Text=value.X;
        if(SpriteParallaxYInput.Text!=value.Y)SpriteParallaxYInput.Text=value.Y;
        if(SpriteRenderLayerInput.Text!=value.Layer)SpriteRenderLayerInput.Text=value.Layer;
        if(SpriteSortOffsetInput.Text!=value.Offset)SpriteSortOffsetInput.Text=value.Offset;
        if(SpriteMirrorXInput.IsChecked!=value.MirrorX)SpriteMirrorXInput.IsChecked=value.MirrorX;
        if(SpriteMirrorYInput.IsChecked!=value.MirrorY)SpriteMirrorYInput.IsChecked=value.MirrorY;
        if(SpriteTintInput.Text!=value.Tint)SpriteTintInput.Text=value.Tint;
        if(SpriteBlendInput.SelectedIndex!=value.Blend)SpriteBlendInput.SelectedIndex=value.Blend;
    }

    /// <summary>Copy a bounded displayed frame into an owned bitmap. Never keep a borrowed scene cache image in the dialog.</summary>
    private Bitmap? CopySpriteShelfFrame(ForgeSceneEntity entity)
    {
        var path=SceneSpriteAnimation.EditorSprite(entity);
        if(path is null||GetSpriteBitmap(path) is not {} source||
            (source.Format!=PixelFormat.Bgra8888&&source.Format!=PixelFormat.Rgba8888))return null;
        var region=SceneSpriteRegion.Displayed(entity);
        if(SceneSpriteRegion.Pixels(source,region) is not {} size||size.Width is <=0 or >1024||
            size.Height is <=0 or >1024)return null;
        WriteableBitmap? copy=null;
        try
        {
            copy=new(size,source.Dpi,source.Format,source.AlphaFormat);
            using(var buffer=copy.Lock())
            {
                if(buffer.Format!=source.Format||copy.AlphaFormat!=source.AlphaFormat)
                    throw new NotSupportedException("Sprite preview format");
                var pixels=region is {} crop?new PixelRect(crop.X,crop.Y,crop.Width,crop.Height):
                    new PixelRect(0,0,size.Width,size.Height);
                source.CopyPixels(pixels,buffer.Address,checked(buffer.RowBytes*size.Height),buffer.RowBytes);
            }
            return copy;
        }
        catch(Exception ex) when(ex is ArgumentException or InvalidOperationException or NotSupportedException or OverflowException)
        {copy?.Dispose();return null;}
    }

    /// <summary>Review a partial preset on an exact object, then reject stale or protected targets before filling draft fields.</summary>
    private async void OnSpriteShelfClick(object? sender,RoutedEventArgs args)
    {
        if(_currentScene is not {} scene||_selectedEntityId is not Guid id||
            scene.Entities.FirstOrDefault(e=>e.Id==id) is not {} entity||
            !SpriteShelfCanEdit())return;
        var project=_currentProject;var raw=SpriteShelfDraft();
        var authored=SceneSpritePresentation.Read(entity)??SceneSpritePresentation.Default;
        var linked=SceneMaterials.Read(entity);
        using var bitmap=CopySpriteShelfFrame(entity);
        var dialog=new SpritePresentationShelfWindow(entity.Name,raw,authored,linked.HasValue,bitmap);
        var choice=await dialog.ShowDialog<SpritePresentationPresets.Entry?>(this);
        if(choice is null||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
            _selectedEntityId!=id||!ReferenceEquals(scene.Entities.FirstOrDefault(e=>e.Id==id),entity)||
            !SpriteShelfCanEdit()||SpriteShelfDraft()!=raw)return;
        var next=raw.With(choice);
        if(!next.TryRead(out var result))return;
        SetSpriteShelfDraft(next);
        SetStatus(EditorLocalization.Get(linked.HasValue&&SpritePresentationPresets.Detaches(authored,result)
            ?"SpriteShelfMaterialWarning":"SpriteShelfDraftReady"));
    }

    /// <summary>Use the exact editor's existing single-object protection conditions.</summary>
    private bool SpriteShelfCanEdit()=>ApplySpritePresentation.IsEnabled&&!_dragEntityId.HasValue&&
        !_switching&&!_confirming&&!_saving&&!ProtectedSelection()&&_groupSelection.Length<=1;
}
