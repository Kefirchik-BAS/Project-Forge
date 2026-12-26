using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise standalone template creation, resource isolation, F5, native submission and exported player.</summary>
    private async Task VerifyLab3DAsync(DirectoryInfo root)
    {
        if (Marshal.SizeOf<ForgeAbiTransform3D>() != 80 ||
            Marshal.OffsetOf<ForgeAbiTransform3D>(nameof(ForgeAbiTransform3D.X)).ToInt32() != 8 ||
            Marshal.OffsetOf<ForgeAbiTransform3D>(nameof(ForgeAbiTransform3D.ScaleZ)).ToInt32() != 72)
            throw new Exception("Managed Transform3D ABI layout");
        if (!Template3DLabOption.IsEnabled) throw new Exception("Built-in 3D lab should always be available");
        var project = await _projectService.Create3DLabAsync(root.FullName, "3D Laboratory");
        var independent = await _projectService.Create3DLabAsync(root.FullName, "3D Laboratory independent");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var other = await _projectService.LoadMainSceneAsync(independent);
        var items = ScenePrimitives3D.Read(scene);
        var labLighting=new SceneLighting3D(.45f,.55f,-35,55);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset = ProjectMeshAssets.Prefix + "Crystal.obj";
        if (items.Length != 7 || items.Count(p => p.AssetPath == asset && p.AngularVelocity != Vector3.Zero) != 3 || items.Count(p=>p.ControlSpeed==2)!=1 ||
            items.Select(p => p.Id).Intersect(ScenePrimitives3D.Read(other).Select(p => p.Id)).Any() ||
            project.ProjectId == independent.ProjectId || scene.SceneId == other.SceneId ||
            SceneCamera3D.Read(scene)?.FollowId!=items.First(p=>p.ControlSpeed==2).Id || SceneHud.Read(scene).Texts.Length != 2 ||
            SceneLighting3D.Read(scene)!=labLighting||SceneLighting3D.Read(other)!=labLighting||
            scene.Entities.Length != 0 || !File.Exists(Path.Combine(directory, "README.md")) ||
            ProjectMeshAssets.Read(directory, asset).Length != 8)
            throw new Exception("3D lab template content or independent identities");
        byte[] sourceScene = File.ReadAllBytes(scene.SceneFilePath);
        byte[] sourceMesh = File.ReadAllBytes(Path.Combine(directory, asset));
        // Existing template-copy workflow must now also copy referenced OBJ bytes, not the unused library.
        string unused = Path.Combine(directory, ProjectMeshAssets.Prefix + "Unused.obj");
        File.WriteAllBytes(unused, sourceMesh);
        var copy = await _projectService.CreateFromTemplateAsync(root.FullName, "3D Laboratory clone", directory);
        string cloneRoot = Path.GetDirectoryName(copy.ProjectFilePath)!;
        var cloneScene = await _projectService.LoadMainSceneAsync(copy);
        if (!ScenePrimitives3D.Read(cloneScene).SequenceEqual(items) || SceneLighting3D.Read(cloneScene)!=labLighting ||
            !sourceMesh.SequenceEqual(File.ReadAllBytes(Path.Combine(cloneRoot, asset))) ||
            File.Exists(Path.Combine(cloneRoot, ProjectMeshAssets.Prefix + "Unused.obj")))
            throw new Exception("3D lab clone did not copy required mesh exclusively");
        var oldProject = _currentProject; var oldScene = _currentScene;
        _currentProject = project; _currentScene = scene;
        void Verify(RuntimePreviewWindow window)
        {
            var canvas = window.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
            if (canvas.Items.Length != 7 || canvas.Assets?[asset].Length != 8 || canvas.Lighting!=labLighting ||
                !window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text == scene.Name))
                throw new Exception("3D lab mesh or HUD is missing");
        }
        bool nativeSupportForExport=false;
        try
        {
            // The authored 3D and 2D UUID namespaces are intentionally independent.
            var crystal = items.First(p => p.AssetPath == asset);
            var overlay = new ForgeSceneEntity { Id=crystal.Id,Name="2D namespace",Enabled=true };
            var mixed = SceneMovementKeys.Write(scene with { Entities=[overlay] },"IJKL");
            StartPreview(directory, mixed.Entities, false, runtimeScene: mixed);
            try
            {
                await Task.Delay(180);
                var view = _runtimePreview!;
                Verify(view);
                var runtime = _runtimeService!;
                bool native = runtime.SupportsNativeScene3D;
                nativeSupportForExport = native;
                if (runtime.NativeScene3DCount != (native ? 7 : 0) || runtime.CaptureSnapshot().Count != 1)
                    throw new Exception("Native 3D World or independent 2D UUID scope");
                // Explicitly advance a native tick so slow CI hosts need not deliver a timer tick before this assertion.
                if(native){runtime.Update(1.0/60);view.Render(runtime.CaptureSnapshot());}
                var original = runtime.CaptureScene3D();
                if (!ReferenceEquals(original,runtime.CaptureScene3D())) throw new Exception("Unchanged pose snapshot was rebuilt");
                var moved = crystal.Position + new Vector3(.75f,0,0);
                if (runtime.HasScene3DMovement!=native || native && runtime.MovementKeys!="IJKL")
                    throw new Exception("3D movement setup and scene-local bindings");
                if (native && original.Single(p=>p.Id==crystal.Id).Rotation==crystal.Rotation)
                    throw new Exception("F5 author rotation did not advance");
                if (!native && !original.SequenceEqual(items))
                    throw new Exception("Older ABI must not simulate rotation");
                if (native)
                {
                    runtime.SetPaused(true);
                    if (runtime.TrySetScene3DPose(crystal.Id,moved,crystal.Rotation,Vector3.Zero) ||
                        runtime.TrySetScene3DPose(Guid.NewGuid(),moved,crystal.Rotation,crystal.Scale) ||
                        !runtime.TrySetScene3DPose(crystal.Id,moved,crystal.Rotation,crystal.Scale))
                        throw new Exception("Runtime Transform3D validation");
                    var wrapped = new Vector3(0,359.75f,0);
                    if (!runtime.TrySetScene3DPose(crystal.Id,moved,wrapped,crystal.Scale))
                        throw new Exception("Set near angular wrap");
                    var paused=runtime.CaptureScene3D();
                    try
                    {
                        runtime.Update(1.0/60);
                        throw new Exception("Paused World accepted frame update");
                    }
                    catch(InvalidOperationException ex) when(ex.Message.Contains("Forge_UpdateWorld")) { }
                    if(!ReferenceEquals(paused,runtime.CaptureScene3D()))
                        throw new Exception("Paused runtime changed rotation");
                    runtime.Step();
                    view.Render(runtime.CaptureSnapshot());
                    var pose=runtime.CaptureScene3D().Single(p=>p.Id==crystal.Id);
                    var canvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
                    if (canvas.Camera!=SceneCamera3D.Read(scene)!.Value.FollowDisplacement(moved-crystal.Position) || pose.Position!=moved || Math.Abs(pose.Rotation.Y-.5f)>.001f || canvas.Items.Single(p=>p.Id==crystal.Id).Rotation!=pose.Rotation || canvas.Items.Single(p=>p.Id==crystal.Id).Position!=moved ||
                        original.Single(p=>p.Id==crystal.Id).Position!=crystal.Position ||
                        runtime.CaptureSnapshot().Single().Transform.PositionX!=0)
                        throw new Exception("Native 3D pose was not reflected in the software scene or affected 2D");
                    // Actual F5 keyboard route, remapped physical letters and normalized diagonal.
                    runtime.SetPreviewFocus(true);
                    void Key3D(PhysicalKey key,bool down)=>view.RaiseEvent(new KeyEventArgs {PhysicalKey=key,Key=key==PhysicalKey.ArrowRight?Key.Right:Key.None,RoutedEvent=down?KeyDownEvent:KeyUpEvent});
                    Key3D(PhysicalKey.I,true);Key3D(PhysicalKey.L,true);
                    runtime.Step();
                    var diagonal=runtime.CaptureScene3D().Single(p=>p.Id==crystal.Id).Position-moved;
                    if(diagonal.X<=0||diagonal.Z>=0||diagonal.Y!=0||Math.Abs(diagonal.Length()-2f/60)>.0001f)
                        throw new Exception("3D remapped diagonal movement");
                    Key3D(PhysicalKey.I,false);Key3D(PhysicalKey.L,false);
                    runtime.Step();
                    var stopped=runtime.CaptureScene3D().Single(p=>p.Id==crystal.Id).Position;
                    Key3D(PhysicalKey.ArrowRight,true);
                    runtime.Step();
                    var arrow=runtime.CaptureScene3D().Single(p=>p.Id==crystal.Id).Position;
                    if(Math.Abs(arrow.X-stopped.X-2f/60)>.0001f||arrow.Z!=stopped.Z)
                        throw new Exception("3D permanent arrow movement");
                    runtime.SetPreviewFocus(false);runtime.Step();
                    if(runtime.CaptureScene3D().Single(p=>p.Id==crystal.Id).Position!=arrow)
                        throw new Exception("3D focus loss did not clear movement");
                    runtime.SetPreviewFocus(true);
                    if (!runtime.TrySetScene3DPose(crystal.Id,crystal.Position,crystal.Rotation,crystal.Scale))
                        throw new Exception("Restore runtime 3D pose for screenshot");
                    runtime.SetPaused(false);
                    runtime.Update(1.0/60);
                    view.Render(runtime.CaptureSnapshot());
                }
                else if(runtime.TrySetScene3DPose(crystal.Id,moved,crystal.Rotation,crystal.Scale))
                    throw new Exception("Old ABI must preserve static fallback");
                CaptureTestWindow(view, "3d-laboratory-f5");
                if (Environment.GetEnvironmentVariable("FORGE_TEST_NATIVE_PREVIEW") == "1")
                {
                    view.ToggleNativePreview(); await Task.Delay(1300);
                    if (!view.IsNativeRendererVisible || view.SubmittedMeshIndices != 186)
                        throw new Exception("3D laboratory native mesh count");
                    CaptureTestWindow(view, "3d-laboratory-gpu");
                }
            }
            finally { StopRuntime(); }
            string fixture = Path.Combine(root.FullName, "3D lab runtime fixture");
            string output = Path.Combine(root.FullName, "3D lab export");
            Directory.CreateDirectory(Path.Combine(fixture, "Engine"));
            Directory.CreateDirectory(Path.Combine(fixture, "Editor"));
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(fixture, "Project Forge.exe"), "fixture");
            File.WriteAllText(Path.Combine(fixture, "Engine", "forge_abi.dll"), "fixture");
            File.WriteAllText(Path.Combine(fixture, "Engine", "runtime-files.txt"), "");
            string exe = await ProjectService.ExportGameAsync(fixture, output, project, scene);
            string data = Path.Combine(Path.GetDirectoryName(exe)!, "Data");
            if (!sourceMesh.SequenceEqual(File.ReadAllBytes(Path.Combine(data, asset))) ||
                File.Exists(Path.Combine(data, ProjectMeshAssets.Prefix + "Unused.obj")))
                throw new Exception("3D laboratory export did not select mesh");
            var game = RuntimePreviewWindow.OpenGame(Path.Combine(data, "Project.forgeproj"), Path.Combine(root.FullName, "Lab3D Saves"));
            try
            {
                game.Show();
                for (int i = 0; i < 80 && !game.GetVisualDescendants().OfType<Scene3DCanvas>().Any(); i++) await Task.Delay(50);
                await Task.Delay(100);
                Verify(game);
                if (game.NativeScene3DCount != (nativeSupportForExport ? 7 : 0))
                    throw new Exception("Exported game did not initialize native 3D objects");
                var gameCrystal=game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items.First(p=>p.AssetPath==asset);
                // Renderer/timer startup can be delayed on loaded CI hosts. Wait for a real standalone frame.
                for(int i=0;nativeSupportForExport && gameCrystal.Rotation==items.First(p=>p.Id==gameCrystal.Id).Rotation && i<40;i++)
                {
                    await Task.Delay(50);
                    gameCrystal=game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items.First(p=>p.AssetPath==asset);
                }
                if ((gameCrystal.Rotation!=items.First(p=>p.Id==gameCrystal.Id).Rotation)!=nativeSupportForExport)
                    throw new Exception("Standalone authored rotation or static fallback");
                game.RaiseEvent(new KeyEventArgs {RoutedEvent=KeyDownEvent,PhysicalKey=PhysicalKey.D});
                for(int i=0;i<20;i++)
                {
                    await Task.Delay(50);
                    if(!nativeSupportForExport || game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items.First(p=>p.Id==gameCrystal.Id).Position.X>gameCrystal.Position.X)break;
                }
                game.RaiseEvent(new KeyEventArgs {RoutedEvent=KeyUpEvent,PhysicalKey=PhysicalKey.D});
                var afterMove=game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items.First(p=>p.Id==gameCrystal.Id);
                if (game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Camera!=SceneCamera3D.Read(scene)!.Value.FollowDisplacement(afterMove.Position-items.First(p=>p.Id==gameCrystal.Id).Position) ||
                    (nativeSupportForExport ? afterMove.Position.X<=gameCrystal.Position.X || afterMove.Position.Z!=gameCrystal.Position.Z : afterMove.Position!=gameCrystal.Position))
                    throw new Exception("Exported game movement or static fallback");
                CaptureTestWindow(game, "3d-laboratory-game");
            }
            finally { game.Close(); }
        }
        finally { _currentProject = oldProject; _currentScene = oldScene; ResetHistory(); RefreshHierarchy(); }
        if (!sourceScene.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
            !sourceMesh.SequenceEqual(File.ReadAllBytes(Path.Combine(directory, asset))))
            throw new Exception("3D lab testing changed original project");
        Console.WriteLine("3D laboratory: independent projects, native poses and fixed-step rotation and movement or static fallback, F5 HUD, exact export and player PASS");
    }
    /// <summary>Create, simulate and export the complete editable 3D graph-motion template without a solver.</summary>
    private static async Task VerifyGraphDecor3DAsync()
    {
        string root=Path.Combine(Path.GetTempPath(),"forge-graph-decor3d-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var service=new ProjectService();
            var project=await service.Create3DGraphDecorAsync(root,"Живой декор 3D");
            var independent=await service.Create3DGraphDecorAsync(root,"Another 3D decor");
            var scene=await service.LoadMainSceneAsync(project);
            var other=await service.LoadMainSceneAsync(independent);
            var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("3D decor graph");
            var otherGraph=await ProjectService.LoadSceneGraphAsync(independent,other)??throw new Exception("3D decor independent graph");
            var items=ScenePrimitives3D.Read(scene);
            var slider=items.Single(p=>p.Name==EditorLocalization.Get("GraphDecor3DSlider"));
            var spinner=items.Single(p=>p.Name==EditorLocalization.Get("GraphDecor3DSpinner"));
            var hud=SceneHud.Read(scene);
            var phase=hud.Texts.Single(t=>t.Text.StartsWith(EditorLocalization.Get("GraphDecorPhase"))).Binding!;
            var measured=hud.Texts.Single(t=>t.Text.StartsWith(EditorLocalization.Get("GraphDecor3DMeasured"))).Binding!;
            var yaw=hud.Texts.Single(t=>t.Text.StartsWith(EditorLocalization.Get("GraphDecor3DYaw"))).Binding!;
            var scale=hud.Texts.Single(t=>t.Text.StartsWith(EditorLocalization.Get("GraphDecor3DScale"))).Binding!;
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            byte[] original=File.ReadAllBytes(scene.SceneFilePath);
            if(items.Length!=7||items.Any(p=>p.Body.HasValue||p.ControlSpeed!=0||p.AssetPath is not null)||
                items.Select(p=>p.Id).Intersect(ScenePrimitives3D.Read(other).Select(p=>p.Id)).Any()||
                graph.Document.GraphId==otherGraph.Document.GraphId||hud.Buttons.Length!=1||hud.Texts.Length!=6||
                !ProjectService.GraphPositionReferences3D(graph.Document).SetEquals([slider.Id,spinner.Id])||
                !ProjectService.GraphReferences3D(graph.Document).SetEquals([slider.Id,spinner.Id])||scene.Entities.Length!=0||
                !File.Exists(Path.Combine(directory,"README.md")))
                throw new Exception("3D decor template identity, graph or HUD");
            using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:graph.Compiled,hud:hud,scene3D:items,camera3D:SceneCamera3D.Read(scene)))
            {
                if(!world.SupportsNativeScene3D)return;
                world.SetPaused(true);world.SetPreviewFocus(true);
                ScenePrimitive3D Slider()=>world.CaptureScene3D().Single(p=>p.Id==slider.Id);
                void Run(int steps){for(int i=0;i<steps;i++)world.Step();}
                void Position(float x,int expectedPhase,int before,int size,int beforeSize)
                {
                    var turning=world.CaptureScene3D().Single(p=>p.Id==spinner.Id);
                    int liveYaw=(int)Math.Round((double)turning.Rotation.Y,MidpointRounding.AwayFromZero);
                    if(Vector3.Distance(Slider().Position,new(x,1.3f,0))>1e-4f||
                        Slider().Scale!=slider.Scale||turning.Scale!=new Vector3(size/100f,1.1f,size/100f)||
                        world.ReadHudValue(phase)!=expectedPhase||world.ReadHudValue(measured)!=before||
                        world.ReadHudValue(scale)!=beforeSize||world.ReadHudValue(yaw)!=liveYaw||world.InspectLogic()?.Error is not null)
                        throw new Exception("3D decor live position, pulse or HUD mismatch");
                }
                Position(-2.4f,0,-24,70,70);Run(144);Position(2.4f,48,23,118,117);
                if(Slider().Rotation==slider.Rotation||world.CaptureScene3D().Single(p=>p.Id==spinner.Id).Rotation==spinner.Rotation)
                    throw new Exception("3D decor graph replaced independent rotation");
                Run(144);Position(-2.4f,0,-23,70,71);Run(15);Position(-1.9f,5,-20,75,74);
                if(!world.SetGraphKey("R",true))throw new Exception("3D decor reset key");Run(1);
                Position(-2.4f,0,-24,70,70);world.SetGraphKey("R",false);Run(2);Position(-2.3f,1,-24,71,70);
                if(!world.QueueHudClick(hud.Buttons.Single().Id))throw new Exception("3D decor reset button");Run(1);
                Position(-2.4f,0,-24,70,70);
            }
            string package=Path.Combine(root,"fixture"),output=Path.Combine(root,"export");
            Directory.CreateDirectory(Path.Combine(package,"Engine"));Directory.CreateDirectory(Path.Combine(package,"Editor"));Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(package,"Project Forge.exe"),"fixture");
            File.WriteAllText(Path.Combine(package,"Engine","forge_abi.dll"),"fixture");
            File.WriteAllText(Path.Combine(package,"Engine","runtime-files.txt"),"");
            string exe=await ProjectService.ExportGameAsync(package,output,project,scene);
            string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data");
            var exported=await service.OpenAsync(Path.Combine(data,"Project.forgeproj"));
            var exportedScene=await service.LoadMainSceneAsync(exported);
            var exportedGraph=await ProjectService.LoadSceneGraphAsync(exported,exportedScene);
            if(exportedGraph?.Digest!=graph.Digest||!ScenePrimitives3D.Read(exportedScene).SequenceEqual(items))
                throw new Exception("3D decor exact export");
            var game=RuntimePreviewWindow.OpenGame(exported.ProjectFilePath,Path.Combine(root,"saves"));
            try
            {
                game.Show();
                for(int i=0;i<80;i++)
                {
                    await Task.Delay(50);
                    var canvas=game.GetVisualDescendants().OfType<Scene3DCanvas>().SingleOrDefault();
                    if(canvas is not null&&canvas.Items.Any(p=>p.Id==slider.Id&&p.Position.X>slider.Position.X+.1f))break;
                }
                var renderedItems=game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items;
                var rendered=renderedItems.Single(p=>p.Id==slider.Id);
                var renderedSpinner=renderedItems.Single(p=>p.Id==spinner.Id);
                if(rendered.Position.X<=slider.Position.X+.1f||rendered.Position.Y!=slider.Position.Y||
                    renderedSpinner.Scale.X<=spinner.Scale.X||renderedSpinner.Scale.Y!=spinner.Scale.Y||
                    !game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==scene.Name))
                    throw new Exception("Exported 3D decor did not animate and show HUD");
            }
            finally{game.Close();}
            if(!original.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=graph.Digest)
                throw new Exception("3D decor changed authoring files");
            Console.WriteLine("3D graph decoration: complete motion/scale cycle, independent rotation, four live HUD counters, R/button reset and standalone export PASS.");
        }
        finally{Directory.Delete(root,true);}
    }

}
