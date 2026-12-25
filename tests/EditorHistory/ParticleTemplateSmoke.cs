using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.Gameplay;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Uses the bundled project template and real game preview, tests two live effects and a moving player trail.</summary>
    private async Task VerifyParticleExampleAsync(DirectoryInfo root)
    {
        string template = Path.GetFullPath("samples/2D-Demo");
        var originals = Directory.GetFiles(template, "*", SearchOption.AllDirectories).ToDictionary(path => path, File.ReadAllBytes);
        var project = await _projectService.CreateFromTemplateAsync(root.FullName, "Лаборатория частиц", template, particleExample: true);
        var scene = await _projectService.LoadMainSceneAsync(project);
        var graph = await ProjectService.LoadSceneGraphAsync(project, scene) ?? throw new Exception("Particle example graph missing");
        var player = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        var water = scene.Entities.Single(e => e.Name == EditorLocalization.Get("ParticleDemoWater"));
        var sparks = scene.Entities.Single(e => e.Name == EditorLocalization.Get("ParticleDemoSparks"));
        var burst = scene.Entities.Single(e => e.Name == EditorLocalization.Get("ParticleDemoBurst"));
        var hud = SceneHud.Read(scene);
        var active = graph.Document.Variables.Single(v => v.Name == EditorLocalization.Get("ParticleDemoActive")).Id;
        if (scene.Entities.Count(e => SceneParticleEmitter.Read(e).HasValue) != 4 ||
            SceneParticleEmitter.Read(water) is not { Rgb: 0x47DDEB, EndSize: 2, EndRgb: 0x266FA9, Shape: ParticleShape.Circle } || SceneParticleEmitter.Read(sparks) is not { Rgb: 0xFFB05A, EndSize: 1, EndRgb: 0xFF5733, Shape: ParticleShape.Diamond } ||
            SceneParticleEmitter.Read(burst) is not { Rate: 0, Shape: ParticleShape.Diamond } || hud.Buttons.Length != 3 || _projectService.ListPrefabFiles(project).Length < 3)
            throw new Exception("Particle template authored content");
        var graphSource = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        var burstNode = graph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.ParticleBurst);
        var editor = new GraphEditorWindow(project, scene, graphSource);
        var opened = editor.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => editor.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var category = editor.GetVisualDescendants().OfType<ComboBox>().Single(b => b.Name == "GraphPaletteCategory");
            var palette = editor.GetVisualDescendants().OfType<ComboBox>().Single(b => b.Name == "GraphPaletteType");
            var paletteSearch = editor.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "GraphPaletteSearch");
            if (palette.Items.Count != SceneGraphDraft.Types.Length || SceneGraphDraft.Types.Any(t => GraphEditorWindow.PaletteCategory(t) == 0))
                throw new Exception("Particle palette catalog incomplete");
            paletteSearch.Text = GraphNodeTypes.ParticleBurst;
            category.SelectedIndex = 4; await Task.Delay(60);
            if (palette.Items.Count != 1) throw new Exception("Particle action missing from object palette");
            category.SelectedIndex = 3; await Task.Delay(60);
            if (palette.Items.Count != 0) throw new Exception("Particle action assigned to physics palette");
            category.SelectedIndex = 0;
            paletteSearch.Text = ""; await Task.Delay(60);
            var search = editor.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "FindGraphNodeText");
            search.Text = burstNode.Id.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            TextBox CountBox() => editor.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "ParticleCountInput");
            if (CountBox().Text != "24") throw new Exception("Burst graph inspector count");
            CountBox().Text = "30";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (CountBox().Text != "30") throw new Exception("Burst graph inspector apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (CountBox().Text != "24") throw new Exception("Burst graph inspector undo");
            editor.Close(false); await opened;
        }
        finally { if (editor.IsVisible) editor.Close(false); }
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Копия всплеска");
        var copiedGraph = await ProjectService.LoadSceneGraphAsync(project, copy);
        var copiedBurst = copy.Entities.Single(e => e.Name == burst.Name);
        if (copiedBurst.Id == burst.Id || copiedGraph is null ||
            SceneGraphDraft.ReadId(copiedGraph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.ParticleBurst), "entity_id") != copiedBurst.Id)
            throw new Exception("Burst target did not remap in scene copy");
        byte[] source = File.ReadAllBytes(scene.SceneFilePath);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using var world = EngineRuntimeService.StartScene(directory, scene.Entities, player, ScenePlayer.Read(scene).Speed,
            SceneMovementKeys.Read(scene), graph: graph.Compiled, hud: hud);
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Read(scene));
        preview.Show();
        try
        {
            await Task.Delay(130);
            preview.SetPlaybackState(true);
            world.SetPreviewFocus(true);
            void Step(int count)
            {
                for (int tick = 0; tick < count; tick++) world.Step();
                preview.Render(world.CaptureSnapshot());
            }
            int Value() => world.InspectLogic()!.Variables.Single(v => v.Id == active).Value;
            int Active(Guid id) => world.CaptureParticles().Count(p => p.Emitter == id);
            Step(60);
            if (Value() != 1 || Active(water.Id) < 30 || Active(sparks.Id) < 25 || Active(player.Id) < 10 ||
                preview.GetVisualDescendants().OfType<ParticleCanvas>().Single().Count < 60)
                throw new Exception("Particle demo did not show all live effects");
            if (Active(burst.Id) != 0) throw new Exception("Burst-only source emitted spontaneously");
            if (!world.SetGraphKey("B", true)) throw new Exception("Particle burst key not bound");
            Step(1);
            world.SetGraphKey("B", false);
            if (Active(burst.Id) != 24 || world.CaptureParticles().Where(p => p.Emitter == burst.Id).Any(p => p.Rgba != 0xDD99FFFF))
                throw new Exception("Burst did not spawn at full alpha on the next tick");
            Step(24);
            if (world.CaptureParticles().Where(p => p.Emitter == burst.Id).Any(p => p.Size != 4 || p.Rgba != 0xEEB3B17F || p.Shape != ParticleShape.Diamond) || Active(burst.Id) != 24)
                throw new Exception("Burst appearance did not evolve on real fixed steps");
            await Task.Delay(120); // The fixed world stays paused while Avalonia lays out the new particle layer.
            CaptureTestWindow(preview, "particle-fountain-courtyard");
            Step(24);
            if (Active(burst.Id) != 0) throw new Exception("Burst did not expire");
            var burstButton = preview.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is Guid tag && tag == hud.Buttons[2].Id);
            burstButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Step(1);
            if (Active(burst.Id) != 24) throw new Exception("HUD burst did not emit");

            var before = world.CaptureSnapshot().Single(e => e.Id == player.Id).Transform;
            world.SetMovementKey(3, true);
            Step(15);
            world.SetMovementKey(3, false);
            var after = world.CaptureSnapshot().Single(e => e.Id == player.Id).Transform;
            var trail = world.CaptureParticles().Where(p => p.Emitter == player.Id).ToArray();
            if (after.PositionX <= before.PositionX || !trail.Any(p => p.X < after.PositionX - 10) ||
                !trail.Any(p => p.X > before.PositionX + 10)) throw new Exception("Moving player trail did not remain in world space");
            var stop = preview.GetVisualDescendants().OfType<Button>().Single(b => b.Tag is Guid tag && tag == hud.Buttons[1].Id);
            stop.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Step(1);
            if (Value() != 0 || Active(water.Id) == 0 || Active(sparks.Id) == 0) throw new Exception("Stopped emitters did not retain existing particles");
            Step(110);
            if (Active(water.Id) != 0 || Active(sparks.Id) != 0 || Active(player.Id) == 0)
                throw new Exception("Stopped fountains did not drain independently of trail");
            if (!world.SetGraphKey("F", true)) throw new Exception("Particle restart key not bound");
            Step(60);
            if (Value() != 1 || Active(water.Id) == 0 || Active(sparks.Id) == 0 || world.InspectLogic()?.Error is not null)
                throw new Exception("Particle graph restart");
            if (!preview.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsVisible &&
                t.Text == EditorLocalization.Get("ParticleDemoActive") + ": 1")) throw new Exception("Particle HUD status");
        }
        finally { preview.Close(); }
        if (!source.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
            (await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != graphSource?.Digest ||
            originals.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Particle demo modified template or authored source");
        Console.WriteLine("Particle courtyard: editable templates/prefabs, two fountains, moving trail, HUD stop/drain/key restart, burst graph inspector and activation, copy remap, source isolation PASS");
    }
}
