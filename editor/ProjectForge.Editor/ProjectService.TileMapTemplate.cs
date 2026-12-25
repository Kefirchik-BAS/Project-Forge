using ProjectForge.GameUI;
using SkiaSharp;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Create an editable maze with a single scene-local tile layer and only two authored entities.</summary>
    private async Task BuildTileMapExampleAsync(ForgeProjectManifest project)
    {
        var scene=await LoadMainSceneAsync(project);
        var originalRobot=scene.Entities.Single(e=>e.Id==ScenePlayer.Read(scene).Id);
        if(scene.Entities.Length!=4) throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string floorA="Assets/Sprites/TileMaze-Floor-A.png",floorB="Assets/Sprites/TileMaze-Floor-B.png",
            wall="Assets/Sprites/TileMaze-Wall.png";
        WriteMazeTile(directory,floorA,false,false);
        WriteMazeTile(directory,floorB,false,true);
        WriteMazeTile(directory,wall,true,false);
        var cells=new List<TileCell>();
        for(int y=-5;y<=5;y++)
        for(int x=-8;x<=8;x++)
        {
            bool solid=x==-8||x==8||y==-5||y==5||(x==0&&y!=-2&&y!=2)||(x==4&&y<=0);
            cells.Add(new TileCell(x,y,solid?wall:((x+y)&1)==0?floorA:floorB,solid));
        }
        var robot=SceneBox2D.Write(ForgeSceneTransform2D.Write(originalRobot with { Name=EditorLocalization.Get("TileMazeRobot") },
            new ForgeTransform2D(-288,0,0,.65,.65)),new SceneBox2D(40,40));
        var exit=SceneBox2D.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity {Id=Guid.NewGuid(),Name=EditorLocalization.Get("TileMazeGoal"),Enabled=true},
            new ForgeTransform2D(288,0,0,.8,.8)),"Assets/Sprites/beacon.png"),
            new SceneBox2D(40,40,IsTrigger:true,TriggerAction:3));
        scene=new SceneTileMap(48,cells).Write(new ScenePlayer(robot.Id,180).Write(
            new SceneCamera(null,.85).Write(scene with { Name=EditorLocalization.Get("TileMazeName"),Entities=[robot,exit] })));
        scene=SceneMovementKeys.Write(scene,"WASD");
        scene=SceneHud.Write(scene,new HudDocument { Version=1, Texts=[
            new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("TileMazeName"),Anchor=HudAnchor.TopLeft,
                OffsetX=14,OffsetY=10,Width=420,Height=38,FontSize=22,Color="#E4F6F5"},
            new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("TileMazeHint"),Anchor=HudAnchor.BottomLeft,
                OffsetX=14,OffsetY=10,Width=880,Height=40,FontSize=17,Color="#E4F6F5"}
        ]});
        await SaveSceneAsync(project,scene);
        await File.WriteAllTextAsync(Path.Combine(directory,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get("TileMazeInstructions")+"\n");
    }

    /// <summary>Original simple geometric tiles generated only inside the new project.</summary>
    private static void WriteMazeTile(string directory,string path,bool solid,bool alternate)
    {
        using var bitmap=new SKBitmap(48,48,SKColorType.Rgba8888,SKAlphaType.Premul);
        using var canvas=new SKCanvas(bitmap);
        using var paint=new SKPaint {IsAntialias=false};
        canvas.Clear(solid?new SKColor(25,48,62):alternate?new SKColor(37,49,60):new SKColor(31,43,54));
        void Rect(float x,float y,float w,float h,SKColor color){paint.Color=color;canvas.DrawRect(x,y,w,h,paint);}
        if(solid)
        {
            Rect(1,1,46,6,new SKColor(80,169,166));Rect(1,7,46,37,new SKColor(53,92,102));
            Rect(5,11,38,28,new SKColor(35,64,78));Rect(0,44,48,4,new SKColor(15,27,42));
            Rect(5,14,2,20,new SKColor(91,138,143));Rect(41,14,2,20,new SKColor(91,138,143));
        }
        else
        {
            Rect(0,0,48,1,new SKColor(45,64,77));Rect(0,0,1,48,new SKColor(45,64,77));
            Rect(46,46,2,2,new SKColor(59,76,88));
        }
        canvas.Flush();
        using var bytes=bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("Tile PNG encoding failed.");
        using var stream=new FileStream(Path.Combine(directory,path),FileMode.CreateNew,FileAccess.Write,FileShare.None);
        bytes.SaveTo(stream);
    }
}
