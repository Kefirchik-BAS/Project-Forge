using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Search ready interface images and preview the real nine-slice layout before adding a HUD element.</summary>
internal sealed class ReadyHudArtWindow:Window
{
    internal sealed record Result(ReadyHudArtCatalog.Entry Entry,int Tint);
    private sealed record Row(ReadyHudArtCatalog.Entry Entry,string Title,Bitmap Bitmap);
    private readonly Row[] _rows;
    private readonly HudImage? _target;
    private readonly ReadyHudArtFavorites _favorites;
    private readonly CheckBox _favoriteOnly=new(){Name="ReadyHudArtFavoriteOnly"};
    private readonly Button _favorite=new(){Name="ReadyHudArtFavorite"};
    private readonly TextBlock _detail=new(){Name="ReadyHudArtDetail",TextWrapping=TextWrapping.Wrap,Opacity=.9};
    private readonly TextBlock _favoriteStatus=new(){TextWrapping=TextWrapping.Wrap};
    private static readonly PrototypeSpriteCategory[] SpriteCategories=Enum.GetValues<PrototypeSpriteCategory>().Where(c=>c!=PrototypeSpriteCategory.Terrain).ToArray();
    private readonly TextBox _search=new(){Name="ReadyHudArtSearch",MaxLength=128};
    private readonly ComboBox _kind=new(){Name="ReadyHudArtKind",MinWidth=130};
    private readonly ListBox _list=new(){Name="ReadyHudArtList"};
    private readonly Border _preview=new(){Name="ReadyHudArtPreview",Height=170,Background=Brush.Parse("#252C3B"),CornerRadius=new CornerRadius(8)};
    private readonly TextBlock _title=new(){Name="ReadyHudArtSelectedTitle",FontSize=16,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _hint=new(){TextWrapping=TextWrapping.Wrap,Opacity=.85};
    private readonly TextBlock _count=new(){Opacity=.8};
    private readonly TextBox _tint=new(){Name="ReadyHudArtTint",Text="#FFFFFF",MaxLength=7,MinWidth=110};
    private readonly StackPanel _colors=new(){Spacing=6};
    private Control? _colorSection;
    private Bitmap? _coloredPreview;
    private string? _reviewedId;
    private int? _reviewedTint;
    private readonly Button _add=new(){Name="ReadyHudArtAdd",IsDefault=true,MinWidth=130};
    private static string T(string key)=>EditorLocalization.Get(key);

    internal ReadyHudArtWindow(HudImage? target=null,ReadyHudArtFavorites? favorites=null)
    {
        _target=target;_favorites=favorites??ReadyHudArtFavorites.LoadDefault();
        Name="ReadyHudArtWindow";Title=T(target is null?"HudArtTitle":"HudArtReplaceTitle");Width=850;Height=635;MinWidth=620;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var rows=new List<Row>();
        try
        {
            foreach(var entry in ReadyHudArtCatalog.Entries())
            {
                using var png=ReadyHudArtCatalog.Encode(entry);
                using var stream=new MemoryStream(png.ToArray());
                rows.Add(new(entry,T(entry.NameKey),new Bitmap(stream)));
            }
        }
        catch{foreach(var row in rows)row.Bitmap.Dispose();throw;}
        _rows=rows.ToArray();
        _kind.ItemsSource=new[]{T("PrototypeGalleryAll"),T("HudArtFrames"),T("HudArtImages")}.Concat(
            SpriteCategories.Select(c=>T(PrototypeShapeAsset.CategoryKey(c)))).ToArray();_kind.SelectedIndex=0;
        _search.PlaceholderText=T("PrototypeGallerySearch");_add.Content=T(target is null?"HudArtAdd":"HudArtReplace");
        _favoriteOnly.Content=T("HudArtFavoriteOnly");ToolTip.SetTip(_favorite,T("PrototypeFavoriteHelp"));
        var cancel=new Button{Name="ReadyHudArtCancel",Content=T("Cancel"),IsCancel=true};
        _list.ItemTemplate=new FuncDataTemplate<Row>((row,_)=>row is null?null:new StackPanel
        {
            Orientation=Orientation.Horizontal,Spacing=10,Margin=new Thickness(4),Children=
            {
                new Border{Background=Brush.Parse("#252C3B"),CornerRadius=new CornerRadius(5),Padding=new Thickness(3),
                    Child=new Image{Source=row.Bitmap,Width=44,Height=44,Stretch=Stretch.Uniform}},
                new StackPanel{VerticalAlignment=VerticalAlignment.Center,Spacing=3,MaxWidth=190,Children=
                {
                    new TextBlock{Text=(_favorites.Contains(row.Entry.Id)?"★ ":"")+row.Title,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                    new TextBlock{Text=T(row.Entry.Shape is PrototypeShape shape?PrototypeShapeAsset.CategoryKey(PrototypeShapeAsset.Category(shape)):"HudArtFrames"),FontSize=11,Opacity=.75,TextWrapping=TextWrapping.Wrap}
                }}
            }
        });
        var reset=new Button{Name="ReadyHudArtReset",Content=T("ObjFileResetFilters")};
        var options=new WrapPanel{Children={_favoriteOnly,reset}};
        var filters=new StackPanel{Spacing=5,Children={_search,_kind,options}};
        reset.Click+=(_,_)=>{
            // Broaden the selection without changing the current artwork or its tint.
            _favoriteOnly.IsChecked=false;
            _kind.SelectedIndex=0;
            _search.Text="";
            _search.Focus();
        };
        var header=new TextBlock{Text=T(target is null?"HudArtHelp":"HudArtReplaceHelp"),TextWrapping=TextWrapping.Wrap};
        var swatches=new WrapPanel{ItemWidth=34,ItemHeight=30};
        foreach(string hex in new[]{"FFFFFF","F8B84E","F45959","42CB8B","48B5F1","AD90FA","22272F"})
        {
            var swatch=new Button{Width=28,Height=24,Padding=new Thickness(2),Content=new Border{Width=18,Height=14,
                CornerRadius=new CornerRadius(3),Background=Brush.Parse("#"+hex)}};
            ToolTip.SetTip(swatch,"#"+hex);swatch.Click+=(_,_)=>_tint.Text="#"+hex;swatches.Children.Add(swatch);
        }
        _colors.Children.Add(ForgeColorPicker.Row(this,_tint,includeHash:true));_colors.Children.Add(swatches);
        var colorSection=StudioDialog.Section(T("PrototypeGalleryTintLabel"),_colors);_colorSection=colorSection;
        var detail=new StackPanel{Spacing=8,Children={StudioAssetCatalog.Surface(_preview),_favorite,_favoriteStatus,colorSection,StudioAssetCatalog.Surface(_detail),StudioAssetCatalog.Surface(_hint)}};
        _add.Classes.Add("primary");
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,_add}};
        Content=StudioAssetCatalog.Build(this,Title,header,_search,filters,_list,_count,_title,detail,footer,"StudioHudArt");
        _kind.SelectionChanged+=(_,_)=>Refresh();_search.TextChanged+=(_,_)=>Refresh();_favoriteOnly.IsCheckedChanged+=(_,_)=>Refresh();
        _favorite.Click+=(_,_)=>{if(_list.SelectedItem is Row row&&CurrentRows().Contains(row)&&_favorites.Toggle(row.Entry.Id))
            {_favoriteStatus.Text=_favorites.TrySave()?"":T("PrototypeFavoriteSaveFailed");Refresh();}};
        _list.SelectionChanged+=(_,_)=>ShowSelection();_tint.TextChanged+=(_,_)=>ShowSelection();_list.DoubleTapped+=(_,_)=>Confirm();
        _add.Click+=(_,_)=>Confirm();cancel.Click+=(_,_)=>Close();
        Opened+=(_,_)=>_search.Focus();
        Closed+=(_,_)=>{_preview.Child=null;_coloredPreview?.Dispose();_coloredPreview=null;_list.ItemsSource=null;foreach(var row in _rows)row.Bitmap.Dispose();};
        Refresh();
    }

    /// <summary>Filter on both localized labels and stable source IDs.</summary>
    private Row[] CurrentRows()
    {
        var words=(_search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
        int index=_kind.SelectedIndex;
        return _rows.Where(r=>(_favoriteOnly.IsChecked!=true||_favorites.Contains(r.Entry.Id))&&(index!=1||r.Entry.IsFrame)&&(index!=2||!r.Entry.IsFrame)&&
            (index<3||r.Entry.Shape is PrototypeShape shape&&PrototypeShapeAsset.Category(shape)==SpriteCategories[index-3])&&
            words.All(word=>r.Title.Contains(word,StringComparison.OrdinalIgnoreCase)||r.Entry.Id.Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
    }
    private void Refresh()
    {
        var old=(_list.SelectedItem as Row)?.Entry.Id;var rows=CurrentRows();
        _list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(r=>r.Entry.Id==old)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("StudioHudArtCount",rows.Length,_rows.Length);ShowSelection();
    }
    /// <summary>Use the shared runtime nine-slice mapper, not a stretched thumbnail, for the frame preview.</summary>
    private void ShowSelection()
    {
        var row=_list.SelectedItem as Row;
        _title.Text=row?.Title??T("PrototypeGalleryNoResults");_title.Tag=row?.Entry.Id;
        _reviewedId=null;_reviewedTint=null;_preview.Tag=null;
        _favorite.IsEnabled=row is not null;
        _favorite.Content=T(row is not null&&_favorites.Contains(row.Entry.Id)?"PresetRemoveFavorite":"PresetAddFavorite");
        bool valid=SceneSpritePresentation.TryParseTint(_tint.Text,out int tint);
        _add.IsEnabled=row is not null&&(row.Entry.IsFrame||valid);
        _colors.IsVisible=row is not null&&!row.Entry.IsFrame;
        if(_colorSection is not null)_colorSection.IsVisible=_colors.IsVisible;
        _hint.Text=row is null?"":T(_target is null?(row.Entry.IsFrame?"HudArtFrameHint":valid?"HudArtImageHint":"HudArtInvalidTint"):
            row.Entry.IsFrame?"HudArtReplaceFrameHint":!valid?"HudArtInvalidTint":"HudArtReplaceImageHint");
        _preview.Child=null;_coloredPreview?.Dispose();_coloredPreview=null;
        _detail.Text="";
        if(row is null)return;
        double logicalWidth=_target?.Width??(row.Entry.IsFrame?300:64),logicalHeight=_target?.Height??(row.Entry.IsFrame?180:64);
        double angle=_target?.Rotation??0;
        double radians=angle*Math.PI/180;
        double rotatedWidth=Math.Abs(Math.Cos(radians))*logicalWidth+Math.Abs(Math.Sin(radians))*logicalHeight;
        double rotatedHeight=Math.Abs(Math.Sin(radians))*logicalWidth+Math.Abs(Math.Cos(radians))*logicalHeight;
        double scale=Math.Min(220/rotatedWidth,146/rotatedHeight);
        double width=logicalWidth*scale,height=logicalHeight*scale;
        bool stretch=!row.Entry.IsFrame&&_target is {NineSlice:null,Stretch:true};
        string geometry=EditorLocalization.Format("HudArtGeometry",logicalWidth.ToString("0.##"),logicalHeight.ToString("0.##"),angle.ToString("0.##"),
            T(row.Entry.IsFrame?"HudNineSlice":stretch?"HudArtStretchFill":"HudArtStretchUniform"));
        _detail.Text=geometry+(_target is null?"":"\n"+EditorLocalization.Format("HudArtReplaceSource",_target.Text,_target.Id.ToString("D"),_target.AssetPath));
        if(row.Entry.IsFrame)
        {
            var patches=HudNineSliceLayout.Arrange(ReadyHudArtCatalog.Margins,row.Bitmap.PixelSize.Width,row.Bitmap.PixelSize.Height,width,height,scale);
            _preview.Child=new HudNineSliceImage(row.Bitmap,patches){Width=width,Height=height,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center,IsHitTestVisible=false};
        }
        else
        {
            if(valid&&tint!=0xFFFFFF)
            {
                using var png=ReadyHudArtCatalog.Encode(row.Entry,tint);using var stream=new MemoryStream(png.ToArray());
                _coloredPreview=new Bitmap(stream);
            }
            _preview.Child=new Image{Source=_coloredPreview??row.Bitmap,Width=width,Height=height,Stretch=stretch?Stretch.Fill:Stretch.Uniform,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        }
        _reviewedId=row.Entry.Id;_reviewedTint=row.Entry.IsFrame?0xFFFFFF:valid?tint:null;_preview.Tag=_reviewedTint;
        if(angle!=0&&_preview.Child is Control control)
        {
            control.RenderTransformOrigin=new RelativePoint(.5,.5,RelativeUnit.Relative);
            control.RenderTransform=new RotateTransform(angle);
        }
    }
    private void Confirm()
    {
        if(_list.SelectedItem is not Row row||!CurrentRows().Contains(row)){Refresh();return;}
        if(row.Entry.Id!=_reviewedId){ShowSelection();return;}
        if(row.Entry.IsFrame){Close(new Result(row.Entry,0xFFFFFF));return;}
        if(!SceneSpritePresentation.TryParseTint(_tint.Text,out int tint)||_reviewedTint!=tint){ShowSelection();return;}
        Close(new Result(row.Entry,tint));
    }
}
