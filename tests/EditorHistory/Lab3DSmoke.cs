using Avalonia.Controls;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise standalone template creation, resource isolation, F5, native submission and exported player.</summary>
    private async Task VerifyLab3DAsync(DirectoryInfo root)
    {
        if (!Template3DLabOption.IsEnabled) throw new Exception("Built-in 3D lab should always be available");
        var project = await _projectService.Create3DLabAsync(root.FullName, "3D Laboratory");
        var independent = await _projectService.Create3DLabAsync(root.FullName, "3D Laboratory independent");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var other = await _projectService.LoadMainSceneAsync(independent);
        var items = ScenePrimitives3D.Read(scene);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        const string asset = ProjectMeshAssets.Prefix + "Crystal.obj";
        if (items.Length != 7 || items.Count(p => p.AssetPath == asset) != 3 ||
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
        try
        {
            StartPreview(directory, scene.Entities, false, runtimeScene: scene);
            try
            {
                await Task.Delay(180);
                var view = _runtimePreview!;
                Verify(view);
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
                CaptureTestWindow(game, "3d-laboratory-game");
            }
            finally { game.Close(); }
        }
        finally { _currentProject = oldProject; _currentScene = oldScene; ResetHistory(); RefreshHierarchy(); }
        if (!sourceScene.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
            !sourceMesh.SequenceEqual(File.ReadAllBytes(Path.Combine(directory, asset))))
            throw new Exception("3D lab testing changed original project");
        Console.WriteLine("3D laboratory: built-in independent projects, clone resource isolation, F5 HUD, exact export and player PASS");
    }
}
