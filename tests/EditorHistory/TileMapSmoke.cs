using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise signed chunks, atomic editing and real modal paint/erase/save before Adventure preview/export.</summary>
    private async Task VerifyTileMapAuthoringAsync(ForgeProjectManifest project)
    {
        const string tile = "Assets/Sprites/tile-only.png", alternate = "Assets/Sprites/beacon.png";
        var scene = _currentScene ?? throw new Exception("TileMap test scene missing");
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        File.Copy(Path.Combine(directory,"Assets/Sprites/crystal.png"), Path.Combine(directory,tile));
        RefreshSpriteAssets();

        static void Reject(Action action)
        {
            try { action(); throw new Exception("Invalid tile map accepted"); }
            catch (InvalidDataException) { }
        }
        var sparse = new SceneTileMap(32,[new(-17,-16,tile),new(-16,-16,alternate),new(0,0,tile),new(23,24,tile)]);
        if (SceneTileMap.ChunkOf(-17)!=-2||SceneTileMap.ChunkOf(-16)!=-1||SceneTileMap.ChunkOf(-1)!=-1||
            SceneTileMap.ChunkOf(0)!=0||SceneTileMap.ChunkOf(16)!=1||
            sparse.Visible(new Rect(-550,-530,20,30)).Single().X!=-17||
            sparse.Visible(new Rect(-100000,-100000,100,100)).Any()||
            sparse.Visible(new Rect(-1000,-1000,2000,2000)).Count()!=4)
            throw new Exception("Signed chunk or culling geometry");
        Reject(()=>new SceneTileMap(32,[new(0,0,tile),new(0,0,alternate)]));
        Reject(()=>new SceneTileMap(32,[new(313,0,tile)]));
        Reject(()=>new SceneTileMap(2,[]));
        Reject(()=>new SceneTileMap(32,[new(0,0,"Assets/Sprites/../bad.png")]));
        Reject(()=>SceneTileMap.Read(scene with { Settings = new() {
            [SceneTileMap.Key]=JsonSerializer.SerializeToElement(new { Version=2, CellSize=32, Cells=Array.Empty<TileCell>() }) } }));
        var draft = new TileMapDraft(sparse);
        Reject(()=>draft.Apply([(0,0),(400,0)],alternate,32));
        if(draft.At((0,0))!=tile||draft.Count!=4||draft.CanUndo) throw new Exception("Rejected stroke changed draft");
        draft.Apply([(0,0),(1,0)],alternate,32);
        draft.Apply([(0,0)],null,32);
        draft.Undo(false);draft.Undo(false);
        if(draft.At((0,0))!=tile||draft.At((1,0))!=null||draft.Count!=4) throw new Exception("Tile undo");
        draft.Undo(true);draft.Undo(true);
        if(draft.At((0,0))!=null||draft.At((1,0))!=alternate) throw new Exception("Tile redo");
        var full = new TileMapDraft(new SceneTileMap(8,Enumerable.Range(0,SceneTileMap.MaxCells)
            .Select(i=>new TileCell(i%128,i/128,tile))));
        Reject(()=>full.Apply([(0,0),(128,0)],alternate,8));
        if(full.At((0,0))!=tile||full.Count!=SceneTileMap.MaxCells) throw new Exception("Tile capacity was not atomic");

        // Exercise real pointer event handlers in both Avalonia Windows and Headless, with a coalesced drag.
        var dialog = new TileMapEditorWindow(SceneTileMap.Empty,directory,[tile,alternate],tile);
        var opened = dialog.ShowDialog<SceneTileMap?>(this);
        try
        {
            await Task.Delay(150);
            var surface = dialog.GetVisualDescendants().OfType<Control>().Single(c=>c.Name=="TileMapSurface");
            Button ButtonNamed(string name)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Name==name);
            Point Position(int x,int y)=>surface.TranslatePoint(new Point((x+0.5)*TileMapEditorWindow.PixelCell,
                (y+0.5)*TileMapEditorWindow.PixelCell),dialog) ?? throw new Exception("Tile surface layout");
            var pointer = new Pointer(42,PointerType.Mouse,true);
            void Stroke(int x,int y,int endX,int endY,bool erase)
            {
                var down = erase?PointerUpdateKind.RightButtonPressed:PointerUpdateKind.LeftButtonPressed;
                var up = erase?PointerUpdateKind.RightButtonReleased:PointerUpdateKind.LeftButtonReleased;
                var held = erase?RawInputModifiers.RightMouseButton:RawInputModifiers.LeftMouseButton;
                surface.RaiseEvent(new PointerPressedEventArgs(surface,pointer,dialog,Position(x,y),1,
                    new PointerPointProperties(held,down),KeyModifiers.None,1));
                surface.RaiseEvent(new PointerReleasedEventArgs(surface,pointer,dialog,Position(endX,endY),2,
                    new PointerPointProperties(RawInputModifiers.None,up),KeyModifiers.None,erase?MouseButton.Right:MouseButton.Left));
            }
            Stroke(10,8,12,8,false);
            Stroke(11,8,11,8,true);
            ButtonNamed("TileMapUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ButtonNamed("TileMapRedo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
            CaptureTestWindow(dialog,"tile-map-editor");
            ButtonNamed("TileMapSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||await opened is not {} result)
                throw new Exception("Tile dialog did not save");
            if(result.Cells.Count!=2||result.Cells.Any(c=>c.AssetPath!=tile||c.Y!=-1)||
                !result.Cells.Select(c=>c.X).SequenceEqual([-2,0]))
                throw new Exception("Tile painting, interpolation, eraser or history");
            PublishTileMap(scene,result);
            if(!HasChanges||!SceneCanvas.Children.OfType<TileMapCanvas>().Any()||
                !_currentScene!.Entities.SequenceEqual(scene.Entities))
                throw new Exception("Tiles were not rendered independently of ECS");
            MoveHistory(false);
            if(SceneTileMap.Read(_currentScene).Cells.Count!=0) throw new Exception("Scene tile undo");
            MoveHistory(true);
            if(!SceneTileMap.Read(_currentScene).Cells.SequenceEqual(result.Cells)) throw new Exception("Scene tile redo");
        }
        finally { if(dialog.IsVisible) dialog.Close(null); }
        var saved=await _projectService.LoadSceneAsync(project,Path.GetFileName(scene.SceneFilePath));
        if(SceneTileMap.Read(saved).Cells.Count!=0) throw new Exception("Tile draft modified the file");
        var rows=await _projectService.InspectSpriteAssetsAsync(project,_currentScene);
        if(!rows.Any(r=>r.AssetPath==tile&&r.Status==AssetAuditStatus.Used&&r.References.Any(x=>x.Contains("TileMap2D"))))
            throw new Exception("Tile-only resource missing in asset audit");
        var missing= new SceneTileMap(32,[new(0,0,"Assets/Sprites/nonexistent-tile.png")]).Write(_currentScene!);
        Reject(()=>SceneTileMap.ValidateAssets(directory,missing));
        if(!(await _projectService.InspectProjectAsync(project,missing)).Issues.Any(i=>i.Code=="PI_SPRITE_MISSING"&&i.Location.Contains("TileMap2D")))
            throw new Exception("Missing tile not diagnosed");
        Console.WriteLine("Sparse tile map: signed chunks, brush, atomic history, validation and resource audit PASS");
    }
}
