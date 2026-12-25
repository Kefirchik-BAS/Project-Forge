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
        var block=items.Single(p=>p.Body.HasValue);
        if(items.Length!=5 || items.Count(p=>p.Body.HasValue)!=1 || graph.Document.GraphId==otherGraph.Document.GraphId ||
           items.Select(p=>p.Id).Intersect(ScenePrimitives3D.Read(otherScene).Select(p=>p.Id)).Any() ||
           !ProjectService.GraphReferences3D(graph.Document).SetEquals([origin.Id,endpoint.Id,block.Id]) ||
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
            if(world.LogicStatus!=EditorLocalization.Get("Ray3DLabHit")||world.InspectLogic()?.Variables.Single().Value!=1||
                world.CaptureScene3D().Single(p=>p.Id==block.Id).Rgb!=0xDC845B)
                throw new Exception("3D lab expected intersection");
            void Key3D(PhysicalKey key,bool down)=>view.RaiseEvent(new KeyEventArgs {PhysicalKey=key,Key=Key.None,RoutedEvent=down?KeyDownEvent:KeyUpEvent});
            // The real Jolt collider stays in the query when its visual mesh is hidden.
            int shown=new SceneMeshBatch(world.CaptureScene3D()).Indices.Length;
            var poseBefore=world.CaptureScene3D().Single(p=>p.Id==block.Id);
            Key3D(PhysicalKey.H,true);world.Step();Key3D(PhysicalKey.H,false);world.Step();
            view.Render(world.CaptureSnapshot());
            var hidden=world.CaptureScene3D();
            var hiddenCube=hidden.Single(p=>p.Id==block.Id);
            if(hiddenCube!=(poseBefore with {RenderHidden=true}) ||
                world.LogicStatus!=EditorLocalization.Get("Ray3DLabHit") ||
                new SceneMeshBatch(hidden).Indices.Length!=shown-36 ||
                ScenePrimitives3D.Triangles(hidden).Any(t=>t.Id==block.Id) ||
                !world.TryQueryScene3DSegment(origin.Position,endpoint.Position,1,null,out var hit)||hit.Entity!=block.Id)
                throw new Exception("Hidden 3D mesh disabled collider or changed pose");
            Key3D(PhysicalKey.V,true);world.Step();Key3D(PhysicalKey.V,false);world.Step();
            view.Render(world.CaptureSnapshot());
            if(world.CaptureScene3D().Single(p=>p.Id==block.Id)!=poseBefore ||
                new SceneMeshBatch(world.CaptureScene3D()).Indices.Length!=shown)
                throw new Exception("3D mesh did not reappear");
            Key3D(PhysicalKey.W,true);
            for(int i=0;i<110;i++)world.Step();
            Key3D(PhysicalKey.W,false);
            world.Step();
            view.Render(world.CaptureSnapshot());
            if(world.CaptureScene3D().Single(p=>p.Id==endpoint.Id).Position.Z>=-4||
                world.LogicStatus!=EditorLocalization.Get("Ray3DLabMiss")||
                world.InspectLogic()?.Variables.Single().Value!=0||
                world.CaptureScene3D().Single(p=>p.Id==block.Id) != (block with {Rgb=0x68C69B}) ||
                view.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items.Single(p=>p.Id==block.Id).Rgb!=0x68C69B)
                throw new Exception("3D lab keyboard movement did not clear the segment");
            CaptureTestWindow(view,"3d-segment-lab-f5");
            Key3D(PhysicalKey.S,true);
            for(int i=0;i<110;i++)world.Step();
            Key3D(PhysicalKey.S,false);world.Step();
            if(world.LogicStatus!=EditorLocalization.Get("Ray3DLabHit")||world.InspectLogic()?.Variables.Single().Value!=1||
                world.CaptureScene3D().Single(p=>p.Id==block.Id).Rgb!=0xDC845B)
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
    /// <summary>Verify the last hidden mesh keeps the 3D view and camera, and the graph cannot alias a 2D object.</summary>
    private async Task VerifyVisible3DGraphAsync(DirectoryInfo root)
    {
        if(GraphEditorWindow.PaletteCategory(GraphNodeTypes.SetVisible3D)!=4)throw new Exception("3D visibility palette");
        var project=await _projectService.CreateAsync(root.FullName,"3D visibility");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var cube=new ScenePrimitive3D(Guid.NewGuid(),"Скрываемый куб",true,"cube",new(2,1,-1),Vector3.Zero,Vector3.One,0x88AACC);
        if(Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1")cube=cube with {Body=SceneBody3D.DefaultFor(cube)};
        var twoD=ForgeSceneTransform2D.Write(new ForgeSceneEntity {Id=cube.Id,Name="2D alias",Enabled=true},
            new ForgeTransform2D(0,0,0,1,1));
        scene=ScenePrimitives3D.Write(scene with {Entities=[twoD]},[cube]);
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create("Видимость 3D",[],sceneEntities:ProjectService.GraphEntities(scene),
            sceneObjects3D:ProjectService.GraphObjects3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        var hide=draft.AddNode(GraphNodeTypes.SetVisible3D,300,120);
        var repeat=draft.AddNode(GraphNodeTypes.Timer,30,320);
        var show=draft.AddNode(GraphNodeTypes.SetVisible3D,300,520);
        var showTimer=draft.AddNode(GraphNodeTypes.Timer,30,520);
        draft.SetProperties(hide,"",cube.Id,0,visible:false);
        draft.SetProperties(show,"",cube.Id,0,visible:true);
        draft.SetProperties(repeat,"",null,1);
        draft.SetProperties(showTimer,"",null,2);
        draft.Disconnect(start,"out");draft.Connect(start,"out",hide);draft.Connect(hide,"out",end);
        draft.Connect(repeat,"out",hide);draft.Connect(showTimer,"out",show);draft.Connect(show,"out",end);
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("3D visibility source");
        if(!ProjectService.GraphReferences3D(source.Document).SetEquals([cube.Id]))throw new Exception("3D visibility reference catalogue");
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            var search=dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText");
            search.Text=hide.ToString("D");await Task.Delay(60);Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            CheckBox Flag()=>dialog.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Visible3DFlagInput");
            var target=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Visible3DTargetInput");
            if(target.Items.Count!=1 || !target.SelectedItem!.ToString()!.Contains("Скрываемый куб")||Flag().IsChecked!=false)
                throw new Exception("3D visibility inspector namespace");
            Flag().IsChecked=true;Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Flag().IsChecked!=true)throw new Exception("3D visibility inspector apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Flag().IsChecked!=false)throw new Exception("3D visibility inspector undo");
        }
        finally{dialog.Close(false);await opened;}
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"3D visibility copy");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("3D visibility copy");
        if(!ProjectService.GraphReferences3D(copied.Document).SetEquals([ScenePrimitives3D.Read(copy).Single().Id]) ||
            ProjectService.GraphReferences3D(copied.Document).Contains(copy.Entities.Single().Id))
            throw new Exception("3D visibility used wrong UUID map");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        using var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube]);
        var hidden=world.CaptureScene3D();
        var mesh=new SceneMeshBatch(hidden);
        var originalMesh=new SceneMeshBatch([cube]);
        if(hidden.Single()!=(cube with {RenderHidden=true})||!mesh.IsEmpty||!mesh.HasGeometry||
            !mesh.Camera(640,480).Equals(originalMesh.Camera(640,480))||ScenePrimitives3D.Triangles(hidden).Any()||
            world.CaptureSnapshot().Count!=1)
            throw new Exception("3D visibility Start or camera/2D namespace");
        var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Default);
        try
        {
            preview.ShowPreparedScene3D(scene);preview.Show();
            world.SetPaused(true);world.Step();preview.Render(world.CaptureSnapshot());
            var canvas=preview.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
            if(!ReferenceEquals(hidden,world.CaptureScene3D())||!canvas.Items.Single().RenderHidden)
                throw new Exception("Hidden last object lost preview or identical command recreated snapshot");
            if(cube.Body.HasValue)
            {
                if(!world.TryQueryScene3DSegment(cube.Position-new Vector3(3,0,0),cube.Position+new Vector3(3,0,0),1,null,out var hit)||hit.Entity!=cube.Id)
                    throw new Exception("Hidden last collider not queryable");
                // Even with no visible triangles, the same software canvas still paints the collider wire.
                canvas.ShowBodies=true;
                canvas.Measure(new Size(640,480));canvas.Arrange(new Rect(0,0,640,480));Paint(canvas);
                if(canvas.VisibleBodySegments==0)throw new Exception("Hidden last collider did not draw diagnostics");
            }
            world.Step();preview.Render(world.CaptureSnapshot());
            if(!ReferenceEquals(canvas,preview.GetVisualDescendants().OfType<Scene3DCanvas>().Single())||
                world.CaptureScene3D().Single()!=cube||canvas.Items.Single().RenderHidden||
                !new SceneMeshBatch(world.CaptureScene3D()).Indices.SequenceEqual(originalMesh.Indices)||
                ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).Single()!=cube||
                (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source.Digest)
                throw new Exception("3D visibility restore or source isolation");
        }
        finally{preview.Close();}
        // Release the editor-owned Engine before opening the separate standalone session.
        world.Dispose();
        // The standalone game entry stages the world before Start, including the last hidden mesh.
        var game=RuntimePreviewWindow.OpenGame(project.ProjectFilePath,Path.Combine(root.FullName,"3D visibility saves"));
        try
        {
            game.Show();
            if(!game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items.Single().RenderHidden)
                throw new Exception("Standalone 3D visibility Start did not hide mesh");
        }
        finally{game.Close();}
        Console.WriteLine("3D visibility graph: authoring, hidden last mesh, camera, physics, idempotency, standalone and source isolation PASS");
    }

    /// <summary>Exercise independent 3D color action and constant/variable inspector, with or without Jolt.</summary>
    private async Task VerifyColor3DGraphAsync(DirectoryInfo root)
    {
        if(GraphEditorWindow.PaletteCategory(GraphNodeTypes.SetColor3D)!=4 ||
           GraphEditorWindow.PaletteCategory(GraphNodeTypes.BranchRay3D)!=3)
            throw new Exception("3D graph palette categories");
        var project=await _projectService.CreateAsync(root.FullName,"3D color");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var cube=new ScenePrimitive3D(Guid.NewGuid(),"Цветной куб",true,"cube",Vector3.Zero,Vector3.Zero,Vector3.One,0x88AACC);
        var twoD=ForgeSceneTransform2D.Write(new ForgeSceneEntity {Id=cube.Id,Name="2D alias",Enabled=true},
            new ForgeTransform2D(0,0,0,1,1));
        scene=ScenePrimitives3D.Write(scene with {Entities=[twoD]},[cube]);
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create("Цвет 3D",[],sceneEntities:ProjectService.GraphEntities(scene),
            sceneObjects3D:ProjectService.GraphObjects3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        var first=draft.AddNode(GraphNodeTypes.SetColor3D,300,120);
        var second=draft.AddNode(GraphNodeTypes.SetColor3D,300,320);
        var timer=draft.AddNode(GraphNodeTypes.Timer,30,320);
        var variable=draft.AddVariable("RGB",0x1000000);
        draft.SetProperties(first,"",cube.Id,0x123456);
        draft.SetProperties(second,"",cube.Id,0,operandVariable:variable);
        draft.SetProperties(timer,"",null,1);
        draft.Disconnect(start,"out");draft.Connect(start,"out",first);draft.Connect(first,"out",end);
        draft.Connect(timer,"out",second);draft.Connect(second,"out",end);
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(source is null || !ProjectService.GraphReferences3D(source.Document).SetEquals([cube.Id]))
            throw new Exception("3D color reference catalogue");
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            var search=dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText");
            search.Text=first.ToString("D");await Task.Delay(60);Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            ComboBox Choice(string name)=>dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name==name);
            TextBox Rgb()=>dialog.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="Color3DRgbInput");
            if(Choice("Color3DTargetInput").Items.Count!=1 || !Choice("Color3DTargetInput").SelectedItem!.ToString()!.Contains("Цветной куб") || Rgb().Text!="123456")
                throw new Exception("3D color inspector target/type");
            Rgb().Text="#998877";Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Rgb().Text!="998877")throw new Exception("3D color inspector constant");
            Choice("Color3DOperandInput").SelectedIndex=1;Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Rgb().IsEnabled || Choice("Color3DOperandInput").SelectedIndex!=1)throw new Exception("3D color variable inspector");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(!Rgb().IsEnabled || Rgb().Text!="998877")throw new Exception("3D color inspector undo");
        }
        finally{dialog.Close(false);await opened;}
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"3D color copy");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("3D color copy graph");
        if(!ProjectService.GraphReferences3D(copied.Document).SetEquals([ScenePrimitives3D.Read(copy).Single().Id]) ||
            ProjectService.GraphReferences3D(copied.Document).Contains(copy.Entities.Single().Id))
            throw new Exception("3D color copy used wrong UUID map");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        using var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube]);
        if(world.CaptureScene3D().Single()!=(cube with {Rgb=0x123456}))
            throw new Exception("3D color Start");
        var meshBefore=new SceneMeshBatch(world.CaptureScene3D());
        var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Default);
        try
        {
            preview.ShowPreparedScene3D(scene);preview.Show();
            world.SetPaused(true);world.Step();preview.Render(world.CaptureSnapshot());
            var meshAfter=new SceneMeshBatch(world.CaptureScene3D());
            if(world.CaptureScene3D().Single()!=(cube with {Rgb=0xFFFFFF}) ||
                preview.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items.Single().Rgb!=0xFFFFFF ||
                (world.CaptureSnapshot().Single().Presentation??SceneSpritePresentation.Default).TintRgb!=SceneSpritePresentation.Default.TintRgb ||
                !meshBefore.Indices.SequenceEqual(meshAfter.Indices) ||
                !meshBefore.Vertices.Select(v=>(v.X,v.Y,v.Z)).SequenceEqual(meshAfter.Vertices.Select(v=>(v.X,v.Y,v.Z))) ||
                meshBefore.Vertices.Select(v=>v.Rgba).SequenceEqual(meshAfter.Vertices.Select(v=>v.Rgba)) ||
                ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).Single()!=cube ||
                (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source.Digest)
                throw new Exception("3D variable color or source isolation");
        }
        finally{preview.Close();}
        Console.WriteLine("3D material graph: authoring, variable color, independent IDs, live preview and source isolation PASS");
    }

}
