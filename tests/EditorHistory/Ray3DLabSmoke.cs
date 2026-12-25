using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Verify independent template creation, actual F5 input, live graph state and exact export.</summary>
    private async Task VerifyRay3DLabAsync(DirectoryInfo root)
    {
        if(ProjectTemplateChoice.Items.OfType<ComboBoxItem>().LastOrDefault()?.Name!="Template3DRayLabOption")
            throw new Exception("3D segment laboratory is missing from the start screen");
        var project=await _projectService.Create3DRayLabAsync(root.FullName,"Лаборатория отрезка");
        var other=await _projectService.Create3DRayLabAsync(root.FullName,"Лаборатория отрезка копия");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var otherScene=await _projectService.LoadMainSceneAsync(other);
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("3D lab graph");
        var otherGraph=await ProjectService.LoadSceneGraphAsync(other,otherScene)??throw new Exception("3D lab graph copy");
        var items=ScenePrimitives3D.Read(scene);
        var endpoint=items.Single(p=>p.ControlSpeed>0);
        var origin=items.Single(p=>p.Name==EditorLocalization.Get("Ray3DLabOrigin"));
        if(items.Length!=5 || items.Count(p=>p.Body.HasValue)!=1 || graph.Document.GraphId==otherGraph.Document.GraphId ||
           items.Select(p=>p.Id).Intersect(ScenePrimitives3D.Read(otherScene).Select(p=>p.Id)).Any() ||
           !ProjectService.GraphReferences3D(graph.Document).SetEquals([origin.Id,endpoint.Id]) ||
           !File.Exists(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md")))
            throw new Exception("3D lab independent template or reference catalogue");
        if(Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")!="1")return;
        var priorProject=_currentProject;var priorScene=_currentScene;
        try
        {
            _currentProject=project;_currentScene=scene;
            StartRuntimeLevel(scene,[scene],null,new Dictionary<Guid,SceneGraphAsset>{{scene.SceneId,graph}});
            await Task.Delay(150);
            var view=_runtimePreview??throw new Exception("3D lab F5 window");
            var world=_runtimeService??throw new Exception("3D lab F5 world");
            world.SetPaused(true);world.SetPreviewFocus(true);
            if(world.LogicStatus!=EditorLocalization.Get("Ray3DLabHit")||world.InspectLogic()?.Variables.Single().Value!=1)
                throw new Exception("3D lab expected intersection");
            void Key3D(PhysicalKey key,bool down)=>view.RaiseEvent(new KeyEventArgs {PhysicalKey=key,Key=Key.None,RoutedEvent=down?KeyDownEvent:KeyUpEvent});
            Key3D(PhysicalKey.W,true);
            for(int i=0;i<110;i++)world.Step();
            Key3D(PhysicalKey.W,false);
            world.Step();
            view.Render(world.CaptureSnapshot());
            if(world.CaptureScene3D().Single(p=>p.Id==endpoint.Id).Position.Z>=-4||
                world.LogicStatus!=EditorLocalization.Get("Ray3DLabMiss")||
                world.InspectLogic()?.Variables.Single().Value!=0)
                throw new Exception("3D lab keyboard movement did not clear the segment");
            CaptureTestWindow(view,"3d-segment-lab-f5");
            Key3D(PhysicalKey.S,true);
            for(int i=0;i<110;i++)world.Step();
            Key3D(PhysicalKey.S,false);world.Step();
            if(world.LogicStatus!=EditorLocalization.Get("Ray3DLabHit")||world.InspectLogic()?.Variables.Single().Value!=1)
                throw new Exception("3D lab returning to original axis");
        }
        finally{StopRuntime();_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();}
        string package=Path.Combine(root.FullName,"3D segment lab fixture"),output=Path.Combine(root.FullName,"3D segment lab export");
        Directory.CreateDirectory(Path.Combine(package,"Engine"));Directory.CreateDirectory(Path.Combine(package,"Editor"));Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(package,"Project Forge.exe"),"fixture");
        File.WriteAllText(Path.Combine(package,"Engine","forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(package,"Engine","runtime-files.txt"),"");
        File.WriteAllText(Path.Combine(package,"jolt.txt"),"MIT test fixture");
        string exe=await ProjectService.ExportGameAsync(package,output,project,scene);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data");
        var exported=await _projectService.OpenAsync(Path.Combine(data,"Project.forgeproj"));
        var exportedScene=await _projectService.LoadMainSceneAsync(exported);
        var exportedGraph=await ProjectService.ReadSceneGraphSourceAsync(exported,exportedScene);
        if(exportedGraph?.Digest!=graph.Digest || !ScenePrimitives3D.Read(exportedScene).SequenceEqual(items) ||
           (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=graph.Digest)
            throw new Exception("3D segment lab export changed the authored scene or graph");
        var game=RuntimePreviewWindow.OpenGame(exported.ProjectFilePath,Path.Combine(root.FullName,"3D segment lab saves"));
        try
        {
            game.Show();
            for(int i=0;i<80&&!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==EditorLocalization.Get("Ray3DLabHit"));i++)
                await Task.Delay(50);
            if(!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==EditorLocalization.Get("Ray3DLabHit")))
                throw new Exception("3D segment lab exported graph did not run");
        }
        finally{game.Close();}
        Console.WriteLine("3D segment lab: independent projects, keyboard movement, real graph state, F5 and standalone PASS");
    }
}
