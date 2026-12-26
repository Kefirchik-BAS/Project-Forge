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
        if(!ProjectTemplateChoice.Items.OfType<ComboBoxItem>().Any(item=>item.Name=="Template3DRayLabOption"))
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
    /// <summary>Test all three graph vector axes, dynamic catalogue, inspector, copy, native dispatch and source isolation.</summary>
    private async Task VerifyMotion3DGraphAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Движение тел 3D");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var cube=new ScenePrimitive3D(Guid.NewGuid(),"Динамическое тело",true,"cube",new(0,4,0),Vector3.Zero,Vector3.One,0x88AACC);
        cube=cube with {Body=SceneBody3D.DefaultFor(cube) with{Motion="dynamic",Density=100,GravityFactor=0,LinearDamping=0,AngularDamping=0}};
        var floor=new ScenePrimitive3D(Guid.NewGuid(),"Статическое тело",true,"cube",new(0,-2,0),Vector3.Zero,Vector3.One,0x444444);
        floor=floor with {Body=SceneBody3D.DefaultFor(floor)};
        var absent=cube with{Id=Guid.NewGuid(),Enabled=false};
        var twoD=ForgeSceneTransform2D.Write(new ForgeSceneEntity {Id=cube.Id,Name="2D alias",Enabled=true},
            new ForgeTransform2D(7,9,0,1,1));
        scene=ScenePrimitives3D.Write(scene with {Entities=[twoD]},[cube,floor,absent]);
        await _projectService.SaveSceneAsync(project,scene);
        var dynamic=ProjectService.GraphDynamicBodies3D(scene);
        if(!dynamic.SetEquals([cube.Id]))throw new Exception("3D graph dynamic catalogue");
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:ProjectService.GraphEntities(scene),
            sceneObjects3D:ProjectService.GraphObjects3D(scene),dynamicBodies3D:dynamic);
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        Guid Command(string kind,int x,int y,int z,int row)
        {
            if(GraphEditorWindow.PaletteCategory(kind)!=3)throw new Exception("3D motion palette");
            var id=draft.AddNode(kind,300,row);
            draft.SetProperties(id,"",cube.Id,x,secondaryValue:y,tertiaryValue:z);
            return id;
        }
        var speed=Command(GraphNodeTypes.SetVelocity3D,20,-10,5,50);
        var spin=Command(GraphNodeTypes.SetAngularVelocity3D,0,10,20,180);
        draft.Connect(start,"out",speed);draft.Connect(speed,"out",spin);draft.Connect(spin,"out",end);
        void Key(string key,string kind,int x,int y,int z,int row)
        {
            var entry=draft.AddNode(GraphNodeTypes.KeyDown,40,row);draft.SetProperties(entry,key,null,0);
            var cmd=Command(kind,x,y,z,row);draft.Connect(entry,"out",cmd);draft.Connect(cmd,"out",end);
        }
        Key("I",GraphNodeTypes.ApplyImpulse3D,100,200,-50,310);
        Key("H",GraphNodeTypes.ApplyAngularImpulse3D,0,100,50,440);
        Key("X",GraphNodeTypes.SetVelocity3D,0,0,0,570);
        Key("G",GraphNodeTypes.SetAngularVelocity3D,0,0,0,700);
        foreach(var invalid in new[]{floor.Id,absent.Id,Guid.NewGuid()})
        {
            try{draft.SetProperties(speed,"",invalid,1);throw new Exception("Invalid body accepted");}
            catch(InvalidOperationException){}
        }
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("3D motion source");
        if(!ProjectService.GraphReferences3D(source.Document).SetEquals([cube.Id])||
            !ProjectService.GraphMotionReferences3D(source.Document).SetEquals([cube.Id]))
            throw new Exception("3D motion references");
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            var search=dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText");
            search.Text=speed.ToString("D");await Task.Delay(60);Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            var choose=dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="Motion3DTargetInput");
            TextBox Axis(string name)=>dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="Motion3D"+name+"Input");
            if(choose.Items.Count!=1||choose.SelectedIndex!=0||Axis("X").Text!="20"||Axis("Y").Text!="-10"||Axis("Z").Text!="5")
                throw new Exception("3D vector inspector values");
            Axis("Z").Text="30";Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Axis("Z").Text!="30")throw new Exception("3D vector inspector edit");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Axis("Z").Text!="5")throw new Exception("3D vector inspector undo");
        }
        finally{dialog.Close(false);await opened;}
        // A saved motion reference prevents demoting the target through the actual scene inspector.
        var priorProject=_currentProject;var priorScene=_currentScene;
        _currentProject=project;_currentScene=scene;
        try
        {
            OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(150);
            var modal=OwnedWindows.OfType<Scene3DWindow>().Single();
            var list=modal.GetVisualDescendants().OfType<ListBox>().Single(b=>b.Name=="Scene3DObjects");
            list.SelectedIndex=0;await Task.Delay(30);
            var mode=modal.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="Scene3DBodyMode");
            // Static bodies require the default damping, unlike the zero-damping motion fixture.
            foreach(string name in new[]{"Scene3DBodyNumber14","Scene3DBodyNumber15"})
                modal.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name==name).Text="0.05";
            mode.SelectedIndex=1;await Task.Delay(60);
            var apply=modal.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="Scene3DApply");
            if(!apply.IsEnabled)throw new Exception("Demotion test draft did not validate");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(150);
            if(!ReferenceEquals(_currentScene,scene))throw new Exception("Graph-referenced dynamic body was demoted");
        }
        finally
        {
            foreach(var modal in OwnedWindows.OfType<Scene3DWindow>().ToArray())modal.Close();
            _currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();
        }
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"3D motion copy");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("3D motion copy");
        if(!ProjectService.GraphMotionReferences3D(copied.Document).SetEquals(ProjectService.GraphDynamicBodies3D(copy))||
            ProjectService.GraphMotionReferences3D(copied.Document).Contains(copy.Entities.Single().Id))
            throw new Exception("3D motion copy used wrong UUID map");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        bool expected=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        // A runtime target can disappear after compilation; a geometry-only object must not imitate Jolt.
        using(var noBody=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",
            graph:asset.Compiled,scene3D:[cube with {Body=null}]))
            if(noBody.InspectLogic()?.Error is not { } unavailable || !unavailable.Contains("GRAPH_PHYSICS") ||
                noBody.CaptureScene3D().Single().Position!=cube.Position ||
                noBody.CaptureSnapshot().Single().Transform!=ForgeSceneTransform2D.Read(twoD))
                throw new Exception("Unavailable 3D graph motion did not report fault or changed pose");
        EngineRuntimeService world;
        try{world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube,floor,absent]);}
        catch(NotSupportedException) when(!expected){return;}
        using(world)
        {
            if(!expected)throw new Exception("Unexpected available Jolt");
            var id=new ProjectForge.GameSdk.Scene3DObjectId(cube.Id);
            ProjectForge.GameSdk.PhysicsBody3DState State()=>world.TryReadScene3DBody(id,out var live)?live:throw new Exception("Missing live 3D body");
            world.SetPaused(true);world.SetPreviewFocus(true);
            var initial=State();
            if(initial.Velocity!=new Vector3(2,-1,.5f)||initial.AngularVelocity!=new Vector3(0,1,2)||initial.Position!=cube.Position)
                throw new Exception("3D motion graph Start values");
            void Press(string key)
            {
                if(!world.SetGraphKey(key,true))throw new Exception("3D graph key refused "+key);
                world.Step();world.SetGraphKey(key,false);world.Step();
                if(world.InspectLogic()?.Error is not null)throw new Exception("3D graph motion failed "+world.InspectLogic()?.Error);
            }
            Press("I");var pushed=State();if(pushed.Velocity.X<=2||pushed.Velocity.Y<=-1||pushed.Velocity.Z>=.5f||pushed.Position==initial.Position)
                throw new Exception("Real linear impulse");
            Press("H");var rotated=State();if(rotated.AngularVelocity.Y<=1||rotated.AngularVelocity.Z<=2)
                throw new Exception("Real angular impulse");
            Press("X");Press("G");var stopped=State();
            if(stopped.Velocity.Length()>.001f||stopped.AngularVelocity.Length()>.001f||
                world.CaptureSnapshot().Single().Transform!=ForgeSceneTransform2D.Read(twoD))
                throw new Exception("3D stop or alias modification");
            if(!ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).SequenceEqual([cube,floor,absent])||
                (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source.Digest)
                throw new Exception("Authored 3D motion changed during play");
        }
        Console.WriteLine("3D graph motion: XYZ UI, copy, dynamic solver commands, source isolation PASS");
    }

    /// <summary>Test independent sphere template, real F5 controls, HUD and exported preview.</summary>
    private async Task VerifySphere3DLabAsync(DirectoryInfo root)
    {
        if(!ProjectTemplateChoice.Items.OfType<ComboBoxItem>().Any(item=>item.Name=="Template3DSphereLabOption"))
            throw new Exception("Sphere lab missing from start screen");
        var project=await _projectService.Create3DSphereLabAsync(root.FullName,"Лаборатория сферической области");
        var other=await _projectService.Create3DSphereLabAsync(root.FullName,"Копия сферической области");
        var scene=await _projectService.LoadMainSceneAsync(project);var otherScene=await _projectService.LoadMainSceneAsync(other);
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Sphere lab graph");
        var otherGraph=await ProjectService.LoadSceneGraphAsync(other,otherScene)??throw new Exception("Sphere lab copy graph");
        var items=ScenePrimitives3D.Read(scene);
        var center=items.Single(p=>p.Name==EditorLocalization.Get("Sphere3DLabCenter"));
        var mover=items.Single(p=>p.Body is {Motion:"dynamic"});
        var block=items.Single(p=>p.Body is {Motion:"static"});
        if(items.Length!=20||items.Count(p=>p.Body.HasValue)!=2||graph.Document.GraphId==otherGraph.Document.GraphId||
            items.Select(p=>p.Id).Intersect(ScenePrimitives3D.Read(otherScene).Select(p=>p.Id)).Any()||
            !ProjectService.GraphReferences3D(graph.Document).SetEquals([center.Id,mover.Id])||
            graph.Document.Nodes.Count(n=>GraphNodeTypes.IsSphere3D(n.NodeTypeId))!=3||
            !File.ReadAllText(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,"README.md")).Contains("ABI 1.20"))
            throw new Exception("Sphere lab independent objects and graph");
        if(Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")!="1"||EngineRuntimeService.QueryNativeAbiMinor()<20)return;
        var priorProject=_currentProject;var priorScene=_currentScene;
        try
        {
            _currentProject=project;_currentScene=scene;
            StartRuntimeLevel(scene,[scene],null,new Dictionary<Guid,SceneGraphAsset>{{scene.SceneId,graph}});
            await Task.Delay(150);
            var view=_runtimePreview??throw new Exception("Sphere lab F5 window");
            var world=_runtimeService??throw new Exception("Sphere lab F5 world");
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F7});
            if(!_runtimePaused)throw new Exception("Sphere lab F7 did not pause");
            world.SetPreviewFocus(true);
            int Count(string key)=>world.InspectLogic()!.Variables.Single(v=>v.Name==EditorLocalization.Get(key)).Value;
            void SphereKey(PhysicalKey key,bool down)=>view.RaiseEvent(new KeyEventArgs{PhysicalKey=key,Key=Key.None,RoutedEvent=down?KeyDownEvent:KeyUpEvent});
            if(world.LogicStatus!=EditorLocalization.Get("Sphere3DLabOutside")||Count("Sphere3DLabAll")!=1||
                Count("Sphere3DLabDynamic")!=0||world.CaptureScene3D().Single(p=>p.Id==center.Id).Rgb!=0x6CE1E6)
                throw new Exception("Sphere lab initial counts");
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F8});
            var sphereToggle=view.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Physics3DSphereToggle");
            var sphereCenter=view.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="Physics3DSphereCenter");
            var sphereRadius=view.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="Physics3DSphereRadius");
            var sphereFilter=view.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Physics3DSphereFilter");
            var sphereResult=view.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="Physics3DSphereResult");
            var canvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
            sphereToggle.IsChecked=true;await Task.Delay(70);Paint(canvas);
            if(canvas.SphereProbe is not { } initial || !initial.Hits.SequenceEqual([block.Id]) ||
                canvas.VisibleSphereSegments<30 || !(sphereResult.Text??"").Contains(block.Name))
                throw new Exception("Sphere F8 actual body and visible wire");
            sphereFilter.SelectedIndex=2;await Task.Delay(70);Paint(canvas);
            if(canvas.SphereProbe is not {Hits.Length:0} || canvas.VisibleSphereSegments<30 ||
                sphereResult.Text!=EditorLocalization.Get("Physics3DSphereEmpty"))
                throw new Exception("Sphere F8 dynamic-only miss");
            sphereRadius.Text="0";await Task.Delay(70);Paint(canvas);
            if(canvas.SphereProbe is not null||canvas.VisibleSphereSegments!=0||
                sphereResult.Text!=EditorLocalization.Get("Physics3DSphereInvalid"))
                throw new Exception("Sphere F8 invalid radius left stale data");
            sphereRadius.Text="1.8";sphereFilter.SelectedIndex=0;
            sphereCenter.Text="0 0,8 0";world.SetPreviewFocus(true);
            SphereKey(PhysicalKey.D,true);for(int i=0;i<45;i++)world.Step();SphereKey(PhysicalKey.D,false);
            for(int i=0;i<5;i++)world.Step();view.Render(world.CaptureSnapshot());
            if(world.LogicStatus!=EditorLocalization.Get("Sphere3DLabEntered")||Count("Sphere3DLabAll")!=2||
                Count("Sphere3DLabDynamic")!=1||world.CaptureScene3D().Single(p=>p.Id==center.Id).Rgb!=0x68C69B||
                !world.TryReadScene3DBody(new ProjectForge.GameSdk.Scene3DObjectId(mover.Id),out var stopped)||stopped.Velocity!=Vector3.Zero||
                world.CaptureScene3D().Single(p=>p.Id==block.Id)!=block)
                throw new Exception("Sphere lab real motion/count, release stop or static object");
            await Task.Delay(70);Paint(canvas);
            if(canvas.SphereProbe is not { } entered || !entered.Hits.ToHashSet().SetEquals([block.Id,mover.Id])||
                !(sphereResult.Text??"").Contains(mover.Name))throw new Exception("Sphere F8 stale live query");
            sphereFilter.SelectedIndex=1;await Task.Delay(70);
            if(canvas.SphereProbe is not { } staticOnly||!staticOnly.Hits.SequenceEqual([block.Id]))
                throw new Exception("Sphere F8 static-only filter");
            sphereFilter.SelectedIndex=0;
            CaptureTestWindow(view,"3d-sphere-lab-f5");
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F8});
            await Task.Delay(70);Paint(canvas);
            if(canvas.SphereProbe is not null||canvas.VisibleSphereSegments!=0||view.PhysicsVisible)
                throw new Exception("Sphere F8 disable");
            world.SetPreviewFocus(true);
            SphereKey(PhysicalKey.A,true);for(int i=0;i<60;i++)world.Step();SphereKey(PhysicalKey.A,false);for(int i=0;i<4;i++)world.Step();
            if(world.LogicStatus!=EditorLocalization.Get("Sphere3DLabOutside")||Count("Sphere3DLabAll")!=1||
                Count("Sphere3DLabDynamic")!=0||world.CaptureScene3D().Single(p=>p.Id==center.Id).Rgb!=0x6CE1E6)
                throw new Exception("Sphere lab exit counts");
        }
        finally{StopRuntime();_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();}
        string package=Path.Combine(root.FullName,"3D sphere lab fixture"),output=Path.Combine(root.FullName,"3D sphere lab export");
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
        if(exportedGraph?.Digest!=graph.Digest||!ScenePrimitives3D.Read(exportedScene).SequenceEqual(items)||
            (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=graph.Digest)
            throw new Exception("Sphere lab export changed authored scene or graph");
        var game=RuntimePreviewWindow.OpenGame(exported.ProjectFilePath,Path.Combine(root.FullName,"3D sphere lab saves"));
        try
        {
            game.Show();
            if(game.GetVisualDescendants().OfType<CheckBox>().Any(c=>c.Name=="Physics3DSphereToggle"))
                throw new Exception("Sphere F8 controls leaked into standalone game");
            for(int i=0;i<80&&!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==EditorLocalization.Get("Sphere3DLabOutside"));i++)
                await Task.Delay(50);
            if(!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==EditorLocalization.Get("Sphere3DLabOutside")))
                throw new Exception("Exported sphere lab graph unavailable");
        }
        finally{game.Close();}
        Console.WriteLine("3D sphere lab: real F5 movement, filter counts, release stop, independent projects and export PASS");
    }

    /// <summary>Exercise live sphere branch/count, inspector, filters, source exclusion, copy and old ABI handling.</summary>
    private async Task VerifySphere3DGraphAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Сферическая область 3D");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var center=new ScenePrimitive3D(Guid.NewGuid(),"Центр",true,"cube",Vector3.Zero,Vector3.Zero,Vector3.One,0x55AAEE);
        center=center with{Body=SceneBody3D.DefaultFor(center) with{Motion="dynamic",GravityFactor=0,LinearDamping=0}};
        var fixedBody=new ScenePrimitive3D(Guid.NewGuid(),"Статика",true,"cube",new(1.3f,0,0),Vector3.Zero,Vector3.One,0xCC8844);
        fixedBody=fixedBody with{Body=SceneBody3D.DefaultFor(fixedBody)};
        var moving=new ScenePrimitive3D(Guid.NewGuid(),"Динамика",true,"cube",new(-1.3f,0,0),Vector3.Zero,Vector3.One,0x55BB66);
        moving=moving with{Body=SceneBody3D.DefaultFor(moving) with{Motion="dynamic",GravityFactor=0}};
        var disabled=center with{Id=Guid.NewGuid(),Enabled=false};
        var alias2D=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=center.Id,Name="2D alias",Enabled=true},new ForgeTransform2D(8,3,0,1,1));
        scene=ScenePrimitives3D.Write(scene with{Entities=[alias2D]},[center,fixedBody,moving,disabled]);
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:ProjectService.GraphEntities(scene),
            sceneObjects3D:ProjectService.GraphObjects3D(scene),dynamicBodies3D:ProjectService.GraphDynamicBodies3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        var count=draft.AddVariable("Все тела",-1);var dynamicCount=draft.AddVariable("Динамические",-1);var state=draft.AddVariable("Перекрытие",-1);
        Guid Read(Guid variable,int mask,int x)
        {
            var node=draft.AddNode(GraphNodeTypes.ReadSphereCount3D,x,100);
            draft.SetProperties(node,"",center.Id,mask,secondaryValue:10,otherEntity:variable);return node;
        }
        var read=Read(count,3,260);var readDynamic=Read(dynamicCount,2,520);
        var branch=draft.AddNode(GraphNodeTypes.BranchSphere3D,780,100);
        draft.SetProperties(branch,"",center.Id,1,secondaryValue:10);
        draft.Connect(start,"out",read);draft.Connect(read,"out",readDynamic);draft.Connect(readDynamic,"out",branch);
        foreach(var (port,value,y) in new[]{("true",1,60),("false",0,250)})
        {
            var set=draft.AddNode(GraphNodeTypes.SetInt,1040,y);draft.SetProperties(set,"",state,value);
            draft.Connect(branch,port,set);draft.Connect(set,"out",end);
        }
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,300);draft.SetProperties(timer,"",null,1);draft.Connect(timer,"out",read);
        var entry=draft.AddNode(GraphNodeTypes.KeyDown,40,500);draft.SetProperties(entry,"M",null,0);
        var move=draft.AddNode(GraphNodeTypes.SetVelocity3D,300,500);draft.SetProperties(move,"",center.Id,0,secondaryValue:40);
        draft.Connect(entry,"out",move);draft.Connect(move,"out",end);
        draft.Move(end,1300,220);var saved=draft.Document;
        try{draft.SetProperties(read,"",disabled.Id,3,secondaryValue:10,otherEntity:count);throw new Exception("Disabled sphere center");}catch(InvalidOperationException){}
        try{draft.SetProperties(branch,"",center.Id,3,secondaryValue:0);throw new Exception("Zero sphere radius");}catch(InvalidOperationException){}
        if(!ReferenceEquals(saved,draft.Document)||GraphEditorWindow.PaletteCategory(GraphNodeTypes.ReadSphereCount3D)!=3)
            throw new Exception("Sphere graph editor state");
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,saved,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Sphere graph source");
        var dialog=new GraphEditorWindow(project,scene,source);var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            var search=dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText");
            search.Text=readDynamic.ToString("D");await Task.Delay(60);Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            ComboBox Choice(string name)=>dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name==name);
            TextBox Radius()=>dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="Sphere3DRadiusInput");
            if(Choice("Sphere3DCenterInput").Items.Count!=3||Choice("Sphere3DMaskInput").SelectedIndex!=1||
                Choice("Sphere3DVariableInput").SelectedItem?.ToString()!="Динамические"||Radius().Text!="10")
                throw new Exception("Sphere graph inspector");
            Canvas Preview()=>dialog.GetVisualDescendants().OfType<Canvas>().Single(c=>c.Name=="SphereGeometryPreview");
            var sketch=Preview();
            var markers=sketch.Children.OfType<Avalonia.Controls.Shapes.Ellipse>().Where(c=>c.Name=="SphereBodyOrigin").ToArray();
            if(sketch.Children.OfType<Avalonia.Controls.Shapes.Ellipse>().Count(c=>c.Name?.StartsWith("SphereFootprint")==true)!=2||
                markers.Length!=2||markers.Any(c=>c.Tag is not Guid id||id!=moving.Id))
                throw new Exception("Sphere graph orthographic sketch dynamic filter");
            var originalWidth=sketch.Children.OfType<Avalonia.Controls.Shapes.Ellipse>().Single(c=>c.Name=="SphereFootprintXZ").Width;
            Radius().Text="0";await Task.Delay(20);
            if(sketch.Children.Count!=0)throw new Exception("Sphere invalid sketch retained marks");
            Radius().Text="17";Choice("Sphere3DMaskInput").SelectedIndex=0;await Task.Delay(30);
            if(sketch.Children.OfType<Avalonia.Controls.Shapes.Ellipse>().Single(c=>c.Name=="SphereFootprintXZ").Width<=originalWidth||
                sketch.Children.OfType<Avalonia.Controls.Shapes.Ellipse>().Count(c=>c.Name=="SphereBodyOrigin"&&c.Tag is Guid id&&id==fixedBody.Id)!=2||
                sketch.Children.OfType<Avalonia.Controls.Shapes.Ellipse>().Any(c=>c.Name=="SphereBodyOrigin"&&c.Tag is Guid id&&id!=fixedBody.Id))
                throw new Exception("Sphere radius and static sketch preview");
            Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Radius().Text!="17"||Choice("Sphere3DMaskInput").SelectedIndex!=0)throw new Exception("Sphere radius/mask edit");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Radius().Text!="10"||Choice("Sphere3DMaskInput").SelectedIndex!=1)throw new Exception("Sphere radius/mask undo");
        }
        finally{dialog.Close(false);await opened;}
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"3D sphere copy");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Sphere graph copy");
        var newCenter=ScenePrimitives3D.Read(copy).Single(p=>p.Name==center.Name&&p.Enabled);
        if(!ProjectService.GraphReferences3D(copied.Document).SetEquals([newCenter.Id])||newCenter.Id==center.Id)
            throw new Exception("Sphere graph UUID remap");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        bool expected=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        using(var absent=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[center with{Body=null}]))
            if(absent.InspectLogic()?.Error is not { } unavailable||!unavailable.Contains("GRAPH_PHYSICS")||
                absent.InspectLogic()!.Variables.Any(v=>v.Value!=-1))throw new Exception("Missing sphere solver interpreted as miss");
        EngineRuntimeService world;
        try{world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[center,fixedBody,moving,disabled]);}
        catch(NotSupportedException) when(!expected){return;}
        using(world)
        {
            if(!expected)throw new Exception("Unexpected Jolt");
            if(EngineRuntimeService.QueryNativeAbiMinor()<20)
            {
                if(world.InspectLogic()?.Error is not { } legacy||!legacy.Contains("GRAPH_PHYSICS")||
                    world.InspectLogic()!.Variables.Any(v=>v.Value!=-1))throw new Exception("Legacy sphere query");
                return;
            }
            int Value(Guid id)=>world.InspectLogic()!.Variables.Single(v=>v.Id==id).Value;
            if(Value(count)!=2||Value(dynamicCount)!=1||Value(state)!=1||world.InspectLogic()?.Error is not null)
                throw new Exception("Sphere actual filter/source exclusion");
            world.SetPaused(true);world.SetPreviewFocus(true);
            if(!world.SetGraphKey("M",true))throw new Exception("Sphere movement key");
            for(int i=0;i<60;i++)world.Step();
            world.SetGraphKey("M",false);world.Step();
            if(Value(count)!=0||Value(dynamicCount)!=0||Value(state)!=0||world.InspectLogic()?.Error is not null||
                world.CaptureSnapshot().Single().Transform!=ForgeSceneTransform2D.Read(alias2D))
                throw new Exception("Sphere graph failed to observe live geometry");
        }
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source.Digest)
            throw new Exception("Sphere graph changed source");
        Console.WriteLine("3D sphere graph: live count, branch, mask, own collider exclusion, editor, remap and source isolation PASS");
    }

    /// <summary>Verify native linear and angular magnitudes at exact thresholds, graph editor, remap and live stop.</summary>
    private async Task VerifySpeed3DGraphAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Скорость 3D");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var cube=new ScenePrimitive3D(Guid.NewGuid(),"Динамический куб",true,"cube",new(0,4,0),Vector3.Zero,Vector3.One,0x55AAEE);
        cube=cube with{Body=SceneBody3D.DefaultFor(cube) with{Motion="dynamic",GravityFactor=0,LinearDamping=0,AngularDamping=0,
            Velocity=new(3,4,0),AngularVelocity=new(0,0,2)}};
        var staticCube=new ScenePrimitive3D(Guid.NewGuid(),"Статический куб",true,"cube",new(0,-2,0),Vector3.Zero,Vector3.One,0x444444);
        staticCube=staticCube with{Body=SceneBody3D.DefaultFor(staticCube)};
        var twoD=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=cube.Id,Name="2D alias",Enabled=true},
            new ForgeTransform2D(8,3,0,1,1));
        scene=ScenePrimitives3D.Write(scene with{Entities=[twoD]},[cube,staticCube]);
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:ProjectService.GraphEntities(scene),
            sceneObjects3D:ProjectService.GraphObjects3D(scene),dynamicBodies3D:ProjectService.GraphDynamicBodies3D(scene));
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        var linear=draft.AddVariable("Скорость",0);var angular=draft.AddVariable("Вращение",0);
        var linearValue=draft.AddVariable("Скорость ×10",0);var angularValue=draft.AddVariable("Вращение ×10",0);
        Guid Query(string type,Guid variable,Guid next,int threshold,int x)
        {
            if(GraphEditorWindow.PaletteCategory(type)!=3)throw new Exception("3D speed palette");
            var id=draft.AddNode(type,x,100);draft.SetProperties(id,"",cube.Id,threshold);
            foreach(var (port,value,y) in new[]{("true",1,60),("false",0,250)})
            {
                var set=draft.AddNode(GraphNodeTypes.SetInt,x+260,y);draft.SetProperties(set,"",variable,value);
                draft.Connect(id,port,set);draft.Connect(set,"out",next);
            }
            return id;
        }
        var spin=Query(GraphNodeTypes.BranchAngularSpeed3D,angular,end,20,800);
        var speed=Query(GraphNodeTypes.BranchLinearSpeed3D,linear,spin,50,300);
        var readLinear=draft.AddNode(GraphNodeTypes.ReadLinearSpeed3D,100,650);
        var readAngular=draft.AddNode(GraphNodeTypes.ReadAngularSpeed3D,350,650);
        draft.SetProperties(readLinear,"",cube.Id,0,otherEntity:linearValue);
        draft.SetProperties(readAngular,"",cube.Id,0,otherEntity:angularValue);
        draft.Connect(start,"out",readLinear);draft.Connect(readLinear,"out",readAngular);draft.Connect(readAngular,"out",speed);
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,300);draft.SetProperties(timer,"",null,1);draft.Connect(timer,"out",readLinear);
        var entry=draft.AddNode(GraphNodeTypes.KeyDown,40,550);draft.SetProperties(entry,"X",null,0);
        var stop=draft.AddNode(GraphNodeTypes.SetVelocity3D,300,550);draft.SetProperties(stop,"",cube.Id,0);
        var stopSpin=draft.AddNode(GraphNodeTypes.SetAngularVelocity3D,550,550);draft.SetProperties(stopSpin,"",cube.Id,0);
        draft.Connect(entry,"out",stop);draft.Connect(stop,"out",stopSpin);draft.Connect(stopSpin,"out",end);
        draft.Move(end,1300,220);
        var saved=draft.Document;
        try{draft.SetProperties(speed,"",staticCube.Id,50);throw new Exception("Static 3D speed query target");}
        catch(InvalidOperationException){}
        try{draft.SetProperties(spin,"",cube.Id,501);throw new Exception("Invalid angular threshold");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(saved,draft.Document))throw new Exception("Rejected threshold edit changed graph");
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,saved,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("3D speed graph source");
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            var search=dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText");
            search.Text=spin.ToString("D");await Task.Delay(60);Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            var target=dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="Speed3DTargetInput");
            TextBox Threshold()=>dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="Speed3DThresholdInput");
            if(target.Items.Count!=1||target.SelectedIndex!=0||Threshold().Text!="20")throw new Exception("3D speed inspector");
            Threshold().Text="21";Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Threshold().Text!="21")throw new Exception("3D angular threshold edit");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Threshold().Text!="20")throw new Exception("3D threshold undo");
            search.Text=readAngular.ToString("D");await Task.Delay(60);Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            ComboBox Variable()=>dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="ReadSpeed3DVariableInput");
            var readTarget=dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="ReadSpeed3DTargetInput");
            if(readTarget.Items.Count!=1||Variable().Items.Count!=4||!Variable().SelectedItem!.ToString()!.Contains("Вращение ×10"))
                throw new Exception("3D numeric read inspector");
            Variable().SelectedIndex=0;Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Variable().SelectedIndex!=0)throw new Exception("3D numeric destination edit");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(!Variable().SelectedItem!.ToString()!.Contains("Вращение ×10"))throw new Exception("3D numeric destination undo");
        }
        finally{dialog.Close(false);await opened;}
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"3D speed copy");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("3D speed copy");
        var refs=ProjectService.GraphMotionReferences3D(copied.Document);
        if(!refs.SetEquals(ProjectService.GraphDynamicBodies3D(copy))||refs.Contains(copy.Entities.Single().Id))
            throw new Exception("3D speed copy UUID map");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        using(var absent=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube with{Body=null}]))
            if(absent.InspectLogic()?.Error is not { } unavailable||!unavailable.Contains("GRAPH_PHYSICS")||
                absent.InspectLogic()!.Variables.Any(v=>v.Value!=0))throw new Exception("Unavailable speed treated as false or committed partial event");
        bool expected=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        EngineRuntimeService world;
        try{world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube,staticCube]);}
        catch(NotSupportedException) when(!expected){return;}
        using(world)
        {
            if(!expected)throw new Exception("Unexpected Jolt");
            int Value(Guid id)=>world.InspectLogic()!.Variables.Single(v=>v.Id==id).Value;
            if(Value(linear)!=1||Value(angular)!=1||Value(linearValue)!=50||Value(angularValue)!=20||world.InspectLogic()?.Error is not null)
                throw new Exception("Exact native speed thresholds");
            world.SetPaused(true);world.SetPreviewFocus(true);
            if(!world.SetGraphKey("X",true))throw new Exception("3D speed stop key");
            world.Step();world.SetGraphKey("X",false);world.Step();
            if(Value(linear)!=0||Value(angular)!=0||Value(linearValue)!=0||Value(angularValue)!=0||world.InspectLogic()?.Error is not null ||
                world.CaptureSnapshot().Single().Transform!=ForgeSceneTransform2D.Read(twoD))
                throw new Exception("3D speed comparisons did not observe actual stop");
        }
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source.Digest||
            !ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).SequenceEqual([cube,staticCube]))
            throw new Exception("3D speed graph changed authored source");
        Console.WriteLine("3D speed graph: exact live magnitude reads and conditions, dynamic inspector, stop, copy and source isolation PASS");
    }

    /// <summary>Read signed live spatial axes from a nonphysical moving mesh, including editor bindings and scene duplication.</summary>
    private static async Task VerifyPosition3DGraphAsync()
    {
        string root=Path.Combine(Path.GetTempPath(),"forge-position3d-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var service=new ProjectService();var project=await service.CreateAsync(root,"Координаты 3D");
            var scene=await service.LoadMainSceneAsync(project);
            var cube=new ScenePrimitive3D(Guid.NewGuid(),"Подвижный куб",true,"cube",new(-1.25f,2.5f,-3.5f),Vector3.Zero,Vector3.One,0x55AAEE,ControlSpeed:6);
            var stationary=cube with{Id=Guid.NewGuid(),Name="Декорация",ControlSpeed=0};
            var disabled=stationary with{Id=Guid.NewGuid(),Name="Отключён",Enabled=false};
            var twoD=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=cube.Id,Name="2D alias",Enabled=true},
                new ForgeTransform2D(8,3,0,1,1));
            scene=ScenePrimitives3D.Write(scene with{Entities=[twoD]},[cube,stationary,disabled]);
            await service.SaveSceneAsync(project,scene);
            var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:ProjectService.GraphEntities(scene),
                sceneObjects3D:ProjectService.GraphObjects3D(scene));
            var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
            draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
            var x=draft.AddVariable("X",0);var y=draft.AddVariable("Y",0);var z=draft.AddVariable("Z",0);
            Guid Read(string axis,Guid variable,int horizontal)
            {
                var node=draft.AddNode(GraphNodeTypes.ReadPosition3D,horizontal,120);
                draft.SetProperties(node,axis,cube.Id,0,otherEntity:variable);return node;
            }
            var rx=Read("position_x",x,260);var ry=Read("position_y",y,480);var rz=Read("position_z",z,700);
            var timer=draft.AddNode(GraphNodeTypes.Timer,40,300);draft.SetProperties(timer,"",null,1,repeat:true);
            draft.Connect(start,"out",rx);draft.Connect(timer,"out",rx);draft.Connect(rx,"out",ry);draft.Connect(ry,"out",rz);draft.Connect(rz,"out",end);
            var saved=draft.Document;
            try{draft.SetProperties(rx,"position_z",disabled.Id,0,otherEntity:x);throw new Exception("Disabled 3D object accepted");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphPosition3DInvalid")){}
            try{draft.RemoveVariable(x);throw new Exception("Referenced position variable removed");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphVariableUsed")){}
            if(!ReferenceEquals(saved,draft.Document)||!ProjectService.GraphReferences3D(saved).SetEquals([cube.Id])||
                ProjectService.GraphMotionReferences3D(saved).Count!=0||GraphEditorWindow.PaletteCategory(GraphNodeTypes.ReadPosition3D)!=4)
                throw new Exception("3D position reference or palette");
            draft.SetProperties(rx,"position_z",stationary.Id,0,otherEntity:x);draft.Undo(false);
            if(!ReferenceEquals(saved,draft.Document))throw new Exception("Position inspector undo");
            draft.Undo(true);if(SceneGraphDraft.ReadId(draft.Find(rx)!,"object_3d_id")!=stationary.Id)throw new Exception("Position inspector redo");
            draft.Undo(false);
            var asset=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("3D position graph source");
            var dialog=new GraphEditorWindow(project,scene,source);dialog.Show();
            try
            {
                await Task.Delay(150);
                dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText").Text=rx.ToString("D");
                await Task.Delay(50);
                dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphFindGo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(80);
                ComboBox Find(string name)=>dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name==name);
                var targets=Find("ReadPosition3DTargetInput");var axes=Find("ReadPosition3DAxisInput");var variables=Find("ReadPosition3DVariableInput");
                if(targets.Items.Count!=2||targets.SelectedItem?.ToString()?.Contains(cube.Name)!=true||
                    axes.Items.Count!=3||axes.SelectedIndex!=0||variables.SelectedItem?.ToString()!="X")
                    throw new Exception("3D position graph inspector values");
            }
            finally{dialog.Close();}
            var copy=await service.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия координат");
            var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("3D position copy");
            var copiedId=ScenePrimitives3D.Read(copy).Single(p=>p.Name==cube.Name).Id;
            if(copiedId==cube.Id||!ProjectService.GraphReferences3D(copied.Document).SetEquals([copiedId]))
                throw new Exception("3D position duplicate UUID");
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube,stationary,disabled]))
            {
                if(!world.SupportsNativeScene3D)
                {
                    if(world.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true)throw new Exception("Legacy native position unavailable");
                    return;
                }
                int Value(Guid id)=>world.InspectLogic()!.Variables.Single(v=>v.Id==id).Value;
                if(Value(x)!=-13||Value(y)!=25||Value(z)!=-35||world.InspectLogic()?.Error is not null)
                    throw new Exception("Initial native 3D coordinates");
                world.SetPaused(true);world.SetPreviewFocus(true);world.SetMovementKey(3,true);
                for(int i=0;i<20;i++)world.Step();
                world.SetMovementKey(3,false);world.Step();
                var pose=world.CaptureScene3D().Single(p=>p.Id==cube.Id).Position;
                if(pose.X<=0||Value(x)!=(int)Math.Round((double)pose.X*10,MidpointRounding.AwayFromZero)||
                    Value(y)!=25||Value(z)!=-35||world.InspectLogic()?.Error is not null||
                    world.CaptureSnapshot().Single().Transform!=ForgeSceneTransform2D.Read(twoD))
                    throw new Exception("Position graph did not read live moving mesh independently of 2D");
            }
            using(var absent=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[stationary,disabled]))
                if(absent.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true||absent.InspectLogic()!.Variables.Any(v=>v.Value!=0))
                    throw new Exception("3D position unavailable was not diagnosed atomically");
            if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source.Digest||
                !ScenePrimitives3D.Read(await service.LoadMainSceneAsync(project)).SequenceEqual([cube,stationary,disabled]))
                throw new Exception("Position graph changed authored source");
            Console.WriteLine("3D coordinate graph: signed native live position, editor, references and source isolation PASS");
        }
        finally{Directory.Delete(root,true);}
    }

    /// <summary>Read all native spatial angle/scale fields, then observe graph scale only at the next event boundary.</summary>
    private static async Task VerifyPose3DGraphAsync()
    {
        string root=Path.Combine(Path.GetTempPath(),"forge-pose3d-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var service=new ProjectService();var project=await service.CreateAsync(root,"Поворот и масштаб 3D");
            var scene=await service.LoadMainSceneAsync(project);
            var cube=new ScenePrimitive3D(Guid.NewGuid(),"Куб",true,"cube",new(-1,2,3),new(-12.5f,25.5f,0),new(1.25f,.5f,2),0x55AAEE,AngularVelocity:new(0,60,0));
            var disabled=cube with{Id=Guid.NewGuid(),Name="Отключён",Enabled=false};
            var twoD=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=cube.Id,Name="2D alias",Enabled=true},
                new ForgeTransform2D(8,3,99,1,1));
            scene=ScenePrimitives3D.Write(scene with{Entities=[twoD]},[cube,disabled]);
            await service.SaveSceneAsync(project,scene);
            var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:ProjectService.GraphEntities(scene),
                sceneObjects3D:ProjectService.GraphObjects3D(scene),positionTargets3D:ProjectService.GraphPositionTargets3D(scene));
            var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
            draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
            var scale=draft.AddNode(GraphNodeTypes.SetScale3D,250,120);
            draft.SetProperties(scale,"",cube.Id,150,secondaryValue:250,tertiaryValue:50);
            draft.Connect(start,"out",scale);
            var fields=new[]{"rotation_x_degrees","rotation_y_degrees","rotation_z_degrees","scale_x_percent","scale_y_percent","scale_z_percent"};
            Guid[] variables=new Guid[6],nodes=new Guid[6];
            Guid previous=scale;
            for(int i=0;i<fields.Length;i++)
            {
                variables[i]=draft.AddVariable("Поле "+(i+1),0);
                nodes[i]=draft.AddNode(GraphNodeTypes.ReadPose3D,480+i*220,120);
                draft.SetProperties(nodes[i],fields[i],cube.Id,0,otherEntity:variables[i]);
                draft.Connect(previous,"out",nodes[i]);previous=nodes[i];
            }
            draft.Connect(previous,"out",end);
            var timer=draft.AddNode(GraphNodeTypes.Timer,40,300);draft.SetProperties(timer,"",null,1,repeat:true);
            draft.Connect(timer,"out",nodes[0]);
            var saved=draft.Document;
            try{draft.SetProperties(nodes[0],fields[0],disabled.Id,0,otherEntity:variables[0]);throw new Exception("Disabled pose target accepted");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphPose3DInvalid")){}
            try{draft.RemoveVariable(variables[0]);throw new Exception("Referenced pose variable removed");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphVariableUsed")){}
            if(!ReferenceEquals(saved,draft.Document)||!ProjectService.GraphReferences3D(saved).SetEquals([cube.Id])||
                GraphEditorWindow.PaletteCategory(GraphNodeTypes.ReadPose3D)!=4)throw new Exception("3D pose author references");
            draft.SetProperties(nodes[0],fields[1],cube.Id,0,otherEntity:variables[0]);
            draft.Undo(false);if(!ReferenceEquals(saved,draft.Document))throw new Exception("3D pose undo");
            draft.Undo(true);if(SceneGraphDraft.ReadValue(draft.Find(nodes[0])!,"source")!=fields[1])throw new Exception("3D pose redo");
            draft.Undo(false);
            var asset=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("3D pose graph source");
            var dialog=new GraphEditorWindow(project,scene,source);dialog.Show();
            try
            {
                await Task.Delay(150);
                dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText").Text=nodes[5].ToString("D");
                await Task.Delay(50);
                dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphFindGo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(80);
                ComboBox Find(string name)=>dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name==name);
                var axes=Find("ReadPosition3DAxisInput");
                if(axes.Items.Count!=6||axes.SelectedIndex!=5||Find("ReadPosition3DTargetInput").Items.Count!=1||
                    Find("ReadPosition3DVariableInput").SelectedItem?.ToString()!="Поле 6")throw new Exception("3D pose inspector");
            }
            finally{dialog.Close();}
            var copy=await service.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия позы");
            var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("3D pose copy");
            var copiedId=ScenePrimitives3D.Read(copy).Single(p=>p.Name==cube.Name).Id;
            if(copiedId==cube.Id||!ProjectService.GraphReferences3D(copied.Document).SetEquals([copiedId])||
                SceneGraphDraft.ReadId(copied.Document.Nodes.Single(n=>n.Id==nodes[5]),"variable_id")!=variables[5])
                throw new Exception("3D pose copy reference");
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube,disabled]))
            {
                if(!world.SupportsNativeScene3D)
                {
                    if(world.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true)throw new Exception("Legacy native pose unavailable");
                    return;
                }
                int[] Values()=>variables.Select(id=>world.InspectLogic()!.Variables.Single(v=>v.Id==id).Value).ToArray();
                if(!Values().SequenceEqual(new[]{-13,26,0,125,50,200})||
                    world.CaptureScene3D().Single(p=>p.Id==cube.Id).Scale!=new Vector3(1.5f,2.5f,.5f))
                    throw new Exception("3D native pose read before deferred scale");
                world.SetPaused(true);world.Step();
                var turned=world.CaptureScene3D().Single(p=>p.Id==cube.Id);
                int liveYaw=(int)Math.Round((double)turned.Rotation.Y,MidpointRounding.AwayFromZero);
                if(liveYaw==26||!Values().SequenceEqual(new[]{-13,liveYaw,0,150,250,50})||world.InspectLogic()?.Error is not null||
                    world.CaptureSnapshot().Single().Transform!=ForgeSceneTransform2D.Read(twoD))
                    throw new Exception("3D native pose read after scale / 2D isolation");
            }
            using(var absent=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[disabled]))
                if(absent.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true||absent.InspectLogic()!.Variables.Any(v=>v.Value!=0))
                    throw new Exception("3D pose unavailable rollback");
            Console.WriteLine("3D pose graph: six live native fields, deferred scale, editor, remap and rollback PASS.");
        }
        finally{Directory.Delete(root,true);}
    }

    /// <summary>Absolute and relative Euler commands compose in the native pose, without taking position or scale.</summary>
    private static async Task VerifyRotation3DGraphAsync()
    {
        string root=Path.Combine(Path.GetTempPath(),"forge-rotation3d-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var service=new ProjectService();var project=await service.CreateAsync(root,"Поворот 3D");
            var scene=await service.LoadMainSceneAsync(project);
            var cube=new ScenePrimitive3D(Guid.NewGuid(),"Куб",true,"cube",new(-1.25f,2,3),new(10,-20,30),new(1.5f,.5f,2),0x55AAEE);
            var control=cube with{Id=Guid.NewGuid(),Name="Управление",ControlSpeed=3};
            var physical=cube with{Id=Guid.NewGuid(),Name="Коллайдер",Body=SceneBody3D.DefaultFor(cube)};
            var disabled=cube with{Id=Guid.NewGuid(),Name="Отключён",Enabled=false};
            scene=ScenePrimitives3D.Write(scene,[cube,control,physical,disabled]);
            await service.SaveSceneAsync(project,scene);
            var draft=SceneGraphDraft.Create(scene.Name,[],sceneObjects3D:ProjectService.GraphObjects3D(scene),
                physicalBodies3D:ProjectService.GraphPhysicalBodies3D(scene),positionTargets3D:ProjectService.GraphPositionTargets3D(scene));
            var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
            draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
            var value=draft.AddVariable("Угол Z",0);var delta=draft.AddVariable("Сдвиг X",-2);
            var set=draft.AddNode(GraphNodeTypes.SetRotation3D,260,120);
            draft.SetProperties(set,"",cube.Id,-3599,secondaryValue:3599,tertiaryValue:0);
            var rotate=draft.AddNode(GraphNodeTypes.Rotate3D,480,120);
            draft.SetProperties(rotate,"",cube.Id,0,secondaryValue:5,tertiaryValue:20,operandVariable:delta);
            var read=draft.AddNode(GraphNodeTypes.ReadPose3D,700,120);
            draft.SetProperties(read,"rotation_z_degrees",cube.Id,0,otherEntity:value);
            var timer=draft.AddNode(GraphNodeTypes.Timer,40,300);draft.SetProperties(timer,"",null,1,repeat:true);
            draft.Connect(start,"out",set);draft.Connect(set,"out",rotate);draft.Connect(rotate,"out",read);draft.Connect(read,"out",end);draft.Connect(timer,"out",read);
            var saved=draft.Document;
            foreach(Guid invalid in new[]{control.Id,physical.Id,disabled.Id})
            {
                try{draft.SetProperties(set,"",invalid,0);throw new Exception("Owned rotation target accepted");}
                catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphPosition3DTargetInvalid")){}
            }
            try{draft.SetProperties(rotate,"",cube.Id,0);throw new Exception("Zero rotation allowed");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphRotate3DRangeInvalid")){}
            try{draft.SetProperties(set,"",cube.Id,3601);throw new Exception("Outside angle allowed");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphRotation3DRangeInvalid")){}
            if(!ReferenceEquals(saved,draft.Document)||!ProjectService.GraphPositionReferences3D(saved).SetEquals([cube.Id])||
                !ProjectService.GraphReferences3D(saved).SetEquals([cube.Id])||GraphEditorWindow.PaletteCategory(GraphNodeTypes.Rotate3D)!=4)
                throw new Exception("3D rotation reference protection");
            var asset=await ProjectService.SaveSceneGraphAsync(project,scene,saved,null);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Rotation graph source");
            var dialog=new GraphEditorWindow(project,scene,source);dialog.Show();
            try
            {
                await Task.Delay(150);
                dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText").Text=rotate.ToString("D");
                await Task.Delay(50);
                dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphFindGo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(80);
                if(dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="Position3DXOperandInput").SelectedItem?.ToString()?.Contains("Сдвиг X")!=true||
                    dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="Position3DZInput").Text!="20")
                    throw new Exception("3D rotation inspector");
            }
            finally{dialog.Close();}
            var copy=await service.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия поворота");
            var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("3D rotation copy");
            var copiedId=ScenePrimitives3D.Read(copy).Single(p=>p.Name==cube.Name).Id;
            if(copiedId==cube.Id||!ProjectService.GraphPositionReferences3D(copied.Document).SetEquals([copiedId])||
                SceneGraphDraft.ReadId(copied.Document.Nodes.Single(n=>n.Id==rotate),"operand_variable_id")!=delta)
                throw new Exception("3D rotation copied references");
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube,control,disabled]))
            {
                if(!world.SupportsNativeScene3D){if(world.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true)throw new Exception("Legacy rotation unavailable");return;}
                int Value()=>world.InspectLogic()!.Variables.Single(v=>v.Id==value).Value;
                var turned=world.CaptureScene3D().Single(p=>p.Id==cube.Id);
                if(Vector3.Distance(turned.Rotation,new(-.1f,.4f,2))>1e-4f||turned.Position!=cube.Position||turned.Scale!=cube.Scale||Value()!=30)
                    throw new Exception("3D rotation native composition, fractional wrapping or deferred read");
                world.SetPaused(true);world.Step();
                if(Value()!=2||world.InspectLogic()?.Error is not null)throw new Exception("3D rotation did not become visible next event");
            }
            using(var owned=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube with{ControlSpeed=1}]))
                if(owned.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true||owned.CaptureScene3D().Single().Rotation!=cube.Rotation)
                    throw new Exception("Rotation transferred control-owned pose");
            Console.WriteLine("3D rotation graph: signed sequential Euler deltas, live deferred read, UI/ownership/remap PASS.");
        }
        finally{Directory.Delete(root,true);}
    }

    /// <summary>Absolute live 3D position preserves native rotation/scale, respects ownership and is deferred to the event boundary.</summary>
    private static async Task VerifyPosition3DSetGraphAsync()
    {
        string root=Path.Combine(Path.GetTempPath(),"forge-position-set3d-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var service=new ProjectService();var project=await service.CreateAsync(root,"Перемещение 3D");
            var scene=await service.LoadMainSceneAsync(project);
            var cube=new ScenePrimitive3D(Guid.NewGuid(),"Свободный куб",true,"cube",new(-1.25f,2,3),new(10,-20,30),new(1.5f,.5f,2),0x55AAEE);
            var spinner=cube with{Id=Guid.NewGuid(),Name="Вращение",AngularVelocity=new(0,30,0)};
            var control=cube with{Id=Guid.NewGuid(),Name="Управление",ControlSpeed=3};
            var physical=cube with{Id=Guid.NewGuid(),Name="Коллайдер",Body=SceneBody3D.DefaultFor(cube)};
            var disabled=cube with{Id=Guid.NewGuid(),Name="Отключён",Enabled=false};
            var twoD=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=cube.Id,Name="2D alias",Enabled=true},
                new ForgeTransform2D(8,3,0,1,1));
            scene=ScenePrimitives3D.Write(scene with{Entities=[twoD]},[cube,spinner,control,physical,disabled]);
            await service.SaveSceneAsync(project,scene);
            var targets=ProjectService.GraphPositionTargets3D(scene);
            if(!targets.SetEquals([cube.Id,spinner.Id]))throw new Exception("3D position eligibility");
            var draft=SceneGraphDraft.Create(scene.Name,[],sceneEntities:ProjectService.GraphEntities(scene),
                sceneObjects3D:ProjectService.GraphObjects3D(scene),physicalBodies3D:ProjectService.GraphPhysicalBodies3D(scene),positionTargets3D:targets);
            var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
            draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
            var value=draft.AddVariable("X",0);
            var set=draft.AddNode(GraphNodeTypes.SetPosition3D,260,120);
            draft.SetProperties(set,"",cube.Id,20,secondaryValue:-15,tertiaryValue:35);
            var read=draft.AddNode(GraphNodeTypes.ReadPosition3D,480,120);
            draft.SetProperties(read,"position_x",cube.Id,0,otherEntity:value);
            var timer=draft.AddNode(GraphNodeTypes.Timer,40,300);draft.SetProperties(timer,"",null,1,repeat:true);
            draft.Connect(start,"out",set);draft.Connect(set,"out",read);draft.Connect(read,"out",end);draft.Connect(timer,"out",read);
            var saved=draft.Document;
            foreach(Guid invalid in new[]{control.Id,physical.Id,disabled.Id})
            {
                try{draft.SetProperties(set,"",invalid,0);throw new Exception("Graph moved owned 3D object");}
                catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphPosition3DTargetInvalid")){}
            }
            try{draft.SetProperties(set,"",cube.Id,1001);throw new Exception("Outside 3D position accepted");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphPosition3DRangeInvalid")){}
            if(!ReferenceEquals(saved,draft.Document)||!ProjectService.GraphPositionReferences3D(saved).SetEquals([cube.Id])||
                !ProjectService.GraphReferences3D(saved).SetEquals([cube.Id])||GraphEditorWindow.PaletteCategory(GraphNodeTypes.SetPosition3D)!=4)
                throw new Exception("3D position graph reference protection");
            draft.SetProperties(set,"",spinner.Id,0);draft.Undo(false);
            if(!ReferenceEquals(saved,draft.Document))throw new Exception("3D position edit undo");
            draft.Undo(true);if(SceneGraphDraft.ReadId(draft.Find(set)!,"object_3d_id")!=spinner.Id)throw new Exception("3D position edit redo");
            draft.Undo(false);
            var asset=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("3D position setter source");
            var dialog=new GraphEditorWindow(project,scene,source);dialog.Show();
            try
            {
                await Task.Delay(150);
                dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText").Text=set.ToString("D");
                await Task.Delay(50);
                dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphFindGo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(80);
                var picker=dialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="Position3DTargetInput");
                if(picker.Items.Count!=2||picker.SelectedItem?.ToString()?.Contains(cube.Name)!=true)throw new Exception("3D position inspector eligibility");
                string? Axis(string axis)=>dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="Position3D"+axis+"Input").Text;
                if(Axis("X")!="20"||Axis("Y")!="-15"||Axis("Z")!="35")throw new Exception("3D position inspector values");
            }
            finally{dialog.Close();}
            var copy=await service.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия перемещения");
            var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("3D position setter copy");
            var copiedId=ScenePrimitives3D.Read(copy).Single(p=>p.Name==cube.Name).Id;
            if(copiedId==cube.Id||!ProjectService.GraphPositionReferences3D(copied.Document).SetEquals([copiedId])||
                !ProjectService.GraphReferences3D(copied.Document).SetEquals([copiedId]))throw new Exception("3D position setter copy UUID");
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube,spinner,control,disabled]))
            {
                if(!world.SupportsNativeScene3D)
                {if(world.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true)throw new Exception("Legacy native position setter unavailable");return;}
                int Value()=>world.InspectLogic()!.Variables.Single(v=>v.Id==value).Value;
                var moved=world.CaptureScene3D().Single(p=>p.Id==cube.Id);
                if(moved!=(cube with{Position=new(2,-1.5f,3.5f)})||Value()!=-13||world.InspectLogic()?.Error is not null)
                    throw new Exception("3D position command lost pose fields or read became immediate");
                world.SetPaused(true);world.Step();
                if(Value()!=20||world.CaptureSnapshot().Single().Transform!=ForgeSceneTransform2D.Read(twoD))
                    throw new Exception("3D position command did not become visible on next event");
            }
            using(var owned=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube with{ControlSpeed=1}]))
                if(owned.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true||owned.CaptureScene3D().Single().Position!=cube.Position)
                    throw new Exception("Runtime transferred the movement controller's pose");
            if(Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1")
            {
                using var bodyWorld=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:[cube with{Body=physical.Body}]);
                if(bodyWorld.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true||bodyWorld.CaptureScene3D().Single().Position!=cube.Position)
                    throw new Exception("Runtime wrote the physical body's pose");
            }
            if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source.Digest||
                !ScenePrimitives3D.Read(await service.LoadMainSceneAsync(project)).SequenceEqual([cube,spinner,control,physical,disabled]))
                throw new Exception("3D position command changed authored source");
            Console.WriteLine("3D graph absolute position: live native pose, deferred reads, UI, ownership, remap PASS.");

            // Test relative commands in the same scene without changing the saved absolute-graph fixture.
            var offsets=new SceneGraphDraft(saved,[],sceneEntities:ProjectService.GraphEntities(scene),
                sceneObjects3D:ProjectService.GraphObjects3D(scene),physicalBodies3D:ProjectService.GraphPhysicalBodies3D(scene),positionTargets3D:targets);
            offsets.Remove(set);
            var first=offsets.AddNode(GraphNodeTypes.Translate3D,250,120);
            var second=offsets.AddNode(GraphNodeTypes.Translate3D,480,120);
            offsets.SetProperties(first,"",cube.Id,1,secondaryValue:-2,tertiaryValue:1000);
            offsets.SetProperties(second,"",cube.Id,2,secondaryValue:1,tertiaryValue:3);
            offsets.SetProperties(read,"position_y",cube.Id,0,otherEntity:value);
            offsets.Connect(start,"out",first);offsets.Connect(first,"out",second);offsets.Connect(second,"out",read);
            var relativeSource=offsets.Document;
            try{offsets.SetProperties(first,"",cube.Id,0);throw new Exception("Zero 3D translation accepted");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphTranslate3DRangeInvalid")){}
            try{offsets.SetProperties(first,"",physical.Id,1);throw new Exception("3D body translation accepted");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphPosition3DTargetInvalid")){}
            if(!ReferenceEquals(relativeSource,offsets.Document)||!ProjectService.GraphPositionReferences3D(relativeSource).SetEquals([cube.Id])||
                !ProjectService.GraphReferences3D(relativeSource).SetEquals([cube.Id])||GraphEditorWindow.PaletteCategory(GraphNodeTypes.Translate3D)!=4)
                throw new Exception("Relative 3D graph references");
            offsets.SetProperties(first,"",spinner.Id,1);offsets.Undo(false);
            if(!ReferenceEquals(relativeSource,offsets.Document))throw new Exception("Relative 3D edit undo");
            var relativeAsset=await ProjectService.SaveSceneGraphAsync(project,scene,offsets.Document,source.Digest);
            var relativeSaved=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Relative graph source");
            var relativeDialog=new GraphEditorWindow(project,scene,relativeSaved);relativeDialog.Show();
            try
            {
                await Task.Delay(150);
                relativeDialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText").Text=first.ToString("D");
                await Task.Delay(50);
                relativeDialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphFindGo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(80);
                var picker=relativeDialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="Position3DTargetInput");
                if(picker.Items.Count!=2||picker.SelectedItem?.ToString()?.Contains(cube.Name)!=true||
                    relativeDialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="Position3DZInput").Text!="1000")
                    throw new Exception("Relative 3D inspector");
            }
            finally{relativeDialog.Close();}
            var relativeCopy=await service.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия сдвига");
            var copyGraph=await ProjectService.LoadSceneGraphAsync(project,relativeCopy)??throw new Exception("Relative copied graph");
            var copyTarget=ScenePrimitives3D.Read(relativeCopy).Single(p=>p.Name==cube.Name).Id;
            if(copyTarget==cube.Id||!ProjectService.GraphPositionReferences3D(copyGraph.Document).SetEquals([copyTarget]))
                throw new Exception("Relative 3D UUID remap");
            using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:relativeAsset.Compiled,scene3D:[cube,spinner,control,disabled]))
            {
                int Value()=>world.InspectLogic()!.Variables.Single(v=>v.Id==value).Value;
                var moved=world.CaptureScene3D().Single(p=>p.Id==cube.Id);
                if(Vector3.Distance(moved.Position,new(-.95f,1.9f,100))>1e-5f||
                    (moved with{Position=cube.Position})!=cube||Value()!=20||world.InspectLogic()?.Error is not null)
                    throw new Exception("Sequential relative 3D movement lost fraction, clamp, pose or deferred read");
                world.SetPaused(true);world.Step();
                if(Value()!=19)throw new Exception("Relative 3D pose was not visible next event");
            }
            using(var owned=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:relativeAsset.Compiled,scene3D:[cube with{ControlSpeed=1}]))
                if(owned.InspectLogic()?.Error?.Contains("GRAPH_TRANSFORM")!=true||owned.CaptureScene3D().Single().Position!=cube.Position)
                    throw new Exception("Relative command wrote a controlled pose");
            if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=relativeSaved.Digest||
                !ScenePrimitives3D.Read(await service.LoadMainSceneAsync(project)).SequenceEqual([cube,spinner,control,physical,disabled]))
                throw new Exception("Relative runtime changed authoring files");
            // Extend the graph with independent axis operands and authoring protections.
            var deltaX=offsets.AddVariable("Сдвиг X",1);
            var deltaZ=offsets.AddVariable("Сдвиг Z",1000);
            offsets.SetProperties(first,"",cube.Id,0,operandVariable:deltaX,secondaryValue:-2,tertiaryOperandVariable:deltaZ);
            var variableSource=offsets.Document;
            try{offsets.RemoveVariable(deltaZ);throw new Exception("Used tertiary operand was deleted");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphVariableUsed")){}
            try{offsets.SetProperties(first,"",cube.Id,0,tertiaryOperandVariable:Guid.NewGuid());throw new Exception("Unknown tertiary variable accepted");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphVariableInvalid")){}
            if(!ReferenceEquals(variableSource,offsets.Document)||SceneGraphDraft.ReadId(offsets.Find(first)!,"operand_variable_id")!=deltaX||
                SceneGraphDraft.ReadId(offsets.Find(first)!,"tertiary_operand_variable_id")!=deltaZ||SceneGraphDraft.ReadValue(offsets.Find(first)!,"y_tenths")!="-2")
                throw new Exception("3D variable draft axes or reference protection");
            var variableAsset=await ProjectService.SaveSceneGraphAsync(project,scene,variableSource,relativeSaved.Digest);
            var variableGraphSource=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Variable graph source");
            var variableDialog=new GraphEditorWindow(project,scene,variableGraphSource);variableDialog.Show();
            try
            {
                await Task.Delay(150);
                variableDialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText").Text=first.ToString("D");
                await Task.Delay(50);
                variableDialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphFindGo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(80);
                ComboBox Source(string axis)=>variableDialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="Position3D"+axis+"OperandInput");
                TextBox Axis(string axis)=>variableDialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="Position3D"+axis+"Input");
                if(Source("X").SelectedItem?.ToString()?.Contains("Сдвиг X")!=true||Source("Z").SelectedItem?.ToString()?.Contains("Сдвиг Z")!=true||
                    Source("Y").SelectedIndex!=0||Axis("X").IsEnabled||Axis("Z").IsEnabled||!Axis("Y").IsEnabled||Axis("Y").Text!="-2")
                    throw new Exception("Independent 3D variable inspector");
                Source("Z").SelectedIndex=0;
                if(!Axis("Z").IsEnabled)throw new Exception("3D constant source not editable");
            }
            finally{variableDialog.Close();}
            using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:variableAsset.Compiled,scene3D:[cube,spinner,control,disabled]))
            {
                var moved=world.CaptureScene3D().Single(p=>p.Id==cube.Id);
                if(Vector3.Distance(moved.Position,new(-.95f,1.9f,100))>1e-5f||world.InspectLogic()?.Error is not null)
                    throw new Exception("3D live pose from independent axis operands");
            }
            var variableCopy=await service.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия переменных");
            var variableCopyGraph=await ProjectService.LoadSceneGraphAsync(project,variableCopy)??throw new Exception("3D variable copy");
            if(SceneGraphDraft.ReadId(variableCopyGraph.Document.Nodes.Single(n=>n.Id==first),"tertiary_operand_variable_id")!=deltaZ||
                ProjectService.GraphPositionReferences3D(variableCopyGraph.Document).Contains(cube.Id))
                throw new Exception("3D graph-local variable identity or spatial remap");
            Console.WriteLine("3D position variables: distinct operands, live pose, inspector and deletion protection PASS.");
            var scale=offsets.AddNode(GraphNodeTypes.SetScale3D,620,120);
            if(SceneGraphDraft.ReadValue(offsets.Find(scale)!,"x_percent")!="100")throw new Exception("3D scale default");
            offsets.SetProperties(scale,"",cube.Id,125,secondaryOperandVariable:deltaX,tertiaryOperandVariable:deltaZ);
            offsets.Connect(second,"out",scale);offsets.Connect(scale,"out",read);
            var scaleSource=offsets.Document;
            try{offsets.SetProperties(scale,"",cube.Id,4,secondaryValue:100,tertiaryValue:100);throw new Exception("Degenerate 3D scale allowed");}
            catch(InvalidOperationException exception) when(exception.Message==EditorLocalization.Get("GraphScale3DRangeInvalid")){}
            if(!ReferenceEquals(scaleSource,offsets.Document)||!ProjectService.GraphPositionReferences3D(scaleSource).SetEquals([cube.Id])||
                GraphEditorWindow.PaletteCategory(GraphNodeTypes.SetScale3D)!=4)throw new Exception("3D scale author validation");
            var scaleAsset=await ProjectService.SaveSceneGraphAsync(project,scene,scaleSource,variableGraphSource.Digest);
            var scaleGraphSource=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Scale graph source");
            var scaleDialog=new GraphEditorWindow(project,scene,scaleGraphSource);scaleDialog.Show();
            try
            {
                await Task.Delay(150);
                scaleDialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText").Text=scale.ToString("D");
                await Task.Delay(50);
                scaleDialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphFindGo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Task.Delay(80);
                if(scaleDialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="Position3DXInput").Text!="125"||
                    scaleDialog.GetVisualDescendants().OfType<ComboBox>().Single(b=>b.Name=="Position3DZOperandInput").SelectedItem?.ToString()?.Contains("Сдвиг Z")!=true)
                    throw new Exception("3D scale inspector");
            }
            finally{scaleDialog.Close();}
            using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:scaleAsset.Compiled,scene3D:[cube,spinner,control,disabled]))
            {
                var moved=world.CaptureScene3D().Single(p=>p.Id==cube.Id);
                if(Vector3.Distance(moved.Position,new(-.95f,1.9f,100))>1e-5f||moved.Scale!=new Vector3(1.25f,.05f,10)||
                    moved.Rotation!=cube.Rotation||world.InspectLogic()?.Error is not null)
                    throw new Exception("3D scale changed other live fields");
            }
            var scaleCopy=await service.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия масштаба");
            var scaleGraph=await ProjectService.LoadSceneGraphAsync(project,scaleCopy)??throw new Exception("3D scale copy");
            if(ProjectService.GraphPositionReferences3D(scaleGraph.Document).Contains(cube.Id)||
                SceneGraphDraft.ReadId(scaleGraph.Document.Nodes.Single(n=>n.Id==scale),"tertiary_operand_variable_id")!=deltaZ)
                throw new Exception("3D scale copy refs");
            Console.WriteLine("3D graph scale: independent axes, bounds, live pose, inspector, remap PASS.");


            Console.WriteLine("3D graph relative movement: sequential commands, fraction, clamp, ownership, inspector and remap PASS.");

        }
        finally{Directory.Delete(root,true);}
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
