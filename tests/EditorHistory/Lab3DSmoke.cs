using System.Numerics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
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
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset = ProjectMeshAssets.Prefix + "Crystal.obj";
        if (items.Length != 7 || items.Count(p => p.AssetPath == asset && p.AngularVelocity != Vector3.Zero) != 3 ||
            items.Select(p => p.Id).Intersect(ScenePrimitives3D.Read(other).Select(p => p.Id)).Any() ||
            project.ProjectId == independent.ProjectId || scene.SceneId == other.SceneId ||
            SceneCamera3D.Read(scene) is null || SceneHud.Read(scene).Texts.Length != 2 ||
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
        if (!ScenePrimitives3D.Read(cloneScene).SequenceEqual(items) ||
            !sourceMesh.SequenceEqual(File.ReadAllBytes(Path.Combine(cloneRoot, asset))) ||
            File.Exists(Path.Combine(cloneRoot, ProjectMeshAssets.Prefix + "Unused.obj")))
            throw new Exception("3D lab clone did not copy required mesh exclusively");
        var oldProject = _currentProject; var oldScene = _currentScene;
        _currentProject = project; _currentScene = scene;
        void Verify(RuntimePreviewWindow window)
        {
            var canvas = window.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
            if (canvas.Items.Length != 7 || canvas.Assets?[asset].Length != 8 ||
                !window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible && t.Text == scene.Name))
                throw new Exception("3D lab mesh or HUD is missing");
        }
        bool nativeSupportForExport=false;
        try
        {
            // The authored 3D and 2D UUID namespaces are intentionally independent.
            var crystal = items.First(p => p.AssetPath == asset);
            var overlay = new ForgeSceneEntity { Id=crystal.Id,Name="2D namespace",Enabled=true };
            var mixed = scene with { Entities=[overlay] };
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
                var original = runtime.CaptureScene3D();
                if (!ReferenceEquals(original,runtime.CaptureScene3D())) throw new Exception("Unchanged pose snapshot was rebuilt");
                var moved = crystal.Position + new Vector3(.75f,0,0);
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
                    if (pose.Position!=moved || Math.Abs(pose.Rotation.Y-.5f)>.001f || canvas.Items.Single(p=>p.Id==crystal.Id).Rotation!=pose.Rotation || canvas.Items.Single(p=>p.Id==crystal.Id).Position!=moved ||
                        original.Single(p=>p.Id==crystal.Id).Position!=crystal.Position ||
                        runtime.CaptureSnapshot().Single().Transform.PositionX!=0)
                        throw new Exception("Native 3D pose was not reflected in the software scene or affected 2D");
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
                if ((gameCrystal.Rotation!=items.First(p=>p.Id==gameCrystal.Id).Rotation)!=nativeSupportForExport)
                    throw new Exception("Standalone authored rotation or static fallback");
                CaptureTestWindow(game, "3d-laboratory-game");
            }
            finally { game.Close(); }
        }
        finally { _currentProject = oldProject; _currentScene = oldScene; ResetHistory(); RefreshHierarchy(); }
        if (!sourceScene.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
            !sourceMesh.SequenceEqual(File.ReadAllBytes(Path.Combine(directory, asset))))
            throw new Exception("3D lab testing changed original project");
        Console.WriteLine("3D laboratory: independent projects, native poses and fixed-step rotation or static fallback, F5 HUD, exact export and player PASS");
    }
}
