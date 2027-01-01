using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

internal enum PrefabCatalogAction { Select, Independent, Linked }
internal sealed record PrefabCatalogChoice(PrefabCatalogPreview Review,PrefabCatalogAction Action);

/// <summary>Search saved templates, inspect their exact saved geometry and dependencies, and choose an existing placement action.</summary>
internal sealed class PrefabCatalogWindow : Window
{
    private readonly ProjectService _service;
    private readonly ForgeProjectManifest _project;
    private readonly PrefabCatalogListing _listing;
    private readonly ProjectBitmapCache _cache;
    private readonly SpriteTintCache _tints=new(64L*1024*1024,256);
    private readonly TextBox _search;
    private readonly ComboBox _kind,_sort,_component;
    private readonly ResourceFavorites _favorites;
    private readonly CheckBox _favoriteOnly=new(){Name="PrefabCatalogFavoriteOnly"};
    private readonly Button _favorite=new(){Name="PrefabCatalogFavorite",IsEnabled=false};
    internal bool FavoritesChanged { get; private set; }
    private readonly ListBox _rows,_dependencies;
    private readonly TextBlock _detail,_status;
    private readonly TextBlock _title=new(){Name="StudioPrefabTitle",TextWrapping=TextWrapping.Wrap,FontSize=16,FontWeight=FontWeight.SemiBold};
    private readonly TextBlock _count=new(){Name="StudioPrefabCount",TextWrapping=TextWrapping.Wrap,FontSize=11};
    private readonly Canvas _preview;
    private readonly Button _select,_place,_link;
    private PrefabCatalogPreview? _review;
    private bool _imagesValid,_closed;
    private int _version;

    internal PrefabCatalogWindow(ProjectService service,ForgeProjectManifest project,PrefabCatalogListing listing,string? selected,ResourceFavorites? favorites=null)
    {
        _service=service;_project=project;_listing=listing;_favorites=favorites??ResourceFavorites.ForProject(project.ProjectId);_cache=new(Path.GetDirectoryName(project.ProjectFilePath)!,128L*1024*1024);
        Title=T("PrefabCatalog");Width=960;Height=680;MinWidth=680;MinHeight=500;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search=new TextBox{Name="PrefabCatalogSearch",MaxLength=180,PlaceholderText=T("PrefabCatalogSearchHint")};
        _kind=new ComboBox{Name="PrefabCatalogKind",ItemsSource=new[]{T("PrefabCatalogAll"),T("PrefabSingleKind"),T("PrefabBranchKind"),T("PrefabUnknownKind")},SelectedIndex=0,MinWidth=130};
        _sort=new ComboBox{Name="PrefabCatalogSort",ItemsSource=new[]{T("PrefabSortFile"),T("PrefabSortName"),T("PrefabSortLargest")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        _component=new ComboBox{Name="PrefabCatalogComponent",ItemsSource=new[]{T("PrefabComponentsAll")}
            .Concat(PrefabComponentCoverage.Types.Select(SceneSimilarSelectionWindow.ComponentLabel)).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        ToolTip.SetTip(_component,T("PrefabComponentFilterHelp"));
        _favoriteOnly.Content=T("DockFavorites");
        ToolTip.SetTip(_favoriteOnly,T("DockFavoritesTip"));
        _favorite.Content=T("DockStar");_favorite.HorizontalAlignment=HorizontalAlignment.Stretch;
        _rows=new ListBox{Name="PrefabCatalogRows",MinWidth=180};
        _dependencies=new ListBox{Name="PrefabCatalogDependencies",MaxHeight=120};
        _detail=new TextBlock{Name="PrefabCatalogDetail",TextWrapping=TextWrapping.Wrap};
        _status=new TextBlock{Name="PrefabCatalogStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        _preview=new Canvas{Name="PrefabCatalogPreview",Height=225,Background=new SolidColorBrush(Color.Parse("#171C25")),ClipToBounds=true,IsHitTestVisible=false};
        Button Make(string key,string name)=>new(){Content=T(key),Name=name,IsEnabled=false};
        _select=Make("PrefabCatalogSelect","PrefabCatalogSelect");
        _place=Make("PlacePrefab","PrefabCatalogPlace");
        _link=Make("PlaceLinkedPrefab","PrefabCatalogLinked");
        var close=new Button{Name="PrefabCatalogCancel",Content=T("Cancel")};
        _select.Click+=async(_,_)=>await AcceptAsync(PrefabCatalogAction.Select);
        _place.Click+=async(_,_)=>await AcceptAsync(PrefabCatalogAction.Independent);
        _link.Click+=async(_,_)=>await AcceptAsync(PrefabCatalogAction.Linked);
        close.Click+=(_,_)=>Close(null);
        _search.TextChanged+=(_,_)=>Filter();_kind.SelectionChanged+=(_,_)=>Filter();
        _sort.SelectionChanged+=(_,_)=>Filter();_component.SelectionChanged+=(_,_)=>Filter();_favoriteOnly.IsCheckedChanged+=(_,_)=>Filter();
        _favorite.Click+=(_,_)=>ToggleFavorite();
        _rows.SelectionChanged+=async(_,_)=>{RefreshFavoriteAction();await ReviewAsync();};
        _preview.SizeChanged+=(_,_)=>DrawPreview();
        var filters=new StackPanel{Spacing=5,Children={_search,_kind,_component,_sort,_favoriteOnly,_favorite}};
        _rows.ItemTemplate=new FuncDataTemplate<PrefabCatalogRow>((row,_)=>row is null?null:new StackPanel{
            Spacing=3,Margin=new Thickness(4),Children={
                new TextBlock{Text=(IsFavorite(row)?"★  ":"")+row.Name,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=row.File,FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=row.Version>0?EditorLocalization.Format("StudioPrefabRow",row.Count,row.Version):T("PrefabUnknownKind"),FontSize=11,Opacity=.8},
                new TextBlock{Text=CoverageLabel(row),FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap,IsVisible=row.Coverage?.Length>0}}});
        var details=new StackPanel{Spacing=7,Children={
            _status,
            StudioAssetCatalog.Surface(_preview),StudioAssetCatalog.Surface(_detail),
            StudioDialog.Section(T("PrefabCatalogDependenciesLabel"),_dependencies)}};
        _dependencies.MaxHeight=190;
        var actions=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};
        _place.Classes.Add("primary");
        foreach(var button in new[]{close,_select,_link,_place}){button.Margin=new Thickness(4,0,0,0);actions.Children.Add(button);}
        var intro=new TextBlock{Text=T("PrefabCatalogHint")+(listing.Truncated?" "+T("PrefabCatalogLimit"):""),TextWrapping=TextWrapping.Wrap};
        Content=StudioAssetCatalog.Build(this,Title,intro,_search,filters,_rows,_count,_title,details,actions,"StudioPrefab");
        Closed+=(_,_)=>{_closed=true;_version++;_preview.Children.Clear();_tints.Dispose();_cache.Dispose();};
        Filter(selected);
    }

    /// <summary>Filter only catalog descriptors; selecting a row obtains the exact full saved document.</summary>
    private void Filter(string? selected=null)
    {
        string? before=selected??(_rows.SelectedItem as PrefabCatalogRow)?.File;
        var terms=SearchTerms();
        var matches=_listing.Rows.Where(row=>Matches(row,terms));
        var rows=(_sort.SelectedIndex switch
        {
            1=>matches.OrderBy(row=>row.Name,StringComparer.OrdinalIgnoreCase).ThenBy(row=>row.File,StringComparer.Ordinal),
            2=>matches.OrderByDescending(row=>row.Count).ThenBy(row=>row.File,StringComparer.Ordinal),
            _=>matches
        }).ToArray();
        _count.Text=EditorLocalization.Format("StudioPrefabCount",rows.Length,_listing.Rows.Length);
        _rows.ItemsSource=rows;_rows.SelectedItem=rows.FirstOrDefault(row=>row.File==before);
        if(_rows.SelectedItem is null&&rows.Length>0)_rows.SelectedIndex=0;
        if(rows.Length==0){++_version;ClearReview();_title.Text=_detail.Text=T("PrefabCatalogNoMatch");}
        RefreshFavoriteAction();
    }

    private string[] SearchTerms()=>(_search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
    /// <summary>Read the current controls also at confirmation, not only delayed filter notifications.</summary>
    private bool Matches(PrefabCatalogRow row,string[] terms)=>
        (_kind.SelectedIndex<=0||(_kind.SelectedIndex==3?row.Version==0:row.Version==_kind.SelectedIndex))&&
        (_favoriteOnly.IsChecked!=true||IsFavorite(row))&&
        (_component.SelectedIndex<=0||_component.SelectedIndex<=PrefabComponentCoverage.Types.Length&&
            row.Coverage?.Any(c=>c.Type==PrefabComponentCoverage.Types[_component.SelectedIndex-1])==true)&&
        terms.All(term=>row.Name.Contains(term,StringComparison.OrdinalIgnoreCase)||row.File.Contains(term,StringComparison.OrdinalIgnoreCase));

    /// <summary>Use the exact same project-relative key as the resource shelf; no saved template is modified.</summary>
    private static ProjectResourceEntry FavoriteEntry(PrefabCatalogRow row)=>new(ProjectResourceKind.Prefab,row.Name,"Prefabs/"+row.File);
    private bool IsFavorite(PrefabCatalogRow row)=>_favorites.Contains(FavoriteEntry(row));
    private static string CoverageLabel(PrefabCatalogRow row)=>string.Join(" · ",(row.Coverage??[]).Select(item=>
        SceneSimilarSelectionWindow.ComponentLabel(item.Type)+" × "+item.Count));
    private void RefreshFavoriteAction()
    {
        var row=_rows.SelectedItem as PrefabCatalogRow;
        bool favorite=row is not null&&IsFavorite(row);
        _favorite.IsEnabled=row is not null&&ProjectResourceCatalog.IsSupported(ProjectResourceKind.Prefab,row.File)&&(favorite||row.Digest is not null);
        _favorite.Content=T(favorite?"DockUnstar":"DockStar");
    }

    /// <summary>Keep bookmarks independent of the pending placement review, even if the user later cancels it.</summary>
    private void ToggleFavorite()
    {
        if(_rows.SelectedItem is not PrefabCatalogRow row||!_favorite.IsEnabled)return;
        if(!Matches(row,SearchTerms())){Filter();return;}
        if(!_favorites.TryToggle(FavoriteEntry(row))){_count.Text=T("DockFavoriteLimit");return;}
        FavoritesChanged=true;
        // Recreate the row visuals so the star is correct even on an already materialized row.
        _rows.ItemsSource=Array.Empty<PrefabCatalogRow>();
        Filter(row.File);
        if(!_favorites.TrySave())_count.Text=T("DockFavoriteSession");
    }

    private void ClearReview()
    {
        _review=null;_imagesValid=false;_select.IsEnabled=_place.IsEnabled=_link.IsEnabled=false;
        _preview.Children.Clear();_tints.Dispose();_cache.Dispose();_dependencies.ItemsSource=Array.Empty<string>();
    }

    /// <summary>Verify bounded image decoding and saved source bytes before presenting an actionable preview.</summary>
    private async Task ReviewAsync()
    {
        int request=++_version;ClearReview();_status.Text="";
        if(_rows.SelectedItem is not PrefabCatalogRow row){_title.Text=_detail.Text=T("PrefabCatalogNoMatch");return;}
        _title.Text=row.Name;_detail.Text=row.File+" · "+T("PrefabCatalogLoading");
        if(row.Digest is null){_status.Text=T("PrefabCatalogInvalid");return;}
        try
        {
            var review=await _service.ReadPrefabCatalogPreviewAsync(_project,row);
            if(_closed||request!=_version)return;
            _imagesValid=true;
            _dependencies.ItemsSource=review.Dependencies.Select(dependency=>
            {
                bool valid=dependency.Available&&(dependency.Path is null||_cache.Get(dependency.Path) is not null);
                _imagesValid&=valid;return (valid?"✓ ":"⚠ ")+dependency.Label;
            }).ToArray();
            if(review.Available&&_imagesValid)await _service.ConfirmPrefabCatalogPreviewAsync(_project,review,true);
            if(_closed||request!=_version)return;
            _review=review;_detail.Text=EditorLocalization.Format("PrefabCatalogDetails",row.Name,row.File,row.Version,row.Count,row.Id.ToString("D"))+
                (row.Coverage is {Length:>0}?"\n"+T("PrefabComponentCoverage")+": "+CoverageLabel(row):"");
            DrawPreview();
            _select.IsEnabled=true;_place.IsEnabled=review.Available&&_imagesValid;_link.IsEnabled=_place.IsEnabled&&review.CanLink;
            if(!_place.IsEnabled)_status.Text=T("PrefabCatalogDependenciesInvalid");
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
        {if(!_closed&&request==_version)_status.Text=T("PrefabCatalogStale");}
    }

    /// <summary>Normalize actual authored poses into one static preview, retaining layer order, initial sprite crops and rotation.</summary>
    private void DrawPreview()
    {
        _preview.Children.Clear();
        if(_review is not {} review||_preview.Bounds.Width<=10||_preview.Bounds.Height<=10)return;
        var allowed=review.Dependencies.Where(d=>d.Path is not null&&d.Available).Select(d=>d.Path!).ToHashSet(StringComparer.Ordinal);
        var entries=SceneSpritePresentation.DrawOrder(review.Entities).Select(entity=>
        {
            var pose=ForgeSceneTransform2D.Read(entity);var path=SceneSpriteAnimation.EditorSprite(entity);
            var bitmap=path is null||!allowed.Contains(path)?null:_cache.Get(path);var region=SceneSpriteRegion.Displayed(entity);
            var basis=SpritePreviewGeometry.BaseSize(SceneSpriteRegion.Pixels(bitmap,region));
            double width=Math.Clamp(basis.Width*pose.ScaleX,1,100000),height=Math.Clamp(basis.Height*pose.ScaleY,1,100000);
            double angle=pose.RotationDegrees*Math.PI/180,rx=(Math.Abs(Math.Cos(angle))*width+Math.Abs(Math.Sin(angle))*height)/2,
                ry=(Math.Abs(Math.Sin(angle))*width+Math.Abs(Math.Cos(angle))*height)/2;
            return (Entity:entity,Pose:pose,Bitmap:bitmap,Region:region,Width:width,Height:height,Rx:rx,Ry:ry);
        }).Where(e=>double.IsFinite(e.Pose.PositionX)&&double.IsFinite(e.Pose.PositionY)&&double.IsFinite(e.Rx)&&double.IsFinite(e.Ry)).ToArray();
        if(entries.Length==0)return;
        double minX=entries.Min(e=>e.Pose.PositionX-e.Rx),maxX=entries.Max(e=>e.Pose.PositionX+e.Rx);
        double minY=entries.Min(e=>e.Pose.PositionY-e.Ry),maxY=entries.Max(e=>e.Pose.PositionY+e.Ry);
        double zoom=Math.Min(3,Math.Min((_preview.Bounds.Width-16)/Math.Max(1,maxX-minX),(_preview.Bounds.Height-16)/Math.Max(1,maxY-minY)));
        if(!double.IsFinite(zoom)||zoom<=0)return;
        _tints.BeginFrame();
        foreach(var entry in entries)
        {
            var appearance=SceneSpritePresentation.Read(entry.Entity)??SceneSpritePresentation.Default;
            Control content;
            if(entry.Bitmap is {} bitmap&&SceneSpriteRegion.Pixels(bitmap,entry.Region).HasValue&&_tints.Get(bitmap,appearance.TintRgb) is {} tinted)
            {
                var image=new Image{Source=SceneSpriteRegion.Image(tinted,entry.Region),Stretch=Stretch.Fill,Opacity=appearance.Opacity,
                    RenderTransform=appearance.ImageMirror(),RenderTransformOrigin=new RelativePoint(.5,.5,RelativeUnit.Relative)};
                appearance.ApplyBlend(image);content=image;
            }
            else content=new TextBlock{Text=entry.Entity.Name,FontSize=10,TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
            double width=Math.Max(2,entry.Width*zoom),height=Math.Max(2,entry.Height*zoom);
            var marker=new Border{Tag=entry.Entity.Id,Child=content,Width=width,Height=height,
                BorderBrush=entry.Entity.ParentId is null?Brushes.Orange:Brushes.DimGray,BorderThickness=new Thickness(1),
                RenderTransform=new RotateTransform(entry.Pose.RotationDegrees),RenderTransformOrigin=new RelativePoint(.5,.5,RelativeUnit.Relative)};
            Canvas.SetLeft(marker,_preview.Bounds.Width/2+(entry.Pose.PositionX-(minX+maxX)/2)*zoom-width/2);
            Canvas.SetTop(marker,_preview.Bounds.Height/2+(entry.Pose.PositionY-(minY+maxY)/2)*zoom-height/2);
            _preview.Children.Add(marker);
        }
        _tints.EndFrame();
    }

    /// <summary>Require the same reviewed revision immediately before closing for the existing authoring action.</summary>
    private async Task AcceptAsync(PrefabCatalogAction action)
    {
        if(_review is not {} review||_closed||action!=PrefabCatalogAction.Select&&(!_place.IsEnabled||action==PrefabCatalogAction.Linked&&!_link.IsEnabled))return;
        if(_rows.SelectedItem is not PrefabCatalogRow row||row!=review.Row||!Matches(row,SearchTerms())){Filter();return;}
        int request=_version;_select.IsEnabled=_place.IsEnabled=_link.IsEnabled=false;
        try
        {
            await _service.ConfirmPrefabCatalogPreviewAsync(_project,review,action!=PrefabCatalogAction.Select);
            if(!_closed&&request==_version&&ReferenceEquals(_review,review)&&_rows.SelectedItem is PrefabCatalogRow current&&
                current==review.Row&&Matches(current,SearchTerms()))Close(new PrefabCatalogChoice(review,action));
            else if(!_closed&&request==_version)Filter();
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or System.Text.Json.JsonException)
        {if(!_closed&&request==_version)_status.Text=T("PrefabCatalogStale");}
    }

    private static string T(string key)=>EditorLocalization.Get(key);
}
