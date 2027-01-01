using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Choose an original built-in sprite visually; until confirmation all images exist only in memory.</summary>
internal sealed class PrototypeSpriteGalleryWindow : Window
{
    internal enum PlacementKind { Decoration,Solid,Dynamic,Trigger,Light,Particles }
    internal sealed record Result(PrototypeShape Shape,bool Place,int TintRgb=0xFFFFFF,int ScalePercent=100,PrototypeShape[]? Batch=null,bool TerrainAtlas=false,PlacementKind Placement=PlacementKind.Decoration);
    private sealed record PlacementOption(PlacementKind Kind,string Title)
    {public override string ToString()=>Title;}
    private sealed record Entry(PrototypeShape Shape,PrototypeSpriteCategory Category,string Title,Bitmap Image);
    private sealed record CategoryOption(PrototypeSpriteCategory? Category,string Title)
    {
        public override string ToString()=>Title;
    }
    private readonly Entry[] _entries;
    private readonly ReadySpriteBookmarks _bookmarks=ReadySpriteBookmarks.Shared;
    private readonly CheckBox _favoriteOnly=new(){Name="PrototypeGalleryFavoritesOnly"};
    private readonly Button _favorite=new(){Name="PrototypeGalleryFavorite",IsEnabled=false};
    private readonly ComboBox _suggestedRole=new(){Name="PrototypeGallerySuggestedRole",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly bool _terrainBrushOnly,_connectedTerrain,_assignmentOnly;
    private readonly ComboBox _category=new(){Name="PrototypeGalleryCategory",MinWidth=120};
    private readonly TextBox _search=new(){Name="PrototypeGallerySearch",MaxLength=128};
    private readonly ListBox _list=new(){Name="PrototypeGalleryList"};
    private readonly Image _preview=new(){Name="PrototypeGalleryPreview",Width=180,Height=180,Stretch=Stretch.Uniform};
    private readonly TextBlock _title=new(){Name="PrototypeGallerySelected",FontSize=16,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _count=new(){Name="PrototypeGalleryCount",Opacity=.8};
    private readonly TextBlock _description=new(){TextWrapping=TextWrapping.Wrap,Opacity=.85};
    private readonly TextBox _tint=new(){Name="PrototypeGalleryTint",Text="#FFFFFF",MaxLength=7,MinWidth=120};
    private readonly TextBox _scale=new(){Name="PrototypeGalleryScale",Text="100",MaxLength=4,MinWidth=100};
    private readonly TextBlock _configStatus=new(){Name="PrototypeGalleryConfigStatus",TextWrapping=TextWrapping.Wrap,FontSize=12};
    private readonly ComboBox _placement=new(){Name="PrototypeGalleryPlacement",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly TextBlock _placementHelp=new(){Name="PrototypeGalleryPlacementHelp",TextWrapping=TextWrapping.Wrap,FontSize=12,Opacity=.85};
    private readonly Button _suggestPlacement=new(){Name="PrototypeGallerySuggestedPlacement",IsVisible=false,HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly Button _terrainAtlas=new(){Name="PrototypeGalleryTerrainAtlas",IsVisible=false};
    private Bitmap? _coloredPreview;
    private readonly Button _import=new(){Name="PrototypeGalleryImport",MinWidth=105,IsEnabled=false};
    private readonly Button _importSet=new(){Name="PrototypeGalleryImportSet",MinWidth=140,IsEnabled=false};
    private readonly Button _place=new(){Name="PrototypeGalleryPlace",MinWidth=140,IsEnabled=false,IsDefault=true};
    private static string T(string key)=>EditorLocalization.Get(key);

    /// <summary>Suggest the most natural existing placement role, without changing any authored selection or adding a component.</summary>
    internal static PlacementKind? SuggestedPlacement(PrototypeShape shape)=>shape switch
    {
        PrototypeShape.Rock or PrototypeShape.Fence or PrototypeShape.Door or PrototypeShape.Tree or PrototypeShape.PropPine or PrototypeShape.PropCactus or
        PrototypeShape.PropColumn or PrototypeShape.PropWell or PrototypeShape.PropBench or PrototypeShape.PropChair or PrototypeShape.PropTable or
        PrototypeShape.PropBed or PrototypeShape.PropShelf=>PlacementKind.Solid,
        PrototypeShape.Crate or PrototypeShape.Barrel or PrototypeShape.PropCart=>PlacementKind.Dynamic,
        PrototypeShape.PushButton or PrototypeShape.PressurePlate or PrototypeShape.Portal or PrototypeShape.Chest or PrototypeShape.Lever=>PlacementKind.Trigger,
        PrototypeShape.Lamp or PrototypeShape.CraftLantern=>PlacementKind.Light,
        _=>null
    };

    /// <summary>Build a compact categorized thumbnail list and a larger exact-image preview.</summary>
    internal PrototypeSpriteGalleryWindow(bool terrainBrushOnly=false,bool connectedTerrain=false,bool assignmentOnly=false,int initialTint=0xFFFFFF)
    {
        _terrainBrushOnly=terrainBrushOnly;_connectedTerrain=terrainBrushOnly&&connectedTerrain;_assignmentOnly=assignmentOnly&&!terrainBrushOnly;
        if(_assignmentOnly)_tint.Text="#"+initialTint.ToString("X6",System.Globalization.CultureInfo.InvariantCulture);
        Title=T(_assignmentOnly?"ReadySpriteTitle":_connectedTerrain?"TileReadyAutoTerrainTitle":terrainBrushOnly?"TileReadyTerrainTitle":"PrototypeGalleryTitle");Width=890;Height=690;MinWidth=620;MinHeight=465;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var entries=new List<Entry>();
        try
        {
            foreach(var shape in Enum.GetValues<PrototypeShape>().Where(s=>!terrainBrushOnly||PrototypeShapeAsset.IsTerrain(s)))
            {
                using var png=_connectedTerrain?PrototypeTerrainAsset.EncodeConnectedPreview(shape):PrototypeShapeAsset.Encode(shape);
                using var stream=new MemoryStream(png.ToArray());
                entries.Add(new(shape,PrototypeShapeAsset.Category(shape),T(PrototypeShapeAsset.NameKey(shape)),new Bitmap(stream)));
            }
        }
        catch
        {
            foreach(var entry in entries)entry.Image.Dispose();
            throw;
        }
        _entries=entries.ToArray();
        _category.ItemsSource=new[]{new CategoryOption(null,T("PrototypeGalleryAll"))}.Concat(
            Enum.GetValues<PrototypeSpriteCategory>().Select(c=>new CategoryOption(c,T(PrototypeShapeAsset.CategoryKey(c))))).ToArray();
        _category.SelectedIndex=0;
        _category.IsVisible=!terrainBrushOnly;
        _suggestedRole.ItemsSource=new[]{T("PrototypeAllSuggestedRoles"),T("PrototypePlacementSolid"),T("PrototypePlacementDynamic"),T("PrototypePlacementTrigger"),
            T("PrototypePlacementLight"),T("PrototypeRoleUnspecified")};
        _suggestedRole.SelectedIndex=0;_suggestedRole.IsVisible=!terrainBrushOnly&&!_assignmentOnly;
        ToolTip.SetTip(_suggestedRole,T("PrototypeSuggestedRoleFilterHelp"));
        _favoriteOnly.Content=T("DockFavorites");ToolTip.SetTip(_favoriteOnly,T("PrototypeFavoriteHelp"));
        _favorite.Content=T("DockStar");_favorite.HorizontalAlignment=HorizontalAlignment.Stretch;
        _search.PlaceholderText=T("PrototypeGallerySearch");
        _import.Content=T(_assignmentOnly?"ReadySpriteApply":terrainBrushOnly?"TileReadyTerrainSelect":"PrototypeGalleryImport");_place.Content=T("PrototypeGalleryPlace");
        _place.IsVisible=_importSet.IsVisible=!terrainBrushOnly&&!_assignmentOnly;
        _place.IsDefault=!terrainBrushOnly&&!_assignmentOnly;_import.IsDefault=terrainBrushOnly||_assignmentOnly;
        _terrainAtlas.Content=T("PrototypeGalleryTerrainAtlas");ToolTip.SetTip(_terrainAtlas,T("PrototypeGalleryTerrainAtlasHelp"));
        var cancel=new Button{Name="PrototypeGalleryCancel",Content=T("Cancel"),IsCancel=true,MinWidth=80};
        _list.ItemTemplate=new FuncDataTemplate<Entry>((entry,_)=>{
            if(entry is null)return null;
            var row=new Grid{Name="StudioReadySpriteRow",Tag=entry.Shape,ColumnDefinitions=new("48,*"),ColumnSpacing=7,Margin=new Thickness(3)};
            row.Children.Add(new Border{Background=Brush.Parse("#252C3B"),CornerRadius=new CornerRadius(5),Padding=new Thickness(4),
                Child=new Image{Source=entry.Image,Width=40,Height=40,Stretch=Stretch.Uniform}});
            var text=new StackPanel{VerticalAlignment=VerticalAlignment.Center,Spacing=2,Children={
                new TextBlock{Text=(_bookmarks.Contains(entry.Shape)?"★ ":"")+entry.Title,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap,MaxLines=2,TextTrimming=TextTrimming.CharacterEllipsis},
                new TextBlock{Text=T(PrototypeShapeAsset.CategoryKey(entry.Category))+
                    (!_terrainBrushOnly&&!_assignmentOnly&&SuggestedPlacement(entry.Shape) is {} role?" · "+T("PrototypePlacement"+role):""),FontSize=11,Foreground=Brush.Parse("#B4C1D3"),TextWrapping=TextWrapping.Wrap}}};
            Grid.SetColumn(text,1);row.Children.Add(text);ToolTip.SetTip(row,entry.Title+" · "+entry.Shape);
            return row;
        });
        (_terrainBrushOnly||_assignmentOnly?_import:_place).Classes.Add("primary");
        var filters=new StackPanel{Spacing=6,Children={_search,_category,_suggestedRole,_favoriteOnly,_favorite}};
        var help=new TextBlock{Text=T(_assignmentOnly?"ReadySpriteHelp":_connectedTerrain?"TileReadyAutoTerrainHelp":terrainBrushOnly?"TileReadyTerrainHelp":"PrototypeGalleryHelp"),
            TextWrapping=TextWrapping.Wrap,Opacity=.85};
        var colors=new WrapPanel{ItemWidth=38,ItemHeight=34};
        foreach(string hex in new[]{"FFFFFF","F8B84E","F45959","42CB8B","48B5F1","AD90FA","22272F"})
        {
            var swatch=new Button{Width=32,Height=28,Padding=new Thickness(2),Content=new Border{Width=22,Height=18,
                CornerRadius=new CornerRadius(3),Background=new SolidColorBrush(Color.Parse("#"+hex))}};
            ToolTip.SetTip(swatch,"#"+hex);swatch.Click+=(_,_)=>_tint.Text="#"+hex;colors.Children.Add(swatch);
        }
        var config=new Grid{ColumnDefinitions=new(_assignmentOnly?"*":"*,*"),ColumnSpacing=8};
        config.Children.Add(new StackPanel{Spacing=4,Children={new TextBlock{Text=T("PrototypeGalleryTintLabel")},_tint}});
        var scaleFields=new StackPanel{Spacing=4,Children={new TextBlock{Text=T("PrototypeGalleryScaleLabel")},_scale}};
        if(!_assignmentOnly){Grid.SetColumn(scaleFields,1);config.Children.Add(scaleFields);}
        config.IsVisible=colors.IsVisible=_configStatus.IsVisible=!terrainBrushOnly;
        _placement.ItemsSource=Enum.GetValues<PlacementKind>().Select(kind=>new PlacementOption(kind,T("PrototypePlacement"+kind))).ToArray();
        _placement.SelectedIndex=0;
        var placementFields=new StackPanel{Spacing=4,IsVisible=!terrainBrushOnly&&!_assignmentOnly,Children=
            {new TextBlock{Text=T("PrototypePlacementLabel")},_placement,_suggestPlacement,_placementHelp}};
        ToolTip.SetTip(_suggestPlacement,T("PrototypePlacementSuggestionHelp"));
        var settings=StudioAssetCatalog.Surface(new StackPanel{Spacing=8,Children={config,colors,placementFields,_configStatus,_terrainAtlas}});
        settings.IsVisible=!terrainBrushOnly;
        var details=new StackPanel{Spacing=8,Children={
            StudioAssetCatalog.Surface(new StackPanel{Spacing=6,Children={_preview,_description}}),settings}};
        var footer=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_import,_importSet,_place}};
        Content=StudioAssetCatalog.Build(this,Title!,help,_search,filters,_list,_count,_title,details,footer,"StudioReadySprite");
        _category.SelectionChanged+=(_,_)=>Refresh();
        _search.TextChanged+=(_,_)=>Refresh();
        _suggestedRole.SelectionChanged+=(_,_)=>Refresh();_favoriteOnly.IsCheckedChanged+=(_,_)=>Refresh();
        _favorite.Click+=(_,_)=>ToggleFavorite();
        _list.SelectionChanged+=(_,_)=>ShowSelection();
        _tint.TextChanged+=(_,_)=>ShowSelection();_scale.TextChanged+=(_,_)=>RefreshConfiguration();
        _placement.SelectionChanged+=(_,_)=>RefreshConfiguration();
        _suggestPlacement.Click+=(_,_)=>{
            if(_terrainBrushOnly||_assignmentOnly||_list.SelectedItem is not Entry row||!CurrentRows().Contains(row)||SuggestedPlacement(row.Shape) is not {} recommended)return;
            _placement.SelectedItem=_placement.Items.Cast<PlacementOption>().Single(option=>option.Kind==recommended);
        };
        _place.Click+=(_,_)=>Confirm(true);_import.Click+=(_,_)=>Confirm(false);
        _terrainAtlas.Click+=(_,_)=>{if(_list.SelectedItem is Entry row&&CurrentRows().Contains(row)&&PrototypeShapeAsset.IsTerrain(row.Shape))
            Close(new Result(row.Shape,false,TerrainAtlas:true));};
        _importSet.Click+=(_,_)=>ConfirmSet();ToolTip.SetTip(_importSet,T("PrototypeGalleryImportSetHelp"));
        _list.DoubleTapped+=(_,_)=>Confirm(!terrainBrushOnly);
        cancel.Click+=(_,_)=>Close();
        Opened+=(_,_)=>_search.Focus();
        Closed+=(_,_)=>{_preview.Source=null;_list.ItemsSource=null;_coloredPreview?.Dispose();_coloredPreview=null;foreach(var entry in _entries)entry.Image.Dispose();};
        Refresh();
    }

    /// <summary>Filter by category and either the localized or stable English asset name.</summary>
    private Entry[] CurrentRows()
    {
        var category=(_category.SelectedItem as CategoryOption)?.Category;
        var terms=(_search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
        bool RoleMatches(Entry entry)=>!_suggestedRole.IsVisible||(_suggestedRole.SelectedIndex switch
        {1=>SuggestedPlacement(entry.Shape)==PlacementKind.Solid,2=>SuggestedPlacement(entry.Shape)==PlacementKind.Dynamic,
            3=>SuggestedPlacement(entry.Shape)==PlacementKind.Trigger,4=>SuggestedPlacement(entry.Shape)==PlacementKind.Light,
            5=>SuggestedPlacement(entry.Shape) is null,_=>true});
        return _entries.Where(e=>(category is null||e.Category==category)&&(_favoriteOnly.IsChecked!=true||_bookmarks.Contains(e.Shape))&&RoleMatches(e)&&
            terms.All(term=>e.Title.Contains(term,StringComparison.OrdinalIgnoreCase)||e.Shape.ToString().Contains(term,StringComparison.OrdinalIgnoreCase)||
                T(PrototypeShapeAsset.CategoryKey(e.Category)).Contains(term,StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    /// <summary>Retain the selected entry when it still matches; empty results cannot be confirmed.</summary>
    private void Refresh(PrototypeShape? preferred=null,bool redraw=false)
    {
        var selected=preferred??(_list.SelectedItem as Entry)?.Shape;
        if(redraw)_list.ItemsSource=Array.Empty<Entry>();
        var rows=CurrentRows();_list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(e=>e.Shape==selected)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("PrototypeGalleryCount",rows.Length,_entries.Length);
        _importSet.Content=EditorLocalization.Format("PrototypeGalleryImportSet",rows.Length);_importSet.IsEnabled=rows.Length>1;
        ShowSelection();
    }

    /// <summary>Bookmark built-in asset identity without importing a texture or editing an object.</summary>
    private void ToggleFavorite()
    {
        if(_list.SelectedItem is not Entry row||!CurrentRows().Contains(row))return;
        bool saved=_bookmarks.Toggle(row.Shape);Refresh(row.Shape,true);
        if(!saved)_count.Text=T("PrototypeFavoriteSaveFailed");
    }

    /// <summary>Display the exact 64-pixel PNG used for both placement and standalone resource import.</summary>
    private void ShowSelection()
    {
        var selected=_list.SelectedItem as Entry;
        _preview.Source=null;_coloredPreview?.Dispose();_coloredPreview=null;
        if(selected is not null)
        {
            if(SceneSpritePresentation.TryParseTint(_tint.Text,out int rgb)&&rgb!=0xFFFFFF)
            {
                using var png=PrototypeShapeAsset.Encode(selected.Shape,rgb);
                using var stream=new MemoryStream(png.ToArray());_coloredPreview=new Bitmap(stream);
            }
            _preview.Source=_coloredPreview??selected.Image;
        }
        _title.Text=selected?.Title??T("PrototypeGalleryNoResults");
        _favorite.IsEnabled=selected is not null;
        _favorite.Content=T(selected is not null&&_bookmarks.Contains(selected.Shape)?"DockUnstar":"DockStar");
        _terrainAtlas.IsVisible=!_terrainBrushOnly&&!_assignmentOnly&&selected is not null&&PrototypeShapeAsset.IsTerrain(selected.Shape);
        _description.Text=T(_assignmentOnly?"ReadySpriteDetails":_connectedTerrain?"TileReadyAutoTerrainDetails":_terrainBrushOnly?"TileReadyTerrainDetails":_terrainAtlas.IsVisible?"PrototypeGalleryTerrainDetails":"PrototypeGalleryDetails");
        RefreshConfiguration();
    }

    /// <summary>Only valid authored color and relative size can be applied to an object; PNG-only import remains neutral.</summary>
    private bool ReadConfiguration(out int tint,out int scale)
    {
        bool colorValid=SceneSpritePresentation.TryParseTint(_tint.Text,out tint);
        bool scaleValid=int.TryParse(_scale.Text?.Trim(),System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,out scale)&&scale is >=10 and <=1000;
        return colorValid&&scaleValid;
    }

    /// <summary>Expose validation immediately without touching the asset or project.</summary>
    private void RefreshConfiguration()
    {
        bool available=_list.SelectedItem is Entry;
        bool valid=ReadConfiguration(out _,out _);
        _place.IsEnabled=available&&valid&&_placement.SelectedItem is PlacementOption;_import.IsEnabled=available&&(!_assignmentOnly||valid);
        _placementHelp.Text=_placement.SelectedItem is PlacementOption option?T("PrototypePlacementHelp"+option.Kind):"";
        var recommended=_list.SelectedItem is Entry row?SuggestedPlacement(row.Shape):null;
        _suggestPlacement.IsVisible=!_terrainBrushOnly&&!_assignmentOnly&&recommended.HasValue;
        _suggestPlacement.IsEnabled=recommended.HasValue&&(_placement.SelectedItem as PlacementOption)?.Kind!=recommended;
        _suggestPlacement.Content=recommended is {} role?EditorLocalization.Format("PrototypePlacementSuggestion",T("PrototypePlacement"+role)):"";
        _configStatus.Text=T(_assignmentOnly?valid?"ReadySpriteTintHint":"ReadySpriteTintInvalid":valid?"PrototypeGalleryConfigHelp":"PrototypeGalleryConfigInvalid");
        _configStatus.Foreground=valid?Brush.Parse("#B8C3D0"):Brush.Parse("#FFA08C");
    }

    /// <summary>Import the exact visible filtered set, independent of placement color or scale.</summary>
    private void ConfirmSet()
    {
        var rows=CurrentRows();if(rows.Length<2)return;
        Close(new Result(rows[0].Shape,false,Batch:rows.Select(row=>row.Shape).ToArray()));
    }

    /// <summary>Re-evaluate live filters before closing, without writing any files or scene data.</summary>
    private void Confirm(bool place)
    {
        if(_list.SelectedItem is not Entry selected||!CurrentRows().Any(e=>e.Shape==selected.Shape))return;
        if(_assignmentOnly){if(ReadConfiguration(out int selectedTint,out _))Close(new Result(selected.Shape,false,selectedTint));return;}
        if(!place){Close(new Result(selected.Shape,false));return;}
        if(ReadConfiguration(out int tint,out int scale)&&_placement.SelectedItem is PlacementOption option)
            Close(new Result(selected.Shape,true,tint,scale,Placement:option.Kind));
    }
}
