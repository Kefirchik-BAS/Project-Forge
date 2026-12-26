using System.Numerics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Check the optimized polygon against the former list-based six-plane algorithm.</summary>
    private static void VerifySceneProjectionContract()
    {
        const double width=800,height=600;
        var random=new Random(731);
        int visible=0,rejected=0,clipped=0;
        foreach(var camera in new[]{new SceneCamera3D(new(0,0,5),Vector3.Zero,60,1,10),
            new SceneCamera3D(new(3,4,8),new(1,-2,0),75,.1f,30)})
        {
            var native=camera.Native();
            var projection=new SceneProjection3D(native,width,height);
            var forward=Vector3.Normalize(camera.Target-camera.Eye);
            var right=Vector3.Normalize(Vector3.Cross(forward,Vector3.UnitY));
            var up=Vector3.Cross(right,forward);
            float tanY=MathF.Tan(native.VerticalFovDegrees*MathF.PI/360),tanX=tanY*(float)(width/height);
            Vector3 View(Vector3 world){var v=world-camera.Eye;return new(Vector3.Dot(v,right),Vector3.Dot(v,up),Vector3.Dot(v,forward));}
            Func<Vector3,float>[] planes=[v=>v.Z-native.NearPlane,v=>native.FarPlane-v.Z,
                v=>v.X+v.Z*tanX,v=>v.Z*tanX-v.X,v=>v.Y+v.Z*tanY,v=>v.Z*tanY-v.Y];
            (Point[] Points,float Depth)? Reference(Vector3 a,Vector3 b,Vector3 c)
            {
                var polygon=new List<Vector3>{View(a),View(b),View(c)};
                foreach(var distance in planes)
                {
                    if(polygon.Count==0)return null;
                    var output=new List<Vector3>(polygon.Count+1);var last=polygon[^1];float old=distance(last);
                    foreach(var next in polygon)
                    {
                        float d=distance(next);bool inside=d>=0,previous=old>=0;
                        if(inside!=previous)output.Add(Vector3.Lerp(last,next,Math.Clamp(old/(old-d),0,1)));
                        if(inside)output.Add(next);
                        last=next;old=d;
                    }
                    polygon=output;
                }
                if(polygon.Count<3)return null;
                return (polygon.Select(v=>new Point(width*.5*(1+Math.Clamp(v.X/(v.Z*tanX),-1,1)),
                    height*.5*(1-Math.Clamp(v.Y/(v.Z*tanY),-1,1)))).ToArray(),polygon.Average(v=>v.Z));
            }
            Vector3 Sample()=>camera.Eye+forward*(float)(random.NextDouble()*45-5)+
                right*(float)(random.NextDouble()*60-30)+up*(float)(random.NextDouble()*60-30);
            void Check(Vector3 a,Vector3 b,Vector3 c)
            {
                var expected=Reference(a,b,c);var actual=projection.Triangle(a,b,c);
                if(expected.HasValue!=actual.HasValue)throw new Exception("3D optimized clipping visibility differs");
                if(actual is not { } polygon){rejected++;return;}
                var reference=expected!.Value;
                if(polygon.Points.Length!=reference.Points.Length||Math.Abs(polygon.Depth-reference.Depth)>1e-5||
                    !polygon.Points.Zip(reference.Points).All(p=>Math.Abs(p.First.X-p.Second.X)<1e-5&&Math.Abs(p.First.Y-p.Second.Y)<1e-5))
                    throw new Exception("3D optimized projection changed depth, winding or points");
                visible++;if(polygon.Points.Length!=3)clipped++;
            }
            for(int i=0;i<2000;i++)
            {
                var a=Sample();var b=Sample();var c=Sample();
                Check(a,b,c);
                // Small triangles exercise the fully visible and common-outside-plane fast paths.
                Check(a,a+right*.05f,a+up*.08f);
            }
            // Exact near/far and side-plane boundaries, including coincident vertices.
            foreach(float depth in new[]{native.NearPlane,native.FarPlane,1,2})
            {
                var center=camera.Eye+forward*depth;var edge=center+right*(depth*tanX);
                Check(center,edge,center+up*(depth*tanY));
                Check(edge,edge+right,edge-up);
            }
            var far=camera.Eye-forward*10;
            for(int i=0;i<32;i++)projection.Triangle(far,far+right,far+up);
            long allocated=GC.GetAllocatedBytesForCurrentThread();
            for(int i=0;i<1024;i++)if(projection.Triangle(far,far+right,far+up) is not null)
                throw new Exception("Behind-camera triangle");
            if(GC.GetAllocatedBytesForCurrentThread()!=allocated)throw new Exception("Rejected triangles allocated clipping buffers");
        }
        if(visible<100||rejected<100||clipped<100)throw new Exception("Insufficient projection oracle coverage");
    }

    /// <summary>Exercise camera validation and six-plane clipping, nested authoring, history and game framing.</summary>
    private async Task VerifyScene3DCameraAsync(DirectoryInfo root)
    {
        VerifySceneProjectionContract();
        var p=new SceneCamera3D(new(0,0,5),Vector3.Zero,60,1,10);
        var projection=new SceneProjection3D(p.Native(),800,600);
        var clipped=projection.Triangle(new(-1,-1,3),new(1,-1,3),new(0,.1f,4.9f));
        if(clipped is null||clipped.Value.Points.Length<3||
            clipped.Value.Points.Any(v=>!double.IsFinite(v.X)||!double.IsFinite(v.Y)||v.X<0||v.X>800||v.Y<0||v.Y>600)||
            projection.Triangle(new(0,0,6),new(1,0,6),new(0,1,6)) is not null||
            projection.Triangle(new(100,0,0),new(101,0,0),new(100,1,0)) is not null||
            projection.Triangle(new(0,0,-6),new(1,0,-6),new(0,1,-6)) is not null)
            throw new Exception("3D camera frustum clipping");
        if(projection.OnPlane(new Point(400,300),PlacementPlane3D.YZ,Vector3.Zero) is not null ||
            projection.OnPlane(new Point(400,300),PlacementPlane3D.XZ,Vector3.Zero) is not null ||
            projection.OnPlane(new Point(400,300),PlacementPlane3D.XY,new Vector3(0,0,1))!=new Vector3(0,0,1))
            throw new Exception("Parallel or locked-axis 3D plane intersection");
        var project=await _projectService.CreateAsync(root.FullName,"Камера 3D");
        var initial=await _projectService.LoadMainSceneAsync(project);
        var cube=new ScenePrimitive3D(Guid.NewGuid(),"Куб камеры",true,"cube",Vector3.Zero,Vector3.Zero,Vector3.One,0xF5A040);
        var baseline=ScenePrimitives3D.Write(initial,[cube]);
        var back=cube with { Id=Guid.NewGuid(),Position=new(0,0,-1) };
        var hidden=cube with { Id=Guid.NewGuid(),Position=new(0,0,2),Enabled=false };
        var hitCanvas=new Scene3DCanvas { Items=[back,cube,hidden],Camera=p };
        hitCanvas.Measure(new Size(500,350));hitCanvas.Arrange(new Rect(0,0,500,350));
        if(hitCanvas.Pick(new Point(250,175))!=cube.Id||hitCanvas.Pick(new Point(2,2)) is not null)
            throw new Exception("3D picking depth, disabled object or blank viewport");
        long builds=hitCanvas.ProjectionBuilds;
        hitCanvas.Selected=cube.Id;
        Paint(hitCanvas);
        hitCanvas.Selected=back.Id;
        Paint(hitCanvas);
        if(hitCanvas.ProjectionBuilds!=builds||hitCanvas.Pick(new Point(250,175))!=cube.Id)
            throw new Exception("Static painting, picking or selection rebuilt the projected frame");
        hitCanvas.Camera=p with { Eye=new(8,0,5),Target=new(8,0,0) };
        if(hitCanvas.Pick(new Point(250,175)) is not null||hitCanvas.ProjectionBuilds!=++builds)
            throw new Exception("Camera change retained stale projected faces");
        hitCanvas.Camera=p;
        hitCanvas.Measure(new Size(600,400));hitCanvas.Arrange(new Rect(0,0,600,400));
        if(hitCanvas.Pick(new Point(300,200))!=cube.Id||hitCanvas.ProjectionBuilds!=++builds)
            throw new Exception("Viewport size or camera restoration retained stale faces");
        hitCanvas.Items=[back,cube with {RenderHidden=true},hidden];
        if(hitCanvas.Pick(new Point(300,200))!=back.Id||hitCanvas.ProjectionBuilds!=++builds)
            throw new Exception("Geometry visibility retained a stale projected face");
        hitCanvas.Lighting=new SceneLighting3D(.25f,.75f,0,90);
        Paint(hitCanvas);
        if(hitCanvas.ProjectionBuilds!=++builds||hitCanvas.Pick(new Point(300,200))!=back.Id)
            throw new Exception("Lighting change did not replace cached drawing resources");
        var equal=cube with {Id=Guid.NewGuid()};
        hitCanvas.Items=[cube,equal];
        if(hitCanvas.Pick(new Point(300,200))!=equal.Id||hitCanvas.ProjectionBuilds!=++builds)
            throw new Exception("Equal-depth painter order changed");
        hitCanvas.Items=[equal,cube];
        if(hitCanvas.Pick(new Point(300,200))!=cube.Id||hitCanvas.ProjectionBuilds!=++builds)
            throw new Exception("Reordered equal-depth faces retained stale picking order");
        var light=new SceneLighting3D(.25f,.75f,0,90);
        var white=cube with {Rgb=0xFFFFFF};
        var plane=white with {Id=Guid.NewGuid(),Kind="plane"};
        var oldColors=ScenePrimitives3D.Triangles([white,plane]).ToArray();
        var litColors=ScenePrimitives3D.Triangles([white,plane],lighting:light).ToArray();
        var litMesh=new SceneMeshBatch([white,plane],lighting:light);
        if(SceneLighting3D.Read(initial) is not null||oldColors.Last().Rgb!=0xFFFFFF||
            litColors.Count(t=>t.Rgb==0xFFFFFF)!=6||litColors.Count(t=>t.Rgb==0x3F3F3F)!=8||
            litMesh.Vertices.Length!=litColors.Length*3)
            throw new Exception("Lighting contrast or legacy compatibility");
        if(!litMesh.Faces.SequenceEqual(litColors))throw new Exception("Shared software mesh changed face order or colours");
        if(!litMesh.Vertices.Select(v=>v.Rgba).SequenceEqual(litColors.SelectMany(t=>Enumerable.Repeat(((uint)t.Rgb<<8)|255,3))))
            throw new Exception("Software/native lighting colours differ");
        // Visibility affects both backends identically without changing auto-fit bounds.
        var hiddenPlane=plane with {RenderHidden=true,Position=new(8,0,0)};
        var fullBatch=new SceneMeshBatch([white,hiddenPlane with {RenderHidden=false}],lighting:light);
        var maskedBatch=new SceneMeshBatch([white,hiddenPlane],lighting:light);
        if(!maskedBatch.Faces.SequenceEqual(ScenePrimitives3D.Triangles([white,hiddenPlane],lighting:light))||
            maskedBatch.Indices.Length!=36||maskedBatch.Camera(800,600).EyeX!=fullBatch.Camera(800,600).EyeX||
            maskedBatch.Camera(800,600).TargetX!=fullBatch.Camera(800,600).TargetX)
            throw new Exception("Shared mesh visibility changed faces or camera fit");
        var hiddenBatch=new SceneMeshBatch([hiddenPlane],lighting:light);
        if(!hiddenBatch.HasGeometry||!hiddenBatch.IsEmpty||hiddenBatch.Faces.Count!=0)
            throw new Exception("Hidden-only scene lost its camera geometry");
        // Scene-scoped pose reuse must match a fresh batch for movement, hiding, reordering and replacement.
        var cacheAssets=new Dictionary<string,ObjTriangle[]>();
        var poseCache=new SceneMeshPoseCache(cacheAssets,light);
        var original=poseCache.Build([white,plane]);
        if(poseCache.GeometryBuilds!=2||!original.Faces.SequenceEqual(litColors))
            throw new Exception("Initial pose geometry differs");
        var moved=plane with {Position=new(2,1,-1),Rotation=new(30,40,50)};
        var changed=poseCache.Build([white,moved]);
        var fresh=new SceneMeshBatch([white,moved],lighting:light);
        if(poseCache.GeometryBuilds!=3||!changed.Faces.SequenceEqual(fresh.Faces)||
            !original.Faces.SequenceEqual(litColors)||!changed.Indices.SequenceEqual(fresh.Indices)||
            !changed.Vertices.SequenceEqual(fresh.Vertices))
            throw new Exception("Unchanged object was rebuilt or moved geometry changed old frame");
        var hiddenMoved=moved with {RenderHidden=true};
        var reordered=poseCache.Build([hiddenMoved,white]);
        var freshReordered=new SceneMeshBatch([hiddenMoved,white],lighting:light);
        if(poseCache.GeometryBuilds!=3||!reordered.Faces.SequenceEqual(freshReordered.Faces)||
            !reordered.Camera(800,600).Equals(freshReordered.Camera(800,600)))
            throw new Exception("Visibility/reorder invalidated pose geometry or camera");
        var onlyCube=poseCache.Build([white,moved with {Enabled=false}]);
        if(poseCache.GeometryBuilds!=3||onlyCube.Faces.Count!=12)
            throw new Exception("Disabled object retained stale geometry");
        var restoredPoseMesh=poseCache.Build([white,moved]);
        if(poseCache.GeometryBuilds!=4||!restoredPoseMesh.Faces.SequenceEqual(fresh.Faces))
            throw new Exception("Re-enabled object not rebuilt correctly");
        var replaced=new SceneMeshPoseCache(cacheAssets,null).Build([white,moved]);
        if(!replaced.Faces.SequenceEqual(new SceneMeshBatch([white,moved]).Faces))
            throw new Exception("Scene replacement reused old lighting");
        var denseA=white with {Kind="cylinder"};var denseB=plane with {Kind="cylinder"};
        var movingCache=new SceneMeshPoseCache(cacheAssets,light);
        movingCache.Build([denseA,denseB]);
        var movingA=denseA with {Position=Vector3.UnitX};
        var movingB=denseB with {Position=Vector3.UnitZ};
        var allMoving=movingCache.Build([movingA,movingB]);
        if(movingCache.GeometryBuilds!=4||!allMoving.Faces.SequenceEqual(new SceneMeshBatch([movingA,movingB],lighting:light).Faces))
            throw new Exception("Mostly-moving fallback differs from full geometry");
        movingCache.Build([movingA,movingB]);
        if(movingCache.GeometryBuilds!=6)throw new Exception("Pose cache did not warm after movement stopped");
        movingCache.Build([movingA,movingB]);
        if(movingCache.GeometryBuilds!=6)throw new Exception("Settled pose cache failed to reuse geometry");

        const string meshPath="Assets/Meshes/test.obj";
        var obj=white with {Id=Guid.NewGuid(),Kind="obj",AssetPath=meshPath};
        var objAssets=new Dictionary<string,ObjTriangle[]> { [meshPath]=[new ObjTriangle(Vector3.Zero,Vector3.UnitX,Vector3.UnitY)] };
        var objCache=new SceneMeshPoseCache(objAssets,light);
        var objFirst=objCache.Build([obj]);
        if(objFirst.Faces.Count!=1||objCache.GeometryBuilds!=1||
            !objCache.Build([obj]).Faces.SequenceEqual(new SceneMeshBatch([obj],objAssets,light).Faces)||objCache.GeometryBuilds!=1)
            throw new Exception("Unchanged OBJ geometry was rebuilt");
        var replacement=new Dictionary<string,ObjTriangle[]> { [meshPath]=[new ObjTriangle(Vector3.Zero,Vector3.UnitZ,Vector3.UnitY)] };
        if(new SceneMeshPoseCache(replacement,light).Build([obj]).Faces.SequenceEqual(objFirst.Faces))
            throw new Exception("New scene retained previous OBJ geometry");
        var lightScene=SceneLighting3D.Write(baseline,light);
        if(SceneLighting3D.Read(lightScene)!=light||SceneLighting3D.Read(SceneLighting3D.Write(lightScene,null)) is not null)
            throw new Exception("3D lighting roundtrip");
        foreach(var invalid in new[]{light with {Ambient=-1},light with {Intensity=float.NaN},light with {Elevation=91},light with {Azimuth=181}})
        {
            try{SceneLighting3D.Write(baseline,invalid);throw new Exception("Invalid lighting accepted");}
            catch(InvalidDataException){}
        }
        try
        {
            await _projectService.SaveSceneAsync(project,lightScene with { Settings=new(lightScene.Settings) {
                [SceneLighting3D.Key]=JsonSerializer.SerializeToElement(new {version=1,ambient=.5})} });
            throw new Exception("Malformed profile saved");
        }
        catch(InvalidDataException){}
        var authored=SceneCamera3D.Write(baseline,p);
        if(SceneCamera3D.Read(initial) is not null||SceneCamera3D.Read(authored)!=p||
            SceneCamera3D.Read(SceneCamera3D.Write(authored,null)) is not null)
            throw new Exception("Camera default/explicit roundtrip");
        foreach(var invalid in new[]{p with { Eye=Vector3.Zero },p with { Eye=new(0,5,0) },p with { Fov=1 },
            p with { Far=.5f },p with { Eye=new(float.NaN,0,0) },p with { FollowId=Guid.Empty },p with { FollowId=Guid.NewGuid() },p with {HorizontalFollow=true},p with{SmoothSeconds=.2f},p with{SmoothSeconds=float.NaN}})
        {
            try{SceneCamera3D.Write(baseline,invalid);throw new Exception("Invalid perspective camera accepted");}
            catch(InvalidDataException){}
        }
        try
        {
            await _projectService.SaveSceneAsync(project,authored with { Settings=new(authored.Settings) {
                [SceneCamera3D.Key]=JsonSerializer.SerializeToElement(new {version=1,eye=new[]{0,0,5}})} });
            throw new Exception("Malformed camera saved");
        }
        catch(InvalidDataException){}
        await _projectService.SaveSceneAsync(project,authored);
        var loaded=await _projectService.LoadMainSceneAsync(project);
        var clone=await _projectService.DuplicateSceneAsync(project,"Main.forgeScene","Копия камеры");
        if(SceneCamera3D.Read(loaded)!=p||SceneCamera3D.Read(clone)!=p)throw new Exception("Camera persistence/copy");
        var oldProject=_currentProject;var oldScene=_currentScene;
        _currentProject=project;_currentScene=loaded;
        OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(120);
        var dialog=OwnedWindows.OfType<Scene3DWindow>().Single();
        T Find<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        void Click(Window w,string name)=>Find<Button>(w,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var canvas=Find<Scene3DCanvas>(dialog,"Scene3DPreview");
        dialog.SelectAt(new Point(2,2));
        if(Find<ListBox>(dialog,"Scene3DObjects").SelectedIndex!=-1)throw new Exception("3D blank selection");
        dialog.SelectAt(new Point(canvas.Bounds.Width/2,canvas.Bounds.Height/2));
        if(Find<ListBox>(dialog,"Scene3DObjects").SelectedIndex!=0||canvas.Selected!=cube.Id)throw new Exception("3D viewport selection");
        var toggle=Find<CheckBox>(dialog,"Scene3DGameView");toggle.IsChecked=false;
        if(canvas.Camera is not null||!Find<Slider>(dialog,"Scene3DOrbit").IsEnabled)throw new Exception("Independent edit orbit");
        var orbit=Find<Slider>(dialog,"Scene3DOrbit");
        var elevation=Find<Slider>(dialog,"Scene3DElevation");
        var zoom=Find<Slider>(dialog,"Scene3DZoom");
        var initialView=canvas.ViewCamera();
        float Distance(ForgeCamera3D c)=>Vector3.Distance(new(c.EyeX,c.EyeY,c.EyeZ),new(c.TargetX,c.TargetY,c.TargetZ));
        orbit.Value=90;elevation.Value=60;zoom.Value=2;
        var close=canvas.ViewCamera();
        if(Math.Abs(Distance(close)*2-Distance(initialView))>.001f ||
            Math.Abs((close.EyeY-close.TargetY)/Distance(close)-MathF.Sin(MathF.PI/3))>.001f)
            throw new Exception("Free view elevation or zoom");
        var beforePan=new SceneProjection3D(close,canvas.Bounds.Width,canvas.Bounds.Height).Segment(Vector3.Zero,Vector3.Zero)!.Value.A;
        canvas.PanBy(new Avalonia.Vector(36,21));
        var afterPan=new SceneProjection3D(canvas.ViewCamera(),canvas.Bounds.Width,canvas.Bounds.Height).Segment(Vector3.Zero,Vector3.Zero)!.Value.A;
        if(Math.Abs(afterPan.X-beforePan.X-36)>.05 || Math.Abs(afterPan.Y-beforePan.Y-21)>.05 ||
            canvas.Pick(afterPan)!=cube.Id)
            throw new Exception("Free view pan or shared picking projection");
        var previousPan=canvas.Pan;
        toggle.IsChecked=true;
        canvas.PanBy(new Avalonia.Vector(30,40));
        if(canvas.Camera!=p||orbit.IsEnabled||elevation.IsEnabled||zoom.IsEnabled||
            canvas.Pan!=previousPan||!canvas.ViewCamera().Equals(p.Native()))
            throw new Exception("Game camera restored independently of free view");
        toggle.IsChecked=false;
        if(canvas.Pan!=previousPan||zoom.Value!=2)throw new Exception("Free view state lost after game view");
        Click(dialog,"Scene3DFit");
        if(canvas.Pan!=Vector3.Zero||zoom.Value!=1||orbit.Value!=30||
            Math.Abs(elevation.Value-SceneMeshBatch.DefaultElevation)>.001||
            Math.Abs(Distance(canvas.ViewCamera())-Distance(initialView))>.001f)
            throw new Exception("Free view fit/reset");
        // Focusing is transient, uses the selected geometry size, and cannot override the game camera.
        var focus=Find<Button>(dialog,"Scene3DFocusSelection");
        if(!focus.IsEnabled)throw new Exception("Selected visible object cannot be framed");
        orbit.Value=90;elevation.Value=60;zoom.Value=2;
        Click(dialog,"Scene3DFocusSelection");
        var selectedView=canvas.ViewCamera();
        if(canvas.FocusRadius is null||Vector3.Distance(new(selectedView.TargetX,selectedView.TargetY,selectedView.TargetZ),cube.Position)>.001f||
            zoom.Value!=1||orbit.Value!=90||elevation.Value!=60||
            !canvas.Items.SequenceEqual([cube])||Find<Button>(dialog,"Scene3DUndo").IsEnabled)
            throw new Exception("Focus changed scene, history or orbit");
        toggle.IsChecked=true;
        if(focus.IsEnabled||!canvas.ViewCamera().Equals(p.Native()))throw new Exception("Focus overrode game camera");
        toggle.IsChecked=false;
        if(canvas.FocusRadius is null)throw new Exception("Game view erased focus");
        Click(dialog,"Scene3DFit");
        if(canvas.FocusRadius is not null||canvas.FocusCenter is not null||canvas.Pan!=Vector3.Zero||
            Math.Abs(Distance(canvas.ViewCamera())-Distance(initialView))>.001f)
            throw new Exception("Fit did not restore whole scene");
        var wide=cube with{Id=Guid.NewGuid(),Position=new(90,0,90),Scale=new(10)};
        var distant=cube with{Id=Guid.NewGuid(),Position=new(-90,0,-90),Scale=new(.1f)};
        var invisible=cube with{Id=Guid.NewGuid(),RenderHidden=true};
        var disabledFocus=cube with{Id=Guid.NewGuid(),Enabled=false};
        var focusCanvas=new Scene3DCanvas{Items=[wide,distant,invisible,disabledFocus],Selected=distant.Id};
        focusCanvas.Measure(new Size(800,600));focusCanvas.Arrange(new Rect(0,0,800,600));
        var all=focusCanvas.ViewCamera();
        if(!focusCanvas.FocusSelected())throw new Exception("Distant small object not frameable");
        var small=focusCanvas.ViewCamera();
        if(Vector3.Distance(new(small.TargetX,small.TargetY,small.TargetZ),distant.Position)>.001f||
            Distance(small)>=Distance(all)/10||small.FarPlane<=Distance(small))
            throw new Exception("Focus did not use distant object geometry");
        foreach(var noFocus in new Guid?[]{invisible.Id,disabledFocus.Id,null})
        {
            focusCanvas.Selected=noFocus;
            if(focusCanvas.CanFocusSelected||focusCanvas.FocusSelected()||!focusCanvas.ViewCamera().Equals(small))
                throw new Exception("Invisible selection changed editor framing");
        }
        var move=Find<CheckBox>(dialog,"Scene3DMoveXZ");
        var snap=Find<ComboBox>(dialog,"Scene3DMoveSnap");
        var dragProjection=new SceneProjection3D(canvas.ViewCamera(),canvas.Bounds.Width,canvas.Bounds.Height);
        var center=dragProjection.Segment(Vector3.Zero,Vector3.Zero)!.Value.A;
        var target=new Vector3(.69f,0,-.8f);
        var end=dragProjection.Segment(target,target)!.Value.A;
        if(dragProjection.OnHorizontalPlane(end,0) is not Vector3 planeHit ||
            Vector3.Distance(planeHit,target)>.001f ||
            dragProjection.OnHorizontalPlane(new Point(-1,-1),0) is not null)
            throw new Exception("Free view perspective plane inversion");
        if(dialog.BeginObjectDrag(center))throw new Exception("XZ drag should be opt-in");
        move.IsChecked=true;snap.SelectedIndex=2;
        Find<CheckBox>(dialog,"Scene3DGrid").IsChecked=true;
        Paint(canvas);
        if(canvas.GridStep!=.5f || canvas.GridOrigin!=Vector3.Zero || canvas.VisibleGridSegments is <2 or >42)
            throw new Exception("XZ placement grid clipping or snap spacing");
        if(!dialog.BeginObjectDrag(center)||dialog.UpdateObjectDrag(center)||!dialog.UpdateObjectDrag(end))
            throw new Exception("XZ drag capture, click threshold or update");
        if(canvas.Items.Single().Position!=new Vector3(.5f,0,-1f) ||
            Find<TextBox>(dialog,"Scene3DNumber0").Text!="0.5" ||
            Find<TextBox>(dialog,"Scene3DNumber2").Text!="-1" || canvas.DragCamera is null || canvas.GridOrigin!=Vector3.Zero)
            throw new Exception("XZ snapped delta, inspector synchronization or frozen projection");
        var frozen=canvas.ViewCamera();
        dialog.EndObjectDrag();
        var restored=canvas.ViewCamera();
        if(canvas.DragCamera is not null||canvas.GridOrigin!=new Vector3(.5f,0,-1f)||Distance(restored)<=0||
            Math.Abs(restored.TargetX-frozen.TargetX)>.001f||Math.Abs(restored.TargetZ-frozen.TargetZ)>.001f)
            throw new Exception("XZ free camera preservation on release");
        Find<TextBox>(dialog,"Scene3DNumber0").Text="0";
        Find<TextBox>(dialog,"Scene3DNumber2").Text="0";
        await Task.Delay(70);
        var planeChoice=Find<ComboBox>(dialog,"Scene3DMovePlane");
        foreach(var (choice,planeType,offset,expected) in new[]{
            (1,PlacementPlane3D.XY,new Vector3(.30f,.77f,0),new Vector3(.5f,1,0)),
            (2,PlacementPlane3D.YZ,new Vector3(0,-.69f,.8f),new Vector3(0,-.5f,1))})
        {
            Click(dialog,"Scene3DFit");
            planeChoice.SelectedIndex=choice;
            await Task.Delay(80);
            Paint(canvas);
            var map=new SceneProjection3D(canvas.ViewCamera(),canvas.Bounds.Width,canvas.Bounds.Height);
            var zero=map.Segment(Vector3.Zero,Vector3.Zero)!.Value.A;
            var destination=map.Segment(offset,offset)!.Value.A;
            bool began=dialog.BeginObjectDrag(zero);
            bool updated=began&&dialog.UpdateObjectDrag(destination);
            if(canvas.GridPlane!=planeType||canvas.VisibleGridSegments is <2 or >42||
                !began||!updated||canvas.Items.Single().Position!=expected||canvas.GridOrigin!=Vector3.Zero)
                throw new Exception($"Vertical plane {planeType}: grid {canvas.GridPlane}/{canvas.VisibleGridSegments}, begin {began}, update {updated}, position {canvas.Items.Single().Position}, expected {expected}, origin {canvas.GridOrigin}, mapped {map.OnPlane(destination,planeType,Vector3.Zero)}, anchor {map.OnPlane(zero,planeType,Vector3.Zero)}");
            dialog.EndObjectDrag();
            if(canvas.GridOrigin!=expected)throw new Exception("Vertical grid origin after drag");
            Find<TextBox>(dialog,"Scene3DNumber0").Text="0";
            Find<TextBox>(dialog,"Scene3DNumber1").Text="0";
            Find<TextBox>(dialog,"Scene3DNumber2").Text="0";
        }
        Click(dialog,"Scene3DFit");planeChoice.SelectedIndex=1;
        await Task.Delay(80);
        var switchedProjection=new SceneProjection3D(canvas.ViewCamera(),canvas.Bounds.Width,canvas.Bounds.Height);
        var switchedCenter=switchedProjection.Segment(Vector3.Zero,Vector3.Zero)!.Value.A;
        if(!dialog.BeginObjectDrag(switchedCenter))throw new Exception($"Plane switch setup, position {canvas.Items.Single().Position}, picked {canvas.Pick(switchedCenter)}, mapping {switchedProjection.OnPlane(switchedCenter,PlacementPlane3D.XY,Vector3.Zero)}");
        planeChoice.SelectedIndex=0;
        if(canvas.DragCamera is not null||dialog.UpdateObjectDrag(switchedCenter)||canvas.GridPlane!=PlacementPlane3D.XZ)
            throw new Exception("Plane switch retained captured drag");
        move.IsChecked=false;
        if(canvas.Items.Single().Position!=Vector3.Zero)throw new Exception("XZ drag restoration in authoring draft");
        Click(dialog,"Scene3DFit");
        toggle.IsChecked=true;Paint(canvas);
        if(canvas.VisibleGridSegments!=0||Find<CheckBox>(dialog,"Scene3DGrid").IsEnabled||planeChoice.IsEnabled)
            throw new Exception("Editor grid leaked into game camera view");
        Click(dialog,"Scene3DOpenCamera");await Task.Delay(120);
        var camera=dialog.OwnedWindows.OfType<SceneCamera3DWindow>().Single();
        var auto=Find<CheckBox>(camera,"Scene3DAutoCamera");
        auto.IsChecked=true;await Task.Delay(40);
        Click(camera,"Scene3DCameraPresetHigh");await Task.Delay(50);
        if(auto.IsChecked==true||Find<Scene3DCanvas>(camera,"Scene3DCameraPreview").Camera is not {IsValid:true,FollowId:null})
            throw new Exception("Auto-fit did not create an editable preset camera");
        Click(camera,"Scene3DCameraCancel");await Task.Delay(60);
        if(Find<Scene3DCanvas>(dialog,"Scene3DPreview").Camera!=p)throw new Exception("Cancelled preset changed parent draft");
        Click(dialog,"Scene3DOpenCamera");await Task.Delay(100);
        camera=dialog.OwnedWindows.OfType<SceneCamera3DWindow>().Single();
        Find<TextBox>(camera,"Scene3DCameraNumber6").Text="10";await Task.Delay(60);
        if(Find<Button>(camera,"Scene3DCameraApply").IsEnabled)throw new Exception("Camera dialog accepted invalid FOV");
        Find<TextBox>(camera,"Scene3DCameraNumber6").Text="75";await Task.Delay(60);
        Find<ComboBox>(camera,"Scene3DCameraFollow").SelectedIndex=1;
        Find<CheckBox>(camera,"Scene3DCameraHorizontalFollow").IsChecked=true;
        var instant=p with { Fov=75,FollowId=cube.Id,HorizontalFollow=true };
        var instantScene=SceneCamera3D.Write(ScenePrimitives3D.Write(baseline,[cube]),instant);
        if(SceneCamera3D.Read(instantScene)!=instant||((JsonElement)instantScene.Settings[SceneCamera3D.Key]!).GetProperty("version").GetInt32()!=3)
            throw new Exception("Legacy horizontal follow changed");
        Find<TextBox>(camera,"Scene3DCameraSmooth").Text="6";await Task.Delay(40);
        if(Find<Button>(camera,"Scene3DCameraApply").IsEnabled)throw new Exception("Invalid camera smoothing accepted");
        Find<TextBox>(camera,"Scene3DCameraSmooth").Text="0,5";await Task.Delay(40);
        var draft=instant with{SmoothSeconds=.5f};
        var smoothScene=SceneCamera3D.Write(ScenePrimitives3D.Write(baseline,[cube]),draft);
        if(SceneCamera3D.Read(smoothScene)!=draft||((JsonElement)smoothScene.Settings[SceneCamera3D.Key]!).GetProperty("version").GetInt32()!=4)
            throw new Exception("Smooth camera v4 roundtrip");
        var delta=new Vector3(4,9,-2);
        var half=draft.TrackDisplacement(delta,draft,.5);
        var two=draft.TrackDisplacement(delta,draft.TrackDisplacement(delta,draft,.25),.25);
        if(Vector3.Distance(half.Eye,draft.Eye+new Vector3(2,0,-1))>.0001f||
            Vector3.Distance(half.Eye,two.Eye)>.0001f||Vector3.Distance(half.Target,two.Target)>.0001f||
            draft.TrackDisplacement(delta,half,0)!=half||draft.TrackDisplacement(delta,null,0)!=draft.FollowDisplacement(delta))
            throw new Exception("Camera smoothing half-life or redraw semantics");
        foreach(var preset in Enum.GetValues<SceneCameraPreset3D>())
        {
            var result=draft.WithPreset(preset)??throw new Exception("Valid camera preset rejected");
            if(result.Target!=draft.Target||(result with{Eye=draft.Eye})!=draft||
                Math.Abs(Vector3.Distance(result.Eye,result.Target)-Vector3.Distance(draft.Eye,draft.Target))>.0001f)
                throw new Exception("Camera preset changed target, distance or follow settings");
            Click(camera,"Scene3DCameraPreset"+preset);await Task.Delay(50);
            var view=Find<Scene3DCanvas>(camera,"Scene3DCameraPreview").Camera;
            if(view is not { } actual||Vector3.Distance(actual.Eye,result.Eye)>.0001f||
                (actual with{Eye=draft.Eye})!=draft)throw new Exception("Camera preset live preview or settings");
        }
        var high=draft.WithPreset(SceneCameraPreset3D.High)!.Value;
        if(Math.Abs(Vector3.Dot(Vector3.Normalize(high.Eye-high.Target),Vector3.UnitY)-MathF.Sin(80*MathF.PI/180))>.0001f)
            throw new Exception("High camera preset elevation");
        var edge=draft with{Eye=new(999,0,10),Target=new(999,0,0)};
        if(edge.WithPreset(SceneCameraPreset3D.Side) is not null||draft.WithPreset((SceneCameraPreset3D)99) is not null)
            throw new Exception("Out-of-range or unknown camera preset accepted");
        Click(camera,"Scene3DCameraPresetFront");await Task.Delay(50);
        Find<TextBox>(camera,"Scene3DCameraNumber2").Text=draft.Eye.Z.ToString("G9",System.Globalization.CultureInfo.InvariantCulture);
        await Task.Delay(40);
        var centered=draft.CenterOn(new(2,3,-4))??throw new Exception("Target centering rejected");
        if(centered.Target!=new Vector3(2,3,-4)||centered.Eye-centered.Target!=draft.Eye-draft.Target||
            (centered with{Eye=draft.Eye,Target=draft.Target})!=draft||draft.CenterOn(new(1100,0,0)) is not null)
            throw new Exception("Target centering changed camera settings");
        Find<TextBox>(camera,"Scene3DCameraNumber3").Text="2";await Task.Delay(40);
        Click(camera,"Scene3DCameraFocusFollow");await Task.Delay(60);
        if(Find<Scene3DCanvas>(camera,"Scene3DCameraPreview").Camera is not { } focused||
            focused.Target!=cube.Position||focused.Eye!=new Vector3(-2,0,5)||focused.FollowId!=cube.Id||focused.SmoothSeconds!=.5f)
            throw new Exception("Focus follow target did not preserve offset and follow settings");
        Find<TextBox>(camera,"Scene3DCameraNumber0").Text="0";await Task.Delay(40);
        var smoothAll=draft with{HorizontalFollow=false};
        if(Math.Abs(smoothAll.TrackDisplacement(delta,smoothAll,.5).Eye.Y-smoothAll.Eye.Y-4.5f)>.0001f)
            throw new Exception("Full axis camera smoothing");
        var fullFollow=instant with{HorizontalFollow=false};
        var legacy=SceneCamera3D.Write(ScenePrimitives3D.Write(baseline,[cube]),fullFollow);
        if(SceneCamera3D.Read(legacy)!=fullFollow||
            ((JsonElement)legacy.Settings[SceneCamera3D.Key]!).GetProperty("version").GetInt32()!=2||
            fullFollow.FollowDisplacement(new(2,3,-4)).Eye!=fullFollow.Eye+new Vector3(2,3,-4))
            throw new Exception("Legacy full-axis camera follow changed");
        var translated=draft.FollowDisplacement(new(2,3,-4));
        if(translated.Eye!=draft.Eye+new Vector3(2,0,-4)||translated.Target!=draft.Target+new Vector3(2,0,-4))
            throw new Exception("Horizontal camera follow changed height");
        if(!Find<Button>(camera,"Scene3DCameraApply").IsEnabled||Find<Scene3DCanvas>(camera,"Scene3DCameraPreview").Camera!=draft)
            throw new Exception("Camera preview did not update");
        Click(camera,"Scene3DCameraApply");await Task.Delay(100);
        if(Find<Scene3DCanvas>(dialog,"Scene3DPreview").Camera!=draft||Find<Slider>(dialog,"Scene3DOrbit").IsEnabled)
            throw new Exception("Fixed camera not shown in authoring");
        Click(dialog,"Scene3DUndo");await Task.Delay(40);
        if(Find<Scene3DCanvas>(dialog,"Scene3DPreview").Camera!=p)throw new Exception("Local camera undo");
        Click(dialog,"Scene3DRedo");await Task.Delay(40);
        if(Find<Scene3DCanvas>(dialog,"Scene3DPreview").Camera!=draft)throw new Exception("Local camera redo");
        Click(dialog,"Scene3DApply");await Task.Delay(100);
        if(SceneCamera3D.Read(_currentScene!)!=draft||ScenePrimitives3D.Read(_currentScene!).Length!=1)
            throw new Exception("Camera-only edit was not applied");
        MoveHistory(false);if(SceneCamera3D.Read(_currentScene!)!=p)throw new Exception("Camera undo");
        MoveHistory(true);if(SceneCamera3D.Read(_currentScene!)!=draft)throw new Exception("Camera redo");
        var beforeDragApply=_currentScene;
        async Task<Scene3DWindow> DragInNewDialog()
        {
            OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(100);
            var view=OwnedWindows.OfType<Scene3DWindow>().Single();
            Find<CheckBox>(view,"Scene3DGameView").IsChecked=false;
            Find<CheckBox>(view,"Scene3DMoveXZ").IsChecked=true;
            Find<ComboBox>(view,"Scene3DMoveSnap").SelectedIndex=3;
            var surface=Find<Scene3DCanvas>(view,"Scene3DPreview");
            var mapping=new SceneProjection3D(surface.ViewCamera(),surface.Bounds.Width,surface.Bounds.Height);
            if(!view.BeginObjectDrag(mapping.Segment(Vector3.Zero,Vector3.Zero)!.Value.A)||
                !view.UpdateObjectDrag(mapping.Segment(new(.9f,0,.1f),new(.9f,0,.1f))!.Value.A))
                throw new Exception("XZ drag in reopened dialog");
            view.EndObjectDrag();
            return view;
        }
        var dragged=await DragInNewDialog();
        Click(dragged,"Scene3DUndo");await Task.Delay(40);
        if(Find<Scene3DCanvas>(dragged,"Scene3DPreview").Items.Single().Position!=Vector3.Zero||
            Find<Button>(dragged,"Scene3DUndo").IsEnabled)throw new Exception("Local drag one-step undo");
        Click(dragged,"Scene3DRedo");await Task.Delay(40);
        if(Find<Scene3DCanvas>(dragged,"Scene3DPreview").Items.Single().Position!=Vector3.UnitX)
            throw new Exception("Local drag redo");
        Click(dragged,"Scene3DApply");await Task.Delay(100);
        if(ScenePrimitives3D.Read(_currentScene!).Single().Position!=Vector3.UnitX||SceneCamera3D.Read(_currentScene!)!=draft)
            throw new Exception("XZ apply failed or changed game camera");
        MoveHistory(false);
        if(!ReferenceEquals(beforeDragApply,_currentScene))throw new Exception("XZ single-step undo");
        MoveHistory(true);
        if(ScenePrimitives3D.Read(_currentScene!).Single().Position!=Vector3.UnitX)throw new Exception("XZ redo");
        MoveHistory(false);
        var cancelledDrag=await DragInNewDialog();
        Click(cancelledDrag,"Scene3DCancel");await Task.Delay(100);
        if(!ReferenceEquals(beforeDragApply,_currentScene))throw new Exception("XZ cancel changed source scene");
        await _projectService.SaveSceneAsync(project,_currentScene!);
        var followed=await _projectService.DuplicateSceneAsync(project,"Main.forgeScene","Копия следящей камеры");
        var copiedId=ScenePrimitives3D.Read(followed).Single().Id;
        if(copiedId==cube.Id||SceneCamera3D.Read(followed)!=(draft with {FollowId=copiedId}))
            throw new Exception("3D camera copy target remap");
        await _projectService.SaveSceneAsync(project,loaded);
        var beforeRemove=_currentScene;
        OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(100);
        var removal=OwnedWindows.OfType<Scene3DWindow>().Single();
        Click(removal,"Scene3DDelete");await Task.Delay(40);
        Click(removal,"Scene3DUndo");await Task.Delay(40);
        var restoredDraft=Find<Scene3DCanvas>(removal,"Scene3DPreview");
        if(restoredDraft.Items.Single().Id!=cube.Id||restoredDraft.Camera?.FollowId!=cube.Id)
            throw new Exception("Local delete undo did not restore camera target");
        Click(removal,"Scene3DRedo");await Task.Delay(40);
        if(restoredDraft.Items.Length!=0||restoredDraft.Camera?.FollowId is not null||restoredDraft.Camera?.HorizontalFollow==true||restoredDraft.Camera?.SmoothSeconds!=0)throw new Exception("Local delete redo camera target");
        Click(removal,"Scene3DApply");await Task.Delay(100);
        if(ScenePrimitives3D.Read(_currentScene!).Length!=0||SceneCamera3D.Read(_currentScene!)?.FollowId is not null||SceneCamera3D.Read(_currentScene!)?.HorizontalFollow==true||SceneCamera3D.Read(_currentScene!)?.SmoothSeconds!=0)
            throw new Exception("Removing followed 3D object did not clear camera reference");
        MoveHistory(false);if(!ReferenceEquals(beforeRemove,_currentScene))throw new Exception("Follow removal undo");
        var beforeLight=_currentScene;
        OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(100);
        var lightEditor=OwnedWindows.OfType<Scene3DWindow>().Single();
        Click(lightEditor,"Scene3DLighting");await Task.Delay(100);
        var lightingWindow=lightEditor.OwnedWindows.OfType<SceneLighting3DWindow>().Single();
        Find<CheckBox>(lightingWindow,"Scene3DLightLegacy").IsChecked=false;
        Find<Slider>(lightingWindow,"Scene3DLightAmbient").Value=.25;
        Find<Slider>(lightingWindow,"Scene3DLightIntensity").Value=.75;
        Find<Slider>(lightingWindow,"Scene3DLightAzimuth").Value=0;
        Find<Slider>(lightingWindow,"Scene3DLightElevation").Value=90;
        if(Find<Scene3DCanvas>(lightingWindow,"Scene3DLightPreview").Lighting!=light)
            throw new Exception("Live 3D lighting preview");
        Click(lightingWindow,"Scene3DLightApply");await Task.Delay(100);
        if(Find<Scene3DCanvas>(lightEditor,"Scene3DPreview").Lighting!=light||!ReferenceEquals(beforeLight,_currentScene))
            throw new Exception("Lighting leaked from nested draft");
        Click(lightEditor,"Scene3DUndo");await Task.Delay(40);
        if(Find<Scene3DCanvas>(lightEditor,"Scene3DPreview").Lighting!=SceneLighting3D.Read(beforeLight!))
            throw new Exception("Local lighting undo");
        Click(lightEditor,"Scene3DRedo");await Task.Delay(40);
        if(Find<Scene3DCanvas>(lightEditor,"Scene3DPreview").Lighting!=light)throw new Exception("Local lighting redo");
        Click(lightEditor,"Scene3DApply");await Task.Delay(100);
        if(SceneLighting3D.Read(_currentScene!)!=light||SceneCamera3D.Read(_currentScene!)!=draft)
            throw new Exception("Lighting-only history apply");
        MoveHistory(false);if(!ReferenceEquals(beforeLight,_currentScene))throw new Exception("Lighting undo");
        MoveHistory(true);if(SceneLighting3D.Read(_currentScene!)!=light)throw new Exception("Lighting redo");
        var beforeLightCancel=_currentScene;
        OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(100);
        var cancelLightEditor=OwnedWindows.OfType<Scene3DWindow>().Single();
        Click(cancelLightEditor,"Scene3DLighting");await Task.Delay(100);
        var cancelLightWindow=cancelLightEditor.OwnedWindows.OfType<SceneLighting3DWindow>().Single();
        Find<CheckBox>(cancelLightWindow,"Scene3DLightLegacy").IsChecked=true;
        Click(cancelLightWindow,"Scene3DLightCancel");await Task.Delay(100);
        if(Find<Scene3DCanvas>(cancelLightEditor,"Scene3DPreview").Lighting!=light)throw new Exception("Nested lighting cancel");
        Click(cancelLightEditor,"Scene3DCancel");await Task.Delay(100);
        if(!ReferenceEquals(beforeLightCancel,_currentScene))throw new Exception("Lighting cancel applied");
        await _projectService.SaveSceneAsync(project,SceneLighting3D.Write(loaded,light));
        var litClone=await _projectService.DuplicateSceneAsync(project,"Main.forgeScene","Копия света");
        if(SceneLighting3D.Read(litClone)!=light)throw new Exception("Lighting save and copy");
        var mesh=new SceneMeshBatch(ScenePrimitives3D.Read(_currentScene!));
        if(mesh.Camera(800,600,authored:draft).VerticalFovDegrees!=75||
            mesh.Camera(400,800,authored:draft).EyeZ!=5)throw new Exception("Custom native framing");
        StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,_currentScene!.Entities,false,runtimeScene:_currentScene);
        try
        {
            await Task.Delay(120);
            if(_runtimePreview!.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Camera!=draft||_runtimePreview!.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Lighting!=light)
                throw new Exception("F5 ignored authored 3D camera");
            CaptureTestWindow(_runtimePreview!,"3d-authored-camera");
        }
        finally{StopRuntime();}
        var game=RuntimePreviewWindow.OpenGame(project.ProjectFilePath,Path.Combine(root.FullName,"Camera saves"));
        try
        {
            game.Show();
            for(int i=0;i<80&&!game.GetVisualDescendants().OfType<Scene3DCanvas>().Any();i++)await Task.Delay(50);
            if(game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Camera!=p||game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Lighting!=light)
                throw new Exception("Standalone camera ignored saved framing");
        }
        finally{game.Close();}
        _currentProject=oldProject;_currentScene=oldScene;ResetHistory();RefreshHierarchy();
    }
}
