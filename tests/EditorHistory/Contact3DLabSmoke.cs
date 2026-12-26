using System.Numerics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the last-step contact sample in actual F5 and exported standalone windows.</summary>
    private async Task VerifyContact3DLabAsync(DirectoryInfo root)
    {
        if(!ProjectTemplateChoice.Items.OfType<ComboBoxItem>().Any(item=>item.Name=="Template3DContactLabOption"))
            throw new Exception("Contact lab missing from start screen");
        var project=await _projectService.Create3DContactLabAsync(root.FullName,"Лаборатория контактов");
        var duplicate=await _projectService.Create3DContactLabAsync(root.FullName,"Вторая лаборатория контактов");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var duplicateScene=await _projectService.LoadMainSceneAsync(duplicate);
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Contact lab graph");
        var duplicateGraph=await ProjectService.LoadSceneGraphAsync(duplicate,duplicateScene)??throw new Exception("Contact lab copy graph");
        var items=ScenePrimitives3D.Read(scene);
        var mover=items.Single(p=>p.Body is {Motion:"dynamic"});
        var wall=items.Single(p=>p.Body is {Motion:"static"});
        if(items.Length!=4||items.Count(p=>p.Body.HasValue)!=2||graph.Document.GraphId==duplicateGraph.Document.GraphId||
            items.Select(p=>p.Id).Intersect(ScenePrimitives3D.Read(duplicateScene).Select(p=>p.Id)).Any()||
            !ProjectService.GraphContactReferences3D(graph.Document).SetEquals([wall.Id,mover.Id])||
            graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.BranchLastContact3D)!=1||
            !File.ReadAllText(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md")).Contains("ABI 1.21"))
            throw new Exception("Contact lab independent authoring");
        var priorProject=_currentProject;var priorScene=_currentScene;
        bool supported=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1"&&EngineRuntimeService.QueryNativeAbiMinor()>=21;
        try
        {
            _currentProject=project;_currentScene=scene;
            bool jolt=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
            try{StartRuntimeLevel(scene,[scene],null,new Dictionary<Guid,SceneGraphAsset>{{scene.SceneId,graph}});}
            catch(NotSupportedException e) when(!jolt&&e.Message==EditorLocalization.Get("Scene3DPhysicsUnavailable")){return;}
            await Task.Delay(150);
            var view=_runtimePreview??throw new Exception("Contact lab F5 window");
            var world=_runtimeService??throw new Exception("Contact lab F5 world");
            if(!supported)
            {
                if(world.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS")!=true)
                    throw new Exception("Unavailable contact lab treated as miss");
                return;
            }
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F7});
            if(!_runtimePaused)throw new Exception("Contact lab F7 did not pause");
            world.SetPreviewFocus(true);
            int Count()=>world.InspectLogic()!.Variables.Single(v=>v.Name==EditorLocalization.Get("Contact3DLabState")).Value;
            void ContactKey(PhysicalKey key,bool down)=>view.RaiseEvent(new KeyEventArgs{PhysicalKey=key,Key=Key.None,RoutedEvent=down?KeyDownEvent:KeyUpEvent});
            if(world.LogicStatus!=EditorLocalization.Get("Contact3DLabMiss")||Count()!=0)
                throw new Exception("Contact lab initially separated");
            ContactKey(PhysicalKey.D,true);
            for(int i=0;i<100&&Count()!=1;i++)world.Step();
            if(world.LogicStatus!=EditorLocalization.Get("Contact3DLabHit")||Count()!=1||
                world.CaptureScene3D().Single(p=>p.Id==wall.Id).Rgb!=0x68C69B||
                !world.TryQueryScene3DLastStepContacts(new ProjectForge.GameSdk.Scene3DObjectId(mover.Id),out var hits)||
                !hits.Select(h=>h.Value).SequenceEqual([wall.Id]))
                throw new Exception("Contact lab actual contact/HUD/tint");
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F8});
            var toggle=view.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Physics3DContactToggle");
            var body=view.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Physics3DContactBody");
            var canvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
            toggle.IsChecked=true;
            body.SelectedItem=body.Items.OfType<ComboBoxItem>().Single(i=>Equals(i.Tag,mover.Id));
            await Task.Delay(70);view.Render(world.CaptureSnapshot());Paint(canvas);
            if(canvas.ContactProbe is not { } probe||probe.Source!=mover.Id||!probe.Hits.SequenceEqual([wall.Id])||
                canvas.VisibleContactSegments==0)throw new Exception("Contact lab F8 solver outline");
            CaptureTestWindow(view,"3d-contact-lab-f5");
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F8});
            world.SetPreviewFocus(true);
            ContactKey(PhysicalKey.D,false);ContactKey(PhysicalKey.A,true);
            for(int i=0;i<45;i++)world.Step();
            ContactKey(PhysicalKey.A,false);for(int i=0;i<3;i++)world.Step();
            if(Count()!=0||world.LogicStatus!=EditorLocalization.Get("Contact3DLabMiss")||
                world.CaptureScene3D().Single(p=>p.Id==wall.Id).Rgb!=0xDC845B||
                !world.TryReadScene3DBody(new ProjectForge.GameSdk.Scene3DObjectId(mover.Id),out var stopped)||stopped.Velocity!=Vector3.Zero)
                throw new Exception("Contact lab separate again or release stop");
        }
        finally{StopRuntime();_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();}
        string package=Path.Combine(root.FullName,"3D contact lab fixture"),output=Path.Combine(root.FullName,"3D contact lab export");
        Directory.CreateDirectory(Path.Combine(package,"Engine"));Directory.CreateDirectory(Path.Combine(package,"Editor"));Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(package,"Project Forge.exe"),"fixture");
        File.WriteAllText(Path.Combine(package,"Engine","forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(package,"Engine","runtime-files.txt"),"");
        File.WriteAllText(Path.Combine(package,"jolt.txt"),"MIT test fixture");
        string exe=await ProjectService.ExportGameAsync(package,output,project,scene);
        var exported=await _projectService.OpenAsync(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"));
        var exportedScene=await _projectService.LoadMainSceneAsync(exported);
        var exportedGraph=await ProjectService.ReadSceneGraphSourceAsync(exported,exportedScene);
        if(exportedGraph?.Digest!=graph.Digest||!ScenePrimitives3D.Read(exportedScene).SequenceEqual(items)||
            (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=graph.Digest)
            throw new Exception("Contact lab export changed authored scene or graph");
        var game=RuntimePreviewWindow.OpenGame(exported.ProjectFilePath,Path.Combine(root.FullName,"3D contact saves"));
        try
        {
            game.Show();
            if(game.GetVisualDescendants().OfType<CheckBox>().Any(c=>c.Name=="Physics3DContactToggle"))
                throw new Exception("F8 contact controls leaked into standalone");
            for(int i=0;i<80&&!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==EditorLocalization.Get("Contact3DLabMiss"));i++)
                await Task.Delay(50);
            if(!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==EditorLocalization.Get("Contact3DLabMiss")))
                throw new Exception("Exported contact lab graph unavailable");
        }
        finally{game.Close();}
        Console.WriteLine("3D contact lab: editable independent projects, Jolt contact/HUD/tint, F8, release, exact export PASS");
    }
}
