using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise only ready visual profiles through a real project, an actual bounded atlas crop and the inspector.</summary>
    private async Task VerifyReadySpriteShelfAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Ready sprite profiles");
        var directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset="Assets/Sprites/ready-appearance.png";
        using(var bitmap=new SkiaSharp.SKBitmap(64,48))
        {
            using var canvas=new SkiaSharp.SKCanvas(bitmap);
            canvas.Clear(SkiaSharp.SKColors.Transparent);
            using var paint=new SkiaSharp.SKPaint{Color=SkiaSharp.SKColors.Turquoise};
            canvas.DrawRect(5,5,20,20,paint);
            paint.Color=SkiaSharp.SKColors.Gold;canvas.DrawCircle(28,16,8,paint);
            using var png=bitmap.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(Path.Combine(directory,asset),png.ToArray());
        }
        await ShowProjectAsync(project);
        var baseline=_currentScene??throw new Exception("Missing sprite scene");
        var entity=SceneSpriteRegion.Write(ForgeSceneSprite2D.Write(
            ForgeSceneTransform2D.Write(CreateSceneEntity("Ready appearance"),new ForgeTransform2D(10,20,15,1,1)),asset),
            new TileSourceRect(0,0,40,32));
        RememberScene();
        _currentScene=baseline with {Entities=baseline.Entities.Append(entity).ToArray()};
        var original=_currentScene;
        RefreshHierarchy(entity.Id);
        using(var snapshot=CopySpriteShelfFrame(entity))
            if(snapshot is null||snapshot.PixelSize!=new PixelSize(40,32))throw new Exception("Ready sprite actual atlas crop");
        await VerifySpriteShelfAsync(original,entity);
    }

    /// <summary>Exercise the real appearance shelf, stale draft guard and existing single-undo apply in the isolated appearance fixture.</summary>
    private async Task VerifySpriteShelfAsync(ForgeSceneManifest scene,ForgeSceneEntity entity)
    {
        if(SpritePresentationPresets.All.Count!=16||SpritePresentationPresets.All.Select(p=>p.Id).Distinct().Count()!=16)
            throw new Exception("Ready sprite preset identities");
        var original=SpriteShelfDraft();
        if(SpritePresentationPresets.All.Any(p=>!original.With(p).TryRead(out _)))
            throw new Exception("Invalid ready sprite preset");
        var mirror=SpritePresentationPresets.All.Single(p=>p.Id=="mirror-x");
        if(!(original with {MirrorY=true}).With(mirror).MirrorY.GetValueOrDefault())
            throw new Exception("Horizontal preset changed the Y mirror axis");
        SpriteOpacityInput.Text="075";SpriteSortOffsetInput.Text="+12";SpriteTintInput.Text="#abcdef";
        var raw=SpriteShelfDraft();
        async Task<SpritePresentationShelfWindow> Open()
        {
            SpriteShelfButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100;i++)
            {
                if(OwnedWindows.OfType<SpritePresentationShelfWindow>().FirstOrDefault(w=>w.IsVisible) is {} w) {await Task.Delay(50);return w;}
                await Task.Delay(20);
            }
            throw new Exception("Sprite shelf inspector entry did not open");
        }
        static T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        var canceled=await Open();
        Find<Button>(canceled,"SpriteShelfCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(30);
        if(!ReferenceEquals(scene,_currentScene)||SpriteShelfDraft()!=raw)throw new Exception("Sprite shelf cancel changed draft");
        var stale=await Open();
        try
        {
            Find<TextBox>(stale,"SpriteShelfSearch").Text="far";
            SpriteSortOffsetInput.Text="+13";
            Find<Button>(stale,"SpriteShelfUse").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(30);
            if(SpriteShelfDraft()!=(raw with {Offset="+13"})||!ReferenceEquals(scene,_currentScene))
                throw new Exception("Stale draft accepted");
        }
        finally{if(stale.IsVisible)stale.Close(null);}
        SetSpriteShelfDraft(raw);
        var dialog=await Open();
        try
        {
            Find<TextBox>(dialog,"SpriteShelfSearch").Text="far";
            var list=Find<ListBox>(dialog,"SpriteShelfList");
            if(list.Items.Count!=1||list.SelectedItem is not SpritePresentationPresets.Entry selected||selected.Id!="far")
                throw new Exception("Ready sprite stable ID search");
            Find<Slider>(dialog,"SpriteShelfCameraX").Value=80;
            if(Find<Canvas>(dialog,"SpriteShelfBefore").Children.OfType<Image>().Count()!=1||
                Find<Canvas>(dialog,"SpriteShelfAfter").Children.OfType<Image>().Count()!=1)
                throw new Exception("Ready sprite preview has no rendered image");
            await Task.Delay(80);CaptureTestWindow(dialog,"studio-sprite-presentation-shelf");
            Find<Button>(dialog,"SpriteShelfUse").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(30);
            if(SpriteShelfDraft()!=raw.With(selected)||!ReferenceEquals(scene,_currentScene))
                throw new Exception("Ready sprite preset did not preserve partial raw fields");
            OnSpritePresentationClick(ApplySpritePresentation,new RoutedEventArgs());
            var updated=_currentScene!.Entities.Single(e=>e.Id==entity.Id);
            if(SceneSpritePresentation.Read(updated) is not {OpacityPercent:75,ParallaxXPercent:25,ParallaxYPercent:25,
                RenderLayer:-40,SortOffsetY:12,TintRgb:0xABCDEF}||
                ForgeSceneTransform2D.Read(updated)!=ForgeSceneTransform2D.Read(entity)||
                ForgeSceneSprite2D.ReadAssetPath(updated)!=ForgeSceneSprite2D.ReadAssetPath(entity))
                throw new Exception("Ready sprite apply changed transform/asset or lost draft settings");
            MoveHistory(false);
            if(!ReferenceEquals(scene,_currentScene)||SpriteShelfDraft()!=original)
                throw new Exception("Ready sprite preset did not undo in one step");
        }
        finally{if(dialog.IsVisible)dialog.Close(null);}
        // Exercise the precise material warning without adding a fake material to the live project.
        using var bmp=CopySpriteShelfFrame(entity);
        var warning=new SpritePresentationShelfWindow(entity.Name,original,SceneSpritePresentation.Default,true,bmp);
        var closed=warning.ShowDialog<SpritePresentationPresets.Entry?>(this);
        await Task.Delay(80);
        try
        {
            Find<TextBox>(warning,"SpriteShelfSearch").Text="ghost";
            if(Find<TextBlock>(warning,"SpriteShelfWarning").Text!=EditorLocalization.Get("SpriteShelfMaterialWarning"))
                throw new Exception("Material detach warning absent");
            Find<TextBox>(warning,"SpriteShelfSearch").Text="far";
            if(!string.IsNullOrEmpty(Find<TextBlock>(warning,"SpriteShelfWarning").Text))
                throw new Exception("Non-material parallax falsely detaches material");
            Find<Button>(warning,"SpriteShelfCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await closed is not null)throw new Exception("Cancel returned a sprite profile");
        }
        finally{if(warning.IsVisible)warning.Close(null);}
    }

}
