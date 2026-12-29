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
            if(group.Items.OfType<MenuItem>().Count()!=3)throw new Exception("Blank-canvas shape choices incomplete.");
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

        // An existing authored mask requires the ordinary mask tool; quick fit must never silently erase it.
        RefreshHierarchy(square.Id);var rectangular=SceneBox2D.Read(Square())!.Value;
        RememberScene();_currentScene=_currentScene! with{Entities=_currentScene.Entities.Select(item=>item.Id==square.Id?
            SceneBox2D.Write(item,rectangular with{Mask=new string('1',1024)}):item).ToArray()};
        var masked=_currentScene!;RefreshHierarchy(square.Id);
        if(ColliderFitSpriteButton.IsEnabled)throw new Exception("Quick rectangle fit exposed for authored mask.");
        Click(ColliderFitSpriteButton);
        if(!ReferenceEquals(masked,_currentScene))throw new Exception("Quick fit replaced an authored mask.");
        MoveHistory(false);if(!ReferenceEquals(triggerFit,_currentScene))throw new Exception("Mask fixture undo.");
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
