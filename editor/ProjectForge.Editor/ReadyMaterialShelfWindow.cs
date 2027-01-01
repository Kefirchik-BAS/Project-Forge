using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Discover and review material recipes. Nothing here writes a project, assigns a material or applies physics.</summary>
internal sealed class ReadyMaterialShelfWindow:Window
{
    private readonly Bitmap _sample=CreateSample();
    private readonly SpriteTintCache _tints=new(8L*1024*1024,24);
    private readonly ListBox _list=new(){Name="ReadyMaterialList"};
    private readonly TextBox _search=new(){Name="ReadyMaterialSearch",MaxLength=128};
    private readonly ComboBox _category=new(){Name="ReadyMaterialCategory"};
    private readonly ComboBox _physics=new(){Name="ReadyMaterialPhysicsFilter"};
    private readonly CheckBox _favoritesOnly=new(){Name="ReadyMaterialFavorites"};
    private readonly Button _favorite=new(){Name="ReadyMaterialBookmark",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly Button _add=new(){Name="ReadyMaterialUse",IsDefault=true,IsEnabled=false};
    private readonly TextBlock _count=new(){Opacity=.8};
    private readonly TextBlock _selected=new(){TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
    private readonly TextBlock _details=new(){Name="ReadyMaterialDetails",TextWrapping=TextWrapping.Wrap};
    private readonly Grid _dark=new(){Name="ReadyMaterialDark",Height=95,Background=Brush.Parse("#3B4049")};
    private readonly Grid _light=new(){Name="ReadyMaterialLight",Height=95,Background=Brush.Parse("#B7BFCB")};
    private readonly int _existingCount;
    private static string T(string key)=>EditorLocalization.Get(key);
    private static string N(double n)=>n.ToString("0.###",CultureInfo.CurrentCulture);

    internal ReadyMaterialShelfWindow(int existingCount)
    {
        _existingCount=existingCount;Title=T("ReadyMaterialShelfTitle");Name="ReadyMaterialShelfWindow";
        Width=850;Height=650;MinWidth=620;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search.PlaceholderText=T("PrototypeGallerySearch");
        _category.ItemsSource=new[]{T("ReadyMaterialAll"),T("ReadyMaterialSolid"),T("ReadyMaterialSoft"),T("ReadyMaterialTransparent"),T("ReadyMaterialEffect")};
        _category.SelectedIndex=0;
        _physics.ItemsSource=new[]{T("ReadyMaterialPhysicsAny"),T("ReadyMaterialPhysicsYes"),T("ReadyMaterialPhysicsNo")};_physics.SelectedIndex=0;
        _favoritesOnly.Content=T("ReadyMaterialFavorites");
        _list.ItemTemplate=new FuncDataTemplate<ReadyMaterialCatalog.Entry>((entry,_)=>entry is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(4),Children={
                new TextBlock{Text=entry.ToString(),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=entry.Description,FontSize=11,Opacity=.75,TextWrapping=TextWrapping.Wrap}}});
        _add.Content=T("ReadyMaterialUse");_add.Classes.Add("primary");
        var cancel=new Button{Name="ReadyMaterialCancel",Content=T("Cancel"),IsCancel=true};
        var filters=new StackPanel{Spacing=5,Children={_search,_category,_physics,_favoritesOnly,_favorite}};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_add}};
        var sampleGrid=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=6};
        sampleGrid.Children.Add(_dark);Grid.SetColumn(_light,1);sampleGrid.Children.Add(_light);
        var right=new StackPanel{Spacing=7,Children={
            StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={new TextBlock{Text=T("ReadyMaterialPreviewHelp"),TextWrapping=TextWrapping.Wrap},
                sampleGrid}}),StudioAssetCatalog.Surface(_details)}};
        Content=StudioAssetCatalog.Build(this,Title,new TextBlock{Text=EditorLocalization.Format("ReadyMaterialShelfHelp",existingCount,SceneMaterials.Limit),TextWrapping=TextWrapping.Wrap},
            _search,filters,_list,_count,_selected,right,actions,"StudioReadyMaterial");
        _list.SelectionChanged+=(_,_)=>Render();_search.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Refresh();};
        _category.SelectionChanged+=(_,_)=>Refresh();_physics.SelectionChanged+=(_,_)=>Refresh();
        _favoritesOnly.IsCheckedChanged+=(_,_)=>Refresh();
        _favorite.Click+=(_,_)=>{if(_list.SelectedItem is ReadyMaterialCatalog.Entry p&&Rows().Contains(p)){ReadyMediaBookmarks.Material.Toggle(p.Id);Refresh();}};
        _add.Click+=(_,_)=>{if(_existingCount<SceneMaterials.Limit&&_list.SelectedItem is ReadyMaterialCatalog.Entry p&&Rows().Contains(p))Close(p);else Refresh();};
        cancel.Click+=(_,_)=>Close(null);Opened+=(_,_)=>_search.Focus();
        Closed+=(_,_)=>{_dark.Children.Clear();_light.Children.Clear();_tints.Dispose();_sample.Dispose();};
        Refresh();
    }

    /// <summary>Neutral texture with mixed luminance and partial alpha; the tint is produced by the actual sprite cache.</summary>
    private static Bitmap CreateSample()
    {
        using var sample=new SKBitmap(110,80);
        using var canvas=new SKCanvas(sample);canvas.Clear(SKColors.Transparent);
        using var paint=new SKPaint{IsAntialias=true,Color=new SKColor(236,236,236)};
        canvas.DrawRoundRect(new SKRect(4,4,106,76),9,9,paint);
        paint.Color=new SKColor(153,153,153);canvas.DrawRect(new SKRect(13,16,96,26),paint);
        paint.Color=new SKColor(78,78,78);canvas.DrawRect(new SKRect(13,32,96,42),paint);
        paint.BlendMode=SKBlendMode.Src;paint.Color=new SKColor(255,255,255,128);canvas.DrawRect(new SKRect(20,50,90,68),paint);
        using var png=sample.Encode(SKEncodedImageFormat.Png,100);using var stream=new MemoryStream(png.ToArray());
        return new Bitmap(stream);
    }

    /// <summary>Case-insensitive multiword search plus exact category, physics availability and favorite filters.</summary>
    private ReadyMaterialCatalog.Entry[] Rows()
    {
        var words=(_search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        return ReadyMaterialCatalog.All.Where(p=>(_category.SelectedIndex<=0||p.Category==_category.SelectedIndex)&&
            (_physics.SelectedIndex switch{1=>p.Physics is not null,2=>p.Physics is null,_=>true})&&
            (_favoritesOnly.IsChecked!=true||ReadyMediaBookmarks.Material.Contains(p.Id)))
            .Where(p=>words.All(word=>p.Id.Contains(word,StringComparison.OrdinalIgnoreCase)||
                p.ToString().Contains(word,StringComparison.OrdinalIgnoreCase)||p.Description.Contains(word,StringComparison.OrdinalIgnoreCase)||
                p.Tint.Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
    }
    private void Refresh()
    {
        var old=(_list.SelectedItem as ReadyMaterialCatalog.Entry)?.Id;
        var rows=Rows();_list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(p=>p.Id==old)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("ReadyMaterialCount",rows.Length,ReadyMaterialCatalog.All.Count);Render();
    }
    /// <summary>Show real serialized appearance and numeric physical values, without pretending to simulate a body.</summary>
    private void Render()
    {
        _dark.Children.Clear();_light.Children.Clear();_tints.BeginFrame();_details.Text="";
        var p=_list.SelectedItem as ReadyMaterialCatalog.Entry;
        _favorite.IsEnabled=p is not null;_add.IsEnabled=p is not null&&_existingCount<SceneMaterials.Limit;
        _favorite.Content=T(p is not null&&ReadyMediaBookmarks.Material.Contains(p.Id)?"ReadyMaterialUnfavorite":"ReadyMaterialFavorite");
        _selected.Text=p?.ToString()??T("PrototypeGalleryNoResults");if(p is null)return;
        _details.Text=string.Join("\n",new[]{p.Description,T("MaterialTint")+": "+p.Tint,
            T("MaterialOpacity")+": "+p.Opacity+"%",T("MaterialBlend")+": "+T(p.Blend==1?"MaterialAdditive":"MaterialNormal"),
            p.Physics is {} physics?T("BodyDensity")+": "+N(physics.Density)+"\n"+T("BodyFriction")+": "+N(physics.Friction)+"\n"+
                T("BodyBounce")+": "+N(physics.Bounce):T("ReadyMaterialPhysicsNo"),T("ReadyMaterialNoSound")});
        if(!SceneSpritePresentation.TryParseTint(p.Tint,out int rgb))return;
        var appearance=SceneSpritePresentation.Default with{TintRgb=rgb,OpacityPercent=p.Opacity,BlendMode=p.Blend};
        var image=_tints.Get(_sample,rgb);
        foreach(var backdrop in new[]{_dark,_light})
        {
            if(image is null){backdrop.Children.Add(new TextBlock{Text=T("SpriteTintUnavailable"),TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold});continue;}
            var sprite=new Image{Source=image,Width=110,Height=80,Stretch=Stretch.Uniform,Opacity=appearance.Opacity,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
            appearance.ApplyBlend(sprite);backdrop.Children.Add(sprite);
        }
    }
}
