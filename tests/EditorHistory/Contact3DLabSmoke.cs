using System.Numerics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Real managed joint lifecycle, separate scene UUIDs and current-world token ownership.</summary>
    private static void VerifyDistanceJointSdk3D(DirectoryInfo root)
    {
        var pin=new ScenePrimitive3D(Guid.NewGuid(),"Опора",true,"cube",new(0,5,0),new(0,0,90),new(.4f),0x445566);
        pin=pin with{Body=SceneBody3D.DefaultFor(pin)};
        var bob=new ScenePrimitive3D(Guid.NewGuid(),"Маятник",true,"sphere",new(0,4,0),Vector3.Zero,new(.6f),0xCC8844);
        bob=bob with{Body=SceneBody3D.DefaultFor(bob) with{Motion="dynamic",Density=1}};
        var sensor=pin with{Id=Guid.NewGuid(),Name="Зона",Body=pin.Body!.Value with{Sensor=true}};
        var anchor=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="SDK anchor",Enabled=true},new ForgeTransform2D(0,0,0,1,1));
        using var runtime=new EngineRuntimeService(root.FullName,[anchor,anchor with{Id=bob.Id}]);
        var probe=new NativeBehaviourProbe();runtime.AttachTrustedBehaviour(anchor.Id,probe);var world=probe.WorldAccess;
        var description=new DistanceJoint3DDescription(new(pin.Id),new(bob.Id),2,new(1,0,0));
        if(!description.IsValid||(description with{Hertz=float.NaN}).IsValid||(description with{DampingRatio=.5f}).IsValid||
            (description with{Second=description.First}).IsValid||world.TryCreateDistanceJoint3D(description,out var unready)||unready.IsValid)
            throw new Exception("3D joint SDK pre-world validation");
        bool jolt=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        bool supported=jolt&&EngineRuntimeService.QueryNativeAbiMinor()>=29;
        try{runtime.ConfigureScene3D([pin,bob,sensor]);}
        catch(NotSupportedException) when(!jolt)
        {
            if(world.TryCreateDistanceJoint3D(description,out var none)||none.IsValid)throw new Exception("Unavailable Jolt created joint");
            Console.WriteLine("3D joint SDK: unavailable native guard PASS");return;
        }
        if(!supported)
        {
            if(world.TryCreateDistanceJoint3D(description,out var none)||none.IsValid)throw new Exception("Old ABI created joint");
            Console.WriteLine("3D joint SDK: legacy ABI guard PASS");return;
        }
        runtime.SetPaused(true);
        if(world.TryCreateDistanceJoint3D(description with{First=new(sensor.Id)},out _)||
            world.TryCreateDistanceJoint3D(description with{Second=new(Guid.NewGuid())},out _)||
            !world.TryCreateDistanceJoint3D(description,out var handle)||!handle.IsValid||handle.WorldId!=world.Id||
            !world.TryReadDistanceJoint3D(handle,out var state)||state.First!=description.First||state.Second!=description.Second||
            Vector3.Distance(state.WorldAnchorFirst,new(0,6,0))>.001f||MathF.Abs(state.CurrentLength-2)>.001f)
            throw new Exception("3D joint SDK real creation and rotated COM anchors");
        if(!world.TrySetPhysicsVelocity3D(description.Second,new(2,0,0)))throw new Exception("Drive SDK pendulum");
        for(int i=0;i<45;i++)runtime.Step();
        if(!world.TryReadDistanceJoint3D(handle,out state)||MathF.Abs(state.CurrentLength-2)>.03f||MathF.Abs(state.WorldAnchorSecond.X)<.2f)
            throw new Exception("3D SDK pendulum not constrained");
        if(Task.Run(()=>handle.IsValid||world.TryDestroyDistanceJoint3D(handle)||world.TryCreateDistanceJoint3D(description,out _)).GetAwaiter().GetResult())
            throw new Exception("Joint SDK crossed simulation thread");
        if(!world.TryDestroyDistanceJoint3D(handle)||handle.IsValid||world.TryReadDistanceJoint3D(handle,out state)||state!=default||
            !world.TryCreateDistanceJoint3D(description with{Hertz=3,DampingRatio=.7f},out var spring)||!spring.IsValid||
            !world.TryReadDistanceJoint3D(spring,out state)||state.Hertz!=3||state.DampingRatio!=.7f)
            throw new Exception("3D SDK spring lifecycle");
        runtime.ConfigureScene3D([pin,bob]);
        if(spring.IsValid||world.TryDestroyDistanceJoint3D(spring)||!world.TryCreateDistanceJoint3D(description,out var next)||!next.IsValid)
            throw new Exception("Scene replacement leaked previous joint");
        runtime.Dispose();
        if(next.IsValid||world.TryDestroyDistanceJoint3D(next)||world.TryReadDistanceJoint3D(next,out state)||state!=default)
            throw new Exception("Disposed SDK joint retained");
        using var foreignRuntime=new EngineRuntimeService(root.FullName,[anchor]);
        foreignRuntime.ConfigureScene3D([pin,bob]);var foreignProbe=new NativeBehaviourProbe();
        foreignRuntime.AttachTrustedBehaviour(anchor.Id,foreignProbe);var foreign=foreignProbe.WorldAccess;
        if(foreign.TryReadDistanceJoint3D(next,out var stale)||stale!=default||foreign.TryDestroyDistanceJoint3D(next)||
            !foreign.TryCreateDistanceJoint3D(description,out var foreignJoint)||!foreignJoint.IsValid)
            throw new Exception("New world reused previous 3D joint token");
        Console.WriteLine("3D distance joint SDK: real Jolt, rotated anchors, pendulum, spring, thread and generation guards PASS");
    }

    /// <summary>Exercise the independent native sensor SDK on a real passing dynamic body.</summary>
    private static void VerifySensorSdk3D(DirectoryInfo root)
    {
        var zone=new ScenePrimitive3D(Guid.NewGuid(),"Зона",true,"cube",new(0,2,0),Vector3.Zero,new(8,.6f,4),0x9875CF);
        zone=zone with{Body=SceneBody3D.DefaultFor(zone) with{Sensor=true}};
        var floor=new ScenePrimitive3D(Guid.NewGuid(),"Пол",true,"cube",new(0,-.5f,0),Vector3.Zero,new(10,1,10),0x445566);
        floor=floor with{Body=SceneBody3D.DefaultFor(floor)};
        var ball=new ScenePrimitive3D(Guid.NewGuid(),"Шар",true,"sphere",new(0,4,0),Vector3.Zero,Vector3.One,0xCC8844);
        ball=ball with{Body=SceneBody3D.DefaultFor(ball) with{Motion="dynamic",Density=1}};
        var anchor=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="SDK anchor",Enabled=true},
            new ForgeTransform2D(0,0,0,1,1));
        var alias=anchor with{Id=ball.Id};
        using var runtime=new EngineRuntimeService(root.FullName,[anchor,alias]);
        var probe=new NativeBehaviourProbe();runtime.AttachTrustedBehaviour(anchor.Id,probe);
        var world=probe.WorldAccess;
        var source=new Scene3DObjectId(ball.Id);var target=new Scene3DObjectId(zone.Id);var ground=new Scene3DObjectId(floor.Id);
        var sentinel=new Scene3DObjectId(Guid.NewGuid());var buffer=new[]{sentinel,sentinel};
        if(world.TryGetSensorContacts3D(source,Physics3DContactSet.Active,buffer,out int count)||count!=0||buffer[0]!=sentinel)
            throw new Exception("Sensor SDK before 3D world");
        var ids=new HashSet<Guid>{ball.Id,zone.Id};
        var author=SceneGraphDraft.Create("Sensor contact graph",[],sceneObjects3D:ids,dynamicBodies3D:new(){ball.Id},physicalBodies3D:ids);
        var start=author.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=author.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        author.Remove(author.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        var branch=author.AddNode(GraphNodeTypes.BranchSensorContact3D,200,40);
        var hit=author.AddNode(GraphNodeTypes.Message,420,40);author.SetProperties(hit,"hit",null,0);
        var miss=author.AddNode(GraphNodeTypes.Message,420,160);author.SetProperties(miss,"miss",null,0);
        var timer=author.AddNode(GraphNodeTypes.Timer,40,220);author.SetProperties(timer,"",null,1,repeat:true);
        author.Connect(timer,"out",branch);author.Connect(start,"out",branch);
        author.Connect(branch,"true",hit);author.Connect(branch,"false",miss);author.Connect(hit,"out",end);author.Connect(miss,"out",end);
        var programs=new Dictionary<Physics3DContactSet,CompiledGraph>();
        foreach(var set in Enum.GetValues<Physics3DContactSet>())
        {
            author.SetProperties(branch,"",ball.Id,(int)set,otherEntity:zone.Id);
            programs[set]=author.Compile();
        }
        void Graph(Physics3DContactSet set,bool expected)
        {
            var result=programs[set].Instantiate().Start(new GraphGameSnapshot(100,0,0){SensorContact3DReader=runtime});
            if(result.Message!=(expected?"hit":"miss"))throw new Exception("Native sensor contact graph result");
        }
        bool enabled=EngineRuntimeService.QueryNativeAbiMinor()>=28&&Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        try{runtime.ConfigureScene3D([ball,zone,floor]);}
        catch(NotSupportedException) when(!enabled)
        {
            if(world.TryGetSensorContacts3D(source,Physics3DContactSet.Began,buffer,out count)||count!=0||buffer[0]!=sentinel)
                throw new Exception("Unavailable sensor SDK fabricated result");
            try{Graph(Physics3DContactSet.Active,false);throw new Exception("OFF trigger graph treated as miss");}
            catch(GraphDiagnosticException error) when(error.Code=="GRAPH_PHYSICS"){}
            Console.WriteLine("3D sensor SDK/graph: unsupported backend, no buffer write PASS");return;
        }
        if(!enabled)throw new Exception("Unexpected trigger support");
        runtime.SetPaused(true);
        foreach(var set in Enum.GetValues<Physics3DContactSet>())
            if(!world.TryGetSensorContacts3D(source,set,buffer,out count)||count!=0||buffer[0]!=sentinel)
                throw new Exception("Sensor SDK not empty before solve");
        int Read(Physics3DContactSet set)
        {
            buffer[0]=buffer[1]=sentinel;
            if(!world.TryGetSensorContacts3D(source,set,buffer,out int n)||n>1||buffer[1]!=sentinel||
                (n==1?buffer[0]!=target:buffer[0]!=sentinel))throw new Exception("Sensor SDK partner mapping/capacity");
            return n;
        }
        foreach(var set in Enum.GetValues<Physics3DContactSet>())Graph(set,false);
        int began=0,ended=0;bool active=false;
        for(int i=0;i<180;i++)
        {
            runtime.Step();
            int entry=Read(Physics3DContactSet.Began),exit=Read(Physics3DContactSet.Ended);
            began+=entry;ended+=exit;
            if(entry!=0)
            {
                if(Read(Physics3DContactSet.Began)!=1||
                    world.TryGetSensorContacts3D(source,Physics3DContactSet.Began,Span<Scene3DObjectId>.Empty,out count)||count!=1||
                    !world.TryGetSensorContacts3D(target,Physics3DContactSet.Began,buffer,out count)||count!=1||buffer[0]!=source)
                    throw new Exception("Sensor SDK non-consuming symmetric entry");
            }
            if(exit!=0&&(!world.TryGetSensorContacts3D(target,Physics3DContactSet.Ended,buffer,out count)||count!=1||buffer[0]!=source))
                throw new Exception("Sensor SDK symmetric exit");
            bool inside=Read(Physics3DContactSet.Active)>0;active|=inside;
            Graph(Physics3DContactSet.Active,inside);Graph(Physics3DContactSet.Began,entry!=0);Graph(Physics3DContactSet.Ended,exit!=0);
            if(!world.TryGetContacts3D(target,Physics3DContactSet.Active,buffer,out count)||count!=0||
                !world.TryGetLastStepContacts3D(target,buffer,out count)||count!=0)
                throw new Exception("Sensor leaked into solid SDK");
        }
        if(began!=1||ended!=1||!active||Read(Physics3DContactSet.Active)!=0||
            !world.TryGetContacts3D(source,Physics3DContactSet.Active,buffer,out count)||count!=1||buffer[0]!=ground)
            throw new Exception("Sensor SDK did not pass through to solid floor");
        runtime.ConfigureScene3D([floor]);buffer[0]=buffer[1]=sentinel;
        if(world.TryGetSensorContacts3D(source,Physics3DContactSet.Active,buffer,out count)||count!=0||buffer[0]!=sentinel||
            !world.TryGetSensorContacts3D(ground,Physics3DContactSet.Active,buffer,out count)||count!=0||buffer[0]!=sentinel)
            throw new Exception("Sensor SDK scene replacement leaked previous pairs");
        runtime.Dispose();
        if(world.TryGetSensorContacts3D(ground,Physics3DContactSet.Active,buffer,out count)||count!=0||buffer[0]!=sentinel)
            throw new Exception("Sensor SDK read after disposal");
        using var authored=EngineRuntimeService.StartScene(root.FullName,[anchor],null,100,SceneMovementKeys.Default,
            graph:programs[Physics3DContactSet.Active],scene3D:[ball,zone,floor]);
        if(authored.LogicStatus!="miss")throw new Exception("Authored trigger graph initial miss");
        authored.SetPaused(true);bool graphInside=false;
        for(int i=0;i<180;i++){authored.Step();graphInside|=authored.LogicStatus=="hit";}
        if(!graphInside||authored.LogicStatus!="miss"||authored.InspectLogic()?.Error is not null)
            throw new Exception("Authored trigger graph missed entry or exit");
        Console.WriteLine("3D sensor SDK/graph: real Jolt Enter/Exit, separate solid contacts, symmetry, capacity and lifetime PASS");
    }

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
        var pairIds=new HashSet<Guid>{ball.Id,floor.Id};
        var author=SceneGraphDraft.Create("Persistent contact graph",[],sceneObjects3D:pairIds,dynamicBodies3D:new(){ball.Id},physicalBodies3D:pairIds);
        var start=author.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=author.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        author.Remove(author.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);
        var branch=author.AddNode(GraphNodeTypes.BranchPersistentContact3D,200,40);
        var hit=author.AddNode(GraphNodeTypes.Message,420,40);author.SetProperties(hit,"hit",null,0);
        var miss=author.AddNode(GraphNodeTypes.Message,420,160);author.SetProperties(miss,"miss",null,0);
        var timer=author.AddNode(GraphNodeTypes.Timer,40,220);author.SetProperties(timer,"",null,1,repeat:true);
        author.Connect(timer,"out",branch);
        author.Connect(start,"out",branch);author.Connect(branch,"true",hit);author.Connect(branch,"false",miss);
        author.Connect(hit,"out",end);author.Connect(miss,"out",end);
        var programs=new Dictionary<Physics3DContactSet,CompiledGraph>();
        foreach(var set in Enum.GetValues<Physics3DContactSet>())
        {
            author.SetProperties(branch,"",ball.Id,(int)set,otherEntity:floor.Id);
            programs[set]=author.Compile();
        }
        void Graph(Physics3DContactSet set,bool expected)
        {
            var result=programs[set].Instantiate().Start(new GraphGameSnapshot(100,0,0){PersistentContact3DReader=runtime});
            if(result.Message!=(expected?"hit":"miss"))throw new Exception("Native persistent contact graph result");
        }
        bool jolt=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        try{runtime.ConfigureScene3D([ball,floor]);}
        catch(NotSupportedException) when(!jolt)
        {
            if(world.TryGetContacts3D(source,Physics3DContactSet.Began,output,out count)||count!=0||output[0]!=sentinel)
                throw new Exception("OFF persistent contacts fabricated");
            try{Graph(Physics3DContactSet.Active,false);throw new Exception("OFF contact graph treated as miss");}
            catch(GraphDiagnosticException error) when(error.Code=="GRAPH_PHYSICS"){}
            Console.WriteLine("3D persistent SDK/graph: OFF rejects without writing output PASS");return;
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
        foreach(var set in Enum.GetValues<Physics3DContactSet>())Graph(set,false);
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
                Graph(Physics3DContactSet.Began,true);Graph(Physics3DContactSet.Active,true);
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
        Graph(Physics3DContactSet.Active,true);Graph(Physics3DContactSet.Began,false);Graph(Physics3DContactSet.Ended,false);
        if(began!=1||ended!=0||!slept||!world.TrySetPhysicsVelocity3D(source,new(0,8,0)))
            throw new Exception($"Persistent SDK resting state: {began}/{ended}/{slept}");
        for(int i=0;i<12;i++)
        {
            runtime.Step();int separation=Read(Physics3DContactSet.Ended);ended+=separation;
            if(separation!=0){Graph(Physics3DContactSet.Ended,true);Graph(Physics3DContactSet.Active,false);}
        }
        if(ended!=1||Read(Physics3DContactSet.Active)!=0)throw new Exception("Persistent SDK one real exit");
        bool reentered=false;
        for(int i=0;i<180&&!reentered;i++){runtime.Step();reentered=Read(Physics3DContactSet.Began)==1;}
        if(!reentered||Read(Physics3DContactSet.Active)!=1)throw new Exception("Persistent SDK second landing");
        Graph(Physics3DContactSet.Began,true);Graph(Physics3DContactSet.Active,true);
        runtime.ConfigureScene3D([floor]);
        output[0]=sentinel;
        if(world.TryGetContacts3D(source,Physics3DContactSet.Active,output,out count)||count!=0||output[0]!=sentinel||
            !world.TryGetContacts3D(target,Physics3DContactSet.Active,output,out count)||count!=0||output[0]!=sentinel)
            throw new Exception("Persistent SDK scene replacement leaked previous pairs");
        runtime.Dispose();
        if(world.TryGetContacts3D(target,Physics3DContactSet.Active,output,out count)||count!=0||output[0]!=sentinel)
            throw new Exception("Persistent SDK read after disposal");
        using var authoredWorld=EngineRuntimeService.StartScene(root.FullName,[anchor],null,100,SceneMovementKeys.Default,
            graph:programs[Physics3DContactSet.Active],scene3D:[ball,floor]);
        if(authoredWorld.LogicStatus!="miss")throw new Exception("Authored persistent graph initial miss");
        authoredWorld.SetPaused(true);
        for(int i=0;i<360;i++)authoredWorld.Step();
        if(authoredWorld.LogicStatus!="hit"||authoredWorld.InspectLogic()?.Error is not null)
            throw new Exception("Authored persistent graph lost sleeping contact");
        Console.WriteLine("3D persistent SDK/graph: actual Jolt Begin/End, sleep retention, symmetric UUIDs, capacity, re-entry and scene replacement PASS");
    }

    /// <summary>Verify palette, editor mode selection/undo and copied scene endpoint protection.</summary>
    private async Task VerifyPersistentContactGraphEditorAsync(DirectoryInfo root)
    {
        var project=await _projectService.Create3DContactLabAsync(root.FullName,"Проверка постоянных контактов");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var original=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Contact lab graph missing");
        var branch=original.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchLastContact3D);
        var document=original.Document with {Nodes=original.Document.Nodes.Select(n=>n.Id==branch.Id?n with
        {NodeTypeId=GraphNodeTypes.BranchPersistentContact3D,Properties=new(n.Properties){["contact_set"]=System.Text.Json.JsonSerializer.SerializeToElement(1)}}:n).ToArray()};
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,document,original.Digest);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Persistent graph missing");
        var bodies=ProjectService.GraphPhysicalBodies3D(scene);
        if(!ProjectService.GraphContactReferences3D(source.Document).SetEquals(bodies)||!ProjectService.GraphReferences3D(source.Document).SetEquals(bodies))
            throw new Exception("Persistent graph reference protection");
        var dialog=new GraphEditorWindow(project,scene,source);var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            var category=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GraphPaletteCategory");
            var palette=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GraphPaletteType");
            category.SelectedIndex=3;
            dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="GraphPaletteSearch").Text=GraphNodeTypes.BranchPersistentContact3D;
            await Task.Delay(60);
            if(palette.Items.Count!=1||palette.SelectedItem?.ToString()!=EditorLocalization.Get("GraphPersistentContact3DCondition"))
                throw new Exception("Persistent graph palette exact ID");
            dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="FindGraphNodeText").Text=branch.Id.ToString("D");
            await Task.Delay(45);Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(65);
            ComboBox Mode()=>dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="PersistentContact3DSetInput");
            if(Mode().SelectedIndex!=1||dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Contact3DFromInput").Items.Count!=2||
                dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Contact3DToInput").Items.Count!=1)
                throw new Exception("Persistent graph inspector mode/endpoints");
            Mode().SelectedIndex=2;Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(65);
            if(Mode().SelectedIndex!=2)throw new Exception("Persistent graph mode edit");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(65);
            if(Mode().SelectedIndex!=1)throw new Exception("Persistent graph mode undo");
        }
        finally{dialog.Close(false);await opened;}
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия постоянных контактов");
        var graph=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Persistent graph copy missing");
        if(!ProjectService.GraphContactReferences3D(graph.Document).SetEquals(ProjectService.GraphPhysicalBodies3D(copy))||
            ProjectService.GraphContactReferences3D(graph.Document).Overlaps(bodies)||
            SceneGraphDraft.ReadValue(graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchPersistentContact3D),"contact_set")!="1"||
            (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=saved.Digest)
            throw new Exception("Persistent graph copied endpoints/mode or source changed");
        Console.WriteLine("3D persistent graph: localized palette, mode inspector and undo, copied UUID and source isolation PASS");
    }

    /// <summary>Verify palette, editor mode selection/undo and copied scene endpoint protection.</summary>
    private async Task VerifySensorContactGraphEditorAsync(DirectoryInfo root)
    {
        var project=await _projectService.Create3DContactLabAsync(root.FullName,"Проверка триггеров 3D");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var items=ScenePrimitives3D.Read(scene).Select(p=>p.Body is {Motion:"static"} body?p with{Body=body with{Sensor=true}}:p).ToArray();
        scene=ScenePrimitives3D.Write(scene,items);await _projectService.SaveSceneAsync(project,scene);
        var original=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Contact lab graph missing");
        var branch=original.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchLastContact3D);
        var document=original.Document with {Nodes=original.Document.Nodes.Select(n=>n.Id==branch.Id?n with
        {NodeTypeId=GraphNodeTypes.BranchSensorContact3D,Properties=new(n.Properties){["contact_set"]=System.Text.Json.JsonSerializer.SerializeToElement(1)}}:n).ToArray()};
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,document,original.Digest);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Sensor graph missing");
        var bodies=ProjectService.GraphPhysicalBodies3D(scene);
        if(!ProjectService.GraphContactReferences3D(source.Document).SetEquals(bodies)||!ProjectService.GraphReferences3D(source.Document).SetEquals(bodies))
            throw new Exception("Sensor graph reference protection");
        var dialog=new GraphEditorWindow(project,scene,source);var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            var category=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GraphPaletteCategory");
            var palette=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GraphPaletteType");
            category.SelectedIndex=3;
            dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="GraphPaletteSearch").Text=GraphNodeTypes.BranchSensorContact3D;
            await Task.Delay(60);
            if(palette.Items.Count!=1||palette.SelectedItem?.ToString()!=EditorLocalization.Get("GraphSensorContact3DCondition"))
                throw new Exception("Sensor graph palette exact ID");
            dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="FindGraphNodeText").Text=branch.Id.ToString("D");
            await Task.Delay(45);Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(65);
            ComboBox Mode()=>dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="PersistentContact3DSetInput");
            if(Mode().SelectedIndex!=1||dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Contact3DFromInput").Items.Count!=2||
                dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Contact3DToInput").Items.Count!=1)
                throw new Exception("Sensor graph inspector mode/endpoints");
            Mode().SelectedIndex=2;Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(65);
            if(Mode().SelectedIndex!=2)throw new Exception("Sensor graph mode edit");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(65);
            if(Mode().SelectedIndex!=1)throw new Exception("Sensor graph mode undo");
        }
        finally{dialog.Close(false);await opened;}
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия триггеров 3D");
        var graph=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Sensor graph copy missing");
        if(!ProjectService.GraphContactReferences3D(graph.Document).SetEquals(ProjectService.GraphPhysicalBodies3D(copy))||
            ProjectService.GraphContactReferences3D(graph.Document).Overlaps(bodies)||
            SceneGraphDraft.ReadValue(graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchSensorContact3D),"contact_set")!="1"||
            (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=saved.Digest)
            throw new Exception("Sensor graph copied endpoints/mode or source changed");
        Console.WriteLine("3D sensor graph: localized palette, mode inspector and undo, copied UUID and source isolation PASS");
    }

    /// <summary>Event-only world: catch up at 12 FPS without a timer, report each real Jolt transition exactly once.</summary>
    private static void VerifyContact3DEventCatchUp(DirectoryInfo root)
    {
        var floor=new ScenePrimitive3D(Guid.NewGuid(),"Floor",true,"cube",new(0,-.5f,0),Vector3.Zero,new(8,1,8),0x445566);
        floor=floor with {Body=SceneBody3D.DefaultFor(floor)};
        var ball=new ScenePrimitive3D(Guid.NewGuid(),"Ball",true,"sphere",new(0,2,0),Vector3.Zero,Vector3.One,0xCC8844);
        ball=ball with {Body=SceneBody3D.DefaultFor(ball) with {Motion="dynamic",Density=1}};
        var ids=new HashSet<Guid>{floor.Id,ball.Id};
        var draft=SceneGraphDraft.Create("3D contact event only",[],sceneObjects3D:ids,physicalBodies3D:ids,dynamicBodies3D:new(){ball.Id});
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);draft.Connect(start,"out",end);
        var begins=draft.AddVariable("Begins",0);var ends=draft.AddVariable("Ends",0);
        foreach(var (type,variable) in new[]{(GraphNodeTypes.ContactEnter3D,begins),(GraphNodeTypes.ContactExit3D,ends)})
        {
            var entry=draft.AddNode(type,40,300);draft.SetProperties(entry,"",ball.Id,0,otherEntity:floor.Id);
            var count=draft.AddNode(GraphNodeTypes.AddInt,300,300);draft.SetProperties(count,"",variable,1);
            draft.Connect(entry,"out",count);draft.Connect(count,"out",end);
        }
        var graph=draft.Compile();bool jolt=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        // An event-only graph without live physics must fault, not quietly fabricate a transition.
        using(var absent=EngineRuntimeService.StartScene(root.FullName,[],null,100,SceneMovementKeys.Default,graph:graph))
        {
            absent.Update(5.0/60);
            if(absent.InspectLogic() is not {Error:var fault,Variables:var empty}||fault?.Contains("GRAPH_PHYSICS")!=true||
                empty.Any(v=>v.Value!=0))throw new Exception("Unavailable 3D event dispatched a false transition");
        }
        EngineRuntimeService world;
        try{world=EngineRuntimeService.StartScene(root.FullName,[],null,100,SceneMovementKeys.Default,graph:graph,scene3D:[floor,ball]);}
        catch(NotSupportedException) when(!jolt){return;}
        using(world)
        {
            int Count(Guid variable)=>world.InspectLogic()!.Variables.Single(v=>v.Id==variable).Value;
            if(EngineRuntimeService.QueryNativeAbiMinor()<26||!jolt)
            {
                world.Update(5.0/60);
                if(world.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS")!=true||Count(begins)!=0||Count(ends)!=0)
                    throw new Exception("Unavailable 3D event produced a transition");
                return;
            }
            if(graph.HasTimers||graph.HasKeyBindings||graph.HasUiBindings)throw new Exception("Event catch-up fixture must be event-only");
            for(int i=0;i<72;i++)world.Update(5.0/60);
            var pair=GraphContactPair.Create(ball.Id,floor.Id);
            if(Count(begins)!=1||Count(ends)!=0||world.InspectLogic() is not {EventType:"GraphContactEnter3D",Error:null} began||
                began.EntityId!=pair.First||began.OtherEntityId!=pair.Second||
                !world.TryQueryScene3DLastStepContacts(new Scene3DObjectId(ball.Id),out var raw)||raw.Length!=0)
                throw new Exception("3D event-only catch-up lost/duplicated a landing or sleep");
            if(!world.TryWriteScene3DBody(new Scene3DObjectId(ball.Id),ProjectForge.ManagedRuntime.ScenePhysics3DCommandKind.Velocity,new(0,8,0)))
                throw new Exception("3D event-only launch");
            for(int i=0;i<3;i++)world.Update(5.0/60);
            if(Count(ends)!=1||Count(begins)!=1||world.InspectLogic() is not {EventType:"GraphContactExit3D",Error:null} exited||
                exited.EntityId!=pair.First||exited.OtherEntityId!=pair.Second)
                throw new Exception("3D event-only catch-up lost/duplicated exit");
            for(int i=0;i<72;i++)world.Update(5.0/60);
            if(Count(begins)!=2||Count(ends)!=1)throw new Exception("3D event-only catch-up second landing");
        }
        Console.WriteLine("3D contact events: real event-only catch-up at 12 FPS, debug pair, no timer or sleep duplicates PASS");
    }

    /// <summary>Observe mixed solid and sensor pairs at 12 FPS without timers or duplicate transitions.</summary>
    private static void VerifySensor3DEventCatchUp(DirectoryInfo root)
    {
        var ball=new ScenePrimitive3D(Guid.Parse("00000000-0000-0000-0000-000000000001"),"Ball",true,"sphere",new(0,4,0),Vector3.Zero,Vector3.One,0xCC8844);
        ball=ball with{Body=SceneBody3D.DefaultFor(ball) with{Motion="dynamic",Density=1}};
        var zone=new ScenePrimitive3D(Guid.Parse("00000000-0000-0000-0000-000000000002"),"Zone",true,"cube",new(0,2,0),Vector3.Zero,new(8,.6f,4),0x9875CF);
        zone=zone with{Body=SceneBody3D.DefaultFor(zone) with{Sensor=true}};
        var floor=new ScenePrimitive3D(Guid.Parse("00000000-0000-0000-0000-000000000003"),"Floor",true,"cube",new(0,-.5f,0),Vector3.Zero,new(8,1,8),0x445566);
        floor=floor with{Body=SceneBody3D.DefaultFor(floor)};
        var ids=new HashSet<Guid>{floor.Id,ball.Id,zone.Id};
        var draft=SceneGraphDraft.Create("3D sensor events",[],sceneObjects3D:ids,physicalBodies3D:ids,dynamicBodies3D:new(){ball.Id});
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        draft.Remove(draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id);draft.Connect(start,"out",end);
        var begins=draft.AddVariable("Sensor begins",0);var ends=draft.AddVariable("Sensor ends",0);
        var contacts=draft.AddVariable("Solid landing",0);var falsePairs=draft.AddVariable("Wrong pair kind",0);
        foreach(var (type,variable,target) in new[]{(GraphNodeTypes.SensorEnter3D,begins,zone.Id),(GraphNodeTypes.SensorExit3D,ends,zone.Id),
            (GraphNodeTypes.ContactEnter3D,contacts,floor.Id),(GraphNodeTypes.ContactEnter3D,falsePairs,zone.Id),(GraphNodeTypes.SensorEnter3D,falsePairs,floor.Id)})
        {
            var entry=draft.AddNode(type,40,300);draft.SetProperties(entry,"",ball.Id,0,otherEntity:target);
            var count=draft.AddNode(GraphNodeTypes.AddInt,300,300);draft.SetProperties(count,"",variable,1);
            draft.Connect(entry,"out",count);draft.Connect(count,"out",end);
        }
        var graph=draft.Compile();
        using(var absent=EngineRuntimeService.StartScene(root.FullName,[],null,100,SceneMovementKeys.Default,graph:graph))
        {
            absent.Update(5.0/60);
            if(absent.InspectLogic() is not{Error:var fault,Variables:var empty}||fault?.Contains("GRAPH_PHYSICS")!=true||empty.Any(v=>v.Value!=0))
                throw new Exception("Unavailable 3D trigger dispatched a false event");
        }
        bool jolt=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1"&&EngineRuntimeService.QueryNativeAbiMinor()>=28;
        EngineRuntimeService world;
        try{world=EngineRuntimeService.StartScene(root.FullName,[],null,100,SceneMovementKeys.Default,graph:graph,scene3D:[floor,ball,zone]);}
        catch(NotSupportedException) when(!jolt){Console.WriteLine("3D sensor events: unsupported backend guard PASS");return;}
        using(world)
        {
            if(!jolt||graph.HasTimers||graph.HasKeyBindings||graph.HasUiBindings)throw new Exception("Unexpected trigger backend or timer binding");
            int Count(Guid variable)=>world.InspectLogic()!.Variables.Single(v=>v.Id==variable).Value;
            bool observedEnter=false,observedExit=false;
            for(int i=0;i<72;i++)
            {
                world.Update(5.0/60);
                var debug=world.InspectLogic();
                if(debug?.Error is not null)throw new Exception(debug.Error);
                if(debug is{EventType:"GraphSensorEnter3D",EntityId:var first,OtherEntityId:var second})
                    observedEnter|=first==ball.Id&&second==zone.Id;
                if(debug is{EventType:"GraphSensorExit3D",EntityId:var a,OtherEntityId:var b})
                    observedExit|=a==ball.Id&&b==zone.Id;
            }
            if(Count(begins)!=1||Count(ends)!=1||Count(contacts)!=1||Count(falsePairs)!=0||!observedEnter||!observedExit)
                throw new Exception($"3D trigger catch-up lost/duplicated transition or mixed kinds: {Count(begins)}/{Count(ends)}/{Count(contacts)}/{Count(falsePairs)}");
            if(!world.TryWriteScene3DBody(new Scene3DObjectId(ball.Id),ProjectForge.ManagedRuntime.ScenePhysics3DCommandKind.Velocity,new(0,8,0)))
                throw new Exception("3D trigger event-only relaunch");
            for(int i=0;i<72;i++)world.Update(5.0/60);
            if(Count(begins)!=3||Count(ends)!=3||Count(contacts)!=2||Count(falsePairs)!=0)
                throw new Exception($"3D trigger event-only re-entry: {Count(begins)}/{Count(ends)}/{Count(contacts)}/{Count(falsePairs)}");
        }
        Console.WriteLine("3D trigger events: catch-up at 12 FPS, real repeated crossings, separate snapshot kinds PASS");
    }

    /// <summary>Exercise persistent contact HUD, true transition counts, keyboard/button launch and exact standalone export.</summary>
    private async Task VerifyPersistentContactLabAsync(DirectoryInfo root)
    {
        VerifyContact3DEventCatchUp(root);
        VerifySensor3DEventCatchUp(root);
        if(!ProjectTemplateChoice.Items.OfType<ComboBoxItem>().Any(item=>item.Name=="Template3DPersistentContactLabOption"))
            throw new Exception("Persistent contact lab missing from start screen");
        var project=await _projectService.Create3DPersistentContactLabAsync(root.FullName,"Постоянные контакты");
        var other=await _projectService.Create3DPersistentContactLabAsync(root.FullName,"Копия лаборатории");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var duplicate=await _projectService.LoadMainSceneAsync(other);
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Persistent lab graph");
        var otherGraph=await ProjectService.LoadSceneGraphAsync(other,duplicate)??throw new Exception("Persistent lab duplicate graph");
        var items=ScenePrimitives3D.Read(scene);
        var sphere=items.Single(p=>p.Body is {Motion:"dynamic"});
        var floor=items.Single(p=>p.Body is {Motion:"static"});
        var hud=SceneHud.Read(scene);
        var labels=hud.Texts.Where(t=>t.Binding is not null).ToArray();
        var directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        if(items.Length!=3||labels.Length!=4||hud.Buttons.Length!=1||
            graph.Document.GraphId==otherGraph.Document.GraphId||items.Select(p=>p.Id).Intersect(ScenePrimitives3D.Read(duplicate).Select(p=>p.Id)).Any()||
            !ProjectService.GraphContactReferences3D(graph.Document).SetEquals([sphere.Id,floor.Id])||
            graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.BranchPersistentContact3D)!=2||
            graph.Document.Nodes.Count(n=>GraphNodeTypes.IsContactEvent3D(n.NodeTypeId))!=2||
            !graph.Compiled.ContactPairs3D.SequenceEqual([GraphContactPair.Create(sphere.Id,floor.Id)])||graph.Compiled.ContactPairs.Length!=0||
            !File.ReadAllText(Path.Combine(directory,"README.md")).Contains("ABI 1.26"))
            throw new Exception("Persistent lab template independence, graph, HUD or instructions");
        var pair=GraphContactPair.Create(sphere.Id,floor.Id);
        var reversed=new GraphContactPair(pair.Second,pair.First);
        var instance=graph.Compiled.Instantiate();
        if(!instance.HasContactEvent3D(reversed,true)||!instance.HasContactEvent3D(reversed,false)||
            instance.HasContactEvent3D(reversed with {Sensor=true},true)||
            instance.ContactChanged(pair,true,GraphCompiler.MaxNodes).Trace.Length!=0)
            throw new Exception("3D contact event identity or 2D isolation");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия событий 3D");
        var copyGraph=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("3D event copied graph");
        if(!ProjectService.GraphContactReferences3D(copyGraph.Document).SetEquals(ProjectService.GraphPhysicalBodies3D(copy))||
            ProjectService.GraphContactReferences3D(copyGraph.Document).Overlaps([sphere.Id,floor.Id])||
            copyGraph.Compiled.ContactPairs3D.Length!=1)
            throw new Exception("3D event copy remap");
        var draft=new SceneGraphDraft(graph.Document,[],sceneObjects3D:ProjectService.GraphObjects3D(scene),
            dynamicBodies3D:ProjectService.GraphDynamicBodies3D(scene),physicalBodies3D:ProjectService.GraphPhysicalBodies3D(scene),
            sceneButtons:ProjectService.GraphButtons(scene));
        var entry=graph.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.ContactEnter3D);
        try{draft.AddNode(GraphNodeTypes.ContactEnter3D,0,0);throw new Exception("Reversed duplicate 3D event accepted");}
        catch(InvalidOperationException error) when(error.Message==EditorLocalization.Get("GraphContactEvent3DInvalid")){}
        draft.SetProperties(entry.Id,"",floor.Id,0,otherEntity:sphere.Id);
        if(!draft.Compile().ContactPairs3D.SequenceEqual([pair])||!draft.CanUndo)
            throw new Exception("3D event reversed edit");
        draft.Undo(false);
        if(!draft.Compile().ContactPairs3D.SequenceEqual([pair]))
            throw new Exception("3D event reversed edit/undo");
        var dialog=new GraphEditorWindow(project,scene,await ProjectService.ReadSceneGraphSourceAsync(project,scene));var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            var category=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GraphPaletteCategory");
            var palette=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GraphPaletteType");
            category.SelectedIndex=1;
            dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="GraphPaletteSearch").Text=GraphNodeTypes.ContactEnter3D;
            await Task.Delay(50);
            if(palette.Items.Count!=1||palette.SelectedItem?.ToString()!=EditorLocalization.Get("GraphContactEnter3D"))
                throw new Exception("3D contact event palette category");
            dialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="FindGraphNodeText").Text=entry.Id.ToString("D");
            await Task.Delay(40);
            dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphFindGo"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if(dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Contact3DFromInput").Items.Count!=2||
                dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Contact3DToInput").Items.Count!=1||
                dialog.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name=="PersistentContact3DSetInput"))
                throw new Exception("3D contact event inspector physical endpoints");
        }
        finally{dialog.Close(false);await opened;}
        var priorProject=_currentProject;var priorScene=_currentScene;
        bool jolt=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        try
        {
            _currentProject=project;_currentScene=scene;
            try{StartRuntimeLevel(scene,[scene],null,new Dictionary<Guid,SceneGraphAsset>{{scene.SceneId,graph}});}
            catch(NotSupportedException e) when(!jolt&&e.Message==EditorLocalization.Get("Scene3DPhysicsUnavailable")){return;}
            await Task.Delay(150);
            var view=_runtimePreview??throw new Exception("Persistent lab F5 window");
            var world=_runtimeService??throw new Exception("Persistent lab world");
            if(!jolt||EngineRuntimeService.QueryNativeAbiMinor()<26)
            {
                if(world.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS")!=true)
                    throw new Exception("Persistent lab unavailable treated as miss");
                return;
            }
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F7});
            if(!_runtimePaused)throw new Exception("Persistent lab F7 did not pause");
            world.SetPreviewFocus(true);
            void Run(int steps){for(int i=0;i<steps;i++)world.Step();}
            int Value(int index)=>world.ReadHudValue(labels[index].Binding!)??-1;
            void AssertValues(int active,int raw,int begins,int ends)
            {
                var values=Enumerable.Range(0,4).Select(Value).ToArray();
                if(!values.SequenceEqual(new[]{active,raw,begins,ends})||world.InspectLogic()?.Error is not null||
                    world.CaptureScene3D().Single(p=>p.Id==floor.Id).Rgb!=(active==1?0x68C69B:0x526B83))
                    throw new Exception("Persistent lab HUD/tint: "+string.Join("/",values));
                view.Render(world.CaptureSnapshot());
                foreach(var (label,v) in labels.Zip(values))
                    if(!view.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==ProjectForge.GameUI.HudLayout.DisplayText(label,v)))
                        throw new Exception("Persistent lab visible HUD value");
            }
            // An early launch must do nothing while separated.
            if(!world.SetGraphKey("J",true))throw new Exception("Persistent lab launch key");
            Run(1);world.SetGraphKey("J",false);Run(1);
            AssertValues(0,0,0,0);
            Run(360);AssertValues(1,0,1,0);
            CaptureTestWindow(view,"3d-persistent-contact-sleep");
            if(!world.SetGraphKey("J",true))throw new Exception("Persistent lab launch from sleep");
            Run(1);world.SetGraphKey("J",false);Run(12);
            AssertValues(0,0,1,1);
            Run(360);AssertValues(1,0,2,1);
            var button=view.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Tag,hud.Buttons.Single().Id));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Run(13);
            AssertValues(0,0,2,2);
            Run(360);AssertValues(1,0,3,2);
            if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=graph.Digest||
                !ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).SequenceEqual(items))
                throw new Exception("Persistent lab F5 changed authored content");
        }
        finally{StopRuntime();_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();}
        string package=Path.Combine(root.FullName,"Persistent lab package"),output=Path.Combine(root.FullName,"Persistent lab export");
        Directory.CreateDirectory(Path.Combine(package,"Engine"));Directory.CreateDirectory(Path.Combine(package,"Editor"));Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(package,"Project Forge.exe"),"fixture");
        File.WriteAllText(Path.Combine(package,"Engine","forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(package,"Engine","runtime-files.txt"),"");
        File.WriteAllText(Path.Combine(package,"jolt.txt"),"MIT test fixture");
        string exe=await ProjectService.ExportGameAsync(package,output,project,scene);
        var exported=await _projectService.OpenAsync(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"));
        var exportedScene=await _projectService.LoadMainSceneAsync(exported);
        var exportedGraph=await ProjectService.LoadSceneGraphAsync(exported,exportedScene);
        if(exportedGraph?.Digest!=graph.Digest||!ScenePrimitives3D.Read(exportedScene).SequenceEqual(items)||
            !SceneHud.Read(exportedScene).Texts.SequenceEqual(hud.Texts))
            throw new Exception("Persistent lab export changed authored scene, graph or HUD");
        var game=RuntimePreviewWindow.OpenGame(exported.ProjectFilePath,Path.Combine(root.FullName,"Persistent lab saves"));
        try
        {
            game.Show();
            bool Visible(int index,int value)=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==ProjectForge.GameUI.HudLayout.DisplayText(labels[index],value));
            for(int i=0;i<100&&!Visible(2,1);i++)await Task.Delay(50);
            if(!Visible(0,1)||!Visible(2,1)||game.GetVisualDescendants().OfType<CheckBox>().Any(c=>c.Name=="Physics3DContactToggle"))
                throw new Exception("Persistent lab standalone HUD or leaked F8");
            game.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Tag,hud.Buttons.Single().Id)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100&&!Visible(3,1);i++)await Task.Delay(50);
            if(!Visible(3,1))throw new Exception("Persistent lab standalone launch did not create an exit");
        }
        finally{game.Close();}
        Console.WriteLine("3D persistent contact lab: independent projects, actual Jolt sleep/launch/three landings, HUD, exact export and standalone PASS");
    }

    /// <summary>Exercise the category template with real solver events, an editable mask, F5 and standalone export.</summary>
    private async Task VerifyCollisionFilterLabAsync(DirectoryInfo root)
    {
        if(!ProjectTemplateChoice.Items.OfType<ComboBoxItem>().Any(item=>item.Name=="Template3DCollisionFilterLabOption"))
            throw new Exception("Collision filter lab missing from start screen");
        var project=await _projectService.Create3DCollisionFilterLabAsync(root.FullName,"Категории · лаборатория");
        var duplicate=await _projectService.Create3DCollisionFilterLabAsync(root.FullName,"Категории · второй проект");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var other=await _projectService.LoadMainSceneAsync(duplicate);
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Collision filter lab graph");
        var otherGraph=await ProjectService.LoadSceneGraphAsync(duplicate,other)??throw new Exception("Collision filter lab duplicate graph");
        var items=ScenePrimitives3D.Read(scene);
        var balls=items.Where(p=>p.Body is {Motion:"dynamic"}).OrderBy(p=>p.Position.X).ToArray();
        var pads=items.Where(p=>p.Body is {CollisionLayer:7}).OrderBy(p=>p.Position.X).ToArray();
        var catcher=items.Single(p=>p.Body is {CollisionLayer:6});
        var hud=SceneHud.Read(scene);var labels=hud.Texts.Where(t=>t.Binding is not null).ToArray();
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        if(items.Length!=7||balls.Length!=3||pads.Length!=3||labels.Length!=4||graph.Compiled.ContactPairs3D.Length!=5||
            graph.Document.GraphId==otherGraph.Document.GraphId||
            items.Select(p=>p.Id).Intersect(ScenePrimitives3D.Read(other).Select(p=>p.Id)).Any()||
            !ProjectService.GraphContactReferences3D(graph.Document).SetEquals(items.Select(p=>p.Id))||
            !balls[0].Body!.Value.HasMutualCollisionFilter(pads[0].Body!.Value)||
            balls[1].Body!.Value.HasMutualCollisionFilter(pads[1].Body!.Value)||
            balls[2].Body!.Value.HasMutualCollisionFilter(pads[2].Body!.Value)||
            !File.ReadAllText(Path.Combine(directory,"README.md")).Contains("ABI 1.27"))
            throw new Exception("Collision filter lab independent template, pair rules, HUD or instructions");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Другие категории");
        var copiedGraph=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Collision filter copied graph");
        var copiedItems=ScenePrimitives3D.Read(copy);
        if(copiedGraph.Compiled.ContactPairs3D.Length!=5||!ProjectService.GraphContactReferences3D(copiedGraph.Document).SetEquals(copiedItems.Select(p=>p.Id))||
            !copiedItems.Select(p=>p.Body).SequenceEqual(items.Select(p=>p.Body))||copiedItems.Select(p=>p.Id).Intersect(items.Select(p=>p.Id)).Any())
            throw new Exception("Copy dropped filter or remapped graph identity incorrectly");
        var priorProject=_currentProject;var priorScene=_currentScene;
        bool supported=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1"&&EngineRuntimeService.QueryNativeAbiMinor()>=27;
        int[] expected=[1,1,1,0];
        int[] Read(EngineRuntimeService world)=>labels.Select(t=>world.ReadHudValue(t.Binding!)??-1).ToArray();
        try
        {
            _currentProject=project;_currentScene=scene;
            try{StartRuntimeLevel(scene,[scene],null,new Dictionary<Guid,SceneGraphAsset>{{scene.SceneId,graph}});}
            catch(NotSupportedException) when(!supported)
            {Console.WriteLine("3D collision filter lab: template, copy and unsupported native guard PASS");return;}
            if(!supported)throw new Exception("Filtered template launched without ABI 1.27/Jolt");
            await Task.Delay(150);
            var view=_runtimePreview!;var world=_runtimeService!;
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F7});
            if(!_runtimePaused)throw new Exception("Collision filter lab F7 did not pause");
            for(int i=0;i<360;i++)world.Step();
            if(!Read(world).SequenceEqual(expected)||world.InspectLogic()?.Error is not null||
                !world.TryQueryScene3DContacts(new(balls[0].Id),Physics3DContactSet.Active,out var contactTop)||contactTop.Length!=1||contactTop[0].Value!=pads[0].Id||
                !world.TryQueryScene3DContacts(new(catcher.Id),Physics3DContactSet.Active,out var contactBottom)||
                !contactBottom.Select(p=>p.Value).ToHashSet().SetEquals([balls[1].Id,balls[2].Id])||
                world.CaptureScene3D().Single(p=>p.Id==pads[0].Id).Rgb!=0x68C69B)
                throw new Exception("Collision filter lab expected three true events, zero excluded: "+string.Join("/",Read(world)));
            view.Render(world.CaptureSnapshot());
            foreach(var (label,v) in labels.Zip(expected))
                if(!view.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==ProjectForge.GameUI.HudLayout.DisplayText(label,v)))
                    throw new Exception("Collision filter lab visible result");
            CaptureTestWindow(view,"3d-collision-filter-lab");
        }
        finally{StopRuntime();_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();}
        // A mask edit must change the actual contact event, not only the inspector or HUD label.
        var edited=items.Select(p=>p.Id==balls[1].Id?p with{Body=p.Body!.Value with{CollisionMask=192}}:p).ToArray();
        using(var modified=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:graph.Compiled,hud:hud,scene3D:edited))
        {
            modified.SetPaused(true);for(int i=0;i<360;i++)modified.Step();
            if(!Read(modified).SequenceEqual(new[]{1,0,1,1})||modified.InspectLogic()?.Error is not null)
                throw new Exception("Mask edit did not produce the newly permitted actual contact: "+string.Join("/",Read(modified)));
        }
        if(!ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).SequenceEqual(items))
            throw new Exception("Runtime experiment modified the project");
        string package=Path.Combine(root.FullName,"Filter lab package"),output=Path.Combine(root.FullName,"Filter lab export");
        Directory.CreateDirectory(Path.Combine(package,"Engine"));Directory.CreateDirectory(Path.Combine(package,"Editor"));Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(package,"Project Forge.exe"),"fixture");
        File.WriteAllText(Path.Combine(package,"Engine","forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(package,"Engine","runtime-files.txt"),"");
        File.WriteAllText(Path.Combine(package,"jolt.txt"),"MIT test fixture");
        string exe=await ProjectService.ExportGameAsync(package,output,project,scene);
        var exported=await _projectService.OpenAsync(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"));
        var exportedScene=await _projectService.LoadMainSceneAsync(exported);
        var exportedGraph=await ProjectService.LoadSceneGraphAsync(exported,exportedScene);
        if(exportedGraph?.Digest!=graph.Digest||!ScenePrimitives3D.Read(exportedScene).SequenceEqual(items))
            throw new Exception("Collision filter lab export changed the graph or filter");
        var game=RuntimePreviewWindow.OpenGame(exported.ProjectFilePath,Path.Combine(root.FullName,"Filter lab saves"));
        try
        {
            game.Show();
            bool AllVisible()=>labels.Zip(expected).All(pair=>game.GetVisualDescendants().OfType<TextBlock>()
                .Any(t=>t.Text==ProjectForge.GameUI.HudLayout.DisplayText(pair.First,pair.Second)));
            for(int i=0;i<100&&!AllVisible();i++)await Task.Delay(50);
            if(!AllVisible()||game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Name=="Physics3DCollisionFilterResult"))
                throw new Exception("Standalone category HUD or leaked diagnostic");
        }
        finally{game.Close();}
        Console.WriteLine("3D collision filter lab: three real contacts, both rejection directions, edited mask, export and standalone PASS");
    }

    /// <summary>Verify the independent trigger lab, its event palette, real F5 HUD, filter edit and standalone relaunch.</summary>
    private async Task VerifySensorLabAsync(DirectoryInfo root)
    {
        if(!ProjectTemplateChoice.Items.OfType<ComboBoxItem>().Any(item=>item.Name=="Template3DSensorLabOption"))
            throw new Exception("Sensor lab missing from start screen");
        var project=await _projectService.Create3DSensorLabAsync(root.FullName,"Триггеры · лаборатория");
        var duplicate=await _projectService.Create3DSensorLabAsync(root.FullName,"Триггеры · второй проект");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var other=await _projectService.LoadMainSceneAsync(duplicate);
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Sensor lab graph");
        var otherGraph=await ProjectService.LoadSceneGraphAsync(duplicate,other)??throw new Exception("Sensor lab duplicate graph");
        var items=ScenePrimitives3D.Read(scene);
        var trigger=items.Single(p=>p.Body is {Sensor:true});
        var floor=items.Single(p=>p.Body is {Motion:"static",Sensor:false});
        var visitor=items.Single(p=>p.Body is {Motion:"dynamic",CollisionLayer:2});
        var filtered=items.Single(p=>p.Body is {Motion:"dynamic",CollisionLayer:1});
        var marker=items.Single(p=>p.Body is null&&p.Position.Z>1.8f);
        var hud=SceneHud.Read(scene);var labels=hud.Texts.Where(t=>t.Binding is not null).ToArray();
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        if(items.Length!=8||labels.Length!=5||hud.Buttons.Length!=1||graph.Compiled.ContactPairs3D.Length!=4||
            graph.Compiled.ContactPairs3D.Count(p=>p.Sensor)!=2||graph.Compiled.ContactPairs.Length!=0||
            graph.Document.GraphId==otherGraph.Document.GraphId||
            items.Select(p=>p.Id).Intersect(ScenePrimitives3D.Read(other).Select(p=>p.Id)).Any()||
            !ProjectService.GraphContactReferences3D(graph.Document).SetEquals([trigger.Id,floor.Id,visitor.Id,filtered.Id])||
            !trigger.Body!.Value.HasMutualCollisionFilter(visitor.Body!.Value)||trigger.Body.Value.HasMutualCollisionFilter(filtered.Body!.Value)||
            !File.ReadAllText(Path.Combine(directory,"README.md")).Contains("ABI 1.28"))
            throw new Exception("Sensor lab independent template, pair rules, HUD or instructions");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Другие триггеры");
        var copiedGraph=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Sensor lab copied graph");
        var copiedItems=ScenePrimitives3D.Read(copy);
        if(copiedGraph.Compiled.ContactPairs3D.Length!=4||copiedGraph.Compiled.ContactPairs3D.Count(p=>p.Sensor)!=2||
            !ProjectService.GraphContactReferences3D(copiedGraph.Document).SetEquals(ProjectService.GraphPhysicalBodies3D(copy))||
            !copiedItems.Select(p=>p.Body).SequenceEqual(items.Select(p=>p.Body))||copiedItems.Select(p=>p.Id).Intersect(items.Select(p=>p.Id)).Any())
            throw new Exception("Sensor copy dropped filter, kind or remapped graph identity incorrectly");
        var entry=graph.Document.Nodes.First(n=>n.NodeTypeId==GraphNodeTypes.SensorEnter3D);
        var graphDialog=new GraphEditorWindow(project,scene,await ProjectService.ReadSceneGraphSourceAsync(project,scene));var opened=graphDialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            var category=graphDialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GraphPaletteCategory");
            var palette=graphDialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GraphPaletteType");
            category.SelectedIndex=1;
            graphDialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="GraphPaletteSearch").Text=GraphNodeTypes.SensorEnter3D;
            await Task.Delay(50);
            if(palette.Items.Count!=1||palette.SelectedItem?.ToString()!=EditorLocalization.Get("GraphSensorEnter3D"))
                throw new Exception("Sensor event palette category");
            graphDialog.GetVisualDescendants().OfType<TextBox>().Single(t=>t.Name=="FindGraphNodeText").Text=entry.Id.ToString("D");
            await Task.Delay(40);
            graphDialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphFindGo"))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(graphDialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Contact3DFromInput").Items.Count!=4||
                graphDialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Contact3DToInput").Items.Count!=3||
                graphDialog.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name=="PersistentContact3DSetInput"))
                throw new Exception("Sensor event inspector physical endpoints");
        }
        finally{graphDialog.Close(false);await opened;}
        var priorProject=_currentProject;var priorScene=_currentScene;
        bool supported=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1"&&EngineRuntimeService.QueryNativeAbiMinor()>=28;
        int[] first=[0,1,1,0,2],second=[0,3,3,0,3],third=[0,5,5,0,4];
        int[] Read(EngineRuntimeService world)=>labels.Select(t=>world.ReadHudValue(t.Binding!)??-1).ToArray();
        try
        {
            _currentProject=project;_currentScene=scene;
            try{StartRuntimeLevel(scene,[scene],null,new Dictionary<Guid,SceneGraphAsset>{{scene.SceneId,graph}});}
            catch(NotSupportedException) when(!supported)
            {Console.WriteLine("3D sensor lab: template, copy, palette and unsupported backend PASS");return;}
            if(!supported)throw new Exception("Sensor template launched without ABI 1.28/Jolt");
            var view=_runtimePreview!;var world=_runtimeService!;
            // Freeze before yielding to the dispatcher: a busy CI runner may otherwise advance
            // beyond the first crossing during the unbounded window-settling delay.
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F7});
            if(!_runtimePaused)throw new Exception("Sensor lab F7 did not pause");
            await Task.Delay(130);
            world.SetPreviewFocus(true);
            void Run(int steps){for(int i=0;i<steps;i++)world.Step();}
            void AssertValues(int[] expected)
            {
                if(!Read(world).SequenceEqual(expected)||world.InspectLogic()?.Error is not null||
                    !world.CaptureScene3D().Single(p=>p.Id==trigger.Id).RenderHidden||
                    world.CaptureScene3D().Single(p=>p.Id==marker.Id).Rgb!=(expected[0]==1?0x68C69B:0x9875CF))
                    throw new Exception("Sensor lab HUD/tint: "+string.Join("/",Read(world)));
                view.Render(world.CaptureSnapshot());
                foreach(var (label,v) in labels.Zip(expected))
                    if(!view.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==ProjectForge.GameUI.HudLayout.DisplayText(label,v)))
                        throw new Exception("Sensor lab visible HUD value");
            }
            // Pressing J while separated must not alter the falling body.
            if(!world.SetGraphKey("J",true))throw new Exception("Sensor lab launch key");
            Run(1);world.SetGraphKey("J",false);Run(1);
            AssertValues([0,0,0,0,0]);
            for(int i=0;i<100&&Read(world)[0]!=1;i++)Run(1);
            AssertValues([1,1,0,0,0]);
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F8});
            view.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Physics3DContactToggle").IsChecked=true;
            var picker=view.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Physics3DContactBody");
            picker.SelectedItem=picker.Items.OfType<ComboBoxItem>().Single(i=>Equals(i.Tag,trigger.Id));
            var mode=view.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Physics3DContactMode");mode.SelectedIndex=4;
            var canvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
            if(canvas.ContactProbe is not{Mode:4} overlap||!overlap.Hits.SequenceEqual([visitor.Id]))
                throw new Exception("Hidden 3D trigger F8 active pair");
            CaptureTestWindow(view,"3d-sensor-lab-overlap");
            Run(360);AssertValues(first);
            if(!world.TryQueryScene3DContacts(new(floor.Id),Physics3DContactSet.Active,out var floorContacts)||
                !floorContacts.Select(p=>p.Value).ToHashSet().SetEquals([visitor.Id,filtered.Id])||
                !world.TryQueryScene3DSensorContacts(new(trigger.Id),Physics3DContactSet.Active,out var none)||none.Length!=0)
                throw new Exception("Sensor lab did not reach actual solid floor");
            if(!world.SetGraphKey("J",true))throw new Exception("Sensor lab key relaunch");
            Run(1);world.SetGraphKey("J",false);Run(360);AssertValues(second);
            var button=view.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Tag,hud.Buttons.Single().Id));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Run(361);AssertValues(third);
            CaptureTestWindow(view,"3d-sensor-lab-relaunch");
        }
        finally{StopRuntime();_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();}
        // Editing only the gold category must produce a true previously excluded entry, without changing its floor physics.
        var edited=items.Select(p=>p.Id==filtered.Id?p with{Body=p.Body!.Value with{CollisionLayer=2}}:p).ToArray();
        using(var modified=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:graph.Compiled,hud:hud,scene3D:edited))
        {
            modified.SetPaused(true);for(int i=0;i<360;i++)modified.Step();
            if(!Read(modified).SequenceEqual(new[]{0,1,1,1,2})||modified.InspectLogic()?.Error is not null)
                throw new Exception("Sensor lab category edit did not admit actual gold entry");
        }
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=graph.Digest||
            !ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).SequenceEqual(items))
            throw new Exception("Sensor lab runtime experiment modified authored project");
        string package=Path.Combine(root.FullName,"Sensor lab package"),output=Path.Combine(root.FullName,"Sensor lab export");
        Directory.CreateDirectory(Path.Combine(package,"Engine"));Directory.CreateDirectory(Path.Combine(package,"Editor"));Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(package,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(package,"Engine","forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(package,"Engine","runtime-files.txt"),"");File.WriteAllText(Path.Combine(package,"jolt.txt"),"MIT test fixture");
        string exe=await ProjectService.ExportGameAsync(package,output,project,scene);
        var exported=await _projectService.OpenAsync(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"));
        var exportedScene=await _projectService.LoadMainSceneAsync(exported);
        var exportedGraph=await ProjectService.LoadSceneGraphAsync(exported,exportedScene);
        if(exportedGraph?.Digest!=graph.Digest||!ScenePrimitives3D.Read(exportedScene).SequenceEqual(items)||
            !SceneHud.Read(exportedScene).Texts.SequenceEqual(hud.Texts))
            throw new Exception("Sensor lab export changed authored scene, graph or HUD");
        var game=RuntimePreviewWindow.OpenGame(exported.ProjectFilePath,Path.Combine(root.FullName,"Sensor lab saves"));
        try
        {
            game.Show();
            bool AllVisible(int[] expected)=>labels.Zip(expected).All(pair=>game.GetVisualDescendants().OfType<TextBlock>()
                .Any(t=>t.Text==ProjectForge.GameUI.HudLayout.DisplayText(pair.First,pair.Second)));
            for(int i=0;i<100&&!AllVisible(first);i++)await Task.Delay(50);
            if(!AllVisible(first)||game.GetVisualDescendants().OfType<CheckBox>().Any(c=>c.Name=="Physics3DContactToggle"))
                throw new Exception("Sensor standalone HUD or leaked diagnostic");
            game.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Tag,hud.Buttons.Single().Id)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100&&!AllVisible(second);i++)await Task.Delay(50);
            if(!AllVisible(second))throw new Exception("Sensor standalone relaunch did not produce two new crossings");
        }
        finally{game.Close();}
        Console.WriteLine("3D sensor lab: template, palette, F5/F8, key/button relaunch, category edit and standalone PASS");
    }

    /// <summary>Compare two native constraints in an editable template through real keys, HUD, F5 and standalone.</summary>
    private async Task VerifyJoint3DLabAsync(DirectoryInfo root)
    {
        if(!ProjectTemplateChoice.Items.OfType<ComboBoxItem>().Any(item=>item.Name=="Template3DJointLabOption"))
            throw new Exception("Joint lab missing from start screen");
        var project=await _projectService.Create3DJointLabAsync(root.FullName,"Лаборатория 3D шарниров");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var items=ScenePrimitives3D.Read(scene);
        var rigid=items.Single(p=>p.Joint is {Hertz:0});
        var spring=items.Single(p=>p.Joint is {Hertz:2,DampingRatio:.35f});
        var rod=items.Single(p=>p.Id==rigid.Joint!.Value.Target);
        var bob=items.Single(p=>p.Id==spring.Joint!.Value.Target);
        var hud=SceneHud.Read(scene);
        var labels=hud.Texts.Where(t=>t.Binding is not null).ToArray();
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Joint template graph missing");
        if(labels.Length!=3||hud.Buttons.Length!=1||rigid.Joint!.Value.RestLength!=2||spring.Joint!.Value.RestLength!=2||
            rod.Body is not{Motion:"dynamic"}||bob.Body is not{Motion:"dynamic"}||graph.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.ReadLinearSpeed3D)!=2)
            throw new Exception("Joint template values");
        var duplicate=await _projectService.DuplicateSceneAsync(project,"Main.forgeScene","Копия лаборатории шарниров");
        var copiedItems=ScenePrimitives3D.Read(duplicate);
        var copiedRigid=copiedItems.Single(p=>p.Joint is {Hertz:0});
        var copiedSpring=copiedItems.Single(p=>p.Joint is {Hertz:2});
        var copiedGraph=await ProjectService.LoadSceneGraphAsync(project,duplicate)??throw new Exception("Copied joint graph missing");
        if(copiedItems.Select(p=>p.Id).Intersect(items.Select(p=>p.Id)).Any()||
            !copiedGraph.Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.ReadLinearSpeed3D)
                .Select(n=>n.Properties["object_3d_id"].GetGuid()).ToHashSet().SetEquals([copiedRigid.Joint!.Value.Target,copiedSpring.Joint!.Value.Target]))
            throw new Exception("Joint lab scene / graph UUID remap");
        var priorProject=_currentProject;var priorScene=_currentScene;
        bool supported=EngineRuntimeService.QueryNativeAbiMinor()>=29&&Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        int[] Read(EngineRuntimeService world)=>labels.Select(t=>world.ReadHudValue(t.Binding!)??-1).ToArray();
        try
        {
            _currentProject=project;_currentScene=scene;
            try{StartRuntimeLevel(scene,[scene],null,new Dictionary<Guid,SceneGraphAsset>{{scene.SceneId,graph}});}
            catch(NotSupportedException) when(!supported)
            {Console.WriteLine("3D joint lab: template, remap and unavailable Jolt/ABI PASS");return;}
            if(!supported)throw new Exception("Joint lab launched without ABI 1.29 / Jolt");
            var view=_runtimePreview!;var world=_runtimeService!;
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F7});
            if(!_runtimePaused)throw new Exception("Joint lab did not pause");
            await Task.Delay(100);world.SetPreviewFocus(true);
            void Run(int steps){for(int i=0;i<steps;i++)world.Step();}
            Run(120);
            if(Read(world)[2]!=0||!world.SetGraphKey("J",true))throw new Exception("Joint lab launch key");
            Run(1);world.SetGraphKey("J",false);
            float rodError=0,springError=0;int maximumRigidSpeed=0,maximumSpringSpeed=0;
            for(int i=0;i<120;i++)
            {
                Run(1);
                if(!world.TryReadAuthoredJoint3D(rigid.Id,out var a)||!world.TryReadAuthoredJoint3D(spring.Id,out var b))
                    throw new Exception("Joint lab lost native samples");
                rodError=Math.Max(rodError,Math.Abs(a.CurrentLength-a.RestLength));
                springError=Math.Max(springError,Math.Abs(b.CurrentLength-b.RestLength));
                int[] values=Read(world);maximumRigidSpeed=Math.Max(maximumRigidSpeed,values[0]);maximumSpringSpeed=Math.Max(maximumSpringSpeed,values[1]);
            }
            if(rodError>.07f||springError<.15f||maximumRigidSpeed<10||maximumSpringSpeed<10||Read(world)[2]!=1||world.InspectLogic()?.Error is not null)
                throw new Exception($"Joint lab comparison: rigid error {rodError}, spring error {springError}, speeds {maximumRigidSpeed}/{maximumSpringSpeed}, launches {Read(world)[2]}");
            view.Render(world.CaptureSnapshot());
            var button=view.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Tag,hud.Buttons.Single().Id));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Run(4);
            if(Read(world)[2]!=2)throw new Exception("Joint lab HUD launch action");
            view.Render(world.CaptureSnapshot());
            foreach(var (label,v) in labels.Zip(Read(world)))
                if(!view.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==ProjectForge.GameUI.HudLayout.DisplayText(label,v)))
                    throw new Exception("Joint lab visible live HUD values");
            view.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F8});
            view.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Physics3DJointToggle").IsChecked=true;
            var picker=view.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Physics3DJointChoice");
            picker.SelectedItem=picker.Items.OfType<ComboBoxItem>().Single(i=>Equals(i.Tag,spring.Id));
            var canvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
            if(canvas.LiveJointProbe is not{Hertz:2,DampingRatio:.35f})throw new Exception("Joint lab F8 spring sample");
            CaptureTestWindow(view,"3d-joint-lab");
        }
        finally{StopRuntime();_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();}
        if(!ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).SequenceEqual(items)||
            (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=graph.Digest)
            throw new Exception("Joint lab runtime modified authored project");
        string package=Path.Combine(root.FullName,"Joint lab package"),output=Path.Combine(root.FullName,"Joint lab export");
        Directory.CreateDirectory(Path.Combine(package,"Engine"));Directory.CreateDirectory(Path.Combine(package,"Editor"));Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(package,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(package,"Engine","forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(package,"Engine","runtime-files.txt"),"");File.WriteAllText(Path.Combine(package,"jolt.txt"),"MIT test fixture");
        string exe=await ProjectService.ExportGameAsync(package,output,project,scene);
        var exported=await _projectService.OpenAsync(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"));
        var exportedScene=await _projectService.LoadMainSceneAsync(exported);
        if(!ScenePrimitives3D.Read(exportedScene).SequenceEqual(items)||(await ProjectService.LoadSceneGraphAsync(exported,exportedScene))?.Digest!=graph.Digest)
            throw new Exception("Joint lab export changed authored scene or graph");
        var game=RuntimePreviewWindow.OpenGame(exported.ProjectFilePath,Path.Combine(root.FullName,"Joint lab saves"));
        try
        {
            game.Show();
            bool Count(int expected)=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==ProjectForge.GameUI.HudLayout.DisplayText(labels[2],expected));
            for(int i=0;i<80&&!Count(0);i++)await Task.Delay(25);
            if(!Count(0))throw new Exception("Joint lab standalone initial HUD");
            game.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Tag,hud.Buttons.Single().Id)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100&&!Count(1);i++)await Task.Delay(25);
            if(!Count(1)||game.GetVisualDescendants().OfType<StackPanel>().Any(p=>p.Name=="Physics3DJointPanel"))
                throw new Exception("Joint lab standalone launch or leaked diagnosis");
        }
        finally{game.Close();}
        Console.WriteLine("3D joint lab: editable template, rigid versus spring, native HUD/key/button, F5/F8, copy and standalone PASS");
    }

    /// <summary>Exercise the last-step contact sample in actual F5 and exported standalone windows.</summary>
    private async Task VerifyContact3DLabAsync(DirectoryInfo root)
    {
        VerifyPersistentContacts3D(root);
        VerifyDistanceJointSdk3D(root);
        VerifySensorSdk3D(root);
        await VerifyPersistentContactGraphEditorAsync(root);
        await VerifySensorContactGraphEditorAsync(root);
        await VerifyPersistentContactLabAsync(root);
        await VerifyCollisionFilterLabAsync(root);
        await VerifySensorLabAsync(root);
        await VerifyJoint3DLabAsync(root);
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
