using ProjectForge.GameUI;
using ProjectForge.VisualLogic;
using SkiaSharp;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Create an editable maze with four visual tile layers, optionally demonstrating autonomous collider-free route travel.</summary>
    private async Task BuildTileMapExampleAsync(ForgeProjectManifest project,bool routeLab=false)
    {
        var scene=await LoadMainSceneAsync(project);
        var originalRobot=scene.Entities.Single(e=>e.Id==ScenePlayer.Read(scene).Id);
        if(scene.Entities.Length!=4) throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string atlas="Assets/Sprites/TileMaze-Atlas.png";
        WriteMazeAtlas(directory,atlas);
        var size=new Avalonia.PixelSize(144,96);
        TileSourceRect Region(int index)=>TileSourceRect.FromGrid(size,3,2,index%3,index/3);
        var floorA=Region(0);var floorB=Region(1);var wall=Region(2);
        var marking=Region(3);var canopy=Region(4);var lamps=Region(5);
        var cells=new List<TileCell>();
        for(int y=-5;y<=5;y++)
        for(int x=-8;x<=8;x++)
        {
            bool solid=x==-8||x==8||y==-5||y==5||(x==0&&y!=-2&&y!=2)||(x==4&&y<=0);
            cells.Add(new TileCell(x,y,atlas,solid,Region:solid?wall:((x+y)&1)==0?floorA:floorB));
        }
        // The two openings are recognizable, traversable layered tiles; the canopy covers the robot at runtime.
        foreach(int opening in new[]{-2,2})
        {
            cells.Add(new TileCell(0,opening,atlas,Layer:1,Region:marking));
            cells.Add(new TileCell(0,opening,atlas,Layer:2,Region:canopy));
            cells.Add(new TileCell(0,opening,atlas,Layer:3,Region:lamps));
        }
        var robot=SceneBox2D.Write(ForgeSceneTransform2D.Write(originalRobot with { Name=EditorLocalization.Get("TileMazeRobot") },
            new ForgeTransform2D(-288,0,0,.65,.65)),new SceneBox2D(40,40));
        var exit=SceneBox2D.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity {Id=Guid.NewGuid(),Name=EditorLocalization.Get("TileMazeGoal"),Enabled=true},
            new ForgeTransform2D(288,0,0,.8,.8)),"Assets/Sprites/beacon.png"),
            new SceneBox2D(40,40,IsTrigger:true,TriggerAction:3));
        ForgeSceneEntity? courier=null;
        ForgeSceneEntity[] entities=[robot,exit];
        if(routeLab)
        {
            courier=new SceneDecorBehaviour("tile_route",240,0,6,2,2,true).Write(
                new SceneSpritePresentation(100,100,100,TintRgb:0x7DF2E6).Write(ForgeSceneSprite2D.Write(
                    ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=EditorLocalization.Get("RouteLabCourier"),Enabled=true},
                        new ForgeTransform2D(-288,96,0,.62,.62)),"Assets/Sprites/robot-01.png")));
            var destination=new SceneSpritePresentation(100,100,100,TintRgb:0xFFE090).Write(ForgeSceneSprite2D.Write(
                ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=EditorLocalization.Get("RouteLabDestination"),Enabled=true},
                    new ForgeTransform2D(288,96,0,.45,.45)),"Assets/Sprites/beacon.png"));
            entities=[robot,exit,courier,destination];
        }
        string sceneName=EditorLocalization.Get(routeLab?"RouteLabName":"TileMazeName");
        scene=new SceneTileMap(48,cells).Write(new ScenePlayer(robot.Id,180).Write(
            new SceneCamera(null,.85).Write(scene with { Name=sceneName,Entities=entities })));
        scene=SceneMovementKeys.Write(scene,"WASD");
        // A visible, editable navigation example: route length and reachability follow the player, never move it.
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:GraphEntities(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(message);
        var lengthVariable=draft.AddVariable(EditorLocalization.Get("TileMazeRouteLength"),-1);
        var reachableVariable=draft.AddVariable(EditorLocalization.Get("TileMazeReachable"),0);
        var length=draft.AddNode(GraphNodeTypes.ReadTileRouteLength2D,260,150);
        draft.SetProperties(length,"",robot.Id,8,otherEntity:exit.Id,secondaryOperandVariable:lengthVariable);
        var route=draft.AddNode(GraphNodeTypes.BranchTileRoute2D,500,150);
        draft.SetProperties(route,"",robot.Id,8,otherEntity:exit.Id);
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,250);
        draft.SetProperties(timer,"",null,6,repeat:true);
        var yes=draft.AddNode(GraphNodeTypes.SetInt,740,80);
        var no=draft.AddNode(GraphNodeTypes.SetInt,740,300);
        draft.SetProperties(yes,"",reachableVariable,1);draft.SetProperties(no,"",reachableVariable,0);
        draft.Connect(start,"out",length);draft.Connect(timer,"out",length);draft.Connect(length,"out",route);
        draft.Connect(route,"true",yes);draft.Connect(route,"false",no);
        draft.Connect(yes,"out",end);draft.Connect(no,"out",end);draft.Move(end,980,150);
        scene=SceneHud.Write(scene,new HudDocument { Version=1, Texts=[
            new HudText {Id=Guid.NewGuid(),Text=sceneName,Anchor=HudAnchor.TopLeft,
                OffsetX=14,OffsetY=10,Width=420,Height=38,FontSize=22,Color="#E4F6F5"},
            new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("TileMazeRouteLengthHud"),Anchor=HudAnchor.TopLeft,
                OffsetX=14,OffsetY=48,Width=420,Height=28,FontSize=18,Color="#85F4DB",
                Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=lengthVariable}},
            new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get("TileMazeReachableHud"),Anchor=HudAnchor.TopLeft,
                OffsetX=14,OffsetY=77,Width=420,Height=28,FontSize=18,Color="#85F4DB",
                Binding=new HudBinding{Source=HudValueSource.GraphInt,VariableId=reachableVariable}},
            new HudText {Id=Guid.NewGuid(),Text=EditorLocalization.Get(routeLab?"RouteLabHint":"TileMazeHint"),Anchor=HudAnchor.BottomLeft,
                OffsetX=14,OffsetY=10,Width=880,Height=40,FontSize=17,Color="#E4F6F5"}
        ]});
        await SaveSceneAsync(project,scene);
        await SaveSceneGraphAsync(project,scene,draft.Document,null);
        if(courier is not null)await CreatePrefabAsync(project,"RouteCourier",courier);
        await File.WriteAllTextAsync(Path.Combine(directory,"README.md"),"# "+scene.Name+"\n\n"+EditorLocalization.Get(routeLab?"RouteLabInstructions":"TileMazeInstructions")+"\n");
    }

    /// <summary>One original 3×2 atlas, generated directly in the new project without intermediate PNGs.</summary>
    private static void WriteMazeAtlas(string directory,string path)
    {
        using var bitmap=new SKBitmap(144,96,SKColorType.Rgba8888,SKAlphaType.Premul);
        using var canvas=new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);
        for(int i=0;i<6;i++)
        {
            canvas.Save();
            canvas.Translate(i%3*48,i/3*48);
            canvas.ClipRect(new SKRect(0,0,48,48));
            if(i<3) DrawMazeTile(canvas,i==2,i==1);
            else DrawMazeDecoration(canvas,i-2);
            canvas.Restore();
        }
        canvas.Flush();
        using var bytes=bitmap.Encode(SKEncodedImageFormat.Png,100)??throw new InvalidDataException("Tile atlas PNG encoding failed.");
        using var stream=new FileStream(Path.Combine(directory,path),FileMode.CreateNew,FileAccess.Write,FileShare.None);
        bytes.SaveTo(stream);
    }

    /// <summary>Draw one opaque floor or wall into the clipped atlas cell.</summary>
    private static void DrawMazeTile(SKCanvas canvas,bool solid,bool alternate)
    {
        using var paint=new SKPaint {IsAntialias=false};
        void Rect(float x,float y,float w,float h,SKColor color){paint.Color=color;canvas.DrawRect(x,y,w,h,paint);}
        Rect(0,0,48,48,solid?new SKColor(25,48,62):alternate?new SKColor(37,49,60):new SKColor(31,43,54));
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
    }

    /// <summary>Draw transparent lane and overhead detail within its original atlas cell.</summary>
    private static void DrawMazeDecoration(SKCanvas canvas,int layer)
    {
        using var paint=new SKPaint {IsAntialias=false};
        void Rect(float x,float y,float w,float h,SKColor color){paint.Color=color;canvas.DrawRect(x,y,w,h,paint);}
        if(layer==1)
        {
            // Floor lane stripes identify openings below the walking robot.
            for(int x=2;x<48;x+=12)
            {
                Rect(x,4,7,3,new SKColor(216,179,93));
                Rect(x,41,7,3,new SKColor(216,179,93));
            }
        }
        else if(layer==2)
        {
            // The girder is over the robot; leave most of the opening transparent.
            Rect(0,0,48,8,new SKColor(40,76,89));
            Rect(0,0,48,2,new SKColor(103,173,170));
            Rect(0,8,48,2,new SKColor(12,21,32,175));
        }
        else
        {
            Rect(4,3,7,3,new SKColor(125,236,191));
            Rect(37,3,7,3,new SKColor(125,236,191));
        }
    }
}
