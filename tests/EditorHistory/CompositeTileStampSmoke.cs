using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using SkiaSharp;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Copy a real four-layer room, save/reload its composite catalog, and place all layers as one reversible edit.</summary>
    private async Task VerifyCompositeTileStampsAsync(DirectoryInfo root)
    {
        const string asset="Assets/Sprites/composite-atlas.png";
        var project=await _projectService.CreateAsync(root.FullName,"Composite map patterns");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string assetPath=Path.Combine(directory,asset);
        using(var bitmap=new SKBitmap(8,8))
        {
            using var canvas=new SKCanvas(bitmap);
            using var paint=new SKPaint{IsAntialias=false};
            var colors=new[]{SKColors.Coral,SKColors.Turquoise,SKColors.MediumPurple,SKColors.Gold};
            for(int i=0;i<4;i++){paint.Color=colors[i];canvas.DrawRect(i%2*4,i/2*4,4,4,paint);}
            canvas.Flush();
            using var png=bitmap.Encode(SKEncodedImageFormat.Png,100);
            using var stream=File.Create(assetPath);png.SaveTo(stream);
        }
        byte[] imageBytes=File.ReadAllBytes(assetPath);
        var a=new TileCell(-2,-3,asset,false,0,new TileSourceRect(0,0,4,4));
        var b=new TileCell(-2,-3,asset,true,1,new TileSourceRect(4,0,4,4),new TileOrientation(1,false,true));
        var c=new TileCell(0,-3,asset,false,2,new TileSourceRect(0,4,4,4));
        var d=new TileCell(-2,-2,asset,false,3,new TileSourceRect(4,4,4,4),new TileOrientation(2,true,false));
        TileCell[] sourceCells=[a,b,c,d];
        var source=await _projectService.LoadMainSceneAsync(project);
        await _projectService.SaveSceneAsync(project,new SceneTileMap(32,sourceCells).Write(source));
        var destination=await _projectService.CreateSceneAsync(project,"Second room");
        var replaced=new TileCell(-2,-3,asset,false,1);
        var holeLayer=new TileCell(-2,-3,asset,true,3);
        var holeColumn=new TileCell(-1,-3,asset,false,2);
        var outside=new TileCell(1,-3,asset,false,0);
        await _projectService.SaveSceneAsync(project,new SceneTileMap(32,[replaced,holeLayer,holeColumn,outside]).Write(destination));

        // Establish an actual version-one single-layer library, which must survive the version-two append exactly.
        var ordinary=new TileStampPreset("Legacy",32,1,false,1,1,[a with{X=0,Y=0,Layer=0}]);
        _=TileStampStore.Append(directory,TileStampStore.Read(directory),ordinary);
        string catalog=Path.Combine(directory,TileStampStore.RelativePath);
        using(var json=JsonDocument.Parse(File.ReadAllBytes(catalog)))
            if(json.RootElement.GetProperty("Version").GetInt32()!=1||
                json.RootElement.GetProperty("Presets")[0].TryGetProperty("AllLayers",out _))
                throw new Exception("Single-layer v1 stamp wire format changed");
        await ShowProjectAsync(project);project=_currentProject!;
        var sourceBefore=_currentScene!;
        byte[] savedSource=File.ReadAllBytes(sourceBefore.SceneFilePath),savedDestination=File.ReadAllBytes(destination.SceneFilePath);
        ResetHistory();

        static T Find<T>(Window window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Window window,string name)=>Find<Button>(window,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        async Task<TileMapEditorWindow> OpenMap()
        {
            TileMapButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>OwnedWindows.OfType<TileMapEditorWindow>().Any(w=>w.IsVisible),"Composite map editor missing");
            var map=OwnedWindows.OfType<TileMapEditorWindow>().Single(w=>w.IsVisible);
            await Until(()=>map.GetVisualDescendants().OfType<Control>().Any(c=>c.Name=="TileMapSurface"&&c.Bounds.Width>100),"Composite surface layout");
            return map;
        }
        async Task<TileStampLibraryWindow> OpenLibrary(TileMapEditorWindow map)
        {
            Click(map,"TileStampLibrary");
            await Until(()=>map.OwnedWindows.OfType<TileStampLibraryWindow>().Any(w=>w.IsVisible),"Composite library missing");
            var library=map.OwnedWindows.OfType<TileStampLibraryWindow>().Single(w=>w.IsVisible);
            await Until(()=>library.GetVisualDescendants().OfType<Control>().Any(c=>c.Name=="TileStampLibraryPreview"&&c.Bounds.Width>100),"Composite preview layout");
            return library;
        }
        void Gesture(TileMapEditorWindow map,int x,int y,int endX,int endY)
        {
            var surface=Find<Control>(map,"TileMapSurface");
            Point At(int cx,int cy)=>surface.TranslatePoint(new Point((cx+12+.5)*TileMapEditorWindow.PixelCell,(cy+9+.5)*TileMapEditorWindow.PixelCell),map)
                ??throw new Exception("Composite gesture layout missing");
            var pointer=new Pointer(811,PointerType.Mouse,true);
            surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,map,At(x,y),1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
            surface.RaiseEvent(new PointerReleasedEventArgs(surface,pointer,map,At(endX,endY),2,
                new PointerPointProperties(RawInputModifiers.None,PointerUpdateKind.LeftButtonReleased),KeyModifiers.None,MouseButton.Left));
        }

        var sourceMap=await OpenMap();
        var mode=Find<ComboBox>(sourceMap,"TileMapPaintMode");
        var layer=Find<ComboBox>(sourceMap,"TileMapVisualLayer");
        var other=Find<CheckBox>(sourceMap,"TileMapOtherLayers");
        var holes=Find<CheckBox>(sourceMap,"TileStampHoles");
        mode.SelectedIndex=(int)TileMapPaintMode.Stamp;holes.IsChecked=true;
        layer.SelectedIndex=3;other.IsChecked=false;
        mode.SelectedIndex=(int)TileMapPaintMode.CopyAll;
        if(layer.IsEnabled||other.IsEnabled||holes.IsEnabled)
            throw new Exception("Copy-all did not communicate exact all-layer scope");
        Gesture(sourceMap,0,-2,-2,-3);
        if(mode.SelectedIndex!=(int)TileMapPaintMode.Stamp||layer.IsEnabled||other.IsEnabled||
            holes.IsChecked==true||holes.Content?.ToString()!=EditorLocalization.Get("TileStampAllHoles"))
            throw new Exception("Composite copy inherited destructive hole policy or flattened destination scope");
        if(Find<Button>(sourceMap,"TileMapUndo").IsEnabled)throw new Exception("Composite copy touched history");
        holes.IsChecked=true; // Explicitly record the optional policy; loading must still require re-arming it.
        var library=await OpenLibrary(sourceMap);
        Find<TextBox>(library,"TileStampLibraryName").Text="Room";
        Click(library,"TileStampLibrarySave");
        var snapshot=TileStampStore.Read(directory);
        var room=snapshot.Presets.Single(p=>p.Name=="Room");
        var legacy=snapshot.Presets.Single(p=>p.Name=="Legacy");
        if(legacy.AllLayers||legacy.Layer!=ordinary.Layer||!legacy.Tiles.SequenceEqual(ordinary.Tiles)||
            !room.AllLayers||room.Layer!=0||room.Width!=3||room.Height!=2||room.CellSize!=32||!room.Holes||
            !room.Tiles.SequenceEqual(sourceCells.Select(t=>t with{X=t.X+2,Y=t.Y+3})))
            throw new Exception("Composite library append lost layers, metadata or legacy pattern");
        byte[] catalogBytes=File.ReadAllBytes(catalog);
        using(var json=JsonDocument.Parse(catalogBytes))
            if(json.RootElement.GetProperty("Version").GetInt32()!=2)throw new Exception("Composite catalog version missing");
        await Task.Delay(100);CaptureTestWindow(library,"tile-stamp-composite-library");
        Click(library,"TileStampLibraryCancel");
        await Until(()=>!library.IsVisible,"Composite library cancel");
        // A new ordinary copy must not inherit the previous explicit all-layer destructive policy.
        mode.SelectedIndex=(int)TileMapPaintMode.Copy;
        Gesture(sourceMap,-2,-2,-2,-2);
        if(mode.SelectedIndex!=(int)TileMapPaintMode.Stamp||!layer.IsEnabled||!other.IsEnabled||
            holes.IsChecked==true||holes.Content?.ToString()!=EditorLocalization.Get("TileStampHoles")||
            Find<Button>(sourceMap,"TileMapUndo").IsEnabled)
            throw new Exception("Composite erase policy leaked into ordinary copied scope");
        sourceMap.Close(null);
        await Until(()=>!sourceMap.IsVisible&&IsEnabled,"Source composite map cancel");
        if(!ReferenceEquals(sourceBefore,_currentScene)||HasChanges||UndoMenu.IsEnabled||
            !File.ReadAllBytes(sourceBefore.SceneFilePath).SequenceEqual(savedSource))
            throw new Exception("Saving composite pattern changed source map");

        ProjectScenesList.SelectedItem=ProjectScenesList.Items.OfType<SceneChoice>().Single(s=>s.Id==destination.SceneId);
        OnOpenSceneClick(null,new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>_currentScene?.SceneId==destination.SceneId&&!_switching,"Composite destination navigation");
        var destinationBefore=_currentScene!;

        async Task<TileMapEditorWindow> LoadRoom()
        {
            var map=await OpenMap();
            Find<ComboBox>(map,"TileMapVisualLayer").SelectedIndex=3;
            Find<CheckBox>(map,"TileMapOtherLayers").IsChecked=false;
            var dlg=await OpenLibrary(map);
            var list=Find<ListBox>(dlg,"TileStampLibraryList");
            list.SelectedItem=list.Items.OfType<TileStampPreset>().Single(p=>p.Name=="Room");
            await Until(()=>Find<Button>(dlg,"TileStampLibraryLoad").IsEnabled,"Composite pattern not loadable");
            Click(dlg,"TileStampLibraryLoad");
            await Until(()=>!dlg.IsVisible&&Find<ComboBox>(map,"TileMapPaintMode").SelectedIndex==(int)TileMapPaintMode.Stamp,"Composite placement not armed");
            if(Find<ComboBox>(map,"TileMapVisualLayer").IsEnabled||Find<ComboBox>(map,"TileMapVisualLayer").SelectedIndex!=3||
                Find<CheckBox>(map,"TileMapOtherLayers").IsEnabled||Find<CheckBox>(map,"TileStampHoles").IsChecked==true)
                throw new Exception("Composite placement did not preserve layer IDs or safe default");
            return map;
        }

        // Default keep holes: a foreground occupant and a cell in a separate empty layer both survive.
        var firstMap=await LoadRoom();
        Gesture(firstMap,-2,-3,-2,-3);
        if(!Find<Button>(firstMap,"TileMapUndo").IsEnabled)throw new Exception("Composite default placement failed");
        Click(firstMap,"TileMapSave");
        await Until(()=>!firstMap.IsVisible&&HasChanges,"Composite default scene edit missing");
        var afterKeep=SceneTileMap.Read(_currentScene!);
        if(!afterKeep.Cells.ToHashSet().SetEquals([a,b,c,d,holeLayer,holeColumn,outside]))
            throw new Exception("Default composite stamp erased holes or flattened layers");
        MoveHistory(false);
        if(!ReferenceEquals(destinationBefore,_currentScene)||HasChanges)throw new Exception("Default composite scene undo");

        // Explicit erasing applies to all four layers, but the complete region is still a single undo.
        var secondMap=await LoadRoom();
        Find<CheckBox>(secondMap,"TileStampHoles").IsChecked=true;
        File.WriteAllBytes(assetPath,imageBytes.Concat(new byte[]{32}).ToArray());
        Gesture(secondMap,-2,-3,-2,-3);
        if(Find<Button>(secondMap,"TileMapUndo").IsEnabled)throw new Exception("Stale composite image allowed partial edits");
        File.WriteAllBytes(assetPath,imageBytes);
        var surface=Find<Control>(secondMap,"TileMapSurface");
        var hover=surface.TranslatePoint(new Point((10+.5)*TileMapEditorWindow.PixelCell,(6+.5)*TileMapEditorWindow.PixelCell),secondMap)!.Value;
        var mouse=new Pointer(813,PointerType.Mouse,true);
        surface.RaiseEvent(new PointerEventArgs(InputElement.PointerMovedEvent,surface,mouse,secondMap,hover,5,
            new PointerPointProperties(RawInputModifiers.None,PointerUpdateKind.Other),KeyModifiers.None));
        await Task.Delay(100);CaptureTestWindow(secondMap,"tile-stamp-composite-placement");
        Gesture(secondMap,-2,-3,-2,-3);
        if(!Find<Button>(secondMap,"TileMapUndo").IsEnabled)throw new Exception("Composite erase placement failed");
        Click(secondMap,"TileMapUndo");
        if(Find<Button>(secondMap,"TileMapUndo").IsEnabled||!Find<Button>(secondMap,"TileMapRedo").IsEnabled)
            throw new Exception("Composite placement split local undo");
        Click(secondMap,"TileMapRedo");
        Click(secondMap,"TileMapSave");
        await Until(()=>!secondMap.IsVisible&&HasChanges,"Composite erase scene edit missing");
        var afterErase=SceneTileMap.Read(_currentScene!);
        if(!afterErase.Cells.ToHashSet().SetEquals([a,b,c,d,outside])||
            !File.ReadAllBytes(destination.SceneFilePath).SequenceEqual(savedDestination))
            throw new Exception("Explicit all-layer holes or exact authored metadata incorrect");
        MoveHistory(false);
        if(!ReferenceEquals(destinationBefore,_currentScene)||HasChanges)throw new Exception("Composite erase split scene undo");
        MoveHistory(true);
        if(!await SaveCurrentAsync())throw new Exception("Composite destination save failed");
        var reopened=await _projectService.LoadSceneAsync(project,Path.GetFileName(destination.SceneFilePath));
        if(!SceneTileMap.Read(reopened).Cells.ToHashSet().SetEquals([a,b,c,d,outside])||
            !File.ReadAllBytes(sourceBefore.SceneFilePath).SequenceEqual(savedSource)||
            !File.ReadAllBytes(assetPath).SequenceEqual(imageBytes)||!File.ReadAllBytes(catalog).SequenceEqual(catalogBytes))
            throw new Exception("Composite map or source changed after reopen");
    }
}
