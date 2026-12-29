using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SkiaSharp;

namespace ProjectForge.Editor;
public partial class MainWindow
{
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
        foreach(var shape in Enum.GetValues<PrototypeShape>())
        {
            using var png=PrototypeShapeAsset.Encode(shape);using var bitmap=SKBitmap.Decode(png);
            if(bitmap is null||bitmap.Width!=64||bitmap.Height!=64||bitmap.GetPixel(0,0).Alpha!=0||
                bitmap.GetPixel(32,32)!=SKColors.White||(shape==PrototypeShape.Square?bitmap.GetPixel(5,5).Alpha!=255:bitmap.GetPixel(5,5).Alpha!=0))
                throw new Exception("Prototype silhouette pixels are not neutral/transparent/bounded.");
        }
        await ShowProjectAsync(project);project=_currentProject!;var before=_currentScene!;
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
        await Until(()=>menu.IsOpen&&menu.Items.OfType<MenuItem>().Count()==3,"Three prototype choices unavailable.");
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

        // A pending ordinary placement gesture cannot be discarded by another creation command.
        ArmSpritePlacement(path,null);
        PrototypeSquareMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        if(_placementAsset!=path||Images().Length!=original.Length+1||!ReferenceEquals(first,_currentScene))
            throw new Exception("Prototype interrupted an existing placement gesture.");
        CancelSpritePlacement();

        PrototypeSquareMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>_currentScene!.Entities.Length==2,"Persistent File shape command did not add object.");
        var second=_currentScene!;var square=second.Entities.Single(e=>e.Id!=entity.Id);
        string squarePath=ForgeSceneSprite2D.ReadAssetPath(square)??throw new Exception("Second prototype missing asset.");
        if(!squarePath.StartsWith("Assets/Sprites/Prototype-Square-",StringComparison.Ordinal)||squarePath==path||
            Images().Length!=original.Length+2||!ReferenceEquals(second.Entities.Single(e=>e.Id==entity.Id),entity))
            throw new Exception("Second shape replaced instead of adding independent resource/UUID.");
        byte[] squareBytes=File.ReadAllBytes(Path.Combine(directory,squarePath));
        MoveHistory(false);
        if(!ReferenceEquals(first,_currentScene)||!File.ReadAllBytes(Path.Combine(directory,squarePath)).SequenceEqual(squareBytes))
            throw new Exception("Prototype undo deleted a reusable PNG or altered initial object.");
        MoveHistory(false);
        if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||!PrototypeShapeButton.IsVisible||Images().Length!=original.Length+2||
            !File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes))
            throw new Exception("Prototype undo did not restore empty scene exactly.");
        MoveHistory(true);MoveHistory(true);
        if(!ReferenceEquals(second,_currentScene)||!await SaveCurrentAsync())throw new Exception("Prototype redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        if(!_currentScene!.Entities.Select(ForgeSceneSprite2D.ReadAssetPath).ToHashSet().SetEquals(new[]{path,squarePath})||
            !File.ReadAllBytes(existing).SequenceEqual(existingBytes)||!File.ReadAllBytes(Path.Combine(directory,path)).SequenceEqual(circleBytes)||
            !File.ReadAllBytes(Path.Combine(directory,squarePath)).SequenceEqual(squareBytes))
            throw new Exception("Prototype scene and image roundtrip incorrect.");
    }
}
