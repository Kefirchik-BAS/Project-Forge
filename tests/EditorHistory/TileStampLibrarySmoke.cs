using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Copy a real map rectangle, save it to the project library, then load and place it in another scene.</summary>
    private async Task VerifyTileStampLibraryAsync(DirectoryInfo root)
    {
        const string asset = "Assets/Sprites/stamp-atlas.png";
        var project = await _projectService.CreateAsync(root.FullName, "Reusable map patterns");
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string assetPath = Path.Combine(directory, asset);
        using (var bitmap = new SKBitmap(8, 4))
        {
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.Turquoise);
            using var paint = new SKPaint { Color = SKColors.Gold };
            canvas.DrawRect(4,0,4,4,paint);
            canvas.Flush();
            using var png = bitmap.Encode(SKEncodedImageFormat.Png,100);
            using var stream = File.Create(assetPath); png.SaveTo(stream);
        }
        byte[] imageBytes = File.ReadAllBytes(assetPath);
        var source = await _projectService.LoadMainSceneAsync(project);
        var cropA = new TileSourceRect(0,0,4,4); var cropB = new TileSourceRect(4,0,4,4);
        var a = new TileCell(-2,-3,asset,true,2,cropA,new TileOrientation(1,false,true));
        var b = new TileCell(0,-3,asset,false,2,cropB);
        await _projectService.SaveSceneAsync(project,new SceneTileMap(32,[a,b]).Write(source));
        var destination = await _projectService.CreateSceneAsync(project,"Second map");
        var hole = new TileCell(-1,-3,asset,true,2);
        var untouched = new TileCell(-1,-3,asset,false,1);
        await _projectService.SaveSceneAsync(project,new SceneTileMap(32,[hole,untouched]).Write(destination));
        await ShowProjectAsync(project);
        project = _currentProject!;
        var sourceBefore = _currentScene!;
        byte[] sourceBytes = File.ReadAllBytes(sourceBefore.SceneFilePath);
        byte[] destinationBytes = File.ReadAllBytes(destination.SceneFilePath);
        string catalogPath = Path.Combine(directory,TileStampStore.RelativePath);
        ResetHistory();

        static T Find<T>(Window window,string name) where T:Control => window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Window window,string name) => Find<Button>(window,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> predicate,string error)
        {
            for(int i=0;i<250;i++){if(predicate())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        async Task<TileMapEditorWindow> OpenMap()
        {
            TileMapButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>OwnedWindows.OfType<TileMapEditorWindow>().Any(w=>w.IsVisible),"Tile map editor did not open");
            var map=OwnedWindows.OfType<TileMapEditorWindow>().Single(w=>w.IsVisible);
            await Until(()=>map.GetVisualDescendants().OfType<Control>().Any(c=>c.Name=="TileMapSurface"&&c.Bounds.Width>100),"Tile surface not laid out");
            return map;
        }
        async Task<TileStampLibraryWindow> OpenLibrary(TileMapEditorWindow map)
        {
            Click(map,"TileStampLibrary");
            await Until(()=>map.OwnedWindows.OfType<TileStampLibraryWindow>().Any(w=>w.IsVisible),"Stamp library did not open");
            var library=map.OwnedWindows.OfType<TileStampLibraryWindow>().Single(w=>w.IsVisible);
            await Until(()=>library.GetVisualDescendants().OfType<Control>().Any(c=>c.Name=="TileStampLibraryPreview"&&c.Bounds.Width>100),"Stamp preview not laid out");
            return library;
        }
        void Gesture(TileMapEditorWindow map,int x,int y,int endX,int endY)
        {
            var surface=Find<Control>(map,"TileMapSurface");
            Point At(int cx,int cy)=>surface.TranslatePoint(new Point((cx+12+.5)*TileMapEditorWindow.PixelCell,(cy+9+.5)*TileMapEditorWindow.PixelCell),map)
                ??throw new Exception("Stamp gesture layout missing");
            var pointer=new Pointer(801,PointerType.Mouse,true);
            surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,map,At(x,y),1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
            surface.RaiseEvent(new PointerReleasedEventArgs(surface,pointer,map,At(endX,endY),2,
                new PointerPointProperties(RawInputModifiers.None,PointerUpdateKind.LeftButtonReleased),KeyModifiers.None,MouseButton.Left));
        }

        var sourceMap=await OpenMap();
        Find<ComboBox>(sourceMap,"TileMapVisualLayer").SelectedIndex=2;
        Find<ComboBox>(sourceMap,"TileMapPaintMode").SelectedIndex=(int)TileMapPaintMode.Copy;
        Gesture(sourceMap,-2,-3,0,-3);
        if(Find<ComboBox>(sourceMap,"TileMapPaintMode").SelectedIndex!=(int)TileMapPaintMode.Stamp)
            throw new Exception("Actual copy did not arm stamp");
        Find<CheckBox>(sourceMap,"TileStampHoles").IsChecked=true;
        var library=await OpenLibrary(sourceMap);
        Find<TextBox>(library,"TileStampLibraryName").Text="Room corner";
        Click(library,"TileStampLibrarySave");
        var stored=TileStampStore.Read(directory).Presets.Single();
        if(stored.Name!="Room corner"||stored.Width!=3||stored.Height!=1||stored.CellSize!=32||stored.Layer!=2||!stored.Holes||
            !stored.Tiles.SequenceEqual(new[]{a with{X=0,Y=0,Layer=0},b with{X=2,Y=0,Layer=0}}))
            throw new Exception("Saved reusable tile pattern lost exact metadata");
        byte[] catalogBytes=File.ReadAllBytes(catalogPath);
        Find<TextBox>(library,"TileStampLibraryName").Text="ROOM CORNER";
        Click(library,"TileStampLibrarySave");
        if(!File.ReadAllBytes(catalogPath).SequenceEqual(catalogBytes))throw new Exception("Duplicate stamp replaced catalog");
        await Task.Delay(120); CaptureTestWindow(library,"tile-stamp-library");
        Click(library,"TileStampLibraryCancel");
        await Until(()=>!library.IsVisible,"Library cancel");
        sourceMap.Close(null);
        await Until(()=>!sourceMap.IsVisible&&IsEnabled,"Source map cancel");
        if(!ReferenceEquals(sourceBefore,_currentScene)||HasChanges||UndoMenu.IsEnabled||
            !File.ReadAllBytes(sourceBefore.SceneFilePath).SequenceEqual(sourceBytes))
            throw new Exception("Saving library altered source scene");
        var audit=await _projectService.InspectSpriteAssetsAsync(project);
        if(!audit.Any(row=>row.AssetPath==asset&&row.References.Any(r=>r.Contains(TileStampStore.RelativePath,StringComparison.Ordinal))))
            throw new Exception("Stamp reference missing from sprite audit");

        ProjectScenesList.SelectedItem=ProjectScenesList.Items.OfType<SceneChoice>().Single(c=>c.Id==destination.SceneId);
        OnOpenSceneClick(null,new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>_currentScene?.SceneId==destination.SceneId&&!_switching,"Destination scene open");
        var destinationBefore=_currentScene!;
        var targetMap=await OpenMap();
        Find<TextBox>(targetMap,"TileMapSize").Text="64";
        library=await OpenLibrary(targetMap);
        if(Find<Button>(library,"TileStampLibraryLoad").IsEnabled)throw new Exception("Mismatched map size accepted");
        Click(library,"TileStampLibraryCancel");
        await Until(()=>!library.IsVisible,"Mismatch library cancel");
        Find<TextBox>(targetMap,"TileMapSize").Text="32";
        library=await OpenLibrary(targetMap);
        await Until(()=>Find<Button>(library,"TileStampLibraryLoad").IsEnabled,"Matching stamp not loadable");
        Click(library,"TileStampLibraryLoad");
        await Until(()=>!library.IsVisible&&Find<ComboBox>(targetMap,"TileMapPaintMode").SelectedIndex==(int)TileMapPaintMode.Stamp,"Stamp load did not arm");
        if(Find<Button>(targetMap,"TileMoveRegion").IsEnabled)throw new Exception("Library stamp incorrectly authorized a source move.");
        if(Find<ComboBox>(targetMap,"TileMapVisualLayer").SelectedIndex!=2||Find<CheckBox>(targetMap,"TileStampHoles").IsChecked!=true||
            Find<Button>(targetMap,"TileMapUndo").IsEnabled)
            throw new Exception("Loaded stamp default layer/hole policy or history incorrect");

        // Deliberately replace source bytes with an equally decodable PNG revision; no cached old image may authorize painting.
        File.WriteAllBytes(assetPath,imageBytes.Concat(new byte[]{32}).ToArray());
        Gesture(targetMap,-2,-3,-2,-3);
        if(Find<Button>(targetMap,"TileMapUndo").IsEnabled)throw new Exception("Changed image authorized stamp placement");
        File.WriteAllBytes(assetPath,imageBytes);
        Gesture(targetMap,-2,-3,-2,-3);
        if(!Find<Button>(targetMap,"TileMapUndo").IsEnabled)throw new Exception("Valid loaded pattern did not paint");
        Click(targetMap,"TileMapUndo");
        if(Find<Button>(targetMap,"TileMapUndo").IsEnabled||!Find<Button>(targetMap,"TileMapRedo").IsEnabled)
            throw new Exception("Stamp is not one local undo");
        Click(targetMap,"TileMapRedo");
        Click(targetMap,"TileMapSave");
        await Until(()=>!targetMap.IsVisible&&HasChanges,"Map save did not publish");
        var result=SceneTileMap.Read(_currentScene!);
        if(!result.Cells.ToHashSet().SetEquals([a,b,untouched])||!UndoMenu.IsEnabled||
            !File.ReadAllBytes(destination.SceneFilePath).SequenceEqual(destinationBytes)||
            !File.ReadAllBytes(catalogPath).SequenceEqual(catalogBytes))
            throw new Exception("Destination stamp did not preserve actual tile metadata, holes or source files");
        MoveHistory(false);
        if(!ReferenceEquals(destinationBefore,_currentScene)||HasChanges)throw new Exception("Scene stamp undo was not atomic");
        MoveHistory(true);
        if(!await SaveCurrentAsync())throw new Exception("Destination scene save failed");
        var reopened=await _projectService.LoadSceneAsync(project,Path.GetFileName(destination.SceneFilePath));
        if(!SceneTileMap.Read(reopened).Cells.ToHashSet().SetEquals([a,b,untouched])||
            !File.ReadAllBytes(sourceBefore.SceneFilePath).SequenceEqual(sourceBytes)||
            !File.ReadAllBytes(assetPath).SequenceEqual(imageBytes))
            throw new Exception("Reopened map or unchanged source failed");
        await VerifyCompositeTileStampsAsync(root);
    }
}
