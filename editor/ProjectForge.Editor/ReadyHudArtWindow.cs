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
    private static readonly PrototypeSpriteCategory[] SpriteCategories=Enum.GetValues<PrototypeSpriteCategory>().Where(c=>c!=PrototypeSpriteCategory.Terrain).ToArray();
    private readonly TextBox _search=new(){Name="ReadyHudArtSearch",MaxLength=128};
    private readonly ComboBox _kind=new(){Name="ReadyHudArtKind",MinWidth=130};
    private readonly ListBox _list=new(){Name="ReadyHudArtList"};
    private readonly Border _preview=new(){Name="ReadyHudArtPreview",Height=170,Background=Brush.Parse("#252C3B"),CornerRadius=new CornerRadius(8)};
    private readonly TextBlock _title=new(){FontSize=20,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _hint=new(){TextWrapping=TextWrapping.Wrap,Opacity=.85};
    private readonly TextBlock _count=new(){Opacity=.8};
    private readonly TextBox _tint=new(){Name="ReadyHudArtTint",Text="#FFFFFF",MaxLength=7,MinWidth=110};
    private readonly StackPanel _colors=new(){Spacing=6};
    private Bitmap? _coloredPreview;
    private readonly Button _add=new(){Name="ReadyHudArtAdd",IsDefault=true,MinWidth=130};
    private static string T(string key)=>EditorLocalization.Get(key);

    internal ReadyHudArtWindow()
    {
        Title=T("HudArtTitle");Width=760;Height=620;MinWidth=580;MinHeight=420;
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
        _search.PlaceholderText=T("PrototypeGallerySearch");_add.Content=T("HudArtAdd");
        var cancel=new Button{Name="ReadyHudArtCancel",Content=T("Cancel"),IsCancel=true};
        _list.ItemTemplate=new FuncDataTemplate<Row>((row,_)=>row is null?null:new StackPanel
        {
            Orientation=Orientation.Horizontal,Spacing=10,Margin=new Thickness(4),Children=
            {
                new Border{Background=Brush.Parse("#252C3B"),CornerRadius=new CornerRadius(5),Padding=new Thickness(3),
                    Child=new Image{Source=row.Bitmap,Width=44,Height=44,Stretch=Stretch.Uniform}},
                new StackPanel{VerticalAlignment=VerticalAlignment.Center,Spacing=3,Children=
                {
                    new TextBlock{Text=row.Title,FontWeight=FontWeight.SemiBold},
                    new TextBlock{Text=T(row.Entry.Shape is PrototypeShape shape?PrototypeShapeAsset.CategoryKey(PrototypeShapeAsset.Category(shape)):"HudArtFrames"),FontSize=11,Opacity=.75}
                }}
            }
        });
        var filters=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=8};
        filters.Children.Add(_kind);Grid.SetColumn(_search,1);filters.Children.Add(_search);
        var header=new StackPanel{Spacing=8,Children={new TextBlock{Text=Title,FontSize=21,FontWeight=FontWeight.SemiBold},
            new TextBlock{Text=T("HudArtHelp"),TextWrapping=TextWrapping.Wrap},filters,_count}};
        var swatches=new WrapPanel{ItemWidth=34,ItemHeight=30};
        foreach(string hex in new[]{"FFFFFF","F8B84E","F45959","42CB8B","48B5F1","AD90FA","22272F"})
        {
            var swatch=new Button{Width=28,Height=24,Padding=new Thickness(2),Content=new Border{Width=18,Height=14,
                CornerRadius=new CornerRadius(3),Background=Brush.Parse("#"+hex)}};
            ToolTip.SetTip(swatch,"#"+hex);swatch.Click+=(_,_)=>_tint.Text="#"+hex;swatches.Children.Add(swatch);
        }
        _colors.Children.Add(new TextBlock{Text=T("PrototypeGalleryTintLabel")});_colors.Children.Add(_tint);_colors.Children.Add(swatches);
        var detail=new StackPanel{Spacing=12,Children={_title,_preview,_colors,_hint}};
        var body=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};body.Children.Add(_list);
        var detailScroll=new ScrollViewer{Content=detail};Grid.SetColumn(detailScroll,1);body.Children.Add(detailScroll);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,_add}};
        var root=new Grid{RowDefinitions=new("Auto,*,Auto"),Margin=new Thickness(16),RowSpacing=12};
        root.Children.Add(header);Grid.SetRow(body,1);root.Children.Add(body);Grid.SetRow(footer,2);root.Children.Add(footer);Content=root;
        _kind.SelectionChanged+=(_,_)=>Refresh();_search.TextChanged+=(_,_)=>Refresh();
        _list.SelectionChanged+=(_,_)=>ShowSelection();_tint.TextChanged+=(_,_)=>ShowSelection();_list.DoubleTapped+=(_,_)=>Confirm();
        _add.Click+=(_,_)=>Confirm();cancel.Click+=(_,_)=>Close();
        Opened+=(_,_)=>_search.Focus();
        Closed+=(_,_)=>{_preview.Child=null;_coloredPreview?.Dispose();_coloredPreview=null;_list.ItemsSource=null;foreach(var row in _rows)row.Bitmap.Dispose();};
        Refresh();
    }

    /// <summary>Filter on both localized labels and stable source IDs.</summary>
    private Row[] CurrentRows()
    {
        string query=_search.Text?.Trim()??"";
        int index=_kind.SelectedIndex;
        return _rows.Where(r=>(index!=1||r.Entry.IsFrame)&&(index!=2||!r.Entry.IsFrame)&&
            (index<3||r.Entry.Shape is PrototypeShape shape&&PrototypeShapeAsset.Category(shape)==SpriteCategories[index-3])&&
            (r.Title.Contains(query,StringComparison.OrdinalIgnoreCase)||r.Entry.Id.Contains(query,StringComparison.OrdinalIgnoreCase))).ToArray();
    }
    private void Refresh()
    {
        var old=(_list.SelectedItem as Row)?.Entry.Id;var rows=CurrentRows();
        _list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(r=>r.Entry.Id==old)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("PrototypeGalleryCount",rows.Length,_rows.Length);ShowSelection();
    }
    /// <summary>Use the shared runtime nine-slice mapper, not a stretched thumbnail, for the frame preview.</summary>
    private void ShowSelection()
    {
        var row=_list.SelectedItem as Row;
        _title.Text=row?.Title??T("PrototypeGalleryNoResults");
        bool valid=SceneSpritePresentation.TryParseTint(_tint.Text,out int tint);
        _add.IsEnabled=row is not null&&(row.Entry.IsFrame||valid);
        _colors.IsVisible=row is not null&&!row.Entry.IsFrame;
        _hint.Text=row is null?"":T(row.Entry.IsFrame?"HudArtFrameHint":valid?"HudArtImageHint":"HudArtInvalidTint");
        _preview.Child=null;_coloredPreview?.Dispose();_coloredPreview=null;
        if(row is null)return;
        if(row.Entry.IsFrame)
        {
            const double width=200,height=120;
            var patches=HudNineSliceLayout.Arrange(ReadyHudArtCatalog.Margins,row.Bitmap.PixelSize.Width,row.Bitmap.PixelSize.Height,width,height,1);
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
            _preview.Child=new Image{Source=_coloredPreview??row.Bitmap,Width=112,Height=112,Stretch=Stretch.Uniform,
                HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center};
        }
    }
    private void Confirm()
    {
        if(_list.SelectedItem is not Row row||!CurrentRows().Contains(row))return;
        if(row.Entry.IsFrame){Close(new Result(row.Entry,0xFFFFFF));return;}
        if(SceneSpritePresentation.TryParseTint(_tint.Text,out int tint))Close(new Result(row.Entry,tint));
    }
}
