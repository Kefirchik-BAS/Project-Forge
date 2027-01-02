using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using SkiaSharp;

namespace ProjectForge.Editor;
public partial class MainWindow
{
    /// <summary>Open the actual ready asset gallery, filter by role, bookmark across openings, and never write project assets.</summary>
    private async Task VerifyReadySpriteBookmarkFilterAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window w,string name)where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Ready sprite bookmarks");
        await ShowProjectAsync(project);project=_currentProject!;var scene=_currentScene!;
        string folder=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"Assets","Sprites");
        string[] Images()=>Directory.GetFiles(folder).Order(StringComparer.Ordinal).ToArray();
        await Until(()=>CanCreatePrototypeShape(),"Ready sprite catalog unavailable.");
        var original=Images();var originalScene=File.ReadAllBytes(scene.SceneFilePath);var originalProject=File.ReadAllBytes(project.ProjectFilePath);
        var bookmarks=ReadySpriteBookmarks.Shared;bool prior=bookmarks.Contains(PrototypeShape.PressurePlate);
        if(prior)bookmarks.Toggle(PrototypeShape.PressurePlate);
        async Task<Window> Open()
        {
            PrototypeGalleryMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Any(w=>w.IsVisible&&w.GetVisualDescendants().OfType<ListBox>().Any(c=>c.Name=="PrototypeGalleryList"&&c.Items.Count>0)),
                "Ready sprite catalog did not render.");
            return OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Single(w=>w.IsVisible);
        }
        void Unchanged()
        {
            if(!ReferenceEquals(scene,_currentScene)||UndoMenu.IsEnabled||HasChanges||!Images().SequenceEqual(original)||
                !File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(originalScene)||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(originalProject))
                throw new Exception("Bookmark or filter wrote an asset, history or project files.");
        }
        async Task CloseGallery(Window dialog)
        {
            Click(Find<Button>(dialog,"PrototypeGalleryCancel"));
            await Until(()=>!dialog.IsVisible&&CanCreatePrototypeShape(),"Gallery did not close.");
        }
        var gallery=await Open();var list=Find<ListBox>(gallery,"PrototypeGalleryList");
        int total=list.Items.Count;
        var role=Find<ComboBox>(gallery,"PrototypeGallerySuggestedRole");
        role.SelectedIndex=3;
        await Until(()=>list.Items.Count>1&&list.Items.Count<total,"Trigger filter did not reduce the actual gallery.");
        Find<TextBox>(gallery,"PrototypeGallerySearch").Text="pressure plate";
        string title=EditorLocalization.Get("PrototypeNamePressurePlate");
        await Until(()=>list.Items.Count==1&&Find<TextBlock>(gallery,"PrototypeGallerySelected").Text==title&&
            Find<Image>(gallery,"PrototypeGalleryPreview").Source is not null,"Multi-term trigger search did not identify pressure plate.");
        Click(Find<Button>(gallery,"PrototypeGalleryFavorite"));
        await Until(()=>bookmarks.Contains(PrototypeShape.PressurePlate)&&(Find<Button>(gallery,"PrototypeGalleryFavorite").Content as string)==EditorLocalization.Get("DockUnstar"),
            "Ready sprite bookmark did not attach to the exact built-in asset.");
        Find<CheckBox>(gallery,"PrototypeGalleryFavoritesOnly").IsChecked=true;
        await Until(()=>list.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsEffectivelyVisible&&x.Bounds.Width>0&&x.Bounds.Height>0&&x.Text=="★ "+title),
            "Favorite sprite row did not render.");
        await Task.Delay(150);CaptureTestWindow(gallery,"studio-group-dashboard-ready-sprite-bookmarks");
        await CloseGallery(gallery);Unchanged();
        gallery=await Open();list=Find<ListBox>(gallery,"PrototypeGalleryList");
        Find<CheckBox>(gallery,"PrototypeGalleryFavoritesOnly").IsChecked=true;
        Find<TextBox>(gallery,"PrototypeGallerySearch").Text="pressure plate";
        await Until(()=>list.Items.Count==1&&Find<TextBlock>(gallery,"PrototypeGallerySelected").Text==title,
            "Favorite was not shared across gallery openings.");
        Click(Find<Button>(gallery,"PrototypeGalleryFavorite"));
        await Until(()=>!bookmarks.Contains(PrototypeShape.PressurePlate)&&list.Items.Count==0&&!Find<Button>(gallery,"PrototypeGalleryImport").IsEnabled,
            "Removed bookmark remained in favorite-only results.");
        await CloseGallery(gallery);Unchanged();
        if(prior)bookmarks.Toggle(PrototypeShape.PressurePlate);
    }

    /// <summary>Exercise the five configured placement roles in the canonical ready-asset gate, not each backend.</summary>
    private async Task VerifyReadyObjectRolesAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window w,string name)where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250&&!done();i++)await Task.Delay(20);
            if(!done())throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Ready object roles");
        await ShowProjectAsync(project);var scene=_currentScene??throw new Exception("Role scene missing.");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string folder=Path.Combine(directory,"Assets","Sprites");
        string[] Images()=>Directory.GetFiles(folder,"*.png").Order(StringComparer.Ordinal).ToArray();
        var original=Images();var originalScene=File.ReadAllBytes(scene.SceneFilePath);
        await Until(()=>CanCreatePrototypeShape(),"Role placement unavailable.");
        async Task<Window> Open()
        {
            PrototypeGalleryMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Any(w=>w.IsVisible),"Role gallery did not open.");
            return OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Single(w=>w.IsVisible);
        }
        var gallery=await Open();Find<TextBox>(gallery,"PrototypeGallerySearch").Text="coin";
        await Until(()=>Find<ListBox>(gallery,"PrototypeGalleryList").Items.Count==1&&Find<Button>(gallery,"PrototypeGalleryImport").IsEnabled,"Role coin preview missing.");
        Click(Find<Button>(gallery,"PrototypeGalleryImport"));
        await Until(()=>!gallery.IsVisible&&Images().Length==original.Length+1,"Role coin import failed.");
        string coinAsset=Path.GetRelativePath(directory,Images().Except(original).Single()).Replace('\\','/');
        // Each ready placement role uses the same previously imported neutral PNG and one reversible object transaction.
        foreach(var role in Enum.GetValues<PrototypeSpriteGalleryWindow.PlacementKind>().Where(r=>r!=PrototypeSpriteGalleryWindow.PlacementKind.Decoration))
        {
            gallery=await Open();
            Find<TextBox>(gallery,"PrototypeGallerySearch").Text="coin";
            await Until(()=>Find<ListBox>(gallery,"PrototypeGalleryList").Items.Count==1,"Role placement image unavailable.");
            var placement=Find<ComboBox>(gallery,"PrototypeGalleryPlacement");
            placement.SelectedItem=placement.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypePlacement"+role));
            await Until(()=>Find<Button>(gallery,"PrototypeGalleryPlace").IsEnabled,"Role placement unavailable: "+role);
            Click(Find<Button>(gallery,"PrototypeGalleryPlace"));
            await Until(()=>!gallery.IsVisible&&_currentScene!.Entities.Length==1,"Role object placement failed: "+role);
            var ready=_currentScene!.Entities.Single();
            var box=SceneBox2D.Read(ready);
            var localSize=SpritePreviewGeometry.BaseSize(new PixelSize(PrototypeShapeAsset.Size,PrototypeShapeAsset.Size));
            bool collider=role is PrototypeSpriteGalleryWindow.PlacementKind.Solid or PrototypeSpriteGalleryWindow.PlacementKind.Dynamic or PrototypeSpriteGalleryWindow.PlacementKind.Trigger;
            if(ForgeSceneSprite2D.ReadAssetPath(ready)!=coinAsset||Images().Length!=original.Length+1||
                collider!=box.HasValue||(box is {} actual&&(actual.Dynamic!=(role==PrototypeSpriteGalleryWindow.PlacementKind.Dynamic)||
                    actual.IsTrigger!=(role==PrototypeSpriteGalleryWindow.PlacementKind.Trigger)||actual.TriggerAction!=0||
                    actual.Width!=localSize.Width||actual.Height!=localSize.Height))||
                (SceneLighting2D.Read(ready).HasValue!=(role==PrototypeSpriteGalleryWindow.PlacementKind.Light))||
                (SceneParticleEmitter.Read(ready).HasValue!=(role==PrototypeSpriteGalleryWindow.PlacementKind.Particles))||
                !File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(originalScene))
                throw new Exception("Role placement components, identity or resource reuse incorrect: "+role);
            MoveHistory(false);
            if(!ReferenceEquals(scene,_currentScene)||Images().Length!=original.Length+1)
                throw new Exception("Role placement was not a single reversible object operation.");
        }
    }

    /// <summary>Verify the actual visual gallery, resource-only import and normal scene placement without a demo game.</summary>
    private async Task VerifyPrototypeGalleryAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250&&!done();i++)await Task.Delay(20);
            if(!done())throw new Exception(error);
        }
        var hashes=new HashSet<string>();
        foreach(var shape in Enum.GetValues<PrototypeShape>())
        {
            using var png=PrototypeShapeAsset.Encode(shape);using var image=SKBitmap.Decode(png);
            if(image is null||image.Width!=64||image.Height!=64||
                !hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png.ToArray()))))
                throw new Exception("Gallery image is not distinct or bounded: "+shape);
            if(PrototypeShapeAsset.IsTerrain(shape))
            {
                if(image.Pixels.Any(p=>p.Alpha!=255)||image.Pixels.Distinct().Count()<3)
                    throw new Exception("Terrain is not opaque or colored: "+shape);
                for(int y=0;y<64;y++)for(int x=0;x<64;x++)
                    if(image.GetPixel(x,y)!=PrototypeTerrainAsset.Pixel(shape,x,y)||
                        image.GetPixel(x,y)!=PrototypeTerrainAsset.Pixel(shape,x+64,y-64))
                        throw new Exception("Terrain does not repeat exactly: "+shape);
                using var tinted=PrototypeShapeAsset.Encode(shape,0x21CD85);
                using var colored=SKBitmap.Decode(tinted);
                if(colored.GetPixel(32,32)!=PrototypeTerrainAsset.Pixel(shape,32,32,0x21CD85))
                    throw new Exception("Terrain tint preview changed the base multiplication.");
            }
            else if(image.GetPixel(0,0).Alpha!=0||!image.Pixels.Any(p=>p==SKColors.White)||
                image.Pixels.Any(p=>p.Alpha==255&&p!=SKColors.White))
                throw new Exception("Gallery silhouette is not transparent and neutral: "+shape);
        }
        if(hashes.Count!=129||Enum.GetValues<PrototypeShape>().Count(s=>PrototypeShapeAsset.Category(s)==PrototypeSpriteCategory.Props)!=16||Enum.GetValues<PrototypeShape>().Count(s=>PrototypeShapeAsset.Category(s)==PrototypeSpriteCategory.Status)!=16||Enum.GetValues<PrototypeShape>().Count(s=>PrototypeShapeAsset.Category(s)==PrototypeSpriteCategory.Controls)!=16||Enum.GetValues<PrototypeShape>().Count(s=>PrototypeShapeAsset.Category(s)==PrototypeSpriteCategory.Crafting)!=16||Enum.GetValues<PrototypeShape>().Count(s=>PrototypeShapeAsset.Category(s)==PrototypeSpriteCategory.Terrain)!=12||Enum.GetValues<PrototypeShape>().Count(s=>PrototypeShapeAsset.Category(s)==PrototypeSpriteCategory.World)!=8||
            Enum.GetValues<PrototypeShape>().Count(s=>PrototypeShapeAsset.Category(s)==PrototypeSpriteCategory.Characters)!=6||
            Enum.GetValues<PrototypeShape>().Count(s=>PrototypeShapeAsset.Category(s)==PrototypeSpriteCategory.Interactive)!=12||
            Enum.GetValues<PrototypeShape>().Count(s=>PrototypeShapeAsset.Category(s)==PrototypeSpriteCategory.Widgets)!=8)
            throw new Exception("Expanded asset catalogue category counts differ.");
        // Inspect every original environment prop together in the existing visual artifact, without publishing any resource.
        if(Environment.GetEnvironmentVariable("FORGE_CAPTURE_WINDOWS")=="1")
        {
            var props=Enum.GetValues<PrototypeShape>().Where(shape=>PrototypeShapeAsset.Category(shape)==PrototypeSpriteCategory.Props).ToArray();
            using var sheet=new SKBitmap(4*80,4*80,SKColorType.Rgba8888,SKAlphaType.Premul);
            using var canvas=new SKCanvas(sheet);canvas.Clear(new SKColor(22,28,38));
            for(int i=0;i<props.Length;i++)
            {
                using var png=PrototypeShapeAsset.Encode(props[i]);using var image=SKBitmap.Decode(png)??throw new InvalidDataException("Prop preview decode failed.");
                canvas.DrawBitmap(image,(i%4)*80+8,(i/4)*80+8);
            }
            canvas.Flush();using var sheetPng=sheet.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("Prop preview encode failed.");
            Directory.CreateDirectory("out/editor-views");
            File.WriteAllBytes("out/editor-views/studio-environment-props-sheet.png",sheetPng.ToArray());
        }
        var hudArt=ReadyHudArtCatalog.Entries();
        if(hudArt.Count(e=>e.IsFrame)!=12||hudArt.Count(e=>!e.IsFrame)!=117||
            hudArt.Count(e=>e.Shape is PrototypeShape statusShape&&PrototypeShapeAsset.Category(statusShape)==PrototypeSpriteCategory.Status)!=16||
            hudArt.Count(e=>e.Shape is PrototypeShape shape&&PrototypeShapeAsset.Category(shape)==PrototypeSpriteCategory.Controls)!=16)
            throw new Exception("HUD control artwork not available in the shared catalog.");
        using(var pn=PrototypeShapeAsset.Encode(PrototypeShape.Tree,0x21CD85))
        using(var coloredImage=SKBitmap.Decode(pn))if(coloredImage.GetPixel(32,23)!=new SKColor(0x21,0xCD,0x85)||coloredImage.GetPixel(0,0).Alpha!=0)
            throw new Exception("Tint preview did not preserve exact color and transparency.");
        using(var png=PrototypeShapeAsset.Encode(PrototypeShape.Ring))
        using(var image=SKBitmap.Decode(png))if(image.GetPixel(32,32).Alpha!=0||image.GetPixel(32,10)!=SKColors.White)
            throw new Exception("Ring has no genuine transparent hole.");
        var project=await _projectService.CreateAsync(root.FullName,"Built-in sprite gallery");
        await ShowProjectAsync(project);var scene=_currentScene??throw new Exception("Gallery scene missing.");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string folder=Path.Combine(directory,"Assets","Sprites");
        string[] Images()=>Directory.GetFiles(folder,"*.png").Order(StringComparer.Ordinal).ToArray();
        var original=Images();var originalScene=File.ReadAllBytes(scene.SceneFilePath);
        var originalProject=File.ReadAllBytes(project.ProjectFilePath);
        await Until(()=>CanCreatePrototypeShape(),"Gallery creation unavailable.");
        async Task<Window> Open()
        {
            PrototypeGalleryMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            Window? window=null;
            await Until(()=>{window=OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().SingleOrDefault(w=>w.IsVisible);return window is not null;},"Gallery did not open.");
            return window!;
        }
        static T Find<T>(Window w,string name)where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        var gallery=await Open();
        var list=Find<ListBox>(gallery,"PrototypeGalleryList");
        var search=Find<TextBox>(gallery,"PrototypeGallerySearch");
        var group=Find<ComboBox>(gallery,"PrototypeGalleryCategory");
        await Until(()=>list.Items.Count==hashes.Count&&Find<Image>(gallery,"PrototypeGalleryPreview").Source is not null,"Gallery initial previews missing.");
        group.SelectedItem=group.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypeGalleryCategoryStatus"));
        await Until(()=>list.Items.Count==16&&Find<Button>(gallery,"PrototypeGalleryImportSet").IsEnabled,"Status category incorrect.");
        search.Text="StatusFrost";
        await Until(()=>list.Items.Count==1&&Find<TextBlock>(gallery,"PrototypeGallerySelected").Text==EditorLocalization.Get("PrototypeNameStatusFrost"),"Status icon exact search missing.");
        search.Text="";
        group.SelectedItem=group.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypeGalleryCategoryControls"));
        await Until(()=>list.Items.Count==16&&Find<Button>(gallery,"PrototypeGalleryImportSet").IsEnabled,"Controls category incorrect.");
        search.Text="ControlPause";
        await Until(()=>list.Items.Count==1&&Find<TextBlock>(gallery,"PrototypeGallerySelected").Text==EditorLocalization.Get("PrototypeNameControlPause"),"Control glyph exact search missing.");
        search.Text="";
        group.SelectedItem=group.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypeGalleryCategoryCrafting"));
        await Until(()=>list.Items.Count==16&&Find<Button>(gallery,"PrototypeGalleryImportSet").IsEnabled,"Crafting category incorrect.");
        search.Text="CraftPotion";
        await Until(()=>list.Items.Count==1&&Find<TextBlock>(gallery,"PrototypeGallerySelected").Text==EditorLocalization.Get("PrototypeNameCraftPotion"),"Crafting asset exact search missing.");
        search.Text="";
        group.SelectedItem=group.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypeGalleryCategoryProps"));
        await Until(()=>list.Items.Count==16&&Find<Button>(gallery,"PrototypeGalleryImportSet").IsEnabled,"Environment prop category incorrect.");
        if(Environment.GetEnvironmentVariable("FORGE_CAPTURE_WINDOWS")=="1")
        {
            await Until(()=>list.GetVisualDescendants().OfType<Grid>().Any(row=>row.Name=="StudioReadySpriteRow"&&
                row.IsEffectivelyVisible&&row.Bounds.Height>0),"Environment prop thumbnails did not render.");
            await Task.Delay(150);CaptureTestWindow(gallery,"studio-environment-props");
        }
        search.Text="PropWell";
        await Until(()=>list.Items.Count==1&&Find<TextBlock>(gallery,"PrototypeGallerySelected").Text==EditorLocalization.Get("PrototypeNamePropWell"),
            "Environment prop exact search missing.");
        var rolePicker=Find<ComboBox>(gallery,"PrototypeGalleryPlacement");
        var suggestion=Find<Button>(gallery,"PrototypeGallerySuggestedPlacement");
        await Until(()=>suggestion.IsEffectivelyVisible&&suggestion.IsEnabled&&
            suggestion.Content?.ToString()==EditorLocalization.Format("PrototypePlacementSuggestion",EditorLocalization.Get("PrototypePlacementSolid")),
            "Well role suggestion missing.");
        if(rolePicker.SelectedItem?.ToString()!=EditorLocalization.Get("PrototypePlacementDecoration"))
            throw new Exception("Recommendation overrode the selected role.");
        Click(suggestion);
        await Until(()=>rolePicker.SelectedItem?.ToString()==EditorLocalization.Get("PrototypePlacementSolid")&&!suggestion.IsEnabled,
            "Recommended role was not explicitly selected.");
        if(!ReferenceEquals(scene,_currentScene)||!Images().SequenceEqual(original)||UndoMenu.IsEnabled)
            throw new Exception("Role recommendation mutated the scene or imported a resource.");
        if(Environment.GetEnvironmentVariable("FORGE_CAPTURE_WINDOWS")=="1")
        {await Task.Delay(150);CaptureTestWindow(gallery,"studio-prop-placement-recommendation");}
        search.Text="";
        group.SelectedItem=group.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypeGalleryCategoryWorld"));
        await Until(()=>list.Items.Count==8,"World category incorrect.");
        group.SelectedItem=group.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypeGalleryCategoryCharacters"));
        await Until(()=>list.Items.Count==6,"Characters category incorrect.");
        group.SelectedItem=group.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypeGalleryCategoryInteractive"));
        await Until(()=>list.Items.Count==12,"Interactive category incorrect.");
        search.Text="pressureplate";
        await Until(()=>list.Items.Count==1&&Find<TextBlock>(gallery,"PrototypeGallerySelected").Text==EditorLocalization.Get("PrototypeNamePressurePlate"),"Interactive asset exact search missing.");
        await Until(()=>suggestion.IsEffectivelyVisible&&suggestion.IsEnabled&&
            suggestion.Content?.ToString()==EditorLocalization.Format("PrototypePlacementSuggestion",EditorLocalization.Get("PrototypePlacementTrigger")),
            "Trigger role suggestion missing.");
        if(rolePicker.SelectedItem?.ToString()!=EditorLocalization.Get("PrototypePlacementSolid"))
            throw new Exception("Browsing a new sprite overwrote an explicitly selected role.");
        Click(suggestion);
        await Until(()=>rolePicker.SelectedItem?.ToString()==EditorLocalization.Get("PrototypePlacementTrigger"),"Trigger recommendation was not applied.");
        rolePicker.SelectedItem=rolePicker.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypePlacementDecoration"));
        search.Text="";
        group.SelectedItem=group.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypeGalleryCategoryWidgets"));
        await Until(()=>list.Items.Count==8,"Widget category incorrect.");
        group.SelectedItem=group.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypeGalleryCategoryTerrain"));
        await Until(()=>list.Items.Count==12,"Terrain category incorrect.");
        search.Text="terrainwater";
        await Until(()=>list.Items.Count==1&&Find<TextBlock>(gallery,"PrototypeGallerySelected").Text==EditorLocalization.Get("PrototypeNameTerrainWater"),"Terrain stable search missing.");
        search.Text="";
        group.SelectedItem=group.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypeGalleryCategoryItems"));
        await Until(()=>list.Items.Count==6,"Items category incorrect.");
        search.Text="unmatched-fixture";
        await Until(()=>list.Items.Count==0&&!Find<Button>(gallery,"PrototypeGalleryPlace").IsEnabled&&!Find<Button>(gallery,"PrototypeGalleryImport").IsEnabled&&!Find<Button>(gallery,"PrototypeGalleryImportSet").IsEnabled&&
            Find<Image>(gallery,"PrototypeGalleryPreview").Source is null,"No-match gallery can be confirmed.");
        search.Text="heart";
        await Until(()=>list.Items.Count==1&&Find<TextBlock>(gallery,"PrototypeGallerySelected").Text==EditorLocalization.Get("PrototypeNameHeart"),"Stable name search missing.");
        Click(Find<Button>(gallery,"PrototypeGalleryCancel"));
        await Until(()=>!gallery.IsVisible,"Gallery cancel failed.");
        if(!Images().SequenceEqual(original)||!ReferenceEquals(scene,_currentScene)||UndoMenu.IsEnabled)
            throw new Exception("Gallery browsing wrote resources or scene history.");
        gallery=await Open();Find<TextBox>(gallery,"PrototypeGallerySearch").Text="coin";
        await Until(()=>Find<ListBox>(gallery,"PrototypeGalleryList").Items.Count==1&&Find<Button>(gallery,"PrototypeGalleryImport").IsEnabled,"Coin preview missing.");
        Click(Find<Button>(gallery,"PrototypeGalleryImport"));
        await Until(()=>!gallery.IsVisible&&Images().Length==original.Length+1,"Asset-only gallery import failed.");
        var coin=Images().Except(original).Single();
        using(var png=PrototypeShapeAsset.Encode(PrototypeShape.Coin))
            if(!File.ReadAllBytes(coin).SequenceEqual(png.ToArray())||!ReferenceEquals(scene,_currentScene)||UndoMenu.IsEnabled)
                throw new Exception("Asset-only import changed scene or emitted a different image.");
        var basePose=PlacementTransform(new Point(SceneCanvas.Bounds.Width/2,SceneCanvas.Bounds.Height/2),_snapAlways)
            ??throw new Exception("Gallery placement has no valid centre.");
        gallery=await Open();Find<TextBox>(gallery,"PrototypeGallerySearch").Text="shield";
        await Until(()=>Find<ListBox>(gallery,"PrototypeGalleryList").Items.Count==1&&Find<Image>(gallery,"PrototypeGalleryPreview").Source is not null,"Shield preview missing.");
        var neutral=Find<Image>(gallery,"PrototypeGalleryPreview").Source;
        var tint=Find<TextBox>(gallery,"PrototypeGalleryTint");var scale=Find<TextBox>(gallery,"PrototypeGalleryScale");
        tint.Text="#BAD";
        await Until(()=>!Find<Button>(gallery,"PrototypeGalleryPlace").IsEnabled&&Find<Button>(gallery,"PrototypeGalleryImport").IsEnabled,"Invalid color did not block only placement.");
        tint.Text="#21CD85";scale.Text="9";
        await Until(()=>!Find<Button>(gallery,"PrototypeGalleryPlace").IsEnabled,"Invalid scale accepted.");
        scale.Text="150";
        await Until(()=>Find<Button>(gallery,"PrototypeGalleryPlace").IsEnabled&&Find<Image>(gallery,"PrototypeGalleryPreview").Source is not null&&
            !ReferenceEquals(neutral,Find<Image>(gallery,"PrototypeGalleryPreview").Source),"Configured preview missing.");
        if(!ReferenceEquals(scene,_currentScene)||Images().Length!=original.Length+1||UndoMenu.IsEnabled)throw new Exception("Configuration wrote scene or resources before confirmation.");
        Click(Find<Button>(gallery,"PrototypeGalleryPlace"));
        await Until(()=>!gallery.IsVisible&&_currentScene!.Entities.Length==1&&UndoMenu.IsEnabled,"Gallery placement failed.");
        var entity=_currentScene!.Entities.Single();
        string asset=ForgeSceneSprite2D.ReadAssetPath(entity)??throw new Exception("Gallery entity missing PNG.");
        string saved=Path.Combine(directory,asset);
        using(var png=PrototypeShapeAsset.Encode(PrototypeShape.Shield))
            if(!File.ReadAllBytes(saved).SequenceEqual(png.ToArray())||SceneBox2D.Read(entity) is not null||_selectedEntityId!=entity.Id||
                SceneSpritePresentation.Read(entity)!=(SceneSpritePresentation.Default with{TintRgb=0x21CD85})||
                ForgeSceneTransform2D.Read(entity)!=(basePose with{ScaleX=basePose.ScaleX*1.5,ScaleY=basePose.ScaleY*1.5})||
                !File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(originalScene)||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(originalProject))
                throw new Exception("Gallery placement changed saved records or unexpectedly created mechanics.");
        // Contextual assignment reuses the already imported Coin PNG and retains the exact selected object.
        var placed=_currentScene!;
        var spriteSection=this.GetLogicalDescendants().OfType<Expander>().Single(e=>e.Tag as string=="HeadingSpriteAssets");
        spriteSection.IsExpanded=true;
        _fixedObjects.Add(entity.Id);RefreshHierarchy(entity.Id);
        if(ReadySpriteButton.IsEnabled)throw new Exception("Ready sprite accepted locked selection.");
        _fixedObjects.Remove(entity.Id);RefreshHierarchy(entity.Id);
        async Task<Window> OpenAssignment()
        {
            await Until(()=>ReadySpriteButton.IsEnabled,"Ready sprite inspector button unavailable.");
            Click(ReadySpriteButton);
            await Until(()=>OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Any(w=>w.IsVisible),"Ready sprite assignment picker missing.");
            return OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Single(w=>w.IsVisible);
        }
        var assign=await OpenAssignment();
        Find<TextBox>(assign,"PrototypeGallerySearch").Text="coin";
        await Until(()=>Find<ListBox>(assign,"PrototypeGalleryList").Items.Count==1,"Ready sprite filter missing.");
        if(Find<TextBox>(assign,"PrototypeGalleryTint").Text!="#21CD85"||
            Find<Button>(assign,"PrototypeGalleryPlace").IsVisible||Find<Button>(assign,"PrototypeGalleryImportSet").IsVisible)
            throw new Exception("Ready sprite assignment lost existing tint or offered unrelated placement.");
        Click(Find<Button>(assign,"PrototypeGalleryCancel"));
        await Until(()=>!assign.IsVisible,"Ready sprite cancellation failed.");
        if(!ReferenceEquals(placed,_currentScene)||Images().Length!=original.Length+2)throw new Exception("Ready sprite cancel modified scene or resources.");
        assign=await OpenAssignment();Find<TextBox>(assign,"PrototypeGallerySearch").Text="coin";
        Find<TextBox>(assign,"PrototypeGalleryTint").Text="#BAD";
        await Until(()=>!Find<Button>(assign,"PrototypeGalleryImport").IsEnabled,"Ready sprite invalid tint allowed.");
        Find<TextBox>(assign,"PrototypeGalleryTint").Text="#F45959";
        await Until(()=>Find<Button>(assign,"PrototypeGalleryImport").IsEnabled,"Ready sprite valid tint rejected.");
        Click(Find<Button>(assign,"PrototypeGalleryImport"));
        await Until(()=>!assign.IsVisible&&!ReferenceEquals(placed,_currentScene),"Ready sprite assignment failed.");
        var assigned=_currentScene!;var changed=assigned.Entities.Single();
        string coinAsset=Path.GetRelativePath(directory,coin).Replace('\\','/');
        if(changed.Id!=entity.Id||ForgeSceneSprite2D.ReadAssetPath(changed)!=coinAsset||
            SceneSpritePresentation.Read(changed)!=(SceneSpritePresentation.Default with{TintRgb=0xF45959})||
            ForgeSceneTransform2D.Read(changed)!=ForgeSceneTransform2D.Read(entity)||SceneBox2D.Read(changed)!=SceneBox2D.Read(entity)||
            Images().Length!=original.Length+2||!File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(originalScene))
            throw new Exception("Ready sprite assignment changed unrelated state or duplicated asset.");
        assign=await OpenAssignment();Find<TextBox>(assign,"PrototypeGallerySearch").Text="coin";
        await Until(()=>Find<ListBox>(assign,"PrototypeGalleryList").Items.Count==1&&
            Find<Button>(assign,"PrototypeGalleryImport").IsEnabled,"Ready sprite reuse unavailable.");
        Click(Find<Button>(assign,"PrototypeGalleryImport"));
        await Until(()=>!assign.IsVisible,"Ready sprite identical assignment did not close.");
        if(!ReferenceEquals(assigned,_currentScene)||Images().Length!=original.Length+2)throw new Exception("Identical assignment took new history or duplicated image.");
        MoveHistory(false);
        if(!ReferenceEquals(placed,_currentScene))throw new Exception("Ready sprite Undo did not restore exact prior object.");
        MoveHistory(false);
        if(!ReferenceEquals(scene,_currentScene)||Images().Length!=original.Length+2||!File.Exists(saved)||!File.Exists(coin))
            throw new Exception("Gallery Undo removed reusable assets or did not restore the scene.");
        // Import each exact category through the same real gallery without creating scene snapshots.
        foreach(var (set,count) in new[]{(PrototypeSpriteCategory.World,8),(PrototypeSpriteCategory.Interactive,12),(PrototypeSpriteCategory.Widgets,8),(PrototypeSpriteCategory.Terrain,12),(PrototypeSpriteCategory.Props,16)})
        {
            var beforeSet=Images();gallery=await Open();
            var category=Find<ComboBox>(gallery,"PrototypeGalleryCategory");
            category.SelectedItem=category.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get(PrototypeShapeAsset.CategoryKey(set)));
            await Until(()=>Find<ListBox>(gallery,"PrototypeGalleryList").Items.Count==count&&Find<Button>(gallery,"PrototypeGalleryImportSet").IsEnabled,"Asset set unavailable: "+set);
            Click(Find<Button>(gallery,"PrototypeGalleryImportSet"));
            await Until(()=>!gallery.IsVisible&&Images().Length==beforeSet.Length+count,"Asset set import incomplete: "+set);
            var generated=Images().Except(beforeSet).Select(path=>Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(path)))).ToHashSet();
            var expectedSet=new HashSet<string>();
            foreach(var shape in Enum.GetValues<PrototypeShape>().Where(shape=>PrototypeShapeAsset.Category(shape)==set))
            {using var png=PrototypeShapeAsset.Encode(shape);expectedSet.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(png.ToArray())));}
            if(!generated.SetEquals(expectedSet)||!ReferenceEquals(scene,_currentScene)||UndoMenu.IsEnabled||
                !File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(originalScene)||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(originalProject))
                throw new Exception("Asset set did not preserve scene and exact neutral images: "+set);
        }
        // One explicit atlas import contains the same twelve 64-pixel cells in a stable four-column layout.
        var beforeAtlas=Images();gallery=await Open();
        var atlasCategory=Find<ComboBox>(gallery,"PrototypeGalleryCategory");
        atlasCategory.SelectedItem=atlasCategory.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Get("PrototypeGalleryCategoryTerrain"));
        var atlasButton=Find<Button>(gallery,"PrototypeGalleryTerrainAtlas");
        await Until(()=>atlasButton.IsVisible&&atlasButton.IsEnabled,"Terrain atlas unavailable.");
        Click(atlasButton);
        await Until(()=>!gallery.IsVisible&&Images().Length==beforeAtlas.Length+1,"Terrain atlas import failed.");
        using var atlasPng=PrototypeTerrainAsset.EncodeAtlas();
        using var atlas=SKBitmap.Decode(atlasPng);
        var terrain=Enum.GetValues<PrototypeShape>().Where(PrototypeShapeAsset.IsTerrain).ToArray();
        if(atlas.Width!=256||atlas.Height!=192||!File.ReadAllBytes(Images().Except(beforeAtlas).Single()).SequenceEqual(atlasPng.ToArray())||
            !ReferenceEquals(scene,_currentScene)||UndoMenu.IsEnabled)
            throw new Exception("Terrain atlas changed scene or emitted wrong PNG.");
        for(int tile=0;tile<terrain.Length;tile++)
            for(int y=0;y<64;y++)for(int x=0;x<64;x++)
                if(atlas.GetPixel(tile%4*64+x,tile/4*64+y)!=PrototypeTerrainAsset.Pixel(terrain[tile],x,y))
                    throw new Exception("Terrain atlas cell differs from individual tile.");
    }

    /// <summary>Create original prototype PNGs from the actual empty hierarchy and persistent File menu; scene history never deletes images.</summary>
    private async Task VerifyPrototypeShapeCreationAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Prototype shapes");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string folder=Path.Combine(directory,"Assets","Sprites"),existing=Path.Combine(folder,"existing.png");
        using(var image=PrototypeShapeAsset.Encode(PrototypeShape.Diamond))File.WriteAllBytes(existing,image.ToArray());
        byte[] existingBytes=File.ReadAllBytes(existing);
        foreach(var shape in PrototypeShapeAsset.QuickShapes())
        {
            using var png=PrototypeShapeAsset.Encode(shape);using var bitmap=SKBitmap.Decode(png);
            if(bitmap is null||bitmap.Width!=64||bitmap.Height!=64||bitmap.GetPixel(0,0).Alpha!=0||
                bitmap.GetPixel(32,32)!=SKColors.White||(shape==PrototypeShape.Square?bitmap.GetPixel(5,5).Alpha!=255:bitmap.GetPixel(5,5).Alpha!=0))
                throw new Exception("Prototype silhouette pixels are not neutral/transparent/bounded.");
        }
        await ShowProjectAsync(project);project=_currentProject!;var before=_currentScene!;
        // Gallery browsing/placement can retain the user's previous dock and scroll state.
        // Deliberately open the hierarchy, as a user would, before testing its actual pointer hit.
        ApplyPanelProfile(CapturePanels() with{Hierarchy=true,Inspector=true,ResourceTab=false});
        LeftRailModeCombo.SelectedIndex=1;LeftHierarchySection.IsExpanded=true;
        ForgeLeftScroll.Offset=default;UpdateLayout();PrototypeShapeButton.BringIntoView();
        bool ShapeButtonHittable()
        {
            var bounds=PrototypeShapeButton.Bounds;
            return PrototypeShapeButton.IsEffectivelyVisible&&bounds.Width>30&&bounds.Height>15&&
                PrototypeShapeButton.TranslatePoint(new Point(bounds.Width/2,bounds.Height/2),this) is Point point&&
                this.InputHitTest(point) is Visual hit&&hit.GetSelfAndVisualAncestors().Contains(PrototypeShapeButton);
        }
        await Until(()=>ShapeButtonHittable()&&SceneCanvas.Bounds.Width>0&&SceneCanvas.Bounds.Height>0,"Empty-scene shape shortcut not actually hittable.");
        if(SceneEmptyText.Text!=EditorLocalization.Get("EmptyScenePrototypeHint"))throw new Exception("Empty scene did not disclose shape quick start.");
        if(before.Entities.Length!=0)throw new Exception("Prototype fixture must be empty.");
        byte[] saved=File.ReadAllBytes(before.SceneFilePath),manifest=File.ReadAllBytes(project.ProjectFilePath);
        string[] Images()=>Directory.GetFiles(folder,"*.png").Order(StringComparer.Ordinal).ToArray();

        // The small permanent entry point reports the current draft and does not modify it merely by opening.
        async Task<ContextMenu> OpenLevelChecklist()
        {
            UpdateLayout();
            var center=FirstLevelChecklistButton.TranslatePoint(new Point(FirstLevelChecklistButton.Bounds.Width/2,FirstLevelChecklistButton.Bounds.Height/2),this);
            await Until(() => FirstLevelChecklistButton.IsEffectivelyVisible &&
                FirstLevelChecklistButton.TranslatePoint(new Point(FirstLevelChecklistButton.Bounds.Width/2,
                    FirstLevelChecklistButton.Bounds.Height/2),this) is Point levelPoint &&
                this.InputHitTest(levelPoint) is Visual levelHit &&
                levelHit.GetSelfAndVisualAncestors().Contains(FirstLevelChecklistButton),$"First level checklist not hittable. {WindowState} {Bounds}, {FirstLevelChecklistButton.IsEffectivelyVisible}, {center}, hit {(center is Point at?this.InputHitTest(at):null)}");
            Click(FirstLevelChecklistButton);
            await Until(()=>FirstLevelChecklistButton.ContextMenu is {IsOpen:true},"First level checklist did not open.");
            return FirstLevelChecklistButton.ContextMenu!;
        }
        MenuItem LevelRow(ContextMenu menu,string name)=>menu.Items.OfType<MenuItem>().Single(item=>item.Name=="FirstLevel"+name);
        var emptyChecklist=await OpenLevelChecklist();
        if(!Equals(LevelRow(emptyChecklist,"Summary").Header,EditorLocalization.Format("FirstLevelSummary",0))||
            !Equals(LevelRow(emptyChecklist,"Player").Header,EditorLocalization.Get("FirstPlayerCreate"))||
            !Equals(LevelRow(emptyChecklist,"Pickup").Header,EditorLocalization.Get("FirstLevelPickupNeedsPlayer")))
            throw new Exception("Empty first-level checklist does not reflect missing elements.");
        emptyChecklist.Close();
        if(!ReferenceEquals(before,_currentScene)||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved))
            throw new Exception("Closing first-level checklist changed authored data.");

        // Start a real playable authoring setup from the empty viewport, even with both side docks hidden.
        var bootstrapBefore=Images();
        bool FirstPlayerHittable()
        {
            var bounds=EmptySceneFirstPlayerButton.Bounds;
            return EmptySceneFirstPlayerButton.IsEffectivelyVisible&&EmptySceneFirstPlayerButton.IsEnabled&&
                bounds.Width>30&&bounds.Height>15&&
                EmptySceneFirstPlayerButton.TranslatePoint(new Point(bounds.Width/2,bounds.Height/2),this) is Point point&&
                this.InputHitTest(point) is Visual hit&&hit.GetSelfAndVisualAncestors().Contains(EmptySceneFirstPlayerButton);
        }
        await Until(()=>FirstPlayerHittable(),"Empty viewport first-player action not actually hittable.");
        bool EmptyQuickHittable(Button button)=>button.IsEffectivelyVisible&&button.IsEnabled&&button.Bounds.Width>24&&
            button.Bounds.Height>15&&button.TranslatePoint(new Point(button.Bounds.Width/2,button.Bounds.Height/2),this) is Point point&&
            this.InputHitTest(point) is Visual hit&&hit.GetSelfAndVisualAncestors().Contains(button);
        Button[] emptyCommands=[EmptySceneAddObject,EmptySceneReadySprite,EmptySceneImportSprite];
        await Until(()=>emptyCommands.All(EmptyQuickHittable),"Empty viewport commands are not physically reachable.");
        Click(EmptySceneReadySprite);
        await Until(()=>OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Any(w=>w.IsVisible),"Empty viewport sprite gallery did not open.");
        var quickGallery=OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Single(w=>w.IsVisible);
        Click(quickGallery.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="PrototypeGalleryCancel"));
        await Until(()=>!quickGallery.IsVisible&&emptyCommands.All(EmptyQuickHittable),"Closing ready sprite gallery lost empty viewport actions.");
        if(!ReferenceEquals(before,_currentScene)||!Images().SequenceEqual(bootstrapBefore))
            throw new Exception("Browsing the ready sprite gallery wrote scene or resources.");
        Click(EmptySceneAddObject);
        await Until(()=>_currentScene!.Entities.Length==1&&UndoMenu.IsEnabled&&!EmptySceneQuickActions.IsEffectivelyVisible,
            "Empty viewport Add Object did not create an ordinary authored object.");
        var emptyObject=_currentScene!.Entities.Single();
        if(_selectedEntityId!=emptyObject.Id||ForgeSceneSprite2D.ReadAssetPath(emptyObject) is not null||
            !Images().SequenceEqual(bootstrapBefore)||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved))
            throw new Exception("Plain new object action created extra resources or modified the saved scene.");
        await Until(()=>EmptyQuickHittable(InspectorReadyAppearance),"Sprite shortcut did not appear on the new blank object.");
        CaptureEditorView("prototype-ready-appearance");
        var plainScene=_currentScene;
        Click(InspectorReadyAppearance);
        await Until(()=>OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Any(w=>w.IsVisible),"Blank-object sprite shortcut did not open.");
        var assignment=OwnedWindows.OfType<PrototypeSpriteGalleryWindow>().Single(w=>w.IsVisible);
        Click(assignment.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="PrototypeGalleryCancel"));
        await Until(()=>!assignment.IsVisible&&ReferenceEquals(plainScene,_currentScene),"Cancelling blank-object sprite gallery changed the object.");
        // The unified player tool remains available even after a novice creates another object first.
        var nonEmptyChecklist=await OpenLevelChecklist();
        LevelRow(nonEmptyChecklist,"Player").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow"),"Creating a player after an ordinary object is unavailable.");
        var gameObjectWizard=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow");
        T Wizard<T>(Window window,string id) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==id);
        var availableRoles=Wizard<ListBox>(gameObjectWizard,"GameObjectRolePicker");
        if(availableRoles.SelectedItem is not GameObjectChoice {Role:GameObjectRole.Player}||
            availableRoles.Items.OfType<GameObjectChoice>().Any(c=>c.Role is GameObjectRole.Pickup or GameObjectRole.Finish))
            throw new Exception("Object wizard showed incompatible goal roles or no player.");
        // The real picker action accepts local art without writing any project resources until Create.
        string externalFolder=Path.Combine(root.FullName,"object-wizard-external");
        Directory.CreateDirectory(externalFolder);
        string externalImage=Path.Combine(externalFolder,"existing.png");
        using(var image=PrototypeShapeAsset.Encode(PrototypeShape.Crate))File.WriteAllBytes(externalImage,image.ToArray());
        byte[] reviewedExternal=File.ReadAllBytes(externalImage);
        async Task ReviewExternal(Window window)
        {
            _gameObjectFileForTests=externalImage;
            try
            {
                Click(Wizard<Button>(window,"GameObjectFile"));
                await Until(()=>Wizard<ComboBox>(window,"GameObjectArt").SelectedItem is GameObjectArt {Import:not null}&&
                    Wizard<Button>(window,"GameObjectCreate").IsEnabled&&Wizard<Image>(window,"GameObjectRolePreview").Source is not null,
                    "Local image picker did not stage its real reviewed snapshot.");
            }
            finally{_gameObjectFileForTests=null;}
        }
        await ReviewExternal(gameObjectWizard);
        if(!Images().SequenceEqual(bootstrapBefore))throw new Exception("Image review unexpectedly imported a resource.");
        Click(Wizard<Button>(gameObjectWizard,"GameObjectCancel"));
        await Until(()=>!gameObjectWizard.IsVisible,"Object wizard did not cancel.");
        if(!ReferenceEquals(plainScene,_currentScene)||!Images().SequenceEqual(bootstrapBefore))
            throw new Exception("Cancelling game object creation changed scene or resources.");
        nonEmptyChecklist=await OpenLevelChecklist();
        LevelRow(nonEmptyChecklist,"Player").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow"),"Player authoring did not reopen.");
        gameObjectWizard=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow");
        var playerArt=Wizard<ComboBox>(gameObjectWizard,"GameObjectArt");
        playerArt.SelectedItem=playerArt.Items.OfType<GameObjectArt>().Single(c=>c.Path=="Assets/Sprites/existing.png");
        Wizard<TextBox>(gameObjectWizard,"GameObjectName").Text="Wizard player";
        Wizard<TextBox>(gameObjectWizard,"GameObjectX").Text="120";Wizard<TextBox>(gameObjectWizard,"GameObjectY").Text="80";
        var playerWidth=Wizard<TextBox>(gameObjectWizard,"GameObjectWidth");var playerHeight=Wizard<TextBox>(gameObjectWizard,"GameObjectHeight");
        string? originalWidth=playerWidth.Text,originalHeight=playerHeight.Text;
        playerWidth.Text="96";playerHeight.Text="72";
        availableRoles=Wizard<ListBox>(gameObjectWizard,"GameObjectRolePicker");
        var playerRole=availableRoles.SelectedItem as GameObjectChoice??throw new Exception("Missing selected player role.");
        availableRoles.SelectedItem=availableRoles.Items.OfType<GameObjectChoice>().Single(c=>c.Role==GameObjectRole.Block);
        if(Wizard<TextBox>(gameObjectWizard,"GameObjectName").Text=="Wizard player")throw new Exception("New role inherited the wrong name.");
        availableRoles.SelectedItem=playerRole;
        if(Wizard<TextBox>(gameObjectWizard,"GameObjectName").Text!="Wizard player"||playerWidth.Text!="96"||playerHeight.Text!="72"||
            playerArt.SelectedItem is not GameObjectArt {Path:"Assets/Sprites/existing.png"}||Wizard<TextBox>(gameObjectWizard,"GameObjectX").Text!="120")
            throw new Exception("Browsing another object role lost the authored draft or selected sprite.");
        playerWidth.Text=originalWidth;playerHeight.Text=originalHeight;
        var playerArtSearch=Wizard<TextBox>(gameObjectWizard,"GameObjectArtSearch");
        var exactPlayerArt=playerArt.SelectedItem;
        var playerCreate=Wizard<Button>(gameObjectWizard,"GameObjectCreate");
        var playerReview=Wizard<TextBlock>(gameObjectWizard,"GameObjectExactPreview");
        playerArtSearch.Text="__no_matching_art__";
        await Until(()=>playerArt.SelectedItem is null&&!playerCreate.IsEnabled&&playerReview.Text!.Contains("Assets/Sprites/existing.png",StringComparison.Ordinal),"Hiding an image silently substituted another sprite or allowed creation.");
        await Task.Delay(80);CaptureTestWindow(gameObjectWizard,"prototype-game-object-art-hidden");
        playerArtSearch.Text="";
        await Until(()=>ReferenceEquals(playerArt.SelectedItem,exactPlayerArt)&&playerCreate.IsEnabled,"Clearing image search did not restore the exact sprite.");
        await Task.Delay(80);CaptureTestWindow(gameObjectWizard,"prototype-game-object-art-restored");
        if(!ReferenceEquals(plainScene,_currentScene)||!Images().SequenceEqual(bootstrapBefore))throw new Exception("Browsing object role or image changed the scene/resources.");
        playerWidth.Text="0";
        await Until(()=>!playerCreate.IsEnabled&&playerReview.Text!.Contains(EditorLocalization.Get("GameObjectWidth"),StringComparison.Ordinal),"Invalid width did not name the failing field.");
        playerWidth.Text=originalWidth;
        Wizard<TextBox>(gameObjectWizard,"GameObjectPlayerSpeed").Text="175";
        Wizard<TextBox>(gameObjectWizard,"GameObjectMovementKeys").Text="IIII";
        await Until(()=>!Wizard<Button>(gameObjectWizard,"GameObjectCreate").IsEnabled,"Repeated movement keys enabled player creation.");
        Wizard<TextBox>(gameObjectWizard,"GameObjectMovementKeys").Text="IJKL";
        Wizard<TextBox>(gameObjectWizard,"GameObjectCameraZoom").Text="1.25";
        await Until(()=>Wizard<Button>(gameObjectWizard,"GameObjectCreate").IsEnabled,"Configured player was not ready.");
        Click(Wizard<Button>(gameObjectWizard,"GameObjectCreate"));
        await Until(()=>!gameObjectWizard.IsVisible&&_currentScene!.Entities.Length==2,"Configured player was not created in a nonempty scene.");
        var wizardPlayer=_currentScene!.Entities.Single(e=>e.Name=="Wizard player");
        if(ScenePlayer.Read(_currentScene)!=new ScenePlayer(wizardPlayer.Id,175)||
            SceneCamera.Read(_currentScene)!=new SceneCamera(wizardPlayer.Id,1.25)||SceneMovementKeys.Read(_currentScene)!="IJKL"||
            ForgeSceneTransform2D.Read(wizardPlayer)!=new ForgeTransform2D(120,80,0,1,1)||
            ForgeSceneSprite2D.ReadAssetPath(wizardPlayer)!="Assets/Sprites/existing.png"||
            SceneBox2D.Read(wizardPlayer)!=new SceneBox2D(64,64)||!ReferenceEquals(emptyObject,_currentScene.Entities.Single(e=>e.Id==emptyObject.Id))||
            !Images().SequenceEqual(bootstrapBefore)||!File.ReadAllBytes(existing).SequenceEqual(existingBytes))
            throw new Exception("Configured player did not preserve existing scene, source image or exact settings.");
        // Continue from the real created player into its resource browser. Searching and moving the
        // browser must preserve the exact source without leaving hidden assignment/placement actions live.
        var authoredPlayerScene=_currentScene;
        var resourcePanels=CapturePanels();
        const string playerAssetPath="Assets/Sprites/existing.png";
        T Resource<T>(Control owner,string name) where T:Control=>
            owner.GetLogicalDescendants().OfType<T>().Single(c=>c.Name==name);
        try
        {
            OnFloatingResourceBrowserClick(this,new RoutedEventArgs());
            var browser=_floatingResourceBrowser??throw new Exception("Player resource browser did not open.");
            var resourceView=browser.Browser;
            await resourceView.LocateAsync(ProjectResourceKind.Sprite,playerAssetPath);
            await Until(()=>resourceView.Selected?.RelativePath==playerAssetPath&&resourceView.Preview.Source is not null,
                "Player source was not selected in resources.");
            var resourceSearch=Resource<TextBox>(resourceView,"ResourceSearch");
            var resourceRefresh=Resource<Button>(resourceView,"ResourceRefresh");
            resourceSearch.Text="__hidden_player_resource__";
            bool Hidden(ResourceBrowserView view)=>view.Selected is null&&view.Preview.Source is null&&
                !Resource<Button>(view,"ResourceOpen").IsEnabled&&!Resource<Button>(view,"ResourceAssignSelection").IsEnabled&&
                !Resource<Button>(view,"ResourcePlace").IsEnabled&&view.State.Path==playerAssetPath&&
                Resource<TextBlock>(view,"ResourceDetails").Text==EditorLocalization.Format("ResourceSelectionHidden",playerAssetPath);
            await Until(()=>Hidden(resourceView),"Hidden source was lost or remained actionable.");
            Click(resourceRefresh);
            await Until(()=>resourceRefresh.IsEnabled&&Hidden(resourceView),"Resource refresh lost the exact hidden source.");
            await Task.Delay(80);CaptureTestWindow(browser,"prototype-game-resource-hidden");
            resourceView.DockView!.Invoke();
            await Until(()=>_resourceDock is {} dock&&Resource<Button>(dock,"ResourceRefresh").IsEnabled&&Hidden(dock),
                "Moving the hidden source into the dock lost its context.");
            var restoredDock=_resourceDock!;
            Resource<TextBox>(restoredDock,"ResourceSearch").Text="";
            await Until(()=>restoredDock.Selected?.RelativePath==playerAssetPath&&restoredDock.Preview.Source is not null&&
                Resource<Button>(restoredDock,"ResourceAssignSelection").IsEnabled,"Clearing the dock filter did not restore the source and valid assignment.");
            await Task.Delay(80);CaptureEditorView("prototype-game-resource-restored");

            // An explicit choice replaces the old remembered sprite, even when that new selection is filtered out.
            restoredDock.SelectCategory(ProjectResourceKind.Scene);
            var results=Resource<ListBox>(restoredDock,"ResourceResults");
            await Until(()=>results.Items.OfType<ProjectResourceEntry>().Any(row=>row.Identity==authoredPlayerScene!.SceneId),
                "Current scene was not available as an explicit new resource.");
            results.SelectedItem=results.Items.OfType<ProjectResourceEntry>().Single(row=>row.Identity==authoredPlayerScene!.SceneId);
            var scenePath=restoredDock.Selected?.RelativePath??throw new Exception("Scene choice not selected.");
            restoredDock.SelectCategory(ProjectResourceKind.Sprite);
            await Until(()=>restoredDock.Selected is null&&restoredDock.State.Path==scenePath&&
                !Resource<Button>(restoredDock,"ResourceAssignSelection").IsEnabled,"Changing category restored a superseded sprite.");
            restoredDock.SelectCategory(ProjectResourceKind.Scene);
            await Until(()=>restoredDock.Selected is { } restored&&restored.RelativePath==scenePath&&restored.Identity==authoredPlayerScene!.SceneId,
                "Explicit replacement was not restored by exact identity.");
            // A resource actually removed from disk must not become selected again merely because its path reappears.
            const string temporaryPath="Assets/Sprites/resource-refresh-temporary.png";
            string temporaryFile=Path.Combine(directory,temporaryPath);
            File.Copy(existing,temporaryFile);
            try
            {
                await restoredDock.LocateAsync(ProjectResourceKind.Sprite,temporaryPath);
                await Until(()=>restoredDock.Selected?.RelativePath==temporaryPath,"Temporary source not found.");
                File.Delete(temporaryFile);
                await restoredDock.RefreshAsync();
                await Until(()=>restoredDock.Selected is null&&restoredDock.State.Path is null&&
                    !Resource<Button>(restoredDock,"ResourceAssignSelection").IsEnabled,"Removed source retained an actionable or remembered reference.");
                File.Copy(existing,temporaryFile);
                await restoredDock.RefreshAsync();
                if(restoredDock.Selected is not null||restoredDock.State.Path is not null)
                    throw new Exception("Reappearing path silently became the active source.");
            }
            finally{File.Delete(temporaryFile);}
            if(!ReferenceEquals(authoredPlayerScene,_currentScene)||_selectedEntityId!=wizardPlayer.Id||
                !Images().SequenceEqual(bootstrapBefore)||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved))
                throw new Exception("Resource browsing changed authored player, selection or project files.");
        }
        finally
        {
            CloseFloatingResourceBrowser();ApplyPanelProfile(resourcePanels);
        }
        MoveHistory(false);await Until(()=>ReferenceEquals(plainScene,_currentScene),"Player creation was not one undo step.");

        // Author a genuinely different game genre with the same wizard, without a template or separate collider command.
        async Task<Window> OpenRole(GameObjectRole role)
        {
            var menu=await OpenLevelChecklist();
            LevelRow(menu,"CreateObject").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow"),"Platform authoring did not open.");
            var window=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow");
            var list=Wizard<ListBox>(window,"GameObjectRolePicker");
            list.SelectedItem=list.Items.OfType<GameObjectChoice>().Single(c=>c.Role==role);
            var art=Wizard<ComboBox>(window,"GameObjectArt");
            art.SelectedItem=art.Items.OfType<GameObjectArt>().Single(c=>c.Path=="Assets/Sprites/existing.png");
            return window;
        }
        var platformWizard=await OpenRole(GameObjectRole.Player);
        Wizard<ComboBox>(platformWizard,"GameObjectMovementMode").SelectedIndex=1;
        Wizard<TextBox>(platformWizard,"GameObjectName").Text="Wizard rider";
        Wizard<TextBox>(platformWizard,"GameObjectJumpSpeed").Text="31";
        await Until(()=>!Wizard<Button>(platformWizard,"GameObjectCreate").IsEnabled,"Invalid platform jump speed enabled creation.");
        Wizard<TextBox>(platformWizard,"GameObjectJumpSpeed").Text="7.5";
        Wizard<TextBox>(platformWizard,"GameObjectPlayerSpeed").Text="160";
        Wizard<TextBox>(platformWizard,"GameObjectX").Text="0";
        Wizard<TextBox>(platformWizard,"GameObjectY").Text="0";
        Wizard<TextBox>(platformWizard,"GameObjectWidth").Text="40";
        Wizard<TextBox>(platformWizard,"GameObjectHeight").Text="44";
        await Until(()=>Wizard<Button>(platformWizard,"GameObjectCreate").IsEnabled,"Platform player was not ready.");
        CaptureTestWindow(platformWizard,"prototype-game-platform-player");
        Click(Wizard<Button>(platformWizard,"GameObjectCreate"));
        await Until(()=>!platformWizard.IsVisible&&_currentScene!.Entities.Length==2,"Platform player was not created.");
        var platformScene=_currentScene!;var rider=platformScene.Entities.Single(e=>e.Name=="Wizard rider");
        if(ScenePlayer.Read(platformScene)!=new ScenePlayer(rider.Id,160)||SceneCamera.Read(platformScene)!=new SceneCamera(rider.Id,1)||
            SceneBox2D.Read(rider)!=new SceneBox2D(64,64,Dynamic:true,FixedRotation:true,Platformer:true,JumpSpeed:7.5)||
            ForgeSceneTransform2D.Read(rider)!=new ForgeTransform2D(0,0,0,.625,.6875))
            throw new Exception("Platform player wizard did not author the actual physics and camera.");
        var oneWayWizard=await OpenRole(GameObjectRole.OneWayPlatform);
        Wizard<TextBox>(oneWayWizard,"GameObjectName").Text="Wizard one way";
        Wizard<TextBox>(oneWayWizard,"GameObjectX").Text="0";Wizard<TextBox>(oneWayWizard,"GameObjectY").Text="100";
        Click(Wizard<Button>(oneWayWizard,"GameObjectCreate"));
        await Until(()=>!oneWayWizard.IsVisible&&_currentScene!.Entities.Length==3,"One-way platform was not created.");
        var oneWayScene=_currentScene!;
        if(SceneBox2D.Read(oneWayScene.Entities.Single(e=>e.Name=="Wizard one way"))!=new SceneBox2D(64,64,OneWay:true))
            throw new Exception("One-way platform did not author its native collider.");
        var routeWizard=await OpenRole(GameObjectRole.MovingPlatform);
        Wizard<TextBox>(routeWizard,"GameObjectName").Text="Wizard moving";
        Wizard<TextBox>(routeWizard,"GameObjectX").Text="200";Wizard<TextBox>(routeWizard,"GameObjectY").Text="100";
        Wizard<TextBox>(routeWizard,"GameObjectTravelX").Text="0";Wizard<TextBox>(routeWizard,"GameObjectTravelY").Text="0";
        await Until(()=>!Wizard<Button>(routeWizard,"GameObjectCreate").IsEnabled,"Empty platform motion enabled creation.");
        Wizard<TextBox>(routeWizard,"GameObjectTravelX").Text="120";
        Wizard<TextBox>(routeWizard,"GameObjectTravelY").Text="-60";
        Wizard<TextBox>(routeWizard,"GameObjectTravelSeconds").Text="3";
        await Until(()=>Wizard<Button>(routeWizard,"GameObjectCreate").IsEnabled,"Valid movement route did not enable creation.");
        CaptureTestWindow(routeWizard,"prototype-game-moving-platform");
        Click(Wizard<Button>(routeWizard,"GameObjectCreate"));
        await Until(()=>!routeWizard.IsVisible&&_currentScene!.Entities.Length==4,"Moving platform was not created.");
        var routeScene=_currentScene!;
        if(SceneBox2D.Read(routeScene.Entities.Single(e=>e.Name=="Wizard moving"))!=new SceneBox2D(64,64,TravelX:120,TravelY:-60,TravelSeconds:3)||
            !Images().SequenceEqual(bootstrapBefore))throw new Exception("Moving platform route or reusable assets changed incorrectly.");
        if(Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D")=="1")
        {
            // The authored fields drive the existing Box2D platform controller, not a local UI simulation.
            using var platformWorld=new EngineRuntimeService(directory,routeScene.Entities);
            platformWorld.ConfigureMovement(rider,160,SceneMovementKeys.Read(routeScene));
            platformWorld.SetPaused(true);
            for(int i=0;i<180;i++)platformWorld.Step();
            double riderY=platformWorld.CaptureSnapshot().Single(e=>e.Id==rider.Id).Transform.PositionY;
            var moving=routeScene.Entities.Single(e=>e.Name=="Wizard moving");
            var endpoint=platformWorld.CaptureSnapshot().Single(e=>e.Id==moving.Id).Transform;
            if(!platformWorld.PlatformControls||Math.Abs(riderY-62)>2||Math.Abs(endpoint.PositionX-320)>.1||Math.Abs(endpoint.PositionY-40)>.1)
                throw new Exception("Wizard platform physics did not land or reach the configured endpoint: "+riderY);
            platformWorld.SetPreviewFocus(true);platformWorld.SetJumpKey(true);platformWorld.Step();
            if(platformWorld.PlayerBodyState().Y>-7)throw new Exception("Wizard platformer jump did not reach actual controller.");
        }
        var platformPickup=await OpenRole(GameObjectRole.Pickup);
        Wizard<TextBox>(platformPickup,"GameObjectName").Text="Wizard platform pickup";
        Wizard<TextBox>(platformPickup,"GameObjectX").Text="0";Wizard<TextBox>(platformPickup,"GameObjectY").Text="35";
        Click(Wizard<Button>(platformPickup,"GameObjectCreate"));
        await Until(()=>!platformPickup.IsVisible&&_currentScene!.Entities.Length==5,"Platform pickup creation unavailable.");
        var pickupScene=_currentScene!;
        var platformFinish=await OpenRole(GameObjectRole.Finish);
        Wizard<TextBox>(platformFinish,"GameObjectName").Text="Wizard platform finish";
        Wizard<TextBox>(platformFinish,"GameObjectX").Text="0";Wizard<TextBox>(platformFinish,"GameObjectY").Text="90";
        Click(Wizard<Button>(platformFinish,"GameObjectCreate"));
        await Until(()=>!platformFinish.IsVisible&&_currentScene!.Entities.Length==6,"Platform finish creation unavailable.");
        var platformGame=_currentScene!;
        if(SceneBox2D.Read(platformGame.Entities.Single(e=>e.Name=="Wizard platform pickup")) is not {IsTrigger:true,TriggerAction:1}||
            SceneBox2D.Read(platformGame.Entities.Single(e=>e.Name=="Wizard platform finish")) is not {IsTrigger:true,TriggerAction:3})
            throw new Exception("Platform goals did not retain the runtime trigger actions.");
        if(Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D")=="1")
        {
            using var platformGoalWorld=new EngineRuntimeService(directory,platformGame.Entities);
            platformGoalWorld.ConfigureMovement(rider,160,SceneMovementKeys.Read(platformGame));
            platformGoalWorld.SetPaused(true);
            for(int i=0;i<180&&!platformGoalWorld.GameEnded;i++)platformGoalWorld.Step();
            if(platformGoalWorld.GoalCount!=1||platformGoalWorld.CollectedCount!=1||!platformGoalWorld.GameWon)
                throw new Exception("Authored platform game did not collect and finish in the native controller.");
        }
        MoveHistory(false);if(!ReferenceEquals(pickupScene,_currentScene))throw new Exception("Platform finish not one Undo.");
        MoveHistory(false);if(!ReferenceEquals(routeScene,_currentScene))throw new Exception("Platform pickup not one Undo.");
        MoveHistory(false);if(!ReferenceEquals(oneWayScene,_currentScene))throw new Exception("Moving platform not one Undo.");
        MoveHistory(false);if(!ReferenceEquals(platformScene,_currentScene))throw new Exception("One-way platform not one Undo.");
        MoveHistory(false);if(!ReferenceEquals(plainScene,_currentScene))throw new Exception("Platform player not one Undo.");
        MoveHistory(false);
        await Until(()=>ReferenceEquals(before,_currentScene)&&emptyCommands.All(EmptyQuickHittable),
            "Undo did not restore the empty workspace.");

        var noPlayerMenu=ShowLayerMenu(new Point(SceneCanvas.Bounds.Width*.8,SceneCanvas.Bounds.Height*.2))
            ??throw new Exception("Empty scene context unavailable.");
        if(noPlayerMenu.Items.OfType<MenuItem>().Single(item=>item.Name=="PrototypeGoalHere").IsEnabled)
            throw new Exception("A native goal could be added without a compatible assigned player.");
        noPlayerMenu.Close();
        // Active placement owns the canvas, not the initial guide overlay.
        ArmSpritePlacement("Assets/Sprites/existing.png",null);
        await Until(()=>!EmptySceneFirstPlayerButton.IsEffectivelyVisible&&emptyCommands.All(button=>!button.IsEffectivelyVisible),
            "Empty viewport actions obstructed active sprite placement.");
        Click(EmptySceneFirstPlayerButton);Click(EmptySceneAddObject);
        if(!ReferenceEquals(before,_currentScene)||!Images().SequenceEqual(bootstrapBefore))
            throw new Exception("First-player action interrupted placement.");
        CancelSpritePlacement();
        OnFocusSceneClick(this,new RoutedEventArgs());
        await Until(()=>!ProjectHierarchyPanel.IsVisible&&!ForgeInspectorDock.IsVisible&&FirstPlayerHittable()&&emptyCommands.All(EmptyQuickHittable),
            "Empty viewport actions unavailable when side panels are hidden.");
        UpdateLayout();_cameraOffset=new Point(48,-32);_cameraZoom=1.25;RenderScene();
        await Until(()=>FirstPlayerHittable(),"First-player action not hittable after focus layout.");
        var firstPose=PlacementTransform(new Point(SceneCanvas.Bounds.Width/2,SceneCanvas.Bounds.Height/2),_snapAlways)
            ??throw new Exception("First-player centre unavailable.");
        var hintPoint=SceneEmptyText.TranslatePoint(new Point(SceneEmptyText.Bounds.Width/2,SceneEmptyText.Bounds.Height/2),this)
            ??throw new Exception("Empty scene hint not laid out.");
        if(!ReferenceEquals(this.InputHitTest(hintPoint),SceneCanvas))
            throw new Exception("Noninteractive empty-scene hint intercepted an ordinary canvas hit.");
        await Task.Delay(120);CaptureEditorView("prototype-first-player-empty");
        Click(EmptySceneFirstPlayerButton);
        await Until(()=>_currentScene!.Entities.Length==1&&!EmptySceneFirstPlayerButton.IsEffectivelyVisible&&UndoMenu.IsEnabled,
            "First-player action did not create an ordinary authored object.");
        var playable=_currentScene!;var playerEntity=playable.Entities.Single();
        string playerAsset=ForgeSceneSprite2D.ReadAssetPath(playerEntity)??throw new Exception("First player missing sprite.");
        if(ScenePlayer.Read(playable)!=new ScenePlayer(playerEntity.Id,ScenePlayer.DefaultSpeed)||
            SceneCamera.Read(playable)!=new SceneCamera(playerEntity.Id,1)||SceneBox2D.Read(playerEntity)!=new SceneBox2D(64,64)||
            ForgeSceneTransform2D.Read(playerEntity)!=firstPose||SceneSpriteRegion.Read(playerEntity) is not null||
            !RunPreviewButton.IsEnabled||_runtimeService is not null||_selectedEntityId!=playerEntity.Id||
            Images().Length!=bootstrapBefore.Length+1||!File.ReadAllBytes(existing).SequenceEqual(existingBytes)||
            !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
            throw new Exception("First-player action did not produce the exact unsaved F5-ready scene.");
        string playerFile=Path.Combine(directory,playerAsset);byte[] playerPng=File.ReadAllBytes(playerFile);
        using(var playerBitmap=SKBitmap.Decode(playerPng))
            if(playerBitmap is null||playerBitmap.Width!=64||playerBitmap.Height!=64||playerBitmap.GetPixel(32,32)!=SKColors.White)
                throw new Exception("First player did not use an original neutral PNG.");
        Click(EmptySceneFirstPlayerButton);
        if(!ReferenceEquals(playable,_currentScene)||Images().Length!=bootstrapBefore.Length+1)
            throw new Exception("Stale first-player command replaced existing authoring.");
        await Task.Delay(120);CaptureEditorView("prototype-first-player-created");

        // Add an explicitly sized, solid obstacle beside the first player through the existing canvas context.
        var playerContext=ShowLayerMenu(ScreenCenter(firstPose))??throw new Exception("Player context missing.");
        if(playerContext.Items.OfType<MenuItem>().Any(item=>item.Name=="PrototypeObstacleHere"))
            throw new Exception("Obstacle creation offered on an existing visible object.");
        playerContext.Close();
        var wallPoint=new Point(SceneCanvas.Bounds.Width*.78,SceneCanvas.Bounds.Height*.24);
        var wallCenter=PlacementTransform(wallPoint,true)??throw new Exception("Obstacle position unavailable.");
        if(IsPointInsideEntityMarker(playerEntity,wallPoint)||wallCenter==firstPose)
            throw new Exception("Obstacle fixture not on distinct blank space.");
        MenuItem WallChoice(ContextMenu context)
        {
            var heading=context.Items.OfType<MenuItem>().Single(item=>item.Name=="PrototypeObstacleHere");
            var choices=heading.Items.OfType<MenuItem>().ToArray();
            if(choices.Length!=3||!choices.Any(item=>item.Name=="PrototypeObstacleBlock")||
                !choices.Any(item=>item.Name=="PrototypeObstacleVertical"))
                throw new Exception("Obstacle choices missing.");
            return choices.Single(item=>item.Name=="PrototypeObstacleHorizontal");
        }
        ContextMenu OpenWall()=>ShowLayerMenu(wallPoint,temporarySnap:true)??throw new Exception("Obstacle context unavailable.");
        var wallImages=Images();
        var wallMenu=OpenWall();var deniedWall=WallChoice(wallMenu);wallMenu.Close();
        deniedWall.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if(!ReferenceEquals(playable,_currentScene)||!Images().SequenceEqual(wallImages))
            throw new Exception("Dismissed obstacle menu wrote data.");
        wallMenu=OpenWall();var staleWall=WallChoice(wallMenu);
        MoveHistory(false);staleWall.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if(!ReferenceEquals(before,_currentScene)||!Images().SequenceEqual(wallImages))
            throw new Exception("Stale obstacle menu wrote data.");
        wallMenu.Close();MoveHistory(true);
        wallMenu=OpenWall();var interruptedWall=WallChoice(wallMenu);
        ArmSpritePlacement(playerAsset,null);
        interruptedWall.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if(_placementAsset!=playerAsset||!ReferenceEquals(playable,_currentScene)||!Images().SequenceEqual(wallImages))
            throw new Exception("Obstacle creation interrupted an active placement.");
        wallMenu.Close();CancelSpritePlacement();

        wallMenu=OpenWall();WallChoice(wallMenu).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>_currentScene!.Entities.Length==2,"Blank-canvas solid wall creation failed.");
        var withWall=_currentScene!;var wall=withWall.Entities.Single(item=>item.Id!=playerEntity.Id);
        var wallPose=ForgeSceneTransform2D.Read(wall);
        var wallBox=SceneBox2D.Read(wall)??throw new Exception("Wall missing the solid rectangle.");
        var wallPart=wallBox.Parts(wallPose).Single();
        string wallAsset=ForgeSceneSprite2D.ReadAssetPath(wall)??throw new Exception("Wall missing sprite.");
        if(wallPose!=(wallCenter with{ScaleX=3,ScaleY=.5})||wallBox!=new SceneBox2D(64,64)||
            wallPart.HalfX*2!=192||wallPart.HalfY*2!=32||
            wallPart.Center.X!=wallCenter.PositionX||wallPart.Center.Y!=wallCenter.PositionY||
            !ReferenceEquals(playable.Entities.Single(),withWall.Entities.Single(item=>item.Id==playerEntity.Id))||
            !ReferenceEquals(playable.Settings,withWall.Settings)||_selectedEntityId!=wall.Id||
            !wallAsset.StartsWith("Assets/Sprites/Prototype-Square-",StringComparison.Ordinal)||
            Images().Length!=wallImages.Length+1||!File.ReadAllBytes(playerFile).SequenceEqual(playerPng)||
            !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
            throw new Exception("Obstacle changed its player/camera, wrong world size/centre, assets or authored files.");
        string wallFile=Path.Combine(directory,wallAsset);byte[] wallPng=File.ReadAllBytes(wallFile);
        await Until(()=>SceneCanvas.Children.OfType<Border>().Any(marker=>Equals(marker.Tag,wall.Id)&&
            Math.Abs(marker.Width-Math.Clamp(192*_cameraZoom,8,640))<1e-6&&
            Math.Abs(marker.Height-Math.Clamp(32*_cameraZoom,8,640))<1e-6),"Solid wall visual geometry differs from its collider.");
        await Task.Delay(120);CaptureEditorView("prototype-first-level-wall");

        // A complete first level: native collectible and finish from the same existing blank-canvas menu.
        var pickupPoint=ScreenCenter(firstPose with{PositionX=firstPose.PositionX-160});
        var finishPoint=ScreenCenter(firstPose with{PositionX=firstPose.PositionX+160});
        var pickupPose=PlacementTransform(pickupPoint,true)??throw new Exception("Pickup location invalid.");
        var finishPose=PlacementTransform(finishPoint,true)??throw new Exception("Finish location invalid.");
        if(IsPointInsideEntityMarker(playerEntity,pickupPoint)||IsPointInsideEntityMarker(wall,finishPoint))
            throw new Exception("Goal fixture points overlap existing markers.");
        ContextMenu OpenGoal(Point point)=>ShowLayerMenu(point,temporarySnap:true)??throw new Exception("Goal context unavailable.");
        MenuItem GoalChoice(ContextMenu context,PrototypeGoalPreset preset)
        {
            var heading=context.Items.OfType<MenuItem>().Single(item=>item.Name=="PrototypeGoalHere");
            if(!heading.IsEnabled||heading.Items.OfType<MenuItem>().Count()!=2)
                throw new Exception("Native goal choices unavailable for compatible first player.");
            return heading.Items.OfType<MenuItem>().Single(item=>item.Name=="PrototypeGoal"+preset);
        }
        // Explicit incompatible filter must not be silently changed to make the new trigger reachable.
        var goalImages=Images();
        var playerBox=SceneBox2D.Read(playerEntity)!.Value;
        RememberScene();_currentScene=withWall with{Entities=withWall.Entities.Select(item=>item.Id==playerEntity.Id?
            SceneBox2D.Write(item,playerBox with{CollidesWith=0}):item).ToArray()};
        var incompatibleGoalScene=_currentScene;RefreshHierarchy(playerEntity.Id);
        var incompatibleGoal=OpenGoal(pickupPoint);
        if(incompatibleGoal.Items.OfType<MenuItem>().Single(item=>item.Name=="PrototypeGoalHere").IsEnabled)
            throw new Exception("Layer-incompatible player exposed native goals.");
        incompatibleGoal.Close();
        if(!ReferenceEquals(incompatibleGoalScene,_currentScene)||!Images().SequenceEqual(goalImages))
            throw new Exception("Incompatible goal menu changed authored data.");
        MoveHistory(false);if(!ReferenceEquals(withWall,_currentScene))throw new Exception("Goal compatibility fixture undo.");
        var pickupMenu=OpenGoal(pickupPoint);GoalChoice(pickupMenu,PrototypeGoalPreset.Pickup).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>_currentScene!.Entities.Length==3,"Native pickup creation failed.");
        if(pickupMenu.IsOpen)pickupMenu.Close();
        var withPickup=_currentScene!;var pickup=withPickup.Entities.Single(item=>!withWall.Entities.Any(old=>old.Id==item.Id));
        string pickupAsset=ForgeSceneSprite2D.ReadAssetPath(pickup)??throw new Exception("Pickup missing sprite.");
        var pickupBox=SceneBox2D.Read(pickup);
        if(pickupBox!=new SceneBox2D(64,64,IsTrigger:true,TriggerAction:1)||
            ForgeSceneTransform2D.Read(pickup)!=(pickupPose with{ScaleX=.5,ScaleY=.5})||
            SceneSpritePresentation.Read(pickup)!=(SceneSpritePresentation.Default with{TintRgb=PrototypeGoalTint(PrototypeGoalPreset.Pickup)})||
            !ReferenceEquals(withPickup.Settings,withWall.Settings)||Images().Length!=goalImages.Length+1)
            throw new Exception("Pickup preset was not a regular compatible trigger with exact pose and tint.");
        var finishMenu=OpenGoal(finishPoint);GoalChoice(finishMenu,PrototypeGoalPreset.Finish).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>_currentScene!.Entities.Length==4,"Native finish creation failed.");
        if(finishMenu.IsOpen)finishMenu.Close();
        var withGame=_currentScene!;var finish=withGame.Entities.Single(item=>!withPickup.Entities.Any(old=>old.Id==item.Id));
        string finishAsset=ForgeSceneSprite2D.ReadAssetPath(finish)??throw new Exception("Finish missing sprite.");
        if(SceneBox2D.Read(finish)!=new SceneBox2D(64,64,IsTrigger:true,TriggerAction:3)||
            ForgeSceneTransform2D.Read(finish)!=finishPose||
            SceneSpritePresentation.Read(finish)!=(SceneSpritePresentation.Default with{TintRgb=PrototypeGoalTint(PrototypeGoalPreset.Finish)})||
            !ReferenceEquals(withGame.Settings,withWall.Settings)||
            withPickup.Entities.Any(old=>!ReferenceEquals(old,withGame.Entities.Single(item=>item.Id==old.Id)))||
            Images().Length!=goalImages.Length+2)
            throw new Exception("Finish preset changed existing authored objects or settings.");
        string pickupFile=Path.Combine(directory,pickupAsset),finishFile=Path.Combine(directory,finishAsset);
        byte[] pickupPng=File.ReadAllBytes(pickupFile),finishPng=File.ReadAllBytes(finishFile);
        await Task.Delay(120);CaptureEditorView("prototype-first-level-goals");
        var levelChecklist=await OpenLevelChecklist();
        if(!Equals(LevelRow(levelChecklist,"Summary").Header,EditorLocalization.Format("FirstLevelSummary",4))||
            !LevelRow(levelChecklist,"Run").IsEnabled||!LevelRow(levelChecklist,"Save").IsEnabled||
            !LevelRow(levelChecklist,"Export").IsEnabled)
            throw new Exception("Complete unsaved level checklist did not expose save and export readiness.");
        await Task.Delay(120);CaptureEditorView("prototype-first-level-checklist");
        var checklistOffset=_cameraOffset;var checklistZoom=_cameraZoom;
        LevelRow(levelChecklist,"Pickup").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>!levelChecklist.IsOpen&&_selectedEntityId==pickup.Id,"Checklist did not locate the exact collectible.");
        if(!ReferenceEquals(withGame,_currentScene)||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||
            !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
            throw new Exception("Checklist navigation mutated authored data.");
        // Create a configured solid obstacle through the actual unified authoring window; preserve everything else.
        var objectMenu=await OpenLevelChecklist();LevelRow(objectMenu,"CreateObject").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow"),"Unified game object tool did not open.");
        gameObjectWizard=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GameObjectWizardWindow");
        availableRoles=Wizard<ListBox>(gameObjectWizard,"GameObjectRolePicker");
        if(availableRoles.Items.OfType<GameObjectChoice>().Any(c=>c.Role==GameObjectRole.Player)||
            !availableRoles.Items.OfType<GameObjectChoice>().Any(c=>c.Role==GameObjectRole.Pickup))
            throw new Exception("Object wizard ignored current player assignment.");
        availableRoles.SelectedItem=availableRoles.Items.OfType<GameObjectChoice>().Single(c=>c.Role==GameObjectRole.Block);
        var preWizardAssets=Images();
        await ReviewExternal(gameObjectWizard);
        if(!Images().SequenceEqual(preWizardAssets))throw new Exception("Object review imported before confirmation.");
        // The external source may change after preview. Import only the exact reviewed bytes, never overwrite the existing asset.
        using(var image=PrototypeShapeAsset.Encode(PrototypeShape.Circle))File.WriteAllBytes(externalImage,image.ToArray());
        var changedExternal=File.ReadAllBytes(externalImage);
        Wizard<TextBox>(gameObjectWizard,"GameObjectName").Text="Custom solid";
        Wizard<TextBox>(gameObjectWizard,"GameObjectX").Text="333";Wizard<TextBox>(gameObjectWizard,"GameObjectY").Text="-444";
        Wizard<TextBox>(gameObjectWizard,"GameObjectWidth").Text="0";
        await Until(()=>!Wizard<Button>(gameObjectWizard,"GameObjectCreate").IsEnabled,"Invalid object width did not block creation.");
        Wizard<TextBox>(gameObjectWizard,"GameObjectWidth").Text="96";Wizard<TextBox>(gameObjectWizard,"GameObjectHeight").Text="48";
        await Until(()=>Wizard<Button>(gameObjectWizard,"GameObjectCreate").IsEnabled,"Valid custom object settings did not enable creation.");
        CaptureTestWindow(gameObjectWizard,"prototype-game-object-wizard");
        Click(Wizard<Button>(gameObjectWizard,"GameObjectCreate"));
        await Until(()=>!gameObjectWizard.IsVisible&&_currentScene!.Entities.Length==5,"Configured object was not created.");
        var customSolid=_currentScene!.Entities.Single(e=>e.Name=="Custom solid");
        if(ForgeSceneTransform2D.Read(customSolid)!=new ForgeTransform2D(333,-444,0,1.5,.75)||
            SceneBox2D.Read(customSolid)!=new SceneBox2D(64,64)||ForgeSceneSprite2D.ReadAssetPath(customSolid)!="Assets/Sprites/existing_1.png"||
            Images().Length!=preWizardAssets.Length+1||!File.ReadAllBytes(Path.Combine(folder,"existing_1.png")).SequenceEqual(reviewedExternal)||
            !File.ReadAllBytes(externalImage).SequenceEqual(changedExternal)||!File.ReadAllBytes(existing).SequenceEqual(existingBytes)||
            !ReferenceEquals(withGame.Settings,_currentScene.Settings)||
            withGame.Entities.Any(e=>!ReferenceEquals(e,_currentScene.Entities.Single(n=>n.Id==e.Id))))
            throw new Exception("Custom game object changed unrelated authored values or lost exact dimensions.");
        MoveHistory(false);await Until(()=>ReferenceEquals(withGame,_currentScene),"Custom game object did not undo as one step.");
        _cameraOffset=checklistOffset;_cameraZoom=checklistZoom;RenderScene();
        try
        {
            // Explicit normal F5, not a hidden launch by a creation action. The existing native rules
            // deny the finish, consume one pickup, and win when the player returns to the finish.
            var readyChecklist=await OpenLevelChecklist();
            LevelRow(readyChecklist,"Run").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>_runtimeService is not null&&_runtimePreview is not null&&StudioPlaybackControls.IsVisible&&
                PauseRuntimeButton.IsEnabled&&StopRuntimeButton.IsEnabled,"First level F5 or contextual playback controls failed to start.");
            Click(PauseRuntimeButton);await Task.Delay(60);
            var goalWorld=_runtimeService??throw new Exception("First level runtime missing.");
            if(!_runtimePaused||!StudioPlaybackControls.IsVisible||!StepRuntimeButton.IsEnabled||goalWorld.GoalCount!=1||goalWorld.CollectedCount!=0||goalWorld.GameEnded)
                throw new Exception("First level initial native goal count incorrect.");
            goalWorld.SetPreviewFocus(true);
            void WalkGoal(int direction,Func<bool> reached,string error)
            {
                goalWorld.SetMovementKey(direction,true);
                for(int i=0;i<320&&!reached()&&!goalWorld.GameEnded;i++)goalWorld.Step();
                goalWorld.SetMovementKey(direction,false);
                if(!reached())throw new Exception(error+" · "+goalWorld.GameStatus());
            }
            WalkGoal(3,()=>goalWorld.GameStatus().Contains(EditorLocalization.Get("GameLocked"),StringComparison.Ordinal),
                "Finish did not reject player before pickup.");
            if(goalWorld.GameEnded||goalWorld.CollectedCount!=0)throw new Exception("Premature victory in first level.");
            WalkGoal(1,()=>goalWorld.CollectedCount==1,"Native pickup not collected.");
            if(goalWorld.GameEnded||goalWorld.CaptureSnapshot().Any(item=>item.Id==pickup.Id))
                throw new Exception("Pickup did not disappear only from the runtime.");
            WalkGoal(3,()=>goalWorld.GameWon,"Finish did not grant victory after collection.");
            if(goalWorld.GameLost||goalWorld.CollectedCount!=1)throw new Exception("Incorrect first level final state.");
            _runtimePreview!.Render(goalWorld.CaptureSnapshot(),1.0/60);
            await Task.Delay(100);CaptureTestWindow(_runtimePreview,"prototype-first-level-win");
        }
        finally{StopRuntime();}
        await Until(()=>!StudioPlaybackControls.IsVisible&&!StopRuntimeButton.IsEnabled,"Idle toolbar retained active playback controls.");
        if(!ReferenceEquals(withGame,_currentScene)||!File.ReadAllBytes(pickupFile).SequenceEqual(pickupPng)||
            !File.ReadAllBytes(finishFile).SequenceEqual(finishPng)||
            !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
            throw new Exception("First level F5 wrote authoring data or removed source resources.");
        MoveHistory(false);if(!ReferenceEquals(withPickup,_currentScene))throw new Exception("Finish was not one Undo.");
        MoveHistory(true);if(!ReferenceEquals(withGame,_currentScene))throw new Exception("Finish redo changed UUID.");
        MoveHistory(false);MoveHistory(false);
        if(!ReferenceEquals(withWall,_currentScene)||!File.ReadAllBytes(pickupFile).SequenceEqual(pickupPng)||
            !File.ReadAllBytes(finishFile).SequenceEqual(finishPng))
            throw new Exception("Pickup was not one Undo preserving resources.");
        MoveHistory(false);
        if(!ReferenceEquals(playable,_currentScene)||!File.ReadAllBytes(wallFile).SequenceEqual(wallPng))
            throw new Exception("Obstacle creation was not one Undo retaining its PNG.");
        MoveHistory(true);
        if(!ReferenceEquals(withWall,_currentScene))throw new Exception("Obstacle redo did not preserve exact UUID.");
        MoveHistory(false);
        if(!ReferenceEquals(playable,_currentScene))throw new Exception("Obstacle undo did not preserve first player.");
        MoveHistory(false);
        if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||ScenePlayer.Read(_currentScene).Id.HasValue||
            SceneCamera.Read(_currentScene).Target.HasValue||!File.ReadAllBytes(playerFile).SequenceEqual(playerPng))
            throw new Exception("First-player bootstrap did not undo all authored data in one step and retain PNG.");
        MoveHistory(true);
        if(!ReferenceEquals(playable,_currentScene))throw new Exception("First-player redo changed exact identities.");
        MoveHistory(false);
        OnFocusSceneClick(this,new RoutedEventArgs());
        await Until(()=>ShapeButtonHittable()&&FirstPlayerHittable(),"Ordinary blank-scene actions not restored after undo.");
        if(!ReferenceEquals(before,_currentScene)||!File.ReadAllBytes(playerFile).SequenceEqual(playerPng))
            throw new Exception("First-player undo did not preserve reusable source image.");

        var original=Images();
        _cameraOffset=new Point(24,-36);_cameraZoom=1.5;RenderScene();
        var expected=PlacementTransform(new Point(SceneCanvas.Bounds.Width/2,SceneCanvas.Bounds.Height/2),_snapAlways)??throw new Exception("Invalid prototype viewport.");
        await Task.Delay(100);CaptureEditorView("prototype-empty-hierarchy");
        var railOffset=ForgeLeftScroll.Offset;
        bool QuickActionsHittable()
        {
            var bounds=SceneSelectionSetsButton.Bounds;
            return bounds.Width>10&&bounds.Height>10&&
                SceneSelectionSetsButton.TranslatePoint(new Point(bounds.Width/2,bounds.Height/2),this) is Point point&&
                this.InputHitTest(point) is Visual hit&&hit.GetSelfAndVisualAncestors().Contains(SceneSelectionSetsButton);
        }
        bool headerWasVisible=LeftHierarchySection.TranslatePoint(default,ForgeLeftScroll) is Point header&&
            header.Y>=-1&&header.Y+24<=ForgeLeftScroll.Viewport.Height&&QuickActionsHittable();
        bool firstRowShouldFit=SceneHierarchyList.TranslatePoint(default,ForgeLeftScroll) is Point listTop&&
            listTop.Y>=0&&listTop.Y+48<ForgeLeftScroll.Viewport.Height;

        Click(PrototypeShapeButton);
        var menu=PrototypeShapeButton.ContextMenu??throw new Exception("Prototype context menu unavailable.");
        var expectedQuickMenu=PrototypeShapeAsset.QuickShapes().Select(shape=>"PrototypeShape"+shape)
            .Append("PrototypeGalleryQuick").Append("RoomLayoutQuick").ToArray();
        await Until(()=>menu.IsOpen&&menu.Items.OfType<MenuItem>().Select(item=>item.Name).SequenceEqual(expectedQuickMenu),
            "Prototype shapes, gallery or room layout unavailable.");
        menu.Close();
        if(!Images().SequenceEqual(original)||!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled)
            throw new Exception("Dismissed prototype menu wrote data.");

        Click(PrototypeShapeButton);menu=PrototypeShapeButton.ContextMenu!;
        var circle=menu.Items.OfType<MenuItem>().Single(item=>item.Name=="PrototypeShapeCircle");
        circle.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>_currentScene!.Entities.Length==1&&UndoMenu.IsEnabled&&!PrototypeShapeButton.IsVisible,"Prototype was not added to the empty scene.");
        var first=_currentScene!;var entity=first.Entities.Single();
        string path=ForgeSceneSprite2D.ReadAssetPath(entity)??throw new Exception("Prototype missing sprite.");
        if(!path.StartsWith("Assets/Sprites/Prototype-Circle-",StringComparison.Ordinal)||
            !IsUsableSpriteAsset(path)||ForgeSceneTransform2D.Read(entity)!=expected||SceneSpriteRegion.Read(entity) is not null||
            SceneBox2D.Read(entity) is not null||SceneCSharpBehaviour.Read(entity) is not null||_selectedEntityId!=entity.Id||
            (SpriteAssetsList.SelectedItem as SpriteAssetEntry)?.AssetPath!=path||Images().Length!=original.Length+1||
            !File.ReadAllBytes(existing).SequenceEqual(existingBytes)||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||
            !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
            throw new Exception("Prototype placed wrong sprite/pose, modified other assets or saved early.");
        byte[] circleBytes=File.ReadAllBytes(Path.Combine(directory,path));
        using(var bitmap=SKBitmap.Decode(Path.Combine(directory,path)))
            if(bitmap is null||bitmap.GetPixel(5,5).Alpha!=0||bitmap.GetPixel(32,32)!=SKColors.White)
                throw new Exception("Created prototype was not an original circle PNG.");
        await Until(()=>SceneHierarchyList.ContainerFromItem(entity) is {Bounds.Height:>0},
            "Created prototype has no realized hierarchy row.");
        await Task.Delay(150);
        if(headerWasVisible&&firstRowShouldFit&&railOffset.Y<1&&
            (ForgeLeftScroll.Offset.Y>2||LeftHierarchySection.TranslatePoint(default,ForgeLeftScroll) is not Point afterHeader||
                afterHeader.Y<-2||!QuickActionsHittable()))
            throw new Exception($"Creating a visible first row scrolled the hierarchy header/quick actions away: {ForgeLeftScroll.Offset.Y}.");
        CaptureEditorView("prototype-shape-creation");

        // A newly created white shape exposes the same existing appearance card without adding a component.
        var appearance=InspectorScrollViewer.GetLogicalDescendants().OfType<Expander>()
            .Single(section=>Equals(section.Tag,"SpritePresentationHeading"));
        if(appearance.GetLogicalParent() is not Border{IsVisible:true}||
            SceneSpritePresentation.Read(entity) is not null||SpriteTintInput.Text!="FFFFFF")
            throw new Exception("Plain sprite did not offer existing default appearance, or added an unsolicited component.");
        appearance.IsExpanded=true;
        var tintButton=(Button)SpriteTintInputChip.Content!;
        await Until(()=>tintButton.IsEffectivelyVisible&&tintButton.IsEnabled&&tintButton.Bounds.Height>10,
            "The existing tint palette was not available from plain sprite appearance.");
        tintButton.BringIntoView();
        await Until(()=>tintButton.TranslatePoint(new Point(tintButton.Bounds.Width/2,tintButton.Bounds.Height/2),this) is Point pt&&
            this.InputHitTest(pt) is Visual hit&&hit.GetSelfAndVisualAncestors().Contains(tintButton),
            "The existing tint palette control was not hittable in the inspector.");
        Click(tintButton);
        await Until(()=>OwnedWindows.Any(window=>window.IsVisible&&window.GetVisualDescendants().OfType<TextBox>()
            .Any(box=>box.Name=="PaletteHex")),"Plain sprite RGB palette did not open.");
        var palette=OwnedWindows.Single(window=>window.IsVisible&&window.GetVisualDescendants().OfType<TextBox>()
            .Any(box=>box.Name=="PaletteHex"));
        var hex=palette.GetVisualDescendants().OfType<TextBox>().Single(box=>box.Name=="PaletteHex");
        if(hex.Text!="FFFFFF")throw new Exception("Default palette did not show original white.");
        hex.Text="21CD85";
        Click(palette.GetVisualDescendants().OfType<Button>().Single(button=>button.Name=="PaletteApply"));
        await Until(()=>!palette.IsVisible&&SpriteTintInput.Text=="21CD85","Palette did not update only the appearance draft.");
        if(!ReferenceEquals(first,_currentScene)||!File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes))
            throw new Exception("Palette confirmation wrote the scene or texture before Apply.");
        Click(ApplySpritePresentation);
        var colored=_currentScene!;var tinted=colored.Entities.Single();
        if(tinted.Id!=entity.Id||ForgeSceneTransform2D.Read(tinted)!=expected||ForgeSceneSprite2D.ReadAssetPath(tinted)!=path||
            SceneSpritePresentation.Read(tinted)!=(SceneSpritePresentation.Default with{TintRgb=0x21CD85})||
            !File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes))
            throw new Exception("First tint changed the wrong object, pose, source image or appearance fields.");
        await Task.Delay(150);CaptureEditorView("prototype-shape-color");
        MoveHistory(false);
        if(!ReferenceEquals(first,_currentScene)||SceneSpritePresentation.Read(entity) is not null)
            throw new Exception("First tint was not one reversible scene edit.");
        appearance.IsExpanded=false;
        InspectorScrollViewer.Offset=default;

        // A pending ordinary placement gesture cannot be discarded by another creation command.
        ArmSpritePlacement(path,null);
        PrototypeSquareMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if(_placementAsset!=path||Images().Length!=original.Length+1||!ReferenceEquals(first,_currentScene))
            throw new Exception("Prototype interrupted an existing placement gesture.");
        CancelSpritePlacement();

        // The real viewport context menu preserves object context on a hit and offers local creation only on empty space.
        var onObject=ShowLayerMenu(ScreenCenter(expected))??throw new Exception("Object context menu unavailable.");
        if(onObject.Items.OfType<MenuItem>().Any(item=>item.Name=="PrototypeShapeHere")||_selectedEntityId!=entity.Id)
            throw new Exception("A right click on a visible object unexpectedly offered blank-canvas creation.");
        onObject.Close();
        Point point=new(SceneCanvas.Bounds.Width*.8,SceneCanvas.Bounds.Height*.25);
        var atPoint=PlacementTransform(point,true)??throw new Exception("Invalid blank-canvas prototype position.");
        if(atPoint==expected||IsPointInsideEntityMarker(entity,point))
            throw new Exception("Prototype context fixture did not choose empty, distinct viewport space.");
        MenuItem Choice(ContextMenu menu,PrototypeShape shape)
        {
            var group=menu.Items.OfType<MenuItem>().Single(item=>item.Name=="PrototypeShapeHere");
            var choices=group.Items.OfType<MenuItem>().Select(item=>item.Name).ToArray();
            var expectedChoices=PrototypeShapeAsset.QuickShapes().Select(quick=>"PrototypeShapeHere"+quick).Append("PrototypeGalleryHere").Append("RoomLayoutHere").ToArray();
            if(!choices.SequenceEqual(expectedChoices))
                throw new Exception("Blank-canvas shape choices or asset gallery incomplete.");
            return group.Items.OfType<MenuItem>().Single(item=>item.Name=="PrototypeShapeHere"+shape);
        }
        ContextMenu OpenHere()=>ShowLayerMenu(point,temporarySnap:true)??throw new Exception("Blank-canvas context menu unavailable.");
        var here=OpenHere();var dismissed=Choice(here,PrototypeShape.Diamond);
        here.Close();dismissed.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if(!ReferenceEquals(first,_currentScene)||Images().Length!=original.Length+1)
            throw new Exception("Dismissed canvas shape command wrote data.");
        here=OpenHere();var stale=Choice(here,PrototypeShape.Diamond);
        MoveHistory(false);
        stale.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if(!ReferenceEquals(before,_currentScene)||Images().Length!=original.Length+1)
            throw new Exception("A stale canvas shape menu wrote a PNG or scene.");
        here.Close();MoveHistory(true);

        here=OpenHere();Choice(here,PrototypeShape.Diamond).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>_currentScene!.Entities.Length==2,"Blank-canvas shape command did not place a sprite.");
        var pointed=_currentScene!;var diamond=pointed.Entities.Single(e=>e.Id!=entity.Id);
        var diamondPath=ForgeSceneSprite2D.ReadAssetPath(diamond)??throw new Exception("Pointed prototype missing asset.");
        if(!diamondPath.StartsWith("Assets/Sprites/Prototype-Diamond-",StringComparison.Ordinal)||
            ForgeSceneTransform2D.Read(diamond)!=atPoint||_selectedEntityId!=diamond.Id||
            !ReferenceEquals(pointed.Entities.Single(e=>e.Id==entity.Id),entity)||
            Images().Length!=original.Length+2||!File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes)||
            !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
            throw new Exception("Canvas shape did not use the snapped click, or changed the existing object/resource.");
        byte[] diamondBytes=File.ReadAllBytes(Path.Combine(directory,diamondPath));
        await Task.Delay(150);CaptureEditorView("prototype-shape-here");
        MoveHistory(false);
        if(!ReferenceEquals(first,_currentScene)||!File.ReadAllBytes(Path.Combine(directory,diamondPath)).SequenceEqual(diamondBytes))
            throw new Exception("Point placement wasn't one Undo or deleted its reusable PNG.");

        PrototypeSquareMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>_currentScene!.Entities.Length==2,"Persistent File shape command did not add object.");
        var second=_currentScene!;var square=second.Entities.Single(e=>e.Id!=entity.Id);
        string squarePath=ForgeSceneSprite2D.ReadAssetPath(square)??throw new Exception("Second prototype missing asset.");
        if(!squarePath.StartsWith("Assets/Sprites/Prototype-Square-",StringComparison.Ordinal)||squarePath==path||
            Images().Length!=original.Length+3||!ReferenceEquals(second.Entities.Single(e=>e.Id==entity.Id),entity))
            throw new Exception("Second shape replaced instead of adding independent resource/UUID.");
        byte[] squareBytes=File.ReadAllBytes(Path.Combine(directory,squarePath));
        MoveHistory(false);
        if(!ReferenceEquals(first,_currentScene)||!File.ReadAllBytes(Path.Combine(directory,squarePath)).SequenceEqual(squareBytes))
            throw new Exception("Prototype undo deleted a reusable PNG or altered initial object.");
        MoveHistory(false);
        if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||!PrototypeShapeButton.IsVisible||Images().Length!=original.Length+3||
            !File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes))
            throw new Exception("Prototype undo did not restore empty scene exactly.");
        MoveHistory(true);MoveHistory(true);
        if(!ReferenceEquals(second,_currentScene)||!await SaveCurrentAsync())throw new Exception("Prototype redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        if(!_currentScene!.Entities.Select(ForgeSceneSprite2D.ReadAssetPath).ToHashSet().SetEquals(new[]{path,squarePath})||
            !File.ReadAllBytes(existing).SequenceEqual(existingBytes)||!File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes)||
            !File.ReadAllBytes(Path.Combine(directory,squarePath)).SequenceEqual(squareBytes)||
            !File.ReadAllBytes(Path.Combine(directory,diamondPath)).SequenceEqual(diamondBytes))
            throw new Exception("Prototype scene and image roundtrip incorrect.");

        // A novice can directly size a neutral shape in world units, without deriving scale factors.
        var savedPrototype=_currentScene!;
        RefreshHierarchy(entity.Id);
        InspectorScrollViewer.GetLogicalDescendants().OfType<Expander>()
            .Single(section=>Equals(section.Tag,"HeadingTransform")).IsExpanded=true;
        SpriteWorldSizeExpander.IsExpanded=true;
        await Until(()=>SpriteWorldSizeExpander.IsEffectivelyVisible&&ApplySpriteWorldSize.IsEnabled&&
            SpriteWorldWidthInput.Text=="64"&&SpriteWorldHeightInput.Text=="64","Direct static sprite dimensions unavailable.");
        ApplySpriteWorldSize.BringIntoView();
        await Until(()=>ApplySpriteWorldSize.TranslatePoint(new Point(ApplySpriteWorldSize.Bounds.Width/2,
            ApplySpriteWorldSize.Bounds.Height/2),this) is Point point&&this.InputHitTest(point) is Visual hit&&
            hit.GetSelfAndVisualAncestors().Contains(ApplySpriteWorldSize),"Sprite size Apply was not actually hittable.");
        SpriteWorldWidthInput.Text="128";SpriteWorldHeightInput.Text="32";Click(ApplySpriteWorldSize);
        var sizedCircle=_currentScene!;var circlePose=ForgeSceneTransform2D.Read(savedPrototype.Entities.Single(item=>item.Id==entity.Id));
        var resizedCircle=sizedCircle.Entities.Single(item=>item.Id==entity.Id);
        await Until(()=>SceneCanvas.Children.OfType<Border>().SingleOrDefault(marker=>Equals(marker.Tag,entity.Id)) is {} marker&&
            Math.Abs(marker.Width-Math.Clamp(128*_cameraZoom,8,640))<1e-6&&
            Math.Abs(marker.Height-Math.Clamp(32*_cameraZoom,8,640))<1e-6,"World size did not update actual viewport geometry.");
        if(ForgeSceneTransform2D.Read(resizedCircle)!=(circlePose with{ScaleX=2,ScaleY=.5})||
            ForgeSceneSprite2D.ReadAssetPath(resizedCircle)!=path||SceneSpriteRegion.Read(resizedCircle) is not null||
            !ReferenceEquals(savedPrototype.Entities.Single(item=>item.Id==square.Id),sizedCircle.Entities.Single(item=>item.Id==square.Id))||
            !File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes))
            throw new Exception("Direct world dimensions changed source, unrelated object or pose fields.");
        MoveHistory(false);
        if(!ReferenceEquals(savedPrototype,_currentScene)||UndoMenu.IsEnabled)throw new Exception("World size was not one Undo.");
        MoveHistory(true);
        if(!ReferenceEquals(sizedCircle,_currentScene))throw new Exception("World size redo changed snapshot.");

        // Use the ordinary atlas cell picker on the second static sprite; its 32×64 cell has the 64×128 world basis.
        RefreshHierarchy(square.Id);
        Click(SelectSpriteRegionButton);
        await Until(()=>OwnedWindows.OfType<TileAtlasWindow>().Any(window=>window.IsVisible),"Static atlas picker unavailable.");
        var atlas=OwnedWindows.OfType<TileAtlasWindow>().Single(window=>window.IsVisible);
        try
        {
            var rows=atlas.GetVisualDescendants().OfType<TextBox>().Single(box=>box.Name=="TileAtlasRows");
            rows.Text="1";
            var view=atlas.GetVisualDescendants().OfType<Control>().Single(control=>control.Name=="TileAtlasPreview");
            await Until(()=>view.Bounds.Width>20&&view.Bounds.Height>20,"Atlas preview did not lay out.");
            await Task.Delay(80);
            double side=Math.Min(view.Bounds.Width,view.Bounds.Height);
            var atlasPoint=view.TranslatePoint(new Point((view.Bounds.Width-side)/2+side*.75,
                (view.Bounds.Height-side)/2+side*.5),atlas)??throw new Exception("Atlas sprite selection point unavailable.");
            var pointer=new Pointer(257,PointerType.Mouse,true);
            view.RaiseEvent(new PointerPressedEventArgs(view,pointer,atlas,atlasPoint,1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
            var select=atlas.GetVisualDescendants().OfType<Button>().Single(button=>button.Name=="TileAtlasSelectRegion");
            await Until(()=>select.IsEnabled,"Expected atlas cell was not selectable.");
            Click(select);
            await Until(()=>!atlas.IsVisible&&SceneSpriteRegion.Read(_currentScene!.Entities.Single(item=>item.Id==square.Id))==new TileSourceRect(32,0,32,64),
                "Ordinary atlas cell selection did not choose the exact right half.");
        }
        finally{if(atlas.IsVisible)atlas.Close(null);}
        var croppedScene=_currentScene!;var cropped=croppedScene.Entities.Single(item=>item.Id==square.Id);
        var cropPose=ForgeSceneTransform2D.Read(cropped);
        await Until(()=>SpriteWorldWidthInput.Text=="64"&&SpriteWorldHeightInput.Text=="128"&&ApplySpriteWorldSize.IsEnabled,
            "Direct size did not use the exact cropped sprite aspect.");

        Click(LockButton);
        if(ApplySpriteWorldSize.IsEnabled)throw new Exception("Locked sprite size was editable.");
        Click(ApplySpriteWorldSize);
        if(!ReferenceEquals(croppedScene,_currentScene))throw new Exception("Locked sprite changed size.");
        Click(LockButton);
        SpriteWorldWidthInput.Text="10000";SpriteWorldHeightInput.Text="64";Click(ApplySpriteWorldSize);
        if(!ReferenceEquals(croppedScene,_currentScene))throw new Exception("Out-of-range world scale was accepted.");
        // Replacing the source dimensions after review must not use a stale cached bitmap or old crop.
        string squareFile=Path.Combine(directory,squarePath);
        using(var smaller=new SKBitmap(32,32))
        {
            smaller.Erase(SKColors.White);using var encodedImage=SKImage.FromBitmap(smaller);
            using var png=encodedImage.Encode(SKEncodedImageFormat.Png,100);File.WriteAllBytes(squareFile,png.ToArray());
        }
        try
        {
            SpriteWorldWidthInput.Text="96";SpriteWorldHeightInput.Text="64";Click(ApplySpriteWorldSize);
            if(!ReferenceEquals(croppedScene,_currentScene)||ApplySpriteWorldSize.IsEnabled)
                throw new Exception("Stale atlas dimensions accepted a world-size edit.");
        }
        finally{File.WriteAllBytes(squareFile,squareBytes);}
        RefreshHierarchy(square.Id);
        await Until(()=>ApplySpriteWorldSize.IsEnabled&&SpriteWorldWidthInput.Text=="64"&&SpriteWorldHeightInput.Text=="128",
            "Restored exact atlas was not re-reviewed.");
        SpriteWorldWidthInput.Text="96";SpriteWorldHeightInput.Text="64";Click(ApplySpriteWorldSize);
        var sizedAtlas=_currentScene!;var actual=sizedAtlas.Entities.Single(item=>item.Id==square.Id);
        if(ForgeSceneTransform2D.Read(actual)!=(cropPose with{ScaleX=1.5,ScaleY=.5})||
            SceneSpriteRegion.Read(actual)!=new TileSourceRect(32,0,32,64)||
            ForgeSceneSprite2D.ReadAssetPath(actual)!=squarePath||
            !ReferenceEquals(sizedCircle.Entities.Single(item=>item.Id==entity.Id),sizedAtlas.Entities.Single(item=>item.Id==entity.Id))||
            !File.ReadAllBytes(squareFile).SequenceEqual(squareBytes))
            throw new Exception("Atlas size altered crop/source/other object or used whole-image basis.");
        await Task.Delay(120);CaptureEditorView("prototype-world-size-atlas");
        MoveHistory(false);
        if(!ReferenceEquals(croppedScene,_currentScene))throw new Exception("Atlas world size was not one Undo.");
        MoveHistory(true);
        if(!ReferenceEquals(sizedAtlas,_currentScene)||!await SaveCurrentAsync())throw new Exception("Atlas world size redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        if(ForgeSceneTransform2D.Read(_currentScene!.Entities.Single(item=>item.Id==square.Id))!=ForgeSceneTransform2D.Read(actual)||
            SceneSpriteRegion.Read(_currentScene.Entities.Single(item=>item.Id==square.Id))!=new TileSourceRect(32,0,32,64)||
            ForgeSceneTransform2D.Read(_currentScene.Entities.Single(item=>item.Id==entity.Id))!=ForgeSceneTransform2D.Read(resizedCircle)||
            !File.ReadAllBytes(squareFile).SequenceEqual(squareBytes)||!File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes))
            throw new Exception("World-size save/reopen did not retain authored scale, crop or source bytes.");

        // One explicit rectangle for the sized atlas now needs no manual collider fields.
        var collisionBaseline=_currentScene!;
        RefreshHierarchy(square.Id);
        var colliderSection=InspectorScrollViewer.GetLogicalDescendants().OfType<Expander>()
            .Single(section=>Equals(section.Tag,"ColliderHeader"));
        if(colliderSection.GetLogicalParent() is not Border{IsVisible:true})
            throw new Exception("Ordinary static sprite did not offer existing collider section.");
        colliderSection.IsExpanded=true;
        await Until(()=>ColliderFitSpriteButton.IsEffectivelyVisible&&ColliderFitSpriteButton.IsEnabled&&
            ColliderFitSpriteButton.Bounds.Height>10&&ColliderFitSpriteButton.Bounds.Width>20,
            "Direct fitted collider command unavailable.");
        // Visibility alone precedes the expander's layout and its scroll extent update.
        // Reveal the actual button after layout, then scroll its centre into the inspector viewport
        // just as a reader would scroll down the long Collider card; never bypass the real hit test.
        UpdateLayout();
        ColliderFitSpriteButton.BringIntoView();
        bool FitHittable()
        {
            var bounds=ColliderFitSpriteButton.Bounds;
            var center=new Point(bounds.Width/2,bounds.Height/2);
            return ColliderFitSpriteButton.TranslatePoint(center,this) is Point pt&&
                this.InputHitTest(pt) is Visual hit&&hit.GetSelfAndVisualAncestors().Contains(ColliderFitSpriteButton);
        }
        await Until(()=>
        {
            UpdateLayout();
            if(FitHittable())return true;
            if(ColliderFitSpriteButton.TranslatePoint(new Point(ColliderFitSpriteButton.Bounds.Width/2,
                ColliderFitSpriteButton.Bounds.Height/2),InspectorScrollViewer) is Point inside&&
                InspectorScrollViewer.Viewport.Height>0)
            {
                var scroll=InspectorScrollViewer;
                scroll.Offset=new Vector(scroll.Offset.X, Math.Clamp(scroll.Offset.Y+inside.Y-scroll.Viewport.Height/2,
                    0,Math.Max(0,scroll.Extent.Height-scroll.Viewport.Height)));
            }
            return false;
        },"Fitted collider button was not hittable in the scrolled inspector.");
        Click(ColliderFitSpriteButton);
        var addedCollider=_currentScene!;
        ForgeSceneEntity Square()=>_currentScene!.Entities.Single(item=>item.Id==square.Id);
        ForgeSceneEntity Circle()=>_currentScene!.Entities.Single(item=>item.Id==entity.Id);
        var fitted=SceneBox2D.Read(Square())??throw new Exception("No direct fitted box.");
        var world=fitted.Parts(ForgeSceneTransform2D.Read(Square())).Single();
        if(fitted!=new SceneBox2D(64,128)||Math.Abs(world.HalfX*2-96)>1e-6||Math.Abs(world.HalfY*2-64)>1e-6||
            !ReferenceEquals(collisionBaseline.Entities.Single(item=>item.Id==entity.Id),Circle()))
            throw new Exception("Collider did not match the transformed atlas world size.");
        MoveHistory(false);
        if(!ReferenceEquals(collisionBaseline,_currentScene)||UndoMenu.IsEnabled)throw new Exception("Fitted collider was not one Undo.");
        MoveHistory(true);if(!ReferenceEquals(addedCollider,_currentScene))throw new Exception("Fitted collider redo mismatch.");

        // Change stored body geometry and physical settings through the ordinary inspector, then fit only geometry.
        ColliderW.Text="40";ColliderH.Text="20";ColliderOffsetX.Text="5";ColliderOffsetY.Text="-3";
        ColliderDynamic.IsChecked=true;ColliderLayerChoice.SelectedIndex=2;BodyDensityInput.Text="2.5";
        BodyFrictionInput.Text="0.6";BodyBounceInput.Text="0.2";BodyGravityInput.Text="0.5";BodyLinearDampingInput.Text="1.5";
        Click(ColliderApply);
        var authoredBody=SceneBox2D.Read(Square())??throw new Exception("Dynamic fixture body absent.");
        if(!authoredBody.Dynamic||authoredBody.Width!=40||authoredBody.OffsetX!=5||authoredBody.Density!=2.5||authoredBody.Layer!=3)
            throw new Exception("Ordinary body fixture settings not applied.");
        RefreshHierarchy(entity.Id);Click(ColliderFitSpriteButton);
        if(SceneBox2D.Read(Circle())!=new SceneBox2D(64,64))throw new Exception("Full sprite fitted box incorrect.");
        var joint=new SceneDistanceJoint2D(entity.Id,Length:78);
        RememberScene();_currentScene=_currentScene! with{Entities=_currentScene.Entities.Select(item=>item.Id==square.Id?
            SceneDistanceJoint2D.Write(item,joint):item).ToArray()};
        RefreshHierarchy(square.Id);
        var withJoint=_currentScene!;var jointComponent=Square().Components.Single(c=>c.TypeId==SceneDistanceJoint2D.TypeId);
        Click(ColliderFitSpriteButton);
        var fittedBodyScene=_currentScene!;
        if(SceneBox2D.Read(Square())!=(authoredBody with{Width=64,Height=128,OffsetX=0,OffsetY=0})||
            SceneDistanceJoint2D.Read(Square())!=joint||!ReferenceEquals(jointComponent,Square().Components.Single(c=>c.TypeId==SceneDistanceJoint2D.TypeId))||
            !ReferenceEquals(withJoint.Entities.Single(item=>item.Id==entity.Id),Circle()))
            throw new Exception("Geometry-only collider fit changed body settings or retained joint.");
        MoveHistory(false);if(!ReferenceEquals(withJoint,_currentScene))throw new Exception("Body refit not one Undo.");
        MoveHistory(true);if(!ReferenceEquals(fittedBodyScene,_currentScene))throw new Exception("Body refit redo mismatch.");
        Click(LockButton);
        if(ColliderPanel.IsEnabled||ColliderFitSpriteButton.IsEnabled)throw new Exception("Protected collider still editable.");
        Click(ColliderFitSpriteButton);Click(ColliderRemove);
        if(!ReferenceEquals(fittedBodyScene,_currentScene))throw new Exception("Protected collider changed through actual commit path.");
        Click(LockButton);

        // A geometry refit also preserves a real trigger's local gameplay settings.
        RefreshHierarchy(entity.Id);
        ColliderW.Text="30";ColliderH.Text="18";ColliderOffsetX.Text="2";ColliderOffsetY.Text="6";
        ColliderTrigger.IsChecked=true;TriggerActionChoice.SelectedIndex=4;TriggerAmountInput.Text="17";
        ColliderLayerChoice.SelectedIndex=1;Click(ColliderApply);
        var authoredTrigger=SceneBox2D.Read(Circle())??throw new Exception("Trigger fixture absent.");
        if(!authoredTrigger.IsTrigger||authoredTrigger.TriggerAction!=4||authoredTrigger.TriggerAmount!=17)
            throw new Exception("Trigger fixture settings not applied.");
        var beforeTriggerFit=_currentScene!;Click(ColliderFitSpriteButton);var triggerFit=_currentScene!;
        if(SceneBox2D.Read(Circle())!=(authoredTrigger with{Width=64,Height=64,OffsetX=0,OffsetY=0}))
            throw new Exception("Trigger refit changed gameplay attributes.");
        MoveHistory(false);if(!ReferenceEquals(beforeTriggerFit,_currentScene))throw new Exception("Trigger fit not one Undo.");
        MoveHistory(true);if(!ReferenceEquals(triggerFit,_currentScene))throw new Exception("Trigger fit redo mismatch.");

        // Fitting existing mask bounds preserves its grid, physics and reciprocal filters.
        RefreshHierarchy(square.Id);var rectangular=SceneBox2D.Read(Square())!.Value;
        var mask=new string('1',1024);
        RememberScene();_currentScene=_currentScene! with{Entities=_currentScene.Entities.Select(item=>item.Id==square.Id?
            SceneBox2D.Write(item,rectangular with{Mask=mask,Width=40,Height=20,OffsetX=4,OffsetY=-3}):item).ToArray()};
        var masked=_currentScene!;RefreshHierarchy(square.Id);
        if(!ColliderFitSpriteButton.IsEnabled)throw new Exception("Masked collider bounds cannot fit.");
        Click(ColliderFitSpriteButton);
        if(SceneBox2D.Read(Square())!=(rectangular with{Mask=mask,Width=64,Height=128,OffsetX=0,OffsetY=0}))
            throw new Exception("Quick fit changed authored mask or physics.");
        MoveHistory(false);if(!ReferenceEquals(masked,_currentScene))throw new Exception("Mask fit undo.");
        MoveHistory(false);if(!ReferenceEquals(triggerFit,_currentScene))throw new Exception("Mask fixture undo.");

        // Actual inspector commands use the same local atlas geometry, but light radius is world-space.
        var oldLight=new PointLight2D(210,64,0xCC8844,12,100,2);
        var oldShadow=new ShadowBox2D(42,32,-3,8,3);
        RememberScene();_currentScene=_currentScene! with{Entities=_currentScene.Entities.Select(item=>item.Id==square.Id?
            SceneShadow2D.Write(SceneLighting2D.Write(item,oldLight),oldShadow):item).ToArray()};
        var lightingBaseline=_currentScene!;
        RefreshHierarchy(square.Id);
        var lightingSection=InspectorScrollViewer.GetLogicalDescendants().OfType<Expander>().Single(section=>Equals(section.Tag,"LightHeading"));
        lightingSection.IsExpanded=true;
        await Until(()=>LightFitSpriteButton.IsEffectivelyVisible&&LightFitSpriteButton.IsEnabled&&ShadowFitSpriteButton.IsEnabled,
            "Light/shadow fit commands unavailable.");
        Click(LightFitSpriteButton);Click(ShadowFitSpriteButton);
        if(SceneLighting2D.Read(Square())!=(oldLight with{Radius=58})||
            SceneShadow2D.Read(Square())!=(oldShadow with{Width=64,Height=128,OffsetX=0,OffsetY=0})||
            SceneBox2D.Read(Square())!=rectangular)throw new Exception("Sprite bounds lost authored lighting or collision settings.");
        MoveHistory(false);MoveHistory(false);
        if(!ReferenceEquals(lightingBaseline,_currentScene))throw new Exception("Each fit should be one Undo.");

        // Detached object editor: selection and fitting are private until Save; quality survives a fit.
        var layerWindow=new ObjectLayerEditorWindow(Square(),GetSpriteBitmap(ForgeSceneSprite2D.ReadAssetPath(Square())!),new Size(64,128));
        var layerResult=layerWindow.ShowDialog<(ForgeSceneEntity Entity,SceneBox2D? Box)?>(this);
        await Until(()=>layerWindow.IsVisible,"Object editing window did not open.");
        var picker=layerWindow.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="ObjectLayerPicker");
        var fitLayer=layerWindow.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="ObjectLayerFitSprite");
        picker.SelectedIndex=3;Click(fitLayer);picker.SelectedIndex=4;Click(fitLayer);
        Click(layerWindow.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="ObjectLayerSave"));
        var result=await layerResult;
        if(result is not {} layerEdit||SceneLighting2D.Read(layerEdit.Entity)!=(oldLight with{Radius=58})||
            SceneShadow2D.Read(layerEdit.Entity)!=(oldShadow with{Width=64,Height=128,OffsetX=0,OffsetY=0})||
            !ReferenceEquals(lightingBaseline,_currentScene))throw new Exception("Object layer fit lost draft or mutated scene before save.");
        MoveHistory(false);if(!ReferenceEquals(triggerFit,_currentScene))throw new Exception("Lighting fixture undo.");
        // Reveal an independent zone on a sprite which already has a solid body.
        RefreshHierarchy(square.Id);
        if(InspectorIdentity(square.Id) is not {} zoneIdentity)throw new Exception("No inspector identity.");
        _openedParameters.Reveal(zoneIdentity,"TriggerZoneHeading");RefreshHierarchy(square.Id);
        var zoneSection=InspectorScrollViewer.GetLogicalDescendants().OfType<Expander>().Single(section=>Equals(section.Tag,"TriggerZoneHeading"));
        zoneSection.IsExpanded=true;
        await Until(()=>ZoneFitSprite.IsEffectivelyVisible&&ZoneFitSprite.IsEnabled,"Independent zone fit unavailable.");
        Click(ZoneFitSprite);
        var zoneBaseline=_currentScene!;
        var fittedZone=new SceneTriggerZone2D(64,128);
        if(SceneTriggerZone2D.Read(Square())!=fittedZone||SceneBox2D.Read(Square())!=rectangular||!ZoneConfigureScript.IsEnabled)
            throw new Exception("Zone fit replaced the collider or hid ready graph configuration.");
        var zoneWindow=new ObjectLayerEditorWindow(Square(),GetSpriteBitmap(ForgeSceneSprite2D.ReadAssetPath(Square())!),new Size(64,128));
        var zoneResult=zoneWindow.ShowDialog<(ForgeSceneEntity Entity,SceneBox2D? Box)?>(this);
        await Until(()=>zoneWindow.IsVisible,"Zone editor did not open.");
        zoneWindow.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="ObjectLayerPicker").SelectedIndex=3;
        zoneWindow.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="ObjectLayerValue2").Text="36";
        Click(zoneWindow.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="ObjectLayerFitSprite"));
        Click(zoneWindow.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="ObjectLayerSave"));
        var zoneEdit=await zoneResult;
        if(zoneEdit is not {} editedZone||SceneTriggerZone2D.Read(editedZone.Entity)!=fittedZone||editedZone.Box!=rectangular||
            !ReferenceEquals(zoneBaseline,_currentScene))throw new Exception("Zone layer fit damaged other settings or scene draft.");
        MoveHistory(false);if(!ReferenceEquals(triggerFit,_currentScene))throw new Exception("Zone fit should be one Undo.");

        // One exact animation has both wide and tall atlas frames. Each component uses the entire envelope.
        var clip=new SceneSpriteAnimation([squarePath,squarePath],12,true,Regions:[new TileSourceRect(32,0,32,64),new TileSourceRect(0,0,64,32)]);
        var zoneBefore=new SceneTriggerZone2D(30,40,4,5,2,7);
        RememberScene();_currentScene=_currentScene! with{Entities=_currentScene.Entities.Select(item=>item.Id==square.Id?
            SceneTriggerZone2D.Write(SceneShadow2D.Write(SceneLighting2D.Write(clip.Write(item),oldLight),oldShadow),zoneBefore):item).ToArray()};
        var animationBaseline=_currentScene!;RefreshHierarchy(square.Id);
        colliderSection.IsExpanded=true;lightingSection.IsExpanded=true;zoneSection.IsExpanded=true;
        await Until(()=>ColliderFitSpriteButton.IsEffectivelyVisible&&ColliderFitSpriteButton.IsEnabled&&
            ZoneFitSprite.IsEnabled&&LightFitSpriteButton.IsEnabled&&ShadowFitSpriteButton.IsEnabled,"Animated bounds commands not enabled.");
        if(!TryComponentSpriteBounds(Square(),out var animationBounds)||animationBounds!=new Size(128,128))
            throw new Exception("Animation envelope ignored a non-default atlas frame.");
        Click(ColliderFitSpriteButton);Click(LightFitSpriteButton);Click(ShadowFitSpriteButton);Click(ZoneFitSprite);
        if(SceneBox2D.Read(Square())!=(rectangular with{Width=128,Height=128})||
            SceneLighting2D.Read(Square())!=(oldLight with{Radius=102})||
            SceneShadow2D.Read(Square())!=(oldShadow with{Width=128,Height=128,OffsetX=0,OffsetY=0})||
            SceneTriggerZone2D.Read(Square())!=(zoneBefore with{Width=128,Height=128,OffsetX=0,OffsetY=0})||
            !SceneAnimationLibrary.AllVisualFrames(Square()).SequenceEqual(clip.VisualFrames))
            throw new Exception("Animated fit changed frame, physics, filter or envelope settings.");
        for(int i=0;i<4;i++)MoveHistory(false);
        if(!ReferenceEquals(animationBaseline,_currentScene))throw new Exception("Animated fits did not each have one Undo.");
        MoveHistory(false);if(!ReferenceEquals(triggerFit,_currentScene))throw new Exception("Animation fixture undo failed.");

        await Task.Delay(120);CaptureEditorView("prototype-collider-fit");
        var expectedSquareBox=SceneBox2D.Read(Square());var expectedCircleBox=SceneBox2D.Read(Circle());
        if(!File.ReadAllBytes(squareFile).SequenceEqual(squareBytes)||!File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes)||
            !await SaveCurrentAsync())throw new Exception("Collider fit altered image resources or save failed.");
        await ShowProjectAsync(_currentProject!);
        if(SceneBox2D.Read(Square())!=expectedSquareBox||SceneBox2D.Read(Circle())!=expectedCircleBox||
            SceneSpriteRegion.Read(Square())!=new TileSourceRect(32,0,32,64)||
            ForgeSceneTransform2D.Read(Square())!=ForgeSceneTransform2D.Read(actual)||
            !File.ReadAllBytes(squareFile).SequenceEqual(squareBytes)||!File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes))
            throw new Exception("Collider fit did not survive exact scene reopen.");

        // One explicit beginner action assigns control, follow camera and a missing fitted solid box.
        var playerSection=InspectorScrollViewer.GetLogicalDescendants().OfType<Expander>()
            .Single(section=>Equals(section.Tag,"PlayerHeading"));
        RefreshHierarchy(square.Id);playerSection.IsExpanded=true;
        var conflictingBody=_currentScene!;
        await Until(()=>PlayerCameraSetupButton.IsEffectivelyVisible&&PlayerCameraSetupButton.Bounds.Height>10,
            "Player setup action not exposed in existing player card.");
        if(PlayerCameraSetupButton.IsEnabled)throw new Exception("Player setup exposed for dynamic body.");
        Click(PlayerCameraSetupButton);
        if(!ReferenceEquals(conflictingBody,_currentScene))throw new Exception("Player setup converted a dynamic body.");
        Click(ColliderRemove);
        if(SceneBox2D.Read(Square()) is not null)throw new Exception("Player fixture collider removal failed.");
        if(!await SaveCurrentAsync())throw new Exception("Player fixture save failed.");
        await ShowProjectAsync(_currentProject!);
        RefreshHierarchy(square.Id);playerSection.IsExpanded=true;
        var playerBaseline=_currentScene!;byte[] playerSavedBytes=File.ReadAllBytes(playerBaseline.SceneFilePath);
        Click(LockButton);Click(PlayerCameraSetupButton);
        if(!ReferenceEquals(playerBaseline,_currentScene)||PlayerCameraSetupButton.IsEnabled)
            throw new Exception("Locked sprite allowed player setup.");
        Click(LockButton);
        // Explicit ownership conflicts must remain unchanged, not silently reassigned.
        RefreshHierarchy(entity.Id);Click(AssignCamera);
        var otherCameraScene=_currentScene!;RefreshHierarchy(square.Id);
        if(PlayerCameraSetupButton.IsEnabled)throw new Exception("Player setup offered to replace another camera target.");
        Click(PlayerCameraSetupButton);
        if(!ReferenceEquals(otherCameraScene,_currentScene))throw new Exception("Player setup replaced another camera target.");
        MoveHistory(false);RefreshHierarchy(entity.Id);Click(AssignPlayer);
        var otherPlayerScene=_currentScene!;RefreshHierarchy(square.Id);
        if(PlayerCameraSetupButton.IsEnabled)throw new Exception("Player setup offered to replace another player.");
        Click(PlayerCameraSetupButton);
        if(!ReferenceEquals(otherPlayerScene,_currentScene))throw new Exception("Player setup replaced another player.");
        MoveHistory(false);RefreshHierarchy(square.Id);
        await Until(()=>PlayerCameraSetupButton.IsEnabled&&PlayerCameraSetupButton.IsEffectivelyVisible&&
            PlayerCameraSetupButton.Bounds.Height>10,"Player setup unavailable for ordinary cropped sprite.");
        UpdateLayout();PlayerCameraSetupButton.BringIntoView();
        await Until(()=>
        {
            UpdateLayout();
            var center=new Point(PlayerCameraSetupButton.Bounds.Width/2,PlayerCameraSetupButton.Bounds.Height/2);
            if(PlayerCameraSetupButton.TranslatePoint(center,this) is Point pt&&this.InputHitTest(pt) is Visual hit&&
                hit.GetSelfAndVisualAncestors().Contains(PlayerCameraSetupButton))return true;
            if(PlayerCameraSetupButton.TranslatePoint(center,InspectorScrollViewer) is Point inside&&
                InspectorScrollViewer.Viewport.Height>0)
            {
                var scroll=InspectorScrollViewer;
                scroll.Offset=new Vector(scroll.Offset.X, Math.Clamp(scroll.Offset.Y+inside.Y-scroll.Viewport.Height/2,
                    0,Math.Max(0,scroll.Extent.Height-scroll.Viewport.Height)));
            }
            return false;
        },"Player setup button not hittable in the inspector.");
        PlayerSpeed.Text="245";Click(PlayerCameraSetupButton);
        var configured=_currentScene!;
        var configuredBox=SceneBox2D.Read(Square());
        if(ScenePlayer.Read(configured)!=new ScenePlayer(square.Id,245)||
            SceneCamera.Read(configured)!=new SceneCamera(square.Id,1)||
            configuredBox!=new SceneBox2D(64,128)||
            !ReferenceEquals(playerBaseline.Entities.Single(item=>item.Id==entity.Id),Circle())||
            !File.ReadAllBytes(configured.SceneFilePath).SequenceEqual(playerSavedBytes))
            throw new Exception("Combined player setup did not author correct exact sprite collider, control and camera.");
        Click(PlayerCameraSetupButton);
        if(!ReferenceEquals(configured,_currentScene))throw new Exception("Repeated equivalent player setup made an undo step.");
        MoveHistory(false);
        if(!ReferenceEquals(playerBaseline,_currentScene)||UndoMenu.IsEnabled)
            throw new Exception("Combined player setup was not one Undo.");
        MoveHistory(true);if(!ReferenceEquals(configured,_currentScene))throw new Exception("Combined player setup redo mismatch.");

        // Re-running with explicit speed works without rebuilding a compatible collider or resetting a camera profile.
        var profile=new CameraProfile(10,-20,40,20,.5);
        var customCamera=new SceneCamera(square.Id,1.25,profile);
        RememberScene();_currentScene=customCamera.Write(_currentScene!);var custom=_currentScene!;
        var keptEntity=Square();RefreshHierarchy(square.Id);PlayerSpeed.Text="300";Click(PlayerCameraSetupButton);
        var tuned=_currentScene!;
        if(!ReferenceEquals(keptEntity,Square())||SceneCamera.Read(tuned)!=customCamera||
            ScenePlayer.Read(tuned)!=new ScenePlayer(square.Id,300))
            throw new Exception("Player setup modified compatible collider or existing camera settings.");
        MoveHistory(false);if(!ReferenceEquals(custom,_currentScene))throw new Exception("Player speed tuning was not one Undo.");
        MoveHistory(true);if(!ReferenceEquals(tuned,_currentScene))throw new Exception("Player speed tuning redo mismatch.");
        await Task.Delay(120);CaptureEditorView("prototype-player-camera");
        if(!await SaveCurrentAsync())throw new Exception("Player setup save failed.");
        await ShowProjectAsync(_currentProject!);
        if(ScenePlayer.Read(_currentScene)!=new ScenePlayer(square.Id,300)||SceneCamera.Read(_currentScene)!=customCamera||
            SceneBox2D.Read(Square())!=configuredBox||SceneBox2D.Read(Circle())!=expectedCircleBox||
            SceneSpriteRegion.Read(Square())!=new TileSourceRect(32,0,32,64)||
            !File.ReadAllBytes(squareFile).SequenceEqual(squareBytes)||!File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes))
            throw new Exception("Combined player setup did not survive save and reopen.");
    }
}
