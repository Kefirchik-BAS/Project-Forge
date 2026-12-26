using System.Numerics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise ABI 1.26 through the actual editor/SDK bridge, without a renderer or a fake solver.</summary>
    private static void VerifyPersistentContacts3D(DirectoryInfo root)
    {
        var floor=new ScenePrimitive3D(Guid.NewGuid(),"Пол",true,"cube",new(0,-.5f,0),Vector3.Zero,new(20,1,20),0x445566);
        floor=floor with {Body=SceneBody3D.DefaultFor(floor)};
        var ball=new ScenePrimitive3D(Guid.NewGuid(),"Шар",true,"sphere",new(0,2,0),Vector3.Zero,Vector3.One,0xCC8844);
        ball=ball with {Body=SceneBody3D.DefaultFor(ball) with {Motion="dynamic",Density=1}};
        var anchor=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="SDK anchor",Enabled=true},
            new ForgeTransform2D(0,0,0,1,1));
        var alias=anchor with {Id=ball.Id};
        using var runtime=new EngineRuntimeService(root.FullName,[anchor,alias]);
        var probe=new NativeBehaviourProbe();runtime.AttachTrustedBehaviour(anchor.Id,probe);
        var world=probe.WorldAccess;
        var source=new Scene3DObjectId(ball.Id);var target=new Scene3DObjectId(floor.Id);
        var sentinel=new Scene3DObjectId(Guid.NewGuid());var output=new Scene3DObjectId[]{sentinel,sentinel};
        if(world.TryGetContacts3D(source,Physics3DContactSet.Active,output,out int count)||count!=0||output[0]!=sentinel)
            throw new Exception("Persistent contacts before world");
        bool jolt=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        try{runtime.ConfigureScene3D([ball,floor]);}
        catch(NotSupportedException) when(!jolt)
        {
            if(world.TryGetContacts3D(source,Physics3DContactSet.Began,output,out count)||count!=0||output[0]!=sentinel)
                throw new Exception("OFF persistent contacts fabricated");
            Console.WriteLine("3D persistent SDK: OFF rejects without writing output PASS");return;
        }
        if(!jolt)throw new Exception("Unexpected Jolt backend");
        if(EngineRuntimeService.QueryNativeAbiMinor()<26)
        {
            if(world.TryGetContacts3D(source,Physics3DContactSet.Active,output,out count)||count!=0||output[0]!=sentinel)
                throw new Exception("Old ABI persistent contacts fabricated");
            return;
        }
        runtime.SetPaused(true);
        foreach(var set in Enum.GetValues<Physics3DContactSet>())
            if(!world.TryGetContacts3D(source,set,output,out count)||count!=0||output[0]!=sentinel)
                throw new Exception("Persistent contacts not empty before solve");
        int Read(Physics3DContactSet set)
        {
            output[0]=output[1]=sentinel;
            if(!world.TryGetContacts3D(source,set,output,out int n)||n>1||output[1]!=sentinel||
                (n==1?output[0]!=target:output[0]!=sentinel))throw new Exception("Persistent SDK partner mapping/capacity");
            return n;
        }
        int began=0,ended=0;bool slept=false;
        for(int i=0;i<360;i++)
        {
            runtime.Step();int added=Read(Physics3DContactSet.Began);began+=added;
            if(added!=0)
            {
                if(Read(Physics3DContactSet.Began)!=1||
                    world.TryGetContacts3D(source,Physics3DContactSet.Began,Span<Scene3DObjectId>.Empty,out count)||count!=1)
                    throw new Exception("Persistent SDK non-consuming snapshot / capacity");
                if(!world.TryGetContacts3D(target,Physics3DContactSet.Began,output,out count)||count!=1||output[0]!=source)
                    throw new Exception("Persistent SDK symmetric begin");
            }
            ended+=Read(Physics3DContactSet.Ended);
            if(i>200)
            {
                if(Read(Physics3DContactSet.Active)!=1||
                    !world.TryGetLastStepContacts3D(source,output,out count))
                    throw new Exception("Persistent SDK lost sleeping partner");
                slept|=count==0;
            }
        }
        if(began!=1||ended!=0||!slept||!world.TrySetPhysicsVelocity3D(source,new(0,8,0)))
            throw new Exception($"Persistent SDK resting state: {began}/{ended}/{slept}");
        for(int i=0;i<12;i++)
        {
            runtime.Step();ended+=Read(Physics3DContactSet.Ended);
        }
        if(ended!=1||Read(Physics3DContactSet.Active)!=0)throw new Exception("Persistent SDK one real exit");
        bool reentered=false;
        for(int i=0;i<180&&!reentered;i++){runtime.Step();reentered=Read(Physics3DContactSet.Began)==1;}
        if(!reentered||Read(Physics3DContactSet.Active)!=1)throw new Exception("Persistent SDK second landing");
        runtime.ConfigureScene3D([floor]);
        output[0]=sentinel;
        if(world.TryGetContacts3D(source,Physics3DContactSet.Active,output,out count)||count!=0||output[0]!=sentinel||
            !world.TryGetContacts3D(target,Physics3DContactSet.Active,output,out count)||count!=0||output[0]!=sentinel)
            throw new Exception("Persistent SDK scene replacement leaked previous pairs");
        runtime.Dispose();
        if(world.TryGetContacts3D(target,Physics3DContactSet.Active,output,out count)||count!=0||output[0]!=sentinel)
            throw new Exception("Persistent SDK read after disposal");
        Console.WriteLine("3D persistent SDK: actual Jolt Begin/End, sleep retention, symmetric UUIDs, capacity, re-entry and scene replacement PASS");
    }

    /// <summary>Exercise the last-step contact sample in actual F5 and exported standalone windows.</summary>
    private async Task VerifyContact3DLabAsync(DirectoryInfo root)
    {
        VerifyPersistentContacts3D(root);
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
