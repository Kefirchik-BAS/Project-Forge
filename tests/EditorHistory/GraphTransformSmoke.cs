using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Edit absolute transforms in the real graph inspector and verify the live native pose and scene isolation.</summary>
    private async Task VerifyGraphTransformAsync(ForgeProjectManifest project, ForgeSceneManifest originalScene)
    {
        var scene = await _projectService.CreateSceneAsync(project, "Граф позы");
        var pose = new ForgeTransform2D(15, 25, 30, 2, 1.5);
        var actor = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id=Guid.NewGuid(), Name="Маяк" }, pose);
        var player = actor with { Id=Guid.NewGuid(), Name="Игрок" };
        var disabled = actor with { Id=Guid.NewGuid(), Name="Выключен", Enabled=false };
        var decorated = new SceneDecorBehaviour("rotate", 40, 0).Write(actor with { Id=Guid.NewGuid(), Name="Вращается C#" });
        var sourceBox=originalScene.Entities.First(e=>SceneBox2D.Read(e) is { Dynamic:false, IsTrigger:false, Moving:false });
        var collider=sourceBox with { Id=Guid.NewGuid(), ParentId=null, Name="Стена" };
        scene = new ScenePlayer(player.Id, 180).Write(scene with { Entities=[actor,player,disabled,decorated,collider] });
        await _projectService.SaveSceneAsync(project, scene);
        var ids = ProjectService.GraphTransformTargets(scene);
        if (!ids.SetEquals([actor.Id])) throw new Exception("Graph transform target authority");
        var draft=SceneGraphDraft.Create(scene.Name, [], sceneEntities:ProjectService.GraphEntities(scene), transformTargets:ids);
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var msg=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        var position=draft.AddNode(GraphNodeTypes.SetPosition2D,240,40);
        var rotation=draft.AddNode(GraphNodeTypes.SetRotation2D,480,40);
        draft.SetProperties(position,"",actor.Id,120,secondaryValue:-45);
        draft.SetProperties(rotation,"",actor.Id,90);
        draft.Connect(start,"out",position); draft.Connect(position,"out",rotation); draft.Connect(rotation,"out",msg);
        var timer=draft.AddNode(GraphNodeTypes.Timer,0,240);
        draft.SetProperties(timer,"",null,1,repeat:false);
        var reset=draft.AddNode(GraphNodeTypes.SetRotation2D,240,240);
        draft.SetProperties(reset,"",actor.Id,0);
        draft.Connect(timer,"out",reset); draft.Connect(reset,"out",end);
        var repeat=draft.AddNode(GraphNodeTypes.Timer,0,410);
        draft.SetProperties(repeat,"",null,2,repeat:true);
        var translate=draft.AddNode(GraphNodeTypes.Translate2D,240,410);
        draft.SetProperties(translate,"",actor.Id,5,secondaryValue:-3);
        var turn=draft.AddNode(GraphNodeTypes.Rotate2D,480,410);
        draft.SetProperties(turn,"",actor.Id,10);
        draft.Connect(repeat,"out",translate); draft.Connect(translate,"out",turn); draft.Connect(turn,"out",end);
        var boundary=draft.AddNode(GraphNodeTypes.Timer,0,580);
        draft.SetProperties(boundary,"",null,3,repeat:false);
        var edge=draft.AddNode(GraphNodeTypes.SetPosition2D,240,580);
        draft.SetProperties(edge,"",actor.Id,10000,secondaryValue:-10000);
        var full=draft.AddNode(GraphNodeTypes.SetRotation2D,480,580);
        draft.SetProperties(full,"",actor.Id,360);
        draft.Connect(boundary,"out",edge); draft.Connect(edge,"out",full); draft.Connect(full,"out",end);
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(130);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            async Task Select(Guid id)
            {
                dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText").Text=id.ToString("D");
                await Task.Delay(60);
                Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(70);
                if(dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="TransformTargetInput").Items.Count!=1)
                    throw new Exception("Transform inspector offered an ineligible target");
            }
            await Select(position);
            dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="TransformValueInput").Text="135";
            dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="TransformYInput").Text="-60";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Select(rotation);
            dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="TransformValueInput").Text="-90";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Select(turn);
            dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="TransformValueInput").Text="15";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            CaptureTestWindow(dialog,"graph-object-transform");
            Find("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(opened,Task.Delay(5000))!=opened || !await opened)
                throw new Exception("Graph transform inspector save");
        }
        finally { if(dialog.IsVisible) dialog.Close(false); }
        var saved=await ProjectService.LoadSceneGraphAsync(project,scene) ?? throw new Exception("Graph transform reload");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,player,180,SceneMovementKeys.Default,graph:saved.Compiled))
        {
            world.SetPaused(true);
            void Check(double angle, double x=135, double y=-60)
            {
                var snapshot=world.CaptureSnapshot().Single(e=>e.Id==actor.Id);
                var transform = snapshot.Transform;
                if(Math.Abs(transform.PositionX-x)>1e-8 || Math.Abs(transform.PositionY-y)>1e-8 ||
                    Math.Abs(transform.RotationDegrees-angle)>1e-8 || transform.ScaleX!=2 || transform.ScaleY!=1.5 || world.InspectLogic()?.Error is not null)
                    throw new Exception("Graph transform live pose or scale");
            }
            Check(-90); world.Step(); Check(0);
            world.Step(); Check(1.5,135.5,-60.3);
            world.Step(); Check(360,10000,-10000);
            world.Step(); Check(1.5,10000,-10000);
            world.Step(); world.Step(); Check(3,10000,-10000);
        }
        // A graph compiled without a scene catalog cannot bypass actual host pose ownership.
        foreach(var blocked in new[]{ player,disabled,decorated,collider })
        {
            var tampered=saved.Document with { Nodes=saved.Document.Nodes.Select(n=>n.Id==position
                ? n with { Properties=new(n.Properties) { ["entity_id"]=System.Text.Json.JsonSerializer.SerializeToElement(blocked.Id) } }
                : n).ToArray() };
            try { GraphCompiler.Compile(tampered, transformTargets:ids); throw new Exception("Ineligible target compiled"); }
            catch(GraphDiagnosticException error) when(error.Code=="GRAPH_REFERENCE") { }
            using var world=EngineRuntimeService.StartScene(directory,scene.Entities,player,180,SceneMovementKeys.Default,graph:GraphCompiler.Compile(tampered));
            if(world.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true ||
                world.CaptureSnapshot().Single(e=>e.Id==actor.Id).Transform!=pose)
                throw new Exception("Graph host accepted ineligible transform");
        }
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия графа позы");
        var duplicate=await ProjectService.LoadSceneGraphAsync(project,copy) ?? throw new Exception("Copied transform graph");
        var copyActor=copy.Entities.Single(e=>e.Name==actor.Name);
        if(copyActor.Id==actor.Id || duplicate.Document.Nodes.Where(n=>GraphNodeTypes.IsTransformCommand(n.NodeTypeId))
            .Any(n=>SceneGraphDraft.ReadId(n,"entity_id")!=copyActor.Id) || !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Transform graph scene remap or authoring pose changed");
        Console.WriteLine("Visual transform: real inspector, absolute and relative native pose, bounds, blocked targets, remap PASS");
    }
}
