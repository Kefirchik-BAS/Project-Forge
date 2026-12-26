using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Authors a timer-driven light fade and ambient change; verifies source validation, graph inspector, actual runtime and scene copy.</summary>
    private async Task VerifyLightGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Граф освещения");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var pose = new ForgeTransform2D(10, 20, 0, 1, 1);
        var settings = new PointLight2D(160, 75, 0xFFE1AA, 20, 120);
        var source = SceneLighting2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
        { Id = Guid.NewGuid(), Name = "Фонарь", Enabled = true }, pose), settings);
        var plain = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Без света", Enabled = true },
            new ForgeTransform2D(30, 40, 0, 1, 1));
        scene = SceneLighting2D.WriteAmbient(scene with { Entities = [source, plain] }, 80);
        await _projectService.SaveSceneAsync(project, scene);
        var draft = SceneGraphDraft.Create("Свет", [], sceneEntities: ProjectService.GraphEntities(scene), sceneLights: ProjectService.GraphLights(scene));
        var variable = draft.AddVariable("Яркость", 0);
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var initial = draft.AddNode(GraphNodeTypes.SetLightIntensity, 240, 40);
        draft.SetProperties(initial, "", source.Id, 0);
        var ambient = draft.AddNode(GraphNodeTypes.SetAmbientLight, 480, 40);
        draft.SetProperties(ambient, "", null, 25);
        draft.Connect(start, "out", initial); draft.Connect(initial, "out", ambient); draft.Connect(ambient, "out", message);
        var timer = draft.AddNode(GraphNodeTypes.Timer, 0, 260);
        draft.SetProperties(timer, "", null, 1, repeat: true);
        var add = draft.AddNode(GraphNodeTypes.AddInt, 200, 260);
        draft.SetProperties(add, "", variable, 30);
        var fade = draft.AddNode(GraphNodeTypes.SetLightIntensity, 400, 260);
        draft.SetProperties(fade, "", source.Id, 0, operandVariable: variable);
        draft.Connect(timer, "out", add); draft.Connect(add, "out", fade); draft.Connect(fade, "out", end);
        var expected = draft.Document;
        try { draft.SetProperties(initial, "", plain.Id, 50); throw new Exception("Non-light graph target accepted"); }
        catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphVisualTargetInvalid")) { }
        try { draft.SetProperties(ambient, "", null, 101); throw new Exception("Invalid ambient accepted"); }
        catch (InvalidOperationException error) when (error.Message == EditorLocalization.Get("GraphLightPercentInvalid")) { }
        if (!ReferenceEquals(draft.Document, expected)) throw new Exception("Invalid light graph mutated draft");
        var asset = await ProjectService.SaveSceneGraphAsync(project, scene, expected, null);
        var graphSource = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        var bytes = File.ReadAllBytes(scene.SceneFilePath);
        var dialog = new GraphEditorWindow(project, scene, graphSource);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "FindGraphNodeText");
            search.Text = fade.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            ComboBox Operand() => dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "LightOperandInput");
            TextBox Percent() => dialog.GetVisualDescendants().OfType<TextBox>().Single(t => t.Name == "LightPercentInput");
            if (Operand().Items.Count != 2 || Operand().SelectedIndex != 1 || Percent().IsEnabled)
                throw new Exception("Light variable inspector");
            Operand().SelectedIndex = 0; Percent().Text = "55";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (Operand().SelectedIndex != 0 || Percent().Text != "55")
                throw new Exception("Light constant applied");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if (Operand().SelectedIndex != 1 || Percent().IsEnabled)
                throw new Exception("Light inspector undo");
            dialog.Close(false); await opened;
        }
        finally { if (dialog.IsVisible) dialog.Close(false); }
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Копия света");
        var copied = await ProjectService.LoadSceneGraphAsync(project, copy);
        var copiedLight = copy.Entities.Single(e => e.Name == source.Name);
        if (copied is null || copiedLight.Id == source.Id ||
            copied.Document.Nodes.Where(n => n.NodeTypeId == GraphNodeTypes.SetLightIntensity)
            .Any(n => SceneGraphDraft.ReadId(n, "entity_id") != copiedLight.Id) ||
            SceneLighting2D.Ambient(copy) != 80 || SceneLighting2D.Read(copiedLight) != settings) throw new Exception("Light graph scene remap");
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using (var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1,
            SceneMovementKeys.Default, graph: asset.Compiled, ambientLight: SceneLighting2D.Ambient(scene)))
        {
            world.SetPaused(true);
            var mask = new LightMap2D();
            var view = new Rect(-310, -180, 640, 400);
            int center = (LightMap2D.Height / 2 * LightMap2D.Width + LightMap2D.Width / 2) * 4 + 3;
            byte Alpha(int brightness)
            {
                var snapshot = world.CaptureSnapshot();
                var lights = world.CaptureLights(snapshot);
                if (world.AmbientLight != 25 || lights.Single().Settings != (settings with { Intensity = brightness }) ||
                    snapshot.Single(e => e.Id == source.Id).Transform != pose || world.InspectLogic()?.Error is not null)
                    throw new Exception("Light graph changed source or wrong intensity");
                return mask.Get(view, world.AmbientLight, lights)![center];
            }
            byte last = Alpha(0);
            foreach (int brightness in new[] { 30, 60, 90, 100, 100 })
            {
                world.Step(); byte next = Alpha(brightness);
                if (next > last) throw new Exception("Light graph fade did not brighten center");
                last = next;
            }
        }
        using (var fresh = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1,
            SceneMovementKeys.Default, ambientLight: SceneLighting2D.Ambient(scene)))
            if (fresh.AmbientLight != 80 || fresh.CaptureLights(fresh.CaptureSnapshot()).Single().Settings != settings)
                throw new Exception("Light graph override leaked outside world");
        if (!File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(bytes) ||
            (await ProjectService.ReadSceneGraphSourceAsync(project, scene))?.Digest != graphSource?.Digest)
            throw new Exception("Light graph modified authored source");
        Console.WriteLine("Light graph: bounded intensity/ambient, variable timer, inspector undo, copy remap, live mask and source isolation PASS");
        await VerifyLightConeGraphAsync(root);
    }

    /// <summary>Edits a cone graph in the real inspector, exercises live radial/directional switching and preserves source state.</summary>
    private async Task VerifyLightConeGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "Граф прожектора");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var pose = new ForgeTransform2D(10, 20, 90, 1, 1);
        var settings = new PointLight2D(160, 85, 0xFFE1AA, 20);
        var lamp = SceneLighting2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
        { Id = Guid.NewGuid(), Name = "Прожектор", Enabled = true }, pose), settings);
        var plain = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Без света", Enabled = true },
            new ForgeTransform2D(0, 0, 0, 1, 1));
        scene = SceneLighting2D.WriteAmbient(scene with { Entities = [lamp, plain] }, 0);
        await _projectService.SaveSceneAsync(project, scene);
        var draft = SceneGraphDraft.Create("Прожектор", [], sceneEntities: ProjectService.GraphEntities(scene), sceneLights: ProjectService.GraphLights(scene));
        var variable = draft.AddVariable("Угол", -100);
        Guid start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        Guid message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        Guid end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        Guid open = draft.AddNode(GraphNodeTypes.SetLightCone, 240, 40);
        if(SceneGraphDraft.ReadId(draft.Document.Nodes.Single(n=>n.Id==open), "entity_id") != lamp.Id ||
           SceneGraphDraft.ReadValue(draft.Document.Nodes.Single(n=>n.Id==open), "degrees") != "360")
            throw new Exception("Cone node default target or value");
        draft.SetProperties(open, "", lamp.Id, 90);
        draft.Connect(start, "out", open); draft.Connect(open, "out", message);
        Guid timer = draft.AddNode(GraphNodeTypes.Timer, 0, 260);
        draft.SetProperties(timer, "", null, 1, repeat: true);
        Guid add = draft.AddNode(GraphNodeTypes.AddInt, 200, 260);
        draft.SetProperties(add, "", variable, 140);
        Guid change = draft.AddNode(GraphNodeTypes.SetLightCone, 440, 260);
        draft.SetProperties(change, "", lamp.Id, 360, operandVariable: variable);
        draft.Connect(timer, "out", add); draft.Connect(add, "out", change); draft.Connect(change, "out", end);
        var document = draft.Document;
        try { draft.SetProperties(open, "", plain.Id, 90); throw new Exception("Cone accepted non-light"); }
        catch (InvalidOperationException e) when (e.Message == EditorLocalization.Get("GraphVisualTargetInvalid")) {}
        foreach(int bad in new[]{9,361})
        {
            try { draft.SetProperties(open, "", lamp.Id, bad); throw new Exception("Cone accepted invalid degree"); }
            catch(InvalidOperationException e) when(e.Message == EditorLocalization.Get("GraphLightConeInvalid")) {}
        }
        try { draft.SetProperties(change, "", lamp.Id, 90, operandVariable: Guid.NewGuid()); throw new Exception("Cone accepted missing variable"); }
        catch(InvalidOperationException e) when(e.Message == EditorLocalization.Get("GraphVariableInvalid")) {}
        if(!ReferenceEquals(draft.Document, document)) throw new Exception("Invalid cone mutated graph");
        var asset = await ProjectService.SaveSceneGraphAsync(project, scene, document, null);
        var graphSource = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
        var dialog = new GraphEditorWindow(project, scene, graphSource);
        var opened = dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key) => dialog.GetVisualDescendants().OfType<Button>().Single(b => b.Content?.ToString() == EditorLocalization.Get(key));
            var search = dialog.GetVisualDescendants().OfType<TextBox>().Single(b => b.Name == "FindGraphNodeText");
            search.Text = change.ToString("D"); await Task.Delay(100);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(100);
            ComboBox Operand() => dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="LightConeOperandInput");
            TextBox Degrees() => dialog.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="LightConeDegreesInput");
            if(Operand().Items.Count!=2 || Operand().SelectedIndex!=1 || Degrees().IsEnabled)
                throw new Exception("Cone inspector variable");
            Operand().SelectedIndex=0; Degrees().Text="9";
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            // Invalid input should not enter Undo history; then apply a legitimate constant.
            Degrees().Text="45"; Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if(Operand().SelectedIndex!=0 || Degrees().Text!="45")throw new Exception("Cone inspector constant");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
            if(Operand().SelectedIndex!=1 || Degrees().IsEnabled)throw new Exception("Cone inspector undo");
            dialog.Close(false); await opened;
        }
        finally { if(dialog.IsVisible)dialog.Close(false); }
        var copy = await _projectService.DuplicateSceneAsync(project, Path.GetFileName(scene.SceneFilePath), "Копия прожектора");
        var copied = await ProjectService.LoadSceneGraphAsync(project, copy);
        var copyLamp = copy.Entities.Single(e=>e.Name==lamp.Name);
        if(copied is null || copyLamp.Id==lamp.Id || SceneLighting2D.Read(copyLamp)!=settings ||
            copied.Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetLightCone).Count()!=2 ||
            copied.Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetLightCone).Any(n=>SceneGraphDraft.ReadId(n,"entity_id")!=copyLamp.Id))
            throw new Exception("Cone graph remap");
        byte[] source = File.ReadAllBytes(scene.SceneFilePath);
        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using(var world = EngineRuntimeService.StartScene(directory, scene.Entities, null, 1, SceneMovementKeys.Default,
            graph:asset.Compiled,ambientLight:0))
        {
            world.SetPaused(true);
            var view=new Rect(pose.PositionX-320,pose.PositionY-200,640,400);
            var map=new LightMap2D();
            byte Alpha(byte[] mask,int x,int y)=>mask[((50+y)*LightMap2D.Width+80+x)*4+3];
            byte[] Mask(int degrees)
            {
                var snapshot=world.CaptureSnapshot();
                var light=world.CaptureLights(snapshot).Single();
                if(light.Settings!=(settings with {ConeDegrees=degrees}) ||
                   light.RotationDegrees!=(degrees==360?0:90) ||
                   snapshot.Single(e=>e.Id==lamp.Id).Transform!=pose || world.InspectLogic()?.Error is not null)
                    throw new Exception("Cone graph altered other light fields, pose or failed");
                return map.Get(view,0,[light])!;
            }
            var directional=Mask(90);
            if(Alpha(directional,10,0)!=255 || Alpha(directional,0,10)>=200)
                throw new Exception("Cone graph actual directional mask");
            foreach(int value in new[]{40,180,320,360,360}) { world.Step(); _=Mask(value); }
            var radial=Mask(360);
            if(Alpha(radial,10,0)>=200 || Alpha(radial,10,0)!=Alpha(radial,0,10))
                throw new Exception("Cone graph actual radial mask");
        }
        using(var fresh=EngineRuntimeService.StartScene(directory,scene.Entities,null,1,SceneMovementKeys.Default,ambientLight:0))
            if(fresh.CaptureLights(fresh.CaptureSnapshot()).Single().Settings!=settings)
                throw new Exception("Cone world state leaked into fresh world");
        if(!source.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)) ||
            (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=graphSource?.Digest)
            throw new Exception("Cone graph changed authored source");
        Console.WriteLine("Light cone graph: strict target/degree checks, inspector, undo, clone remap, live mask switch and isolation PASS");
    }
}
