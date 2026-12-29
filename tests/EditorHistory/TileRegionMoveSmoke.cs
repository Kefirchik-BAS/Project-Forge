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
    /// <summary>Move an actual copied four-layer rectangle, safely overlapping its source; review overwrite and save exact cells.</summary>
    private async Task VerifyTileRegionMoveAsync(DirectoryInfo root)
    {
        const string asset="Assets/Sprites/move-atlas.png";
        var project=await _projectService.CreateAsync(root.FullName,"Tile region move");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        using(var bitmap=new SKBitmap(8,4))
        {
            bitmap.Erase(SKColors.Cyan);using var image=SKImage.FromBitmap(bitmap);
            using var png=image.Encode(SKEncodedImageFormat.Png,100);File.WriteAllBytes(Path.Combine(directory,asset),png.ToArray());
        }
        byte[] imageBytes=File.ReadAllBytes(Path.Combine(directory,asset));
        var scene=await _projectService.LoadMainSceneAsync(project);
        var a=new TileCell(-3,-2,asset,true,0,new TileSourceRect(0,0,4,4),new TileOrientation(1,false,true));
        var b=new TileCell(-2,-2,asset,false,0,new TileSourceRect(4,0,4,4));
        var c=new TileCell(-1,-1,asset,true,3,new TileSourceRect(4,0,4,4),new TileOrientation(2,true,false));
        var collision=new TileCell(0,-1,asset,false,3,new TileSourceRect(0,0,4,4));
        var hole=new TileCell(0,-2,asset,true,0);
        var other=new TileCell(0,-1,asset,true,1);
        var initial=new SceneTileMap(32,[a,b,c,collision,hole,other],4,0x53);
        var expected=new SceneTileMap(32,[a with{X=-2},b with{X=-1},c with{X=0},hole,other],4,0x53);
        await _projectService.SaveSceneAsync(project,initial.Write(scene));await ShowProjectAsync(project);
        project=_currentProject!;var before=_currentScene!;
        byte[] saved=File.ReadAllBytes(before.SceneFilePath),manifest=File.ReadAllBytes(project.ProjectFilePath);
        ResetHistory();
        static T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Click(Window w,string name)=>Find<Button>(w,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        void Unchanged()
        {
            if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||HasChanges||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest)||
                !File.ReadAllBytes(Path.Combine(directory,asset)).SequenceEqual(imageBytes))
                throw new Exception("Unapproved tile move changed files or scene history.");
        }

        // Pure invariant proof uses the same production move transaction; undo must restore the exact overwritten destination.
        var draft=new TileMapDraft(initial);
        var source=new TileMapMoveSource((-3,-2),32,0,draft.Revision,draft.Copy((-3,-2),(-1,-1),32,0,true));
        var rejected=draft.ReviewMove(source,(-2,-2),false);
        if(rejected.CanApply||!rejected.Conflicts.SequenceEqual(new[]{collision})||draft.CanUndo||!draft.Finish(32,4,0x53).Cells.SequenceEqual(initial.Cells))
            throw new Exception("Move preflight lost source or did not disclose conflict.");
        var reviewed=draft.ReviewMove(source,(-2,-2),true);
        if(!reviewed.CanApply||!draft.Move(source,reviewed)||!draft.Finish(32,4,0x53).Cells.SequenceEqual(expected.Cells))
            throw new Exception("Overlap-safe move produced incorrect cells.");
        draft.Undo(false);
        if(draft.CanUndo||!draft.CanRedo||!draft.Finish(32,4,0x53).Cells.SequenceEqual(initial.Cells)||draft.ReviewMove(source,(-2,-2),true).CanApply)
            throw new Exception("Tile move not one undo or stale revision reused.");
        draft.Undo(true);
        if(!draft.Finish(32,4,0x53).Cells.SequenceEqual(expected.Cells))throw new Exception("Tile move redo changed result.");
        // Single-layer transfer leaves the same-coordinate foreground untouched.
        var single=new TileMapDraft(initial);
        var one=new TileMapMoveSource((-3,-2),32,0,single.Revision,single.Copy((-3,-2),(-1,-1),32,0,false));
        if(!single.Move(one,single.ReviewMove(one,(-2,-2),false))||single.ValueAt((-1,-1),3)!=c||single.ValueAt((0,-1),3)!=collision)
            throw new Exception("Single-layer move touched other layers.");

        // The existing Commit rule must retile both old and new neighboring terrain in the same move undo.
        var terrain=new TileMapDraft(SceneTileMap.Empty);
        var first=TileAutoTerrain.First(new PixelSize(64,64));
        terrain.Apply([(0,0),(1,0),(3,0)],asset,32,region:first,autoTerrain:true);
        var terrainBefore=terrain.Finish(32);
        var terrainSource=new TileMapMoveSource((1,0),32,0,terrain.Revision,terrain.Copy((1,0),(1,0),32,0));
        int Mask(TileCell? cell)=>cell is {AutoTerrain:true,Region:{} r}?r.X/r.Width+4*(r.Y/r.Height):-1;
        if(!terrain.Move(terrainSource,terrain.ReviewMove(terrainSource,(4,0),false))||
            Mask(terrain.ValueAt((0,0)))!=0||Mask(terrain.ValueAt((3,0)))!=2||Mask(terrain.ValueAt((4,0)))!=8)
            throw new Exception("Tile move did not retile old and new neighbors.");
        terrain.Undo(false);
        if(!terrain.Finish(32).Cells.SequenceEqual(terrainBefore.Cells))throw new Exception("Terrain move undo did not restore neighbors.");

        // Splitting the final joined solid rectangle must be blocked before any source cell is removed.
        var solidCells=Enumerable.Range(0,SceneTileMap.MaxCollisionRects-1)
            .Select(i=>new TileCell(10+(i%23)*3,10+(i/23)*3,asset,true))
            .Concat(new[]{new TileCell(-2,-2,asset,true),new TileCell(-1,-2,asset,true)}).ToArray();
        var limitMap=new SceneTileMap(8,solidCells);var limitDraft=new TileMapDraft(limitMap);
        var limitSource=new TileMapMoveSource((-1,-2),8,0,limitDraft.Revision,limitDraft.Copy((-1,-2),(-1,-2),8,0));
        bool collisionRejected=false;
        try{_=limitDraft.ReviewMove(limitSource,(-5,-5),false);}
        catch(InvalidDataException){collisionRejected=true;}
        if(!collisionRejected||limitDraft.CanUndo||!limitDraft.Finish(8).Cells.SequenceEqual(limitMap.Cells))
            throw new Exception("Tile move collision quota did not preserve the source.");

        TileMapButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<TileMapEditorWindow>().Any(w=>w.IsVisible),"Tile move editor unavailable.");
        var map=OwnedWindows.OfType<TileMapEditorWindow>().Single(w=>w.IsVisible);
        await Until(()=>Find<Control>(map,"TileMapSurface").Bounds.Width>100,"Tile move surface unavailable.");
        var mode=Find<ComboBox>(map,"TileMapPaintMode");
        var move=Find<Button>(map,"TileMoveRegion");
        void Gesture(int x,int y,int endX,int endY)
        {
            var surface=Find<Control>(map,"TileMapSurface");
            Point At(int cx,int cy)=>surface.TranslatePoint(new Point((cx+12+.5)*TileMapEditorWindow.PixelCell,
                (cy+9+.5)*TileMapEditorWindow.PixelCell),map)??throw new Exception("Tile move layout unavailable.");
            var pointer=new Pointer(959,PointerType.Mouse,true);
            surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,map,At(x,y),1,
                new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));
            surface.RaiseEvent(new PointerReleasedEventArgs(surface,pointer,map,At(endX,endY),2,
                new PointerPointProperties(RawInputModifiers.None,PointerUpdateKind.LeftButtonReleased),KeyModifiers.None,MouseButton.Left));
        }
        async Task Copy()
        {
            mode.SelectedIndex=(int)TileMapPaintMode.CopyAll;
            Gesture(-1,-1,-3,-2);
            await Until(()=>mode.SelectedIndex==(int)TileMapPaintMode.Stamp&&move.IsEnabled,"Local copy did not arm move.");
        }
        async Task<TileMapMoveWindow> Open()
        {
            Click(map,"TileMoveRegion");
            await Until(()=>map.OwnedWindows.OfType<TileMapMoveWindow>().Any(w=>w.IsVisible),"Tile move review missing.");
            return map.OwnedWindows.OfType<TileMapMoveWindow>().Single(w=>w.IsVisible);
        }
        async Task Review(TileMapMoveWindow w,bool overwrite)
        {
            Find<TextBox>(w,"TileMoveX").Text="-2";Find<TextBox>(w,"TileMoveY").Text="-2";
            await Until(()=>Find<ListBox>(w,"TileMoveConflicts").Items.OfType<TileCell>().SequenceEqual(new[]{collision})&&
                !Find<Button>(w,"TileMoveApply").IsEnabled,"Occupied destination not blocked.");
            Find<CheckBox>(w,"TileMoveOverwrite").IsChecked=overwrite;
            await Until(()=>Find<Button>(w,"TileMoveApply").IsEnabled==overwrite,"Overwrite guard incorrect.");
        }
        async Task Finish(TileMapMoveWindow w,string action)
        {
            Click(w,action);await Until(()=>!w.IsVisible&&map.IsEnabled,"Tile move dialog did not close.");
        }

        if(move.IsEnabled)throw new Exception("Move available without local source.");
        await Copy();if(Find<Button>(map,"TileMapUndo").IsEnabled)throw new Exception("Copy changed map history.");
        var window=await Open();
        if(Find<Button>(window,"TileMoveApply").IsEnabled)throw new Exception("No-op destination enabled.");
        await Review(window,true);await Task.Delay(100);CaptureTestWindow(window,"tile-region-move");
        await Finish(window,"TileMoveCancel");
        if(!move.IsEnabled||Find<Button>(map,"TileMapUndo").IsEnabled)throw new Exception("Cancel changed local draft.");
        Unchanged();

        // A real ordinary stamp creates another revision. Even undoing it exactly cannot resurrect old move authorization.
        Gesture(5,3,5,3);
        await Until(()=>!move.IsEnabled&&Find<Button>(map,"TileMapUndo").IsEnabled,"Editing failed to invalidate copy revision.");
        Click(map,"TileMapUndo");await Until(()=>!move.IsEnabled&&!Find<Button>(map,"TileMapUndo").IsEnabled,"Undo resurrected stale copy.");
        await Copy();window=await Open();await Review(window,true);
        await Finish(window,"TileMoveApply");
        await Until(()=>!move.IsEnabled&&Find<Button>(map,"TileMapUndo").IsEnabled,"Move failed or remained armed.");
        Click(map,"TileMapUndo");
        await Until(()=>!Find<Button>(map,"TileMapUndo").IsEnabled&&Find<Button>(map,"TileMapRedo").IsEnabled,"Move was not one local undo.");
        Click(map,"TileMapRedo");await Until(()=>Find<Button>(map,"TileMapUndo").IsEnabled,"Move local redo unavailable.");
        Unchanged();
        Click(map,"TileMapSave");
        await Until(()=>!map.IsVisible&&UndoMenu.IsEnabled&&HasChanges,"Tile move did not publish one scene edit.");
        if(!SceneTileMap.Read(_currentScene).Cells.SequenceEqual(expected.Cells)||SceneTileMap.Read(_currentScene).CollisionLayer!=4||
            SceneTileMap.Read(_currentScene).CollisionMask!=0x53||!File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved))
            throw new Exception("Tile region move altered holes/layers/flags or wrote files early.");
        MoveHistory(false);Unchanged();MoveHistory(true);
        if(!await SaveCurrentAsync())throw new Exception("Moved tile map save failed.");
        await ShowProjectAsync(_currentProject!);
        if(!SceneTileMap.Read(_currentScene).Cells.SequenceEqual(expected.Cells)||
            !File.ReadAllBytes(Path.Combine(directory,asset)).SequenceEqual(imageBytes))
            throw new Exception("Moved map failed save/reopen.");
    }
}
