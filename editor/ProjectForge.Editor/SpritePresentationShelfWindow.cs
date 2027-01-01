using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Review the exact raw draft and proposed partial preset with a private sprite and real presentation operations.</summary>
internal sealed class SpritePresentationShelfWindow : Window
{
    private readonly SpriteTintCache _tints=new(32L*1024*1024,24);
    private readonly Bitmap _source;
    private readonly bool _ownsSource;
    private readonly SpritePresentationPresets.Draft _draft;
    private readonly SceneSpritePresentation _authored;
    private readonly bool _linked;
    private readonly ListBox _list=new(){Name="SpriteShelfList"};
    private readonly TextBox _search=new(){Name="SpriteShelfSearch",MaxLength=128};
    private readonly ComboBox _filter=new(){Name="SpriteShelfFilter"};
    private readonly Slider _cameraX=new(){Name="SpriteShelfCameraX",Minimum=-100,Maximum=100,Value=48,TickFrequency=1,IsSnapToTickEnabled=true};
    private readonly Slider _cameraY=new(){Name="SpriteShelfCameraY",Minimum=-50,Maximum=50,Value=20,TickFrequency=1,IsSnapToTickEnabled=true};
    private readonly Canvas _before=new(){Name="SpriteShelfBefore",Width=360,Height=136,ClipToBounds=true};
    private readonly Canvas _after=new(){Name="SpriteShelfAfter",Width=360,Height=136,ClipToBounds=true};
    private readonly TextBlock _count=new(){Opacity=.8};
    private readonly TextBlock _selected=new(){TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
    private readonly TextBlock _comparison=new(){Name="SpriteShelfComparison",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _warning=new(){Name="SpriteShelfWarning",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
    private readonly TextBlock _position=new(){Name="SpriteShelfPosition",TextWrapping=TextWrapping.Wrap,FontSize=11};
    private readonly Button _favorite=new(){Name="SpriteShelfBookmark",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly Button _apply=new(){Name="SpriteShelfUse",IsDefault=true,IsEnabled=false};
    private static string T(string key)=>EditorLocalization.Get(key);

    internal SpritePresentationShelfWindow(string objectName,SpritePresentationPresets.Draft draft,
        SceneSpritePresentation authored,bool linked,Bitmap? source)
    {
        _draft=draft;_authored=authored;_linked=linked;_ownsSource=source is null;_source=source??MakeSample();
        Title=T("SpriteShelfTitle");Name="SpriteShelfWindow";Width=900;Height=740;MinWidth=660;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search.PlaceholderText=T("PrototypeGallerySearch");
        _filter.ItemsSource=new[]{T("SpriteShelfAll"),T("SpriteShelfLayers"),T("SpriteShelfAppearance"),
            T("SpriteShelfGlow"),T("SpriteShelfMirror"),T("SpriteShelfFavorites")};_filter.SelectedIndex=0;
        _list.ItemTemplate=new FuncDataTemplate<SpritePresentationPresets.Entry>((p,_)=>p is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(4),Children={
                new TextBlock{Text=p.ToString(),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=p.Description,FontSize=11,Opacity=.75,TextWrapping=TextWrapping.Wrap}}});
        _apply.Content=T("SpriteShelfUse");_apply.Classes.Add("primary");
        var cancel=new Button{Name="SpriteShelfCancel",Content=T("Cancel"),IsCancel=true};
        var filters=new StackPanel{Spacing=5,Children={_search,_filter,_favorite}};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_apply}};
        Control View(string key,Canvas canvas)=>new StackPanel{Spacing=3,Children={new TextBlock{Text=T(key),FontWeight=FontWeight.SemiBold},
            new Viewbox{Stretch=Stretch.Uniform,Child=canvas}}};
        var right=new StackPanel{Spacing=7,Children={
            StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={_comparison,_warning}}),
            StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={
                new TextBlock{Text=T(source is null?"SpriteShelfSample":"SpriteShelfActual"),TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=T("SpriteShelfCameraX"),FontSize=11},_cameraX,
                new TextBlock{Text=T("SpriteShelfCameraY"),FontSize=11},_cameraY,_position,
                View("SpriteShelfBefore",_before),View("SpriteShelfAfter",_after)}})}};
        Content=StudioAssetCatalog.Build(this,Title,new TextBlock{Text=EditorLocalization.Format("SpriteShelfDialogHelp",objectName),TextWrapping=TextWrapping.Wrap},
            _search,filters,_list,_count,_selected,right,actions,"StudioSpriteShelf");
        _list.SelectionChanged+=(_,_)=>Render();_search.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Refresh();};
        _filter.SelectionChanged+=(_,_)=>Refresh();
        _cameraX.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty)Render();};
        _cameraY.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty)Render();};
        _favorite.Click+=(_,_)=>{if(_list.SelectedItem is SpritePresentationPresets.Entry p&&Rows().Contains(p)){ReadyMediaBookmarks.SpritePresentation.Toggle(p.Id);Refresh();}};
        _apply.Click+=(_,_)=>{if(_list.SelectedItem is SpritePresentationPresets.Entry p&&Rows().Contains(p)&&_draft.With(p).TryRead(out _))Close(p);else Refresh();};
        cancel.Click+=(_,_)=>Close(null);Opened+=(_,_)=>_search.Focus();
        Closed+=(_,_)=>{_before.Children.Clear();_after.Children.Clear();_tints.Dispose();if(_ownsSource)_source.Dispose();};
        Refresh();
    }

    /// <summary>A neutral asymmetric sample with transparency, used only when no bounded texture snapshot is available.</summary>
    private static Bitmap MakeSample()
    {
        using var sample=new SKBitmap(96,64);
        using var canvas=new SKCanvas(sample);
        canvas.Clear(SKColors.Transparent);
        using var paint=new SKPaint{IsAntialias=true,Color=new SKColor(216,216,216)};
        canvas.DrawRoundRect(new SKRect(6,7,82,57),7,7,paint);
        paint.Color=new SKColor(70,140,200);canvas.DrawRect(new SKRect(10,15,37,48),paint);
        paint.Color=new SKColor(230,189,76);canvas.DrawCircle(66,21,9,paint);
        paint.Color=new SKColor(85,85,85);canvas.DrawRect(new SKRect(48,38,77,47),paint);
        using var png=sample.Encode(SKEncodedImageFormat.Png,100);
        using var stream=new MemoryStream(png.ToArray());
        return new Bitmap(stream);
    }

    /// <summary>Multi-term search over localized descriptions and stable IDs, with real category filters.</summary>
    private SpritePresentationPresets.Entry[] Rows()
    {
        var words=(_search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        return SpritePresentationPresets.All.Where(p=>_filter.SelectedIndex switch
        {5=>ReadyMediaBookmarks.SpritePresentation.Contains(p.Id),>0=>p.Category==_filter.SelectedIndex,_=>true})
            .Where(p=>words.All(word=>p.Id.Contains(word,StringComparison.OrdinalIgnoreCase)||
                p.ToString().Contains(word,StringComparison.OrdinalIgnoreCase)||p.Description.Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
    }
    private void Refresh()
    {
        string? old=(_list.SelectedItem as SpritePresentationPresets.Entry)?.Id;
        var rows=Rows();_list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(p=>p.Id==old)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("SpriteShelfCount",rows.Length,SpritePresentationPresets.All.Count);Render();
    }

    /// <summary>Compare every raw field and show precisely when the existing apply would detach the linked material.</summary>
    private void Render()
    {
        _before.Children.Clear();_after.Children.Clear();_tints.BeginFrame();
        _comparison.Text="";_position.Text="";_warning.Text="";_apply.IsEnabled=false;
        var p=_list.SelectedItem as SpritePresentationPresets.Entry;
        _favorite.IsEnabled=p is not null;
        _favorite.Content=T(p is not null&&ReadyMediaBookmarks.SpritePresentation.Contains(p.Id)?"SpriteShelfUnfavorite":"SpriteShelfFavorite");
        _selected.Text=p?.ToString()??T("PrototypeGalleryNoResults");if(p is null)return;
        var next=_draft.With(p);
        string Mirror(bool? flag)=>T(flag==true?"BodyProfileYes":"BodyProfileNo");
        string Blend(int value)=>value switch{0=>T("SpriteBlendNormal"),1=>T("SpriteBlendAdditive"),_=>"?"};
        string Row(string label,string? a,string? b)=>T(label)+": "+(a??"")+" → "+(b??"");
        _comparison.Text=string.Join("\n",new[]{p.Description,Row("SpriteOpacityLabel",_draft.Opacity,next.Opacity),
            Row("SpriteParallaxXLabel",_draft.X,next.X),Row("SpriteParallaxYLabel",_draft.Y,next.Y),
            Row("SpriteRenderLayerLabel",_draft.Layer,next.Layer),Row("SpriteSortOffsetLabel",_draft.Offset,next.Offset),
            Row("SpriteTintLabel",_draft.Tint,next.Tint),Row("SpriteBlendLabel",Blend(_draft.Blend),Blend(next.Blend)),
            Row("SpriteMirrorX",Mirror(_draft.MirrorX),Mirror(next.MirrorX)),Row("SpriteMirrorY",Mirror(_draft.MirrorY),Mirror(next.MirrorY))});
        bool currentValid=_draft.TryRead(out var current),nextValid=next.TryRead(out var proposed);
        _apply.IsEnabled=nextValid;
        if(!nextValid)_warning.Text=T("SpriteShelfInvalidResult");
        else if(_linked&&SpritePresentationPresets.Detaches(_authored,proposed))_warning.Text=T("SpriteShelfMaterialWarning");
        if(!currentValid)_warning.Text=(_warning.Text is {Length:>0}?_warning.Text+"\n":"")+T("SpriteShelfInvalidDraft");
        var camera=new Point(_cameraX.Value,_cameraY.Value);
        if(currentValid)Paint(_before,current,camera);
        if(nextValid)Paint(_after,proposed,camera);
        var transform=new ForgeTransform2D(0,0,0,1,1);
        string Position(SceneSpritePresentation value)
        {var pos=value.Position(transform,camera);return $"{pos.X-camera.X:0.#} / {pos.Y-camera.Y:0.#}";}
        _position.Text=EditorLocalization.Format("SpriteShelfPosition",currentValid?Position(current):"?",nextValid?Position(proposed):"?");
    }

    /// <summary>Real parallax, opacity, image tint, mirror and Avalonia additive blending on the same checker backdrop.
    /// Layer and depth offset are shown in the comparison; this normalized single-sprite view cannot preview inter-object ordering.</summary>
    private void Paint(Canvas target,SceneSpritePresentation value,Point camera)
    {
        const double centerX=180,centerY=68;
        for(int y=0;y<4;y++)for(int x=0;x<10;x++)
        {
            var tile=new Border{Width=36,Height=34,Background=(x+y)%2==0?Brushes.DarkSlateGray:Brushes.DimGray};
            Canvas.SetLeft(tile,x*36);Canvas.SetTop(tile,y*34);target.Children.Add(tile);
        }
        var original=new Border{Width=6,Height=6,Background=Brushes.DeepSkyBlue};
        Canvas.SetLeft(original,centerX-camera.X*.65-3);Canvas.SetTop(original,centerY-camera.Y*.65-3);target.Children.Add(original);
        var pos=value.Position(new ForgeTransform2D(0,0,0,1,1),camera);
        var tinted=_tints.Get(_source,value.TintRgb);
        if(tinted is null)
        {
            var error=new TextBlock{Text=T("SpriteTintUnavailable"),TextWrapping=TextWrapping.Wrap,MaxWidth=320,Foreground=Brushes.Gold};
            Canvas.SetLeft(error,10);Canvas.SetTop(error,8);target.Children.Add(error);return;
        }
        double scale=Math.Min(100d/_source.PixelSize.Width,68d/_source.PixelSize.Height);
        double width=_source.PixelSize.Width*scale,height=_source.PixelSize.Height*scale;
        var sprite=new Image{Source=tinted,Width=width,Height=height,Stretch=Stretch.Fill,
            Opacity=value.Opacity,RenderTransform=value.ImageMirror(),RenderTransformOrigin=new RelativePoint(.5,.5,RelativeUnit.Relative),
            IsHitTestVisible=false};
        value.ApplyBlend(sprite);
        Canvas.SetLeft(sprite,centerX+(pos.X-camera.X)*.65-width/2);
        Canvas.SetTop(sprite,centerY+(pos.Y-camera.Y)*.65-height/2);target.Children.Add(sprite);
    }
}
