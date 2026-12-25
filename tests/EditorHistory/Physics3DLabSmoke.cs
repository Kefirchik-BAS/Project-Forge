using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the generated independent project, wire geometry, real Jolt readback and software F8.</summary>
    private async Task VerifyPhysics3DLabAsync(DirectoryInfo root)
    {
        if(!ProjectTemplateChoice.Items.OfType<ComboBoxItem>().Any(item=>item.Name=="Template3DPhysicsLabOption"))
            throw new Exception("Physics3D template missing from start screen");
        if(!RuntimePreviewWindow.TryReadSegmentPoint(" -1000 2,5 +1000 ",out var probePoint) ||
            probePoint!=new Vector3(-1000,2.5f,1000) ||
            new[]{"1 2","1 2 3 4","NaN 0 0","1000.1 0 0","0 1,2.3 0","Infinity 0 0"}.Any(v=>RuntimePreviewWindow.TryReadSegmentPoint(v,out _)))
            throw new Exception("Physics3D segment point validation");
        if(!RuntimePreviewWindow.TryReadSphereRadius("0,025",out float sphereRadius)||sphereRadius!=.025f||
            !RuntimePreviewWindow.TryReadSphereRadius("100",out _)||
            new[]{"0","0.024","100.001","NaN","Infinity","1,2.3","2e1","-1"}.Any(v=>RuntimePreviewWindow.TryReadSphereRadius(v,out _)))
            throw new Exception("Physics3D sphere radius validation");
        var project=await _projectService.Create3DPhysicsLabAsync(root.FullName,"Jolt laboratory");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var scene=await _projectService.LoadMainSceneAsync(project);
        var items=ScenePrimitives3D.Read(scene);
        var dynamic=items.Where(p=>p.Body is {Motion:"dynamic"}).ToArray();
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Physics3D lab motion graph");
        var motionTarget=items.Single(p=>p.Name==EditorLocalization.Get("Physics3DLabBall"));
        if(!ProjectService.GraphMotionReferences3D(graph.Document).SetEquals([motionTarget.Id]) ||
            graph.Document.Nodes.Count(n=>ProjectForge.VisualLogic.GraphNodeTypes.IsMotion3D(n.NodeTypeId))!=6 ||
            graph.Document.Nodes.Count(n=>ProjectForge.VisualLogic.GraphNodeTypes.IsSpeed3D(n.NodeTypeId))!=2 ||
            graph.Document.Nodes.Count(n=>ProjectForge.VisualLogic.GraphNodeTypes.IsSpeedRead3D(n.NodeTypeId))!=2)
            throw new Exception("Physics3D lab graph bindings");
        if(items.Length!=12 || dynamic.Length!=6 || items.Any(p=>p.Body is not {IsValid:true}) ||
            SceneCamera3D.Read(scene) is null || !File.ReadAllText(Path.Combine(directory,"README.md")).Contains("F8"))
            throw new Exception("Physics3D laboratory contents");
        string asset=items.Single(p=>p.Name==EditorLocalization.Get("Physics3DLabBouncyBall")).AssetPath!;
        var mesh=ProjectMeshAssets.Load(directory,items)[asset];
        if(mesh.Length!=224 || mesh.SelectMany(t=>new[]{t.A,t.B,t.C}).Any(p=>Math.Abs(p.Length()-1)>.0001f))
            throw new Exception("Physics3D sphere visual mesh does not match unit collider");

        // A box collider keeps its dimensions even when the visible geometry has a different scale or rotation.
        var box=items.First(p=>p.Body is {Shape:"box"}) with {Position=new(3,4,5),Scale=new(3),Rotation=new(0,90,0)};
        var wire=SceneColliderWire3D.Segments(box).ToArray();
        float extent=box.Body!.Value.HalfExtent.Z;
        if(wire.Length!=12 || wire.SelectMany(e=>new[]{e.A,e.B}).Any(p=>Math.Abs(Math.Abs(p.X-box.Position.X)-extent)>.001f))
            throw new Exception("Physics3D rotated collider wire scaled with rendering");
        var ball=items.First(p=>p.Body is {Shape:"sphere"}) with {Scale=new(4),Rotation=new(20,30,40)};
        var circles=SceneColliderWire3D.Segments(ball).ToArray();
        if(circles.Length!=3*SceneColliderWire3D.CircleSegments ||
           circles.SelectMany(e=>new[]{e.A,e.B}).Any(p=>Math.Abs(Vector3.Distance(p,ball.Position)-ball.Body!.Value.Radius)>.001f) ||
           SceneColliderWire3D.Segments(ball with {Enabled=false}).Any() ||
           SceneColliderWire3D.VelocitySegments(ball.Position,Vector3.Zero).Any())
            throw new Exception("Physics3D sphere wire or disabled body");
        var arrows=SceneColliderWire3D.VelocitySegments(ball.Position,new(0,-100,0)).ToArray();
        if(arrows.Length!=3 || Math.Abs(Vector3.Distance(arrows[0].A,arrows[0].B)-3)>.001f)
            throw new Exception("Physics3D velocity arrow bounds");
        var projection=new SceneProjection3D(new SceneCamera3D(Vector3.Zero,Vector3.UnitZ,70,.1f,10).Native(),200,120);
        var clipped=projection.Segment(new(-5,0,-1),new(0,0,2));
        if(clipped is null || clipped.Value.A.X<0 || clipped.Value.A.X>200 ||
            projection.Segment(new(0,0,-2),new(0,0,-1)) is not null ||
            projection.Segment(new(float.NaN,0,0),Vector3.One) is not null)
            throw new Exception("Physics3D wire frustum clipping");

        var clone=await _projectService.CreateFromTemplateAsync(root.FullName,"Jolt laboratory copy",directory);
        string cloneRoot=Path.GetDirectoryName(clone.ProjectFilePath)!;
        var cloneScene=await _projectService.LoadMainSceneAsync(clone);
        if(!ScenePrimitives3D.Read(cloneScene).SequenceEqual(items) ||
            !File.ReadAllBytes(Path.Combine(directory,asset)).SequenceEqual(File.ReadAllBytes(Path.Combine(cloneRoot,asset))))
            throw new Exception("Physics3D laboratory clone isolation");
        var sourceBytes=File.ReadAllBytes(scene.SceneFilePath);
        var priorProject=_currentProject;var priorScene=_currentScene;
        _currentProject=project;_currentScene=scene;
        try
        {
            // Real editor control: wire view is opt-in and does not change authoring state.
            OnScene3DClick(this,new RoutedEventArgs());
            await Task.Delay(150);
            var modal=OwnedWindows.OfType<Scene3DWindow>().Single();
            var canvas=modal.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
            var toggle=modal.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Scene3DShowBodies");
            if(canvas.ShowBodies)throw new Exception("Physics3D authoring wire unexpectedly enabled");
            toggle.IsChecked=true;
            await Task.Delay(70);
            Paint(canvas);
            if(!canvas.ShowBodies || canvas.VisibleBodySegments<50 || canvas.VisibleVelocitySegments!=0)
                throw new Exception("Physics3D authoring wire not painted");
            toggle.IsChecked=false;
            await Task.Delay(70);
            Paint(canvas);
            if(canvas.VisibleBodySegments!=0)throw new Exception("Physics3D authoring wire remained visible");
            modal.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="Scene3DCancel")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if(!sourceBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
                throw new Exception("Physics3D wire toggling modified source");

            bool expected=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
            using(var solver=new EngineRuntimeService(directory,[]))
            {
                try {solver.ConfigureScene3D(items);}
                catch(NotSupportedException) when(!expected)
                {
                    if(solver.CapturePhysics3D().Length!=0)throw new Exception("Unavailable Jolt exposed invented bodies");
                    return;
                }
                if(!expected)throw new Exception("Unexpected Jolt enabled in physics lab");
                solver.SetPaused(true);
                solver.Step();
                var states=solver.CapturePhysics3D();
                if(states.Length!=12 || states.Count(b=>b.Dynamic)!=6 || states.Any(b=>!b.Dynamic&&b.Velocity!=Vector3.Zero) ||
                    !states.Any(b=>b.Dynamic&&b.Velocity.Y<-.1f))
                    throw new Exception("Physics3D paused native diagnostic");
                float bounce=0;
                for(int i=1;i<=180;i++)
                {
                    solver.Step();
                    if(i>=40 && i<=105)
                    {
                        var live=solver.CapturePhysics3D();
                        bounce=Math.Max(bounce,live.Single(b=>b.Name==EditorLocalization.Get("Physics3DLabBouncyBall")).Position.Y-
                            live.Single(b=>b.Name==EditorLocalization.Get("Physics3DLabSoftBall")).Position.Y);
                    }
                }
                if(bounce<.3f || solver.CapturePhysics3D().Any(b=>b.Dynamic && b.Position.Y<-.1f))
                    throw new Exception($"Physics3D lab did not demonstrate material bounce: {bounce}");
            }

            StartRuntimeLevel(scene,[scene],null,new Dictionary<Guid,SceneGraphAsset>{{scene.SceneId,graph}});
            try
            {
                await Task.Delay(200);
                var view=_runtimePreview!;
                view.RaiseEvent(new KeyEventArgs {RoutedEvent=KeyDownEvent,Key=Key.F7});
                if(!_runtimePaused)throw new Exception("Physics3D preview did not pause");
                view.RaiseEvent(new KeyEventArgs {RoutedEvent=KeyDownEvent,Key=Key.F6});
                view.RaiseEvent(new KeyEventArgs {RoutedEvent=KeyDownEvent,Key=Key.F8});
                await Task.Delay(70);
                var liveCanvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
                Paint(liveCanvas);
                var world=_runtimeService!;
                world.SetPreviewFocus(true);
                view.RaiseEvent(new KeyEventArgs {PhysicalKey=PhysicalKey.R,Key=Key.None,RoutedEvent=KeyDownEvent});
                world.Step();view.RaiseEvent(new KeyEventArgs {PhysicalKey=PhysicalKey.R,Key=Key.None,RoutedEvent=KeyUpEvent});
                if(!world.TryReadScene3DBody(new(motionTarget.Id),out var velocity)||velocity.Velocity.X<2.8f||
                    world.InspectLogic()?.Error is not null)throw new Exception("Physics3D lab actual F5 graph key");
                // The periodic condition samples real motion on a later tick.
                for(int i=0;i<6;i++)world.Step();
                if(world.InspectLogic()?.Variables.Single(v=>v.Name==EditorLocalization.Get("Physics3DLabLinearState")).Value!=1 ||
                    world.InspectLogic()?.Variables.Single(v=>v.Name==EditorLocalization.Get("Physics3DLabLinearValue")).Value<28)
                    throw new Exception("Physics3D lab live threshold indicator");
                view.Render(world.CaptureSnapshot());
                if(!view.PhysicsVisible || view.VisibleBodies3D!=12 || view.VisibleMotionVectors3D==0 ||
                    liveCanvas.VisibleBodySegments<50 || liveCanvas.VisibleVelocitySegments==0 ||
                    !view.PhysicsDiagnosticText.Contains(EditorLocalization.Get("Physics3DSpeedUnit")))
                    throw new Exception("Physics3D F8 live wire, speed or body count");
                // Probe uses current real solver geometry, not authored mesh. It can be edited while F7-paused.
                var probeToggle=view.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Physics3DSegmentToggle");
                var startBox=view.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="Physics3DSegmentStart");
                var endBox=view.GetVisualDescendants().OfType<TextBox>().Single(c=>c.Name=="Physics3DSegmentEnd");
                var filter=view.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Physics3DSegmentFilter");
                var result=view.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="Physics3DSegmentResult");
                probeToggle.IsChecked=true;
                await Task.Delay(70);Paint(liveCanvas);
                bool queryAvailable=EngineRuntimeService.QueryNativeAbiMinor()>=19;
                if(queryAvailable)
                {
                    var floor=items.Single(p=>p.Name==EditorLocalization.Get("Physics3DLabFloor"));
                    if(liveCanvas.SegmentProbe is not { } probe || probe.Hit.Entity!=floor.Id ||
                        Math.Abs(probe.Hit.Point.Y)>.001f || liveCanvas.VisibleProbeSegments<2 ||
                        !(result.Text??"").Contains(floor.Name))
                        throw new Exception("Physics3D real probe floor intersection or viewport drawing");
                    filter.SelectedIndex=2;await Task.Delay(70);Paint(liveCanvas);
                    if(liveCanvas.SegmentProbe is not {Hit.Entity:null} || liveCanvas.VisibleProbeSegments!=1 ||
                        result.Text!=EditorLocalization.Get("Physics3DSegmentMiss"))
                        throw new Exception("Physics3D dynamic-only probe did not miss");
                    startBox.Text="0 5,0 0";endBox.Text="0 -1 0";filter.SelectedIndex=1;
                    await Task.Delay(70);Paint(liveCanvas);
                    if(liveCanvas.SegmentProbe is not {Hit.Entity:var hit} || hit!=floor.Id)
                        throw new Exception("Physics3D comma decimal or static filter");
                    startBox.Text="NaN 0 0";await Task.Delay(70);Paint(liveCanvas);
                    if(liveCanvas.SegmentProbe is not null || liveCanvas.VisibleProbeSegments!=0 ||
                        result.Text!=EditorLocalization.Get("Physics3DSegmentInvalid"))
                        throw new Exception("Physics3D invalid coordinate retained stale result");
                    startBox.Text="0 5 0";endBox.Text="0 -1 0";
                    await Task.Delay(70);
                }
                else if(liveCanvas.SegmentProbe is not null || result.Text!=EditorLocalization.Get("Physics3DSegmentUnavailable"))
                    throw new Exception("Physics3D probe called unavailable ABI");
                var sphereToggle=view.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Physics3DSphereToggle");
                var sphereResult=view.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="Physics3DSphereResult");
                sphereToggle.IsChecked=true;await Task.Delay(70);Paint(liveCanvas);
                if(EngineRuntimeService.QueryNativeAbiMinor()<20 && (liveCanvas.SphereProbe is not null ||
                    liveCanvas.VisibleSphereSegments!=0 || sphereResult.Text!=EditorLocalization.Get("Physics3DSphereUnavailable")))
                    throw new Exception("Physics3D sphere old ABI guard");
                view.RaiseEvent(new KeyEventArgs {RoutedEvent=KeyDownEvent,Key=Key.F8});
                await Task.Delay(70);Paint(liveCanvas);
                if(view.PhysicsVisible || view.VisibleBodies3D!=0 || liveCanvas.VisibleBodySegments!=0 || liveCanvas.VisibleVelocitySegments!=0 ||
                    liveCanvas.SegmentProbe is not null || liveCanvas.VisibleProbeSegments!=0)
                    throw new Exception("Physics3D F8 disable");
                view.RaiseEvent(new KeyEventArgs {RoutedEvent=KeyDownEvent,Key=Key.F7});
            }
            finally{StopRuntime();}

            // Export copies only the referenced sphere, physics metadata and Jolt notice; game opens the exported scene.
            string fixture=Path.Combine(root.FullName,"Jolt lab runtime fixture"),output=Path.Combine(root.FullName,"Jolt lab export");
            Directory.CreateDirectory(Path.Combine(fixture,"Engine"));Directory.CreateDirectory(Path.Combine(fixture,"Editor"));
            Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(fixture,"Project Forge.exe"),"fixture");
            File.WriteAllText(Path.Combine(fixture,"Engine","forge_abi.dll"),"fixture");
            File.WriteAllText(Path.Combine(fixture,"Engine","runtime-files.txt"),"");
            File.WriteAllText(Path.Combine(fixture,"jolt.txt"),"MIT test fixture");
            string gameExe=await ProjectService.ExportGameAsync(fixture,output,project,scene);
            string exportRoot=Path.GetDirectoryName(gameExe)!;
            var game=RuntimePreviewWindow.OpenGame(Path.Combine(exportRoot,"Data","Project.forgeproj"),Path.Combine(root.FullName,"Jolt lab saves"));
            try
            {
                game.Show();
                if(game.GetVisualDescendants().OfType<CheckBox>().Any(c=>c.Name=="Physics3DSegmentToggle"))
                    throw new Exception("Editor-only geometry query attached to standalone game");
                var target=dynamic.First(p=>p.Body is {Shape:"sphere"});
                for(int i=0;i<80;i++)
                {
                    if(game.GetVisualDescendants().OfType<Scene3DCanvas>().SingleOrDefault() is { } view &&
                       view.Items.Any(p=>p.Id==target.Id && p.Position.Y<target.Position.Y-.05f))break;
                    await Task.Delay(50);
                }
                var fallen=game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Items.Single(p=>p.Id==target.Id);
                if(fallen.Position.Y>=target.Position.Y-.05f ||
                    !File.ReadAllBytes(Path.Combine(exportRoot,"Data",asset)).SequenceEqual(File.ReadAllBytes(Path.Combine(directory,asset))))
                    throw new Exception("Physics3D exported laboratory did not simulate or preserve sphere");
            }
            finally{game.Close();}
        }
        finally
        {
            _currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();
        }
        if(!sourceBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Physics3D runtime altered source");
    }

    /// <summary>Render the actual canvas explicitly, including on headless runners without compositor timing.</summary>
    private static void Paint(Scene3DCanvas canvas)
    {
        int width=Math.Max(1,(int)canvas.Bounds.Width),height=Math.Max(1,(int)canvas.Bounds.Height);
        using var bitmap=new RenderTargetBitmap(new PixelSize(width,height));
        bitmap.Render(canvas);
    }
}
