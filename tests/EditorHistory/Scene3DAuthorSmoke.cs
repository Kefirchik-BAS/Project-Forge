using ProjectForge.GameSdk;
using System.Numerics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise strict scene roundtrip, copy identities, geometry, modal editing and undo/redo.</summary>
    private async Task VerifyScene3DAuthorAsync(DirectoryInfo root)
    {
        var project=await new ProjectService().CreateAsync(root.FullName,"3D authoring");
        var baseline=await _projectService.LoadSceneAsync(project,"Main.forgeScene");
        if(ScenePrimitives3D.Read(baseline).Length!=0)throw new Exception("Legacy scene acquired 3D settings");
        var cube=new ScenePrimitive3D(Guid.NewGuid(),"Куб",true,"cube",new(2,3,4),new(0,90,0),new(2,3,4),0xAF8022);
        var floor=new ScenePrimitive3D(Guid.NewGuid(),"Пол",true,"plane",new(0,-.5f,0),Vector3.Zero,new(8,1,8),0x1234AB);
        var disabled=cube with { Id=Guid.NewGuid(),Enabled=false };
        var legacy=ScenePrimitives3D.Write(baseline,[cube,floor,disabled]);
        if(((JsonElement)legacy.Settings[ScenePrimitives3D.Key]!).GetProperty("version").GetInt32()!=1 ||
            ScenePrimitives3D.Read(legacy).Any(p=>p.AngularVelocity!=Vector3.Zero))
            throw new Exception("Legacy v1 angular rate fallback");
        cube=cube with { AngularVelocity=new(0,45,-15) };
        disabled=disabled with { AngularVelocity=new(10,20,30) };
        var authored=ScenePrimitives3D.Write(baseline,[cube,floor,disabled]);
        if(((JsonElement)authored.Settings[ScenePrimitives3D.Key]!).GetProperty("version").GetInt32()!=3)
            throw new Exception("Angular speed collection version");
        if(!ScenePrimitives3D.Read(authored).SequenceEqual([cube,floor,disabled])||baseline.Settings.ContainsKey(ScenePrimitives3D.Key))
            throw new Exception("3D draft mutation or roundtrip");
        var triangles=ScenePrimitives3D.Triangles([cube,floor,disabled]).ToArray();
        if(triangles.Length!=14||triangles.Any(t=>t.Id==disabled.Id)||Vector3.Distance(Vector3.Transform(Vector3.UnitX,cube.Matrix),new(2,3,2))>.0001f)
            throw new Exception("3D transform, geometry or disabled filtering");
        await _projectService.SaveSceneAsync(project,authored);
        var loaded=await _projectService.LoadSceneAsync(project,"Main.forgeScene");
        if(!ScenePrimitives3D.Read(loaded).SequenceEqual([cube,floor,disabled])||!loaded.Entities.Select(e=>e.Id).SequenceEqual(baseline.Entities.Select(e=>e.Id)))
            throw new Exception("3D project save/load changed data");
        var clone=await _projectService.DuplicateSceneAsync(project,"Main.forgeScene","3D copy");
        var copied=ScenePrimitives3D.Read(clone);
        if(copied.Length!=3||copied.Zip(new[]{cube,floor,disabled}).Any(p=>p.First.Id==p.Second.Id||(p.First with { Id=p.Second.Id }) !=p.Second))
            throw new Exception("3D copy identities");
        foreach(var bad in new object?[]{null,JsonSerializer.SerializeToElement(new { version=7,items=Array.Empty<object>() }),
            JsonSerializer.SerializeToElement(new { version=1,items=new[]{new { name="bad" }} })})
        {
            try
            {
                await _projectService.SaveSceneAsync(project,loaded with { Settings=new(loaded.Settings) { [ScenePrimitives3D.Key]=bad } });
                throw new Exception("Malformed 3D setting accepted");
            }
            catch(InvalidDataException){}
        }
        foreach(var invalid in new[]{cube with { Scale=new(0,1,1) },cube with { Position=new(float.NaN,0,0) },cube with { Rgb=-1 },cube with { AngularVelocity=new(361,0,0) },cube with { AngularVelocity=new(0,float.NaN,0) },cube with { ControlSpeed=-1 },cube with { ControlSpeed=20.1f },cube with { ControlSpeed=float.NaN }})
        {
            try{ScenePrimitives3D.Write(baseline,[invalid]);throw new Exception("Invalid primitive accepted");}
            catch(InvalidDataException){}
        }
        try{ScenePrimitives3D.Write(baseline,[cube,cube]);throw new Exception("Duplicate 3D identity accepted");}
        catch(InvalidDataException){}

        // Open the actual modal from the editor, exercise live choices and one history entry.
        var priorProject=_currentProject;var priorScene=_currentScene;
        _currentProject=project;_currentScene=loaded;
        OnScene3DClick(this,new RoutedEventArgs());
        await Task.Delay(150);
        Scene3DWindow Dialog()=>OwnedWindows.OfType<Scene3DWindow>().Single();
        T Control<T>(string name) where T:Control=>Dialog().GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        void Click(string name)=>Control<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click("Scene3DAddCube");
        Control<TextBox>("Scene3DName").Text="Новый объект";
        Control<TextBox>("Scene3DNumber6").Text="0";
        await Task.Delay(70);
        if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Invalid scale allowed Apply");
        Control<TextBox>("Scene3DNumber6").Text="1,5";
        Control<TextBox>("Scene3DNumber10").Text="361";
        if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Invalid angular velocity allowed Apply");
        Control<TextBox>("Scene3DNumber10").Text="-90,5";
        Control<TextBox>("Scene3DControlSpeed").Text="-1";
        if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Invalid control speed allowed Apply");
        Control<TextBox>("Scene3DControlSpeed").Text="2,5";
        await Task.Delay(70);
        if(!Control<Button>("Scene3DApply").IsEnabled||Control<Scene3DCanvas>("Scene3DPreview").Items.Length!=4)
            throw new Exception("3D live editor preview");
        Click("Scene3DApply");await Task.Delay(100);
        if(_currentScene is null||ScenePrimitives3D.Read(_currentScene).Last() is not { Name:"Новый объект",Scale.X:1.5f,AngularVelocity.Y:-90.5f,ControlSpeed:2.5f })
            throw new Exception("3D apply");
        if(((JsonElement)_currentScene.Settings[ScenePrimitives3D.Key]!).GetProperty("version").GetInt32()!=4)
            throw new Exception("Control speed collection version");
        MoveHistory(false);
        if(!ReferenceEquals(_currentScene,loaded))throw new Exception("3D undo");
        MoveHistory(true);
        if(ScenePrimitives3D.Read(_currentScene!).Length!=4)throw new Exception("3D redo");
        var beforeCancel=_currentScene;
        OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(100);
        Click("Scene3DAddPlane");Click("Scene3DCancel");await Task.Delay(100);
        if(!ReferenceEquals(beforeCancel,_currentScene))throw new Exception("3D cancel changed scene");
        // F5 consumes the current draft; standalone loads the saved scene. Both retain the 2D layer.
        var unsaved=_currentScene!;
        var mesh=new SceneMeshBatch(ScenePrimitives3D.Read(unsaved));
        var camera=mesh.Camera(900,600);
        if(mesh.Indices.Length!=78||mesh.Vertices.Length!=78||camera.EyeZ==camera.TargetZ||camera.FarPlane<=camera.NearPlane)
            throw new Exception("Runtime mesh batch or camera");
        var mixed=unsaved with { Entities=unsaved.Entities.Append(CreateSceneEntity("2D overlay")).ToArray() };
        var exportCamera=new SceneCamera3D(new(4,4,8),Vector3.Zero,60,.1f,100);
        mixed=SceneCamera3D.Write(mixed,exportCamera);
        var exportLight=new SceneLighting3D(.4f,.6f,45,60);
        mixed=SceneLighting3D.Write(mixed,exportLight);
        StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,mixed.Entities,false,runtimeScene:mixed);
        try
        {
            await Task.Delay(150);
            var view=_runtimePreview??throw new Exception("Missing F5 window");
            var canvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
            if(canvas.Items.Length!=4||canvas.Bounds.Width<=0||canvas.Lighting!=exportLight)throw new Exception("F5 did not show 3D draft");
            CaptureTestWindow(view,"3d-runtime-preview");
            if(Environment.GetEnvironmentVariable("FORGE_TEST_NATIVE_PREVIEW")=="1")
            {
                view.ToggleNativePreview();await Task.Delay(1300);
                if(!view.IsNativeRendererVisible||view.SubmittedMeshIndices!=78||view.SubmittedSprites<1)
                    throw new Exception("Combined real native 3D and 2D submission");
                view.ToggleNativePreview();await Task.Delay(150);
                if(view.IsNativeRendererVisible||!view.GetVisualDescendants().OfType<Scene3DCanvas>().Any())
                    throw new Exception("Hybrid software fallback");
            }
        }
        finally { StopRuntime(); }
        var game=RuntimePreviewWindow.OpenGame(project.ProjectFilePath,Path.Combine(root.FullName,"3D saves"));
        try
        {
            game.Show();
            for(int i=0;i<80&&!game.GetVisualDescendants().OfType<Scene3DCanvas>().Any();i++)await Task.Delay(50);
            if(game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items.Length!=3)
                throw new Exception("Standalone did not show saved primitives");
        }
        finally{game.Close();}
        // Export the unsaved mixed scene, while leaving its source and duplicated scene intact.
        string fixture=Path.Combine(root.FullName,"3D runtime fixture"),output=Path.Combine(root.FullName,"3D export");
        Directory.CreateDirectory(Path.Combine(fixture,"Engine"));Directory.CreateDirectory(Path.Combine(fixture,"Editor"));
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(fixture,"Project Forge.exe"),"fixture");
        File.WriteAllText(Path.Combine(fixture,"Engine","forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(fixture,"Engine","runtime-files.txt"),"");
        string exe=await ProjectService.ExportGameAsync(fixture,output,project,mixed,loaded.SceneId);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);
        var exportedLevels=await _projectService.LoadSceneCatalogAsync(exported);
        if(!ScenePrimitives3D.Read(exportedLevels.Single(level=>level.SceneId==loaded.SceneId)).SequenceEqual(ScenePrimitives3D.Read(mixed))||
            SceneCamera3D.Read(exportedLevels.Single(level=>level.SceneId==loaded.SceneId))!=exportCamera||
            SceneLighting3D.Read(exportedLevels.Single(level=>level.SceneId==loaded.SceneId))!=exportLight||
            SceneLighting3D.Read(await _projectService.LoadMainSceneAsync(project)) is not null||
            !ScenePrimitives3D.Read(exportedLevels.Single(level=>level.SceneId==clone.SceneId)).SequenceEqual(copied)||
            !ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).SequenceEqual([cube,floor,disabled]))
            throw new Exception("3D export draft or source isolation");
        var exportedGame=RuntimePreviewWindow.OpenGame(data,Path.Combine(root.FullName,"3D exported saves"));
        try
        {
            exportedGame.Show();
            for(int i=0;i<80&&!exportedGame.GetVisualDescendants().OfType<Scene3DCanvas>().Any();i++)await Task.Delay(50);
            if(exportedGame.GetVisualDescendants().OfType<Scene3DCanvas>().Single() is not { Items.Length:4 } exportView || exportView.Camera!=exportCamera||exportView.Lighting!=exportLight)
                throw new Exception("Exported game did not show draft");
            exportedGame.SetScene3D(baseline);
            await Task.Delay(120);
            if(exportedGame.GetVisualDescendants().OfType<Scene3DCanvas>().Any())throw new Exception("3D scene replacement retained old mesh");
        }
        finally{exportedGame.Close();}
        _currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();
    }
    /// <summary>Test v5 authoring in the real modal, old builds, and actual Jolt ECS preview.</summary>
    private async Task VerifyScene3DPhysicsAsync(DirectoryInfo root)
    {
        var project=await new ProjectService().CreateAsync(root.FullName,"3D physics");
        var baseline=await _projectService.LoadSceneAsync(project,"Main.forgeScene");
        var floor=new ScenePrimitive3D(Guid.NewGuid(),"Пол",true,"cube",new(0,-.5f,0),Vector3.Zero,new(8,1,8),0x445566);
        floor=floor with {Body=SceneBody3D.DefaultFor(floor)};
        var cube=new ScenePrimitive3D(Guid.NewGuid(),"Падающий куб",true,"cube",new(0,4,0),Vector3.Zero,Vector3.One,0xCC8844);
        cube=cube with {Body=SceneBody3D.DefaultFor(cube) with {Motion="dynamic"}};
        var disabled=cube with {Id=Guid.NewGuid(),Enabled=false};
        var scene=ScenePrimitives3D.Write(baseline,[floor,cube,disabled]);
        if(((JsonElement)scene.Settings[ScenePrimitives3D.Key]!).GetProperty("version").GetInt32()!=5 ||
            !ScenePrimitives3D.Read(scene).SequenceEqual(new[]{floor,cube,disabled}))
            throw new Exception("Physics3D v5 roundtrip");
        foreach(var invalid in new[]{cube with {ControlSpeed=1},
            cube with {AngularVelocity=Vector3.One}, cube with {Body=cube.Body!.Value with {Radius=-1}},
            floor with {Body=floor.Body!.Value with {Velocity=Vector3.One}}})
        {
            try {ScenePrimitives3D.Write(baseline,[invalid]);throw new Exception("Physics3D invalid body accepted");}
            catch(InvalidDataException){}
        }
        var priorProject=_currentProject;var priorScene=_currentScene;
        _currentProject=project;_currentScene=scene;
        try
        {
            OnScene3DClick(this,new RoutedEventArgs());
            await Task.Delay(150);
            var modal=OwnedWindows.OfType<Scene3DWindow>().Single();
            T Control<T>(string name) where T:Control=>modal.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            Control<ListBox>("Scene3DObjects").SelectedIndex=1;
            var mode=Control<ComboBox>("Scene3DBodyMode");
            if(mode.SelectedIndex!=2)throw new Exception("Physics3D dynamic body not loaded");
            mode.SelectedIndex=4;
            await Task.Delay(70);
            Control<TextBox>("Scene3DBodyNumber3").Text="-1";
            await Task.Delay(70);
            if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Physics3D bad radius accepted");
            Control<TextBox>("Scene3DBodyNumber3").Text="0,6";
            await Task.Delay(70);
            if(!Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Physics3D decimal edit rejected");
            Control<Button>("Scene3DApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if(ScenePrimitives3D.Read(_currentScene!).Single(p=>p.Id==cube.Id).Body is not {Shape:"sphere",Radius:.6f})
                throw new Exception("Physics3D modal did not apply");
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            string fixture=Path.Combine(root.FullName,"Jolt runtime fixture"),output=Path.Combine(root.FullName,"Jolt export");
            Directory.CreateDirectory(Path.Combine(fixture,"Engine"));Directory.CreateDirectory(Path.Combine(fixture,"Editor"));
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(fixture,"Project Forge.exe"),"fixture");
            File.WriteAllText(Path.Combine(fixture,"Engine","forge_abi.dll"),"fixture");
            File.WriteAllText(Path.Combine(fixture,"Engine","runtime-files.txt"),"");
            try
            {
                await ProjectService.ExportGameAsync(fixture,output,project,_currentScene!);
                throw new Exception("Physics3D export allowed without Jolt marker");
            }
            catch(InvalidOperationException ex) when(ex.Message==EditorLocalization.Get("Scene3DPhysicsUnavailable")) {}
            if(Directory.GetFileSystemEntries(output).Length!=0)throw new Exception("Rejected physics export published files");
            File.WriteAllText(Path.Combine(fixture,"jolt.txt"),"MIT test fixture");
            string gameExe=await ProjectService.ExportGameAsync(fixture,output,project,_currentScene!);
            string exportRoot=Path.GetDirectoryName(gameExe)!;
            if(File.ReadAllText(Path.Combine(exportRoot,"jolt.txt"))!="MIT test fixture")
                throw new Exception("Physics3D export omitted Jolt license");
            var sdkAnchor=ForgeSceneTransform2D.Write(new ForgeSceneEntity {Id=Guid.NewGuid(),Name="SDK anchor",Enabled=true},
                new ForgeTransform2D(0,0,0,1,1));
            using var runtime=new EngineRuntimeService(directory,[sdkAnchor]);
            var sdk=new NativeBehaviourProbe();
            runtime.AttachTrustedBehaviour(sdkAnchor.Id,sdk);
            var sdkWorld=sdk.WorldAccess;
            var sdkQuery=new Raycast3DQuery(new(0,8,0),new(0,-2,0));
            if(sdkWorld.TryRaycast3D(sdkQuery,out var absent3D)||absent3D!=default)
                throw new Exception("SDK 3D query without scene world");
            bool expected=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
            try {runtime.ConfigureScene3D(ScenePrimitives3D.Read(_currentScene!));}
            catch(NotSupportedException) when(!expected)
            {
                if(runtime.NativeScene3DCount!=0||sdkWorld.TryRaycast3D(sdkQuery,out absent3D)||absent3D!=default)
                    throw new Exception("Unsupported 3D physics leaked staged world");
                return;
            }
            if(!expected)throw new Exception("Jolt presence differs from test configuration");
            if(runtime.NativeScene3DCount!=2 || runtime.TrySetScene3DPose(cube.Id,Vector3.Zero,Vector3.Zero,Vector3.One))
                throw new Exception("Physics3D handles or pose ownership");
            // New ABI queries exact Jolt geometry and resolves the attached scene-local UUID.
            bool segmentSupported=EngineRuntimeService.QueryNativeAbiMinor()>=19;
            if(System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiPhysics3DSegmentQuery>()!=40 ||
                System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiPhysics3DSegmentHit>()!=48)
                throw new Exception("Physics3D segment ABI managed layout");
            var from=new Vector3(0,8,0);var to=new Vector3(0,-2,0);
            if(runtime.TryQueryScene3DSegment(from,to,3,null,out var segment)!=segmentSupported)
                throw new Exception("Physics3D segment capability");
            if(segmentSupported && (segment.Entity!=cube.Id || Math.Abs(segment.Point.Y-4.6f)>.005f ||
                !runtime.TryQueryScene3DSegment(from,to,3,cube.Id,out var groundSegment) || groundSegment.Entity!=floor.Id ||
                runtime.TryQueryScene3DSegment(from,to,3,disabled.Id,out _) ||
                !runtime.TryQueryScene3DSegment(new(20,8,0),new(20,-2,0),3,null,out var miss) || miss.Entity.HasValue))
                throw new Exception("Physics3D segment hit, filter, ignored body or miss");
            if(sdkWorld.TryRaycast3D(sdkQuery,out var sdkHit)!=segmentSupported)
                throw new Exception("SDK 3D capability mismatch");
            if(segmentSupported && (!sdkHit.HasHit || sdkHit.Object.Value!=cube.Id || Math.Abs(sdkHit.Point.Y-4.6f)>.005f ||
                !sdkWorld.TryRaycast3D(sdkQuery with {Mask=Raycast3DMask.Static},out var sdkFloor) || sdkFloor.Object.Value!=floor.Id ||
                !sdkWorld.TryRaycast3D(sdkQuery with {Ignore=new Scene3DObjectId(cube.Id)},out sdkFloor) || sdkFloor.Object.Value!=floor.Id ||
                sdkWorld.TryRaycast3D(sdkQuery with {Ignore=new Scene3DObjectId(disabled.Id)},out absent3D) || absent3D!=default ||
                sdkWorld.TryRaycast3D(sdkQuery with {Ignore=new Scene3DObjectId(sdkAnchor.Id)},out absent3D) ||
                !sdkWorld.TryRaycast3D(new(new(20,8,0),new(20,-2,0)),out var sdkMiss) || sdkMiss!=default ||
                !sdkWorld.TryRaycast3D(new(new(0,4,0),new(0,-2,0)),out var inside) || !inside.HasHit ||
                inside.Object.Value!=cube.Id || inside.Fraction!=0 || inside.Normal!=Vector3.Zero))
                throw new Exception("SDK 3D hit/miss, filters, scene identity or start-inside");
            runtime.SetPaused(true); runtime.Step();
            var step=runtime.CaptureScene3D().Single(p=>p.Id==cube.Id);
            if(!(step.Position.Y<4 && step.Position.Y>3.9f))throw new Exception("Physics3D paused step");
            if(segmentSupported && (!runtime.TryQueryScene3DSegment(from,to,3,null,out var movedSegment) ||
                movedSegment.Entity!=cube.Id || Math.Abs(movedSegment.Point.Y-(step.Position.Y+.6f))>.005f))
                throw new Exception("Physics3D segment query used stale geometry after fixed step");
            if(segmentSupported && (!sdkWorld.TryRaycast3D(sdkQuery,out var sdkMoved) ||
                sdkMoved.Object.Value!=cube.Id || Math.Abs(sdkMoved.Point.Y-step.Position.Y-.6f)>.005f))
                throw new Exception("SDK 3D query did not observe fixed step");
            runtime.SetPaused(false);
            for(int i=0;i<180;i++)runtime.Update(1.0/60);
            var landed=runtime.CaptureScene3D().Single(p=>p.Id==cube.Id);
            if(Math.Abs(landed.Position.Y-.6f)>.05f || landed.Scale!=Vector3.One)
                throw new Exception("Physics3D sphere did not land on the cube floor");
            runtime.ConfigureScene3D([]);
            if(runtime.NativeScene3DCount!=0||sdkWorld.TryRaycast3D(sdkQuery,out absent3D)||absent3D!=default)
                throw new Exception("Physics3D world did not clear");
            runtime.Dispose();
            if(sdkWorld.TryRaycast3D(sdkQuery,out absent3D)||absent3D!=default)
                throw new Exception("Disposed SDK 3D world");
            var game=RuntimePreviewWindow.OpenGame(Path.Combine(exportRoot,"Data","Project.forgeproj"),Path.Combine(root.FullName,"Jolt saves"));
            try
            {
                game.Show();
                for(int i=0;i<80;i++)
                {
                    if(game.GetVisualDescendants().OfType<Scene3DCanvas>().SingleOrDefault() is { } view &&
                       view.Items.Any(p=>p.Id==cube.Id && p.Position.Y<3.95f))break;
                    await Task.Delay(50);
                }
                var live=game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items.Single(p=>p.Id==cube.Id);
                if(live.Position.Y>=3.95f || live.Body is not {Shape:"sphere"})throw new Exception("Exported game did not simulate 3D physics");
            }
            finally{game.Close();}

        }
        finally
        {
            _currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();
        }
    }

    /// <summary>Exercise v6 rotation/damping authoring, exact persistence and actual native motion.</summary>
    private async Task VerifyScene3DMotionAsync(DirectoryInfo root)
    {
        if(System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiPhysics3DMotionDesc>()!=24)
            throw new Exception("Physics3D motion ABI layout");
        var project=await _projectService.CreateAsync(root.FullName,"3D motion");
        var baseline=await _projectService.LoadMainSceneAsync(project);
        var freely=new ScenePrimitive3D(Guid.NewGuid(),"Свободное вращение",true,"cube",new(-3,4,0),
            Vector3.Zero,Vector3.One,0xF5CC65);
        var body=SceneBody3D.DefaultFor(freely) with {Motion="dynamic",GravityFactor=0,Velocity=new(0,0,2),
            AngularVelocity=new(0,3,0),LinearDamping=0,AngularDamping=0};
        freely=freely with {Body=body};
        var damped=freely with {Id=Guid.NewGuid(),Name="Затухание",Position=new(3,4,0),
            Body=body with {LinearDamping=2,AngularDamping=2}};
        var v6=ScenePrimitives3D.Write(baseline,[freely,damped]);
        int Version(ForgeSceneManifest scene)=>((JsonElement)scene.Settings[ScenePrimitives3D.Key]!).GetProperty("version").GetInt32();
        if(Version(v6)!=6 || !ScenePrimitives3D.Read(v6).SequenceEqual(new[]{freely,damped}))
            throw new Exception("Physics3D v6 roundtrip");
        var older=freely with {Body=body with {AngularVelocity=Vector3.Zero,LinearDamping=.05f,AngularDamping=.05f}};
        if(Version(ScenePrimitives3D.Write(baseline,[older]))!=5)
            throw new Exception("Physics3D default motion must retain v5");
        foreach(var invalid in new[]{body with {AngularDamping=-1},body with {AngularVelocity=new(0,26,0)},body with {Motion="static",Velocity=Vector3.Zero}})
        {
            try {ScenePrimitives3D.Write(baseline,[freely with {Body=invalid}]);throw new Exception("Invalid v6 accepted");}
            catch(InvalidDataException){}
        }
        var priorProject=_currentProject;var priorScene=_currentScene;
        _currentProject=project;_currentScene=v6;
        try
        {
            OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(150);
            var modal=OwnedWindows.OfType<Scene3DWindow>().Single();
            T Control<T>(string name) where T:Control=>modal.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            Control<ListBox>("Scene3DObjects").SelectedIndex=1;await Task.Delay(50);
            Control<TextBox>("Scene3DBodyNumber15").Text="-1";
            await Task.Delay(70);
            if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Negative angular damping allowed");
            Control<TextBox>("Scene3DBodyNumber15").Text="2,5";
            Control<TextBox>("Scene3DBodyNumber12").Text="3,0";
            await Task.Delay(70);
            if(!Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Valid motion controls rejected");
            Control<Button>("Scene3DApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
            var authored=ScenePrimitives3D.Read(_currentScene!);
            if(authored[1].Body is not {AngularDamping:2.5f} || Version(_currentScene!)!=6)
                throw new Exception("Motion controls not saved");
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            string package=Path.Combine(root.FullName,"Jolt motion package"),output=Path.Combine(root.FullName,"Jolt motion export");
            Directory.CreateDirectory(Path.Combine(package,"Engine"));Directory.CreateDirectory(Path.Combine(package,"Editor"));
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(package,"Project Forge.exe"),"fixture");
            File.WriteAllText(Path.Combine(package,"Engine","forge_abi.dll"),"fixture");
            File.WriteAllText(Path.Combine(package,"Engine","runtime-files.txt"),"");
            File.WriteAllText(Path.Combine(package,"jolt.txt"),"MIT test fixture");
            using var runtime=new EngineRuntimeService(directory,[]);
            bool jolt=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
            bool expected=jolt&&runtime.SupportsPhysics3DMotion;
            if(jolt)runtime.ConfigureScene3D([older]);
            try{runtime.ConfigureScene3D(authored);}
            catch(NotSupportedException) when(!expected)
            {
                if(jolt && runtime.NativeScene3DCount!=1)throw new Exception("v6 rejection replaced previous v5 world");
                if(!runtime.SupportsPhysics3DMotion)
                {
                    try{await ProjectService.ExportGameAsync(package,output,project,_currentScene!);throw new Exception("Old ABI exported new motion");}
                    catch(InvalidOperationException ex) when(ex.Message==EditorLocalization.Get("Scene3DPhysicsMotionUnavailable")){}
                    if(Directory.GetFileSystemEntries(output).Length!=0)throw new Exception("Rejected motion export published files");
                }
                return;
            }
            if(!expected)throw new Exception("Unavailable motion unexpectedly accepted");
            runtime.SetPaused(true);
            for(int step=0;step<30;step++)runtime.Step();
            var states=runtime.CapturePhysics3D();
            var a=states.Single(b=>b.Id==freely.Id);var b=states.Single(b=>b.Id==damped.Id);
            var pose=runtime.CaptureScene3D().Single(p=>p.Id==freely.Id);
            if(Math.Abs(a.AngularVelocity.Y-3)>.02f || b.AngularVelocity.Y>1.2f || b.Velocity.Z>=1 ||
                Math.Abs(a.Velocity.Z-2)>.02f || Math.Abs(pose.Rotation.Y)<20)
                throw new Exception("Real solver did not rotate/damp authored bodies");
            string gameExe=await ProjectService.ExportGameAsync(package,output,project,_currentScene!);
            string exportRoot=Path.GetDirectoryName(gameExe)!;
            runtime.Dispose();
            var game=RuntimePreviewWindow.OpenGame(Path.Combine(exportRoot,"Data","Project.forgeproj"),Path.Combine(root.FullName,"Jolt motion saves"));
            try
            {
                game.Show();
                for(int i=0;i<80;i++)
                {
                    if(game.GetVisualDescendants().OfType<Scene3DCanvas>().SingleOrDefault() is { } view &&
                       view.Items.Any(p=>p.Id==freely.Id && Math.Abs(p.Rotation.Y)>10))break;
                    await Task.Delay(50);
                }
                var item=game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items.Single(p=>p.Id==freely.Id);
                if(Math.Abs(item.Rotation.Y)<=10 || item.Body is not {AngularDamping:0})
                    throw new Exception("Exported game omitted true rotational motion");
            }
            finally{game.Close();}
        }
        finally{_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();}
    }

}
