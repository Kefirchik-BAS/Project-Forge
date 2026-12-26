using ProjectForge.VisualLogic;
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
    /// <summary>Exercise real routed shortcuts in the 3D window; text fields, invalid inputs and the game camera stay protected.</summary>
    private static async Task VerifyScene3DShortcutsAsync()
    {
        var scene=LocalAiSmoke.Fixture();
        var original=ScenePrimitives3D.Read(scene)[0] with{Name="Куб",Position=new(100,0,0),Rotation=new(0,20,0)};
        var second=original with{Id=Guid.NewGuid(),Name="куб (2)",Position=Vector3.Zero};
        var disabled=second with{Id=Guid.NewGuid(),Name="Other",Enabled=false};
        scene=ScenePrimitives3D.Write(scene,[original,second,disabled]);
        var dialog=new Scene3DWindow(scene);dialog.Show();
        try
        {
            T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            var canvas=Find<Scene3DCanvas>("Scene3DPreview");
            var list=Find<ListBox>("Scene3DObjects");var search=Find<TextBox>("Scene3DSearch");
            var scale=Find<TextBox>("Scene3DNumber6");var apply=Find<Button>("Scene3DApply");
            async Task Wait(Func<bool> ready,string error)
            {
                var timer=System.Diagnostics.Stopwatch.StartNew();
                while(!ready()&&timer.Elapsed<TimeSpan.FromSeconds(4))await Task.Delay(20);
                if(!ready())throw new Exception(error);
            }
            void Key(Control origin,Avalonia.Input.Key key,Avalonia.Input.KeyModifiers modifiers=Avalonia.Input.KeyModifiers.None)
                =>origin.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,Key=key,KeyModifiers=modifiers});
            await Wait(()=>canvas.Bounds.Width>0&&canvas.Selected==original.Id,"Shortcut fixture not arranged");
            Key(search,Avalonia.Input.Key.D,Avalonia.Input.KeyModifiers.Control);
            Key(search,Avalonia.Input.Key.Delete);
            if(canvas.Items.Length!=3)throw new Exception("Text field triggered object shortcut");
            Key(list,Avalonia.Input.Key.D,Avalonia.Input.KeyModifiers.Control);
            await Wait(()=>canvas.Items.Length==4,"3D Ctrl+D did not duplicate");
            var copy=canvas.Items[^1];
            if(copy.Id==original.Id||copy.Name!="Куб (3)"||copy.Position!=new Vector3(99,0,0)||
                copy.Rotation!=original.Rotation||copy.Scale!=original.Scale||canvas.Selected!=copy.Id)
                throw new Exception($"3D copy identity, name, pose or boundary offset: {copy}, selected={canvas.Selected}, original={original}");
            Key(canvas,Avalonia.Input.Key.F);
            await Wait(()=>canvas.FocusCenter is not null,"3D F did not focus");
            if(canvas.Selected!=copy.Id||canvas.Items.Length!=4||canvas.Camera is not null)throw new Exception("3D focus changed scene or game camera");
            scale.Text="0";await Wait(()=>!apply.IsEnabled,"Invalid 3D input not detected");
            Key(canvas,Avalonia.Input.Key.Delete);
            if(canvas.Items.Length!=4||apply.IsEnabled)throw new Exception("Shortcut discarded invalid inspector input");
            scale.Text="1";await Wait(()=>apply.IsEnabled,"Valid value not restored");
            Key(canvas,Avalonia.Input.Key.Delete);await Wait(()=>canvas.Items.Length==3,"3D Delete did not remove selected copy");
            Key(list,Avalonia.Input.Key.Z,Avalonia.Input.KeyModifiers.Control);
            await Wait(()=>canvas.Items.Length==4&&canvas.Selected==copy.Id,"3D Ctrl+Z did not restore exact copy");
            Key(list,Avalonia.Input.Key.Y,Avalonia.Input.KeyModifiers.Control);
            await Wait(()=>canvas.Items.Length==3,"3D Ctrl+Y did not repeat deletion");
            if(!ScenePrimitives3D.Read(scene).SequenceEqual(new[]{original,second,disabled}))throw new Exception("Shortcuts modified source scene before Apply");
        }
        finally{dialog.Close();}
    }

    /// <summary>Create an authored row through the actual modal, checking atomic cancellation, coordinates, names, budget, identity and save snapshot.</summary>
    private static async Task VerifyScene3DArrayAsync()
    {
        if(new Scene3DArrayRequest(128,Vector3.UnitX).TryPositions(Vector3.Zero,128,out _)||
            new Scene3DArrayRequest(1,Vector3.Zero).TryPositions(Vector3.Zero,2,out _)||
            new Scene3DArrayRequest(1,new(float.NaN,0,0)).TryPositions(Vector3.Zero,2,out _)||
            new Scene3DArrayRequest(1,new(1e-10f,0,0)).TryPositions(new(99,0,0),2,out _)||
            new Scene3DArrayRequest(2,Vector3.UnitX).TryPositions(new(99,0,0),2,out _)||
            !new Scene3DArrayRequest(1,Vector3.UnitX).TryPositions(new(99,0,0),1,out var edge)||edge.Single().X!=100||
            !new Scene3DArrayRequest(2,new(.1f,0,0)).TryPositions(new(99.8f,0,0),2,out var decimalEdge)||decimalEdge[^1].X!=100)
            throw new Exception("3D array position or count bounds");
        string root=Path.Combine(Path.GetTempPath(),"forge-3d-array-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root,"Assets","Meshes"));string file=Path.Combine(root,"Assets","Meshes","row.obj");
        const string data="v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n";File.WriteAllText(file,data);
        var baseline=LocalAiSmoke.Fixture();
        baseline=baseline with{Entities=[baseline.Entities[0] with{Name="РЯД (3)"},baseline.Entities[1]]};
        var source=ScenePrimitives3D.Read(baseline)[0] with{Name="Ряд",Kind="obj",AssetPath="Assets/Meshes/row.obj",
            Position=new(2,3,4),Rotation=new(0,20,0),Scale=new(1,2,1),Rgb=0x789ABC,AngularVelocity=Vector3.Zero,ControlSpeed=0,Character=null,Body=null};
        source=source with{Body=SceneBody3D.DefaultFor(source)};
        var occupied=source with{Id=Guid.NewGuid(),Name="ряд (2)",Position=new(-2,3,4),Enabled=false};
        var controlled=source with{Id=Guid.NewGuid(),Name="Управляемый",Kind="cube",AssetPath=null,Body=null,ControlSpeed=2};
        var original=new[]{source,occupied,controlled};
        var scene=ScenePrimitives3D.Write(baseline,original);
        var host=new Window();host.Show();
        var dialog=new Scene3DWindow(scene,root);
        var finished=dialog.ShowDialog<ForgeSceneManifest?>(host);
        T Find<T>(Window window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Click(Window window,string name)=>Find<Button>(window,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Wait(Func<bool> ready,string error)
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(!ready()&&timer.Elapsed<TimeSpan.FromSeconds(4))await Task.Delay(20);
            if(!ready())throw new Exception(error);
        }
        async Task<Scene3DArrayWindow> Open()
        {
            Click(dialog,"Scene3DArrayCopies");
            await Wait(()=>dialog.OwnedWindows.OfType<Scene3DArrayWindow>().Any(x=>x.IsVisible),"3D array modal not visible");
            return dialog.OwnedWindows.OfType<Scene3DArrayWindow>().Single(x=>x.IsVisible);
        }
        try
        {
            var canvas=Find<Scene3DCanvas>(dialog,"Scene3DPreview");
            var list=Find<ListBox>(dialog,"Scene3DObjects");
            var undo=Find<Button>(dialog,"Scene3DUndo");var array=Find<Button>(dialog,"Scene3DArrayCopies");
            await Wait(()=>canvas.Selected==source.Id&&array.IsEnabled,"3D array source not ready");
            var first=await Open();Click(first,"Scene3DArrayCancel");
            await Wait(()=>!first.IsVisible,"3D array cancel did not close");
            if(!canvas.Items.SequenceEqual(original)||undo.IsEnabled)throw new Exception("3D array cancel mutated draft or history");
            var modal=await Open();
            var count=Find<TextBox>(modal,"Scene3DArrayCount");
            var x=Find<TextBox>(modal,"Scene3DArrayStepX");var y=Find<TextBox>(modal,"Scene3DArrayStepY");var z=Find<TextBox>(modal,"Scene3DArrayStepZ");
            var apply=Find<Button>(modal,"Scene3DArrayApply");
            count.Text="128";await Wait(()=>!apply.IsEnabled,"3D excessive count accepted");
            count.Text="3";x.Text="200";await Wait(()=>!apply.IsEnabled,"3D out of bounds accepted");
            x.Text="0";await Wait(()=>!apply.IsEnabled,"3D zero offset accepted");
            x.Text="2";y.Text="0,5";z.Text="-3";
            await Wait(()=>apply.IsEnabled&&Find<TextBlock>(modal,"Scene3DArraySummary").Text!.Contains("8"),"3D valid array preview");
            Click(modal,"Scene3DArrayApply");await Wait(()=>canvas.Items.Length==6,"3D array not applied");
            var complete=canvas.Items.ToArray();var copies=complete.Skip(3).ToArray();
            if(complete.Select(p=>p.Id).Distinct().Count()!=6||canvas.Selected!=copies[^1].Id||
                !complete.Take(3).SequenceEqual(original)||copies.Select(p=>p.Name).SequenceEqual(new[]{"Ряд (4)","Ряд (5)","Ряд (6)"})==false)
                throw new Exception("3D array ID, names or selection");
            for(int i=0;i<copies.Length;i++)
                if(copies[i]!=(source with{Id=copies[i].Id,Name=copies[i].Name,Position=source.Position+new Vector3(2,.5f,-3)*(i+1)}))
                    throw new Exception("3D array copy altered original properties");
            if(File.ReadAllText(file)!=data||!ScenePrimitives3D.Read(scene).SequenceEqual(original))
                throw new Exception("3D array modified original files before Apply");
            File.Delete(file);
            if(dialog.CreateArrayCopies(new(1,Vector3.UnitX))||!canvas.Items.SequenceEqual(complete))
                throw new Exception("3D missing mesh array was not atomic");
            File.WriteAllText(file,data);
            Click(dialog,"Scene3DUndo");await Wait(()=>canvas.Items.SequenceEqual(original)&&canvas.Selected==source.Id,"3D array one-step undo");
            if(undo.IsEnabled)throw new Exception("3D array undo contained extra history entries");
            Click(dialog,"Scene3DRedo");await Wait(()=>canvas.Items.SequenceEqual(complete),"3D array exact redo");
            list.SelectedItem=list.Items.OfType<ListBoxItem>().Single(row=>row.Tag is Guid id&&id==controlled.Id);
            await Wait(()=>canvas.Selected==controlled.Id&&!array.IsEnabled,"3D controlled object array not disabled");
            if(dialog.CreateArrayCopies(new(1,Vector3.UnitX)))throw new Exception("3D controlled copy accepted");
            Click(dialog,"Scene3DApply");
            var result=await finished;
            if(result is null||!ScenePrimitives3D.Read(result).SequenceEqual(complete)||!ScenePrimitives3D.Read(scene).SequenceEqual(original))
                throw new Exception("3D array Apply snapshot did not preserve exact copies");
        }
        finally{dialog.Close();host.Close();Directory.Delete(root,true);}
        var sphere=source with{Kind="sphere",AssetPath=null,Body=null,Scale=Vector3.One};
        var spheres=Enumerable.Range(0,36).Select(i=>sphere with{Id=Guid.NewGuid(),Name="Sphere "+i,Position=new(i,0,0)}).ToArray();
        var budget=new Scene3DWindow(ScenePrimitives3D.Write(baseline,spheres));budget.Show();
        try
        {
            var canvas=Find<Scene3DCanvas>(budget,"Scene3DPreview");
            await Wait(()=>canvas.Selected==spheres[0].Id,"3D budget fixture");
            if(budget.CreateArrayCopies(new(1,new(0,0,2)))||!canvas.Items.SequenceEqual(spheres)||Find<Button>(budget,"Scene3DUndo").IsEnabled)
                throw new Exception("3D array over budget not atomic");
        }
        finally{budget.Close();}
        Console.WriteLine("3D array: real modal, bounds, names, exact properties, protected controls, atomic asset/budget failures, undo/redo and Apply PASS.");
    }

    /// <summary>Project-only 3D copy and paste across actual scene windows, including exact referenced mesh validation and undo.</summary>
    private static async Task VerifyScene3DClipboardAsync()
    {
        string root=Path.Combine(Path.GetTempPath(),"forge-3d-clipboard-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(root,"Assets","Meshes"));string file=Path.Combine(root,"Assets","Meshes","test.obj");
        const string data="v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n";File.WriteAllText(file,data);
        var projectId=Guid.NewGuid();var clipboard=new Scene3DClipboard();
        var scene=LocalAiSmoke.Fixture();
        var source=ScenePrimitives3D.Read(scene)[0] with{Name="Кристалл",Kind="obj",AssetPath="Assets/Meshes/test.obj",Position=new(2,3,4),Rotation=new(0,20,0)};
        source=source with{Body=SceneBody3D.DefaultFor(source)};
        scene=ScenePrimitives3D.Write(scene,[source]);
        var destination=ScenePrimitives3D.Write(scene with{SceneId=Guid.NewGuid()},[]);
        async Task Wait(Func<bool> ready,string error)
        {
            var timer=System.Diagnostics.Stopwatch.StartNew();
            while(!ready()&&timer.Elapsed<TimeSpan.FromSeconds(4))await Task.Delay(20);
            if(!ready())throw new Exception(error);
        }
        T Find<T>(Scene3DWindow window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        void Key(Control origin,Avalonia.Input.Key key,Avalonia.Input.KeyModifiers modifiers=Avalonia.Input.KeyModifiers.Control)
            =>origin.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,Key=key,KeyModifiers=modifiers});
        void Click(Scene3DWindow window,string name)=>Find<Button>(window,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            var first=new Scene3DWindow(scene,root,clipboard,projectId);first.Show();
            try
            {
                var canvas=Find<Scene3DCanvas>(first,"Scene3DPreview");
                await Wait(()=>canvas.Selected==source.Id&&canvas.Bounds.Width>0,"3D clipboard source not ready");
                Key(Find<ListBox>(first,"Scene3DObjects"),Avalonia.Input.Key.C);
                if(!clipboard.TryRead(projectId,out var owner,out var snapshot)||owner!=scene.SceneId||snapshot!=source||
                    clipboard.TryRead(Guid.NewGuid(),out _,out _)||Find<Button>(first,"Scene3DUndo").IsEnabled)
                    throw new Exception("3D copy buffer scope, snapshot or history");
                Key(canvas,Avalonia.Input.Key.V);await Wait(()=>canvas.Items.Length==2,"3D same scene paste");
                var same=canvas.Items[^1];
                if(same.Id==source.Id||same.Position!=new Vector3(3,3,4)||same.Name!="Кристалл (2)"||same.AssetPath!=source.AssetPath||same.Body!=source.Body)
                    throw new Exception("3D same scene copy changed geometry");
                Click(first,"Scene3DUndo");await Wait(()=>canvas.Items.Length==1,"3D same scene paste undo");
            }
            finally{first.Close();}
            var foreign=new Scene3DWindow(destination,root,clipboard,Guid.NewGuid());foreign.Show();
            try
            {
                if(Find<Button>(foreign,"Scene3DPasteBuffer").IsEnabled)throw new Exception("3D clipboard crossed project");
            }
            finally{foreign.Close();}
            File.Delete(file);
            var second=new Scene3DWindow(destination,root,clipboard,projectId);second.Show();
            try
            {
                var canvas=Find<Scene3DCanvas>(second,"Scene3DPreview");
                var paste=Find<Button>(second,"Scene3DPasteBuffer");var status=Find<TextBlock>(second,"Scene3DClipboardStatus");
                await Wait(()=>paste.IsEnabled,"3D clipboard destination not ready");
                Click(second,"Scene3DPasteBuffer");
                if(canvas.Items.Length!=0||Find<Button>(second,"Scene3DUndo").IsEnabled||status.Text!=EditorLocalization.Get("Scene3DBufferRejected"))
                    throw new Exception("Missing mesh paste was not atomic");
                File.WriteAllText(file,data);
                Click(second,"Scene3DPasteBuffer");await Wait(()=>canvas.Items.Length==1,"3D cross scene paste");
                var item=canvas.Items[0];
                if(item.Id==source.Id||item!=(source with{Id=item.Id})||File.ReadAllText(file)!=data||
                    ScenePrimitives3D.Read(destination).Length!=0||ScenePrimitives3D.Read(scene).Single()!=source)
                    throw new Exception("Cross scene paste lost properties, identity, resource or isolation");
                Click(second,"Scene3DUndo");await Wait(()=>canvas.Items.Length==0,"3D cross scene undo");
                Click(second,"Scene3DRedo");await Wait(()=>canvas.Items.Length==1&&canvas.Items[0]==item,"3D cross scene redo");
            }
            finally{second.Close();}
            clipboard.Clear();
            if(clipboard.TryRead(projectId,out _,out _))throw new Exception("3D clipboard clear");
            var host=new MainWindow();
            try
            {
                if(!host._scene3DClipboard.Store(projectId,scene.SceneId,source))throw new Exception("Host buffer store");
                host.ClearObjectClipboard();
                if(host._scene3DClipboard.TryRead(projectId,out _,out _))throw new Exception("Host project switch retained 3D buffer");
            }
            finally{host.Close();}
        }
        finally{Directory.Delete(root,true);}
    }

    /// <summary>Verify closed procedural geometry, exact scene budget, editor actions and save/reopen.</summary>
    private async Task VerifyScene3DBuiltInShapesAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Сфера и цилиндр");
        var baseline=await _projectService.LoadMainSceneAsync(project);
        var sphere=new ScenePrimitive3D(Guid.NewGuid(),"Сфера",true,"sphere",new(-1,0,0),Vector3.Zero,Vector3.One,0x6CE1E6);
        var cylinder=new ScenePrimitive3D(Guid.NewGuid(),"Цилиндр",true,"cylinder",new(1,0,0),Vector3.Zero,Vector3.One,0xB8B8FF);
        var disabled=sphere with{Id=Guid.NewGuid(),Enabled=false};
        var hidden=cylinder with{Id=Guid.NewGuid(),RenderHidden=true};
        var shapes=new[]{sphere,cylinder};
        var local=ScenePrimitives3D.Triangles([sphere,cylinder,disabled,hidden]).ToArray();
        if(local.Length!=SceneBuiltInMeshes.SphereTriangleCount+SceneBuiltInMeshes.CylinderTriangleCount||
            local.Count(t=>t.Id==sphere.Id)!=224||local.Count(t=>t.Id==cylinder.Id)!=64||
            local.Any(t=>Vector3.Cross(t.B-t.A,t.C-t.A).LengthSquared()<=1e-10f))
            throw new Exception("Procedural triangle counts or degenerate faces");
        foreach(var shape in shapes)
        {
            var triangles=local.Where(t=>t.Id==shape.Id).ToArray();
            if(triangles.Any(t=>Vector3.Dot(Vector3.Cross(t.B-t.A,t.C-t.A),t.A+t.B+t.C-3*shape.Position)<=0))
                throw new Exception("Procedural face winding");
            var points=triangles.SelectMany(t=>new[]{t.A,t.B,t.C}).ToArray();
            var min=points.Aggregate(Vector3.Min);var max=points.Aggregate(Vector3.Max);
            if(Vector3.Distance(max-min,Vector3.One)>.001f)
                throw new Exception("Procedural unit dimensions");
        }
        var batch=new SceneMeshBatch(shapes);
        if(batch.Indices.Length!=local.Length*3||batch.Vertices.Length!=local.Length*3||
            !ProjectMeshAssets.WithinBudget(Enumerable.Repeat(sphere,36),new Dictionary<string,ObjTriangle[]>())||
            ProjectMeshAssets.WithinBudget(Enumerable.Repeat(sphere,37),new Dictionary<string,ObjTriangle[]>()))
            throw new Exception("Procedural CPU/GPU geometry budget");
        if(SceneBody3D.DefaultFor(sphere).Shape!="sphere"||SceneBody3D.DefaultFor(sphere).Radius!=.5f||
            SceneBody3D.DefaultFor(cylinder).Shape!="cylinder"||SceneBody3D.DefaultFor(cylinder with{Scale=new(2,1,3)}).Radius!=1||
            (sphere with{AssetPath="Assets/Meshes/invalid.obj"}).IsValid)
            throw new Exception("Independent explicit collider or prohibited asset");
        var priorProject=_currentProject;var priorScene=_currentScene;
        _currentProject=project;_currentScene=baseline;
        try
        {
            OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(150);
            var dialog=OwnedWindows.OfType<Scene3DWindow>().Single();
            T Control<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            void Click(string name)=>Control<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var canvas=Control<Scene3DCanvas>("Scene3DPreview");
            Click("Scene3DAddSphere");Click("Scene3DAddCylinder");await Task.Delay(50);
            var added=canvas.Items.ToArray();
            if(added.Length!=2||added[0].Kind!="sphere"||added[1].Kind!="cylinder"||canvas.Selected!=added[1].Id)
                throw new Exception("New primitive actions or selection");
            Click("Scene3DUndo");await Task.Delay(40);
            if(canvas.Items.Length!=1||canvas.Items[0].Id!=added[0].Id)
                throw new Exception("Primitive undo");
            Click("Scene3DRedo");await Task.Delay(40);
            if(!canvas.Items.SequenceEqual(added))throw new Exception("Primitive redo changed IDs");
            var search=Control<TextBox>("Scene3DSearch");
            var list=Control<ListBox>("Scene3DObjects");
            search.Text="cylinder";
            // Avalonia queues TextChanged; a slow Windows runner can render before dispatching it.
            // Wait for the exact filtered UUID, not merely a fixed wall-clock delay or a row count.
            bool CylinderFiltered()=>search.Text=="cylinder"&&list.Items.Count==1&&
                list.Items[0] is ListBoxItem {Tag: Guid id}&&id==added[1].Id&&canvas.Selected==added[1].Id;
            var searchWait=System.Diagnostics.Stopwatch.StartNew();
            while(!CylinderFiltered()&&searchWait.Elapsed<TimeSpan.FromSeconds(3))await Task.Delay(20);
            if(!CylinderFiltered())throw new Exception($"Primitive raw-kind search: query={search.Text}, rows={list.Items.Count}, selected={canvas.Selected}");
            // The new modes are appended, preserving the existing five indexes.
            var bodyMode=Control<ComboBox>("Scene3DBodyMode");
            bodyMode.SelectedIndex=5;await Task.Delay(40);
            if(canvas.Items[1].Body is not {Shape:"cylinder",Motion:"static"}||
                !Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Static cylinder inspector mode");
            bodyMode.SelectedIndex=6;await Task.Delay(40);
            if(canvas.Items[1].Body is not {Shape:"cylinder",Motion:"dynamic"})
                throw new Exception("Dynamic cylinder inspector mode");
            var radius=Control<TextBox>("Scene3DBodyNumber3");
            radius.Text="0";await Task.Delay(40);
            if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Zero cylinder radius accepted");
            radius.Text="0.5";await Task.Delay(40);
            if(!Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Valid cylinder edit rejected");
            bodyMode.SelectedIndex=7;await Task.Delay(40);
            if(canvas.Items[1].Body is not {Shape:"capsule",Motion:"static"})throw new Exception("Static capsule inspector mode");
            bodyMode.SelectedIndex=8;await Task.Delay(40);
            if(canvas.Items[1].Body is not {Shape:"capsule",Motion:"dynamic"})throw new Exception("Dynamic capsule inspector mode");
            radius.Text="0";await Task.Delay(40);
            if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Zero capsule radius accepted");
            radius.Text="0.5";await Task.Delay(40);
            if(!Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Valid capsule edit rejected");
            var lockX=Control<CheckBox>("Scene3DBodyLockX");var lockZ=Control<CheckBox>("Scene3DBodyLockZ");
            lockX.IsChecked=lockZ.IsChecked=true;await Task.Delay(40);
            if(canvas.Items[1].Body is not {RotationLocks:5})throw new Exception("Rotation locks not authored");
            Click("Scene3DUndo");await Task.Delay(40);
            if(canvas.Items[1].Body is not {RotationLocks:4})throw new Exception("Rotation-lock undo");
            Click("Scene3DRedo");await Task.Delay(40);
            if(canvas.Items[1].Body is not {RotationLocks:5})throw new Exception("Rotation-lock redo");
            var omegaX=Control<TextBox>("Scene3DBodyNumber11");omegaX.Text="1";await Task.Delay(40);
            if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Locked initial angular speed accepted");
            omegaX.Text="0";await Task.Delay(40);
            if(!Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Valid rotation locking rejected");
            bodyMode.SelectedIndex=7;await Task.Delay(40);
            if(canvas.Items[1].Body is not {RotationLocks:0,Motion:"static"})throw new Exception("Static body retained locks");
            bodyMode.SelectedIndex=8;await Task.Delay(40);
            if(canvas.Items[1].Body is not {RotationLocks:0,Motion:"dynamic"}||lockX.IsChecked==true||lockZ.IsChecked==true)
                throw new Exception("Hidden rotation locks unexpectedly returned");
            bodyMode.SelectedIndex=0;await Task.Delay(40);
            Click("Scene3DApply");await Task.Delay(100);
            if(!ScenePrimitives3D.Read(_currentScene!).SequenceEqual(added))throw new Exception("Applied primitive draft");
            await _projectService.SaveSceneAsync(project,_currentScene!);
            var reopened=await _projectService.LoadMainSceneAsync(project);
            if(!ScenePrimitives3D.Read(reopened).SequenceEqual(added)||Directory.EnumerateFiles(Path.Combine(
                Path.GetDirectoryName(project.ProjectFilePath)!,"Assets","Meshes")).Any())
                throw new Exception("Primitive re-open or unwanted generated assets");
            using var world=EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!,reopened.Entities,null,100,"WASD",
                scene3D:ScenePrimitives3D.Read(reopened));
            if(!world.CaptureScene3D().SequenceEqual(added))throw new Exception("Runtime primitive authoring roundtrip");
            var physical=cylinder with{Position=Vector3.Zero,Scale=new(4,5,6),Body=SceneBody3D.DefaultFor(cylinder) with
                {Radius=1,HalfExtent=new(.5f,2,.5f)}};
            var wire=SceneColliderWire3D.Segments(physical).ToArray();
            var endpoints=wire.SelectMany(e=>new[]{e.A,e.B}).ToArray();
            if(wire.Length!=52||Vector3.Distance(endpoints.Aggregate(Vector3.Max)-endpoints.Aggregate(Vector3.Min),new(2,4,2))>.001f)
                throw new Exception("Cylinder wire dimensions incorrectly use render scale");
            var physicalScene=ScenePrimitives3D.Write(reopened,[physical]);
            await _projectService.SaveSceneAsync(project,physicalScene);
            var physicalReopened=await _projectService.LoadMainSceneAsync(project);
            if(ScenePrimitives3D.Read(physicalReopened).Single()!=physical)
                throw new Exception("Cylinder scene persistence");
            var capsule=physical with {Body=physical.Body!.Value with {Shape="capsule"}};
            var capsuleWire=SceneColliderWire3D.Segments(capsule).SelectMany(e=>new[]{e.A,e.B}).ToArray();
            if(capsuleWire.Length!=200||Vector3.Distance(capsuleWire.Aggregate(Vector3.Max)-capsuleWire.Aggregate(Vector3.Min),new(2,6,2))>.001f)
                throw new Exception("Capsule wire includes spherical cap radii independent of visual scale");
            var rotatedWire=SceneColliderWire3D.Segments(capsule with {Rotation=new(0,0,90)}).SelectMany(e=>new[]{e.A,e.B}).ToArray();
            if(Vector3.Distance(rotatedWire.Aggregate(Vector3.Max)-rotatedWire.Aggregate(Vector3.Min),new(6,2,2))>.001f)
                throw new Exception("Capsule wire follows rotation");
            foreach(var authored in new[]{capsule,capsule with {Body=capsule.Body!.Value with {Motion="dynamic",AngularVelocity=new(0,1,0)}}})
            {
                await _projectService.SaveSceneAsync(project,ScenePrimitives3D.Write(reopened,[authored]));
                if(ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).Single()!=authored)
                    throw new Exception("Capsule scene persistence v5/v6");
            }
            var constrained=capsule with {Body=capsule.Body!.Value with {Motion="dynamic",RotationLocks=5,AngularVelocity=new(0,1,0)}};
            var staticOther=physical with {Id=Guid.NewGuid()};
            var constrainedScene=ScenePrimitives3D.Write(reopened,[constrained,staticOther,sphere]);
            if(((JsonElement)constrainedScene.Settings![ScenePrimitives3D.Key]!).GetProperty("version").GetInt32()!=7)
                throw new Exception("Constrained scene must use v7");
            await _projectService.SaveSceneAsync(project,constrainedScene);
            if(!ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).SequenceEqual(new[]{constrained,staticOther,sphere}))
                throw new Exception("Rotation lock scene persistence, mixed bodies and null body");
            if((constrained with {Body=constrained.Body!.Value with {RotationLocks=8}}).IsValid||
                (constrained with {Body=constrained.Body!.Value with {AngularVelocity=new(1,0,0)}}).IsValid||
                (capsule with {Body=capsule.Body!.Value with {RotationLocks=1}}).IsValid)
                throw new Exception("Invalid rotation mask, locked velocity or static rotation lock accepted");
            bool locksSupported=EngineRuntimeService.QueryNativeAbiMinor()>=24 &&
                Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
            try
            {
                world.ConfigureScene3D([constrained]);
                if(!locksSupported||!world.TryWriteScene3DBody(new(constrained.Id),ProjectForge.ManagedRuntime.ScenePhysics3DCommandKind.AngularVelocity,new(3,2,-4))||
                    !world.TryReadScene3DBody(new(constrained.Id),out var constrainedSample)||
                    Vector3.Distance(constrainedSample.AngularVelocity,new(0,2,0))>.001f)
                    throw new Exception("Runtime Jolt rotation mask");
                world.ConfigureScene3D(added);
            }
            catch(NotSupportedException ex) when(!locksSupported)
            {
                if(EngineRuntimeService.QueryNativeAbiMinor() is >=23 and <24 &&
                    ex.Message!=EditorLocalization.Get("Scene3DPhysicsRotationLocksUnavailable"))throw new Exception("Legacy rotation-lock diagnostic",ex);
                if(!world.CaptureScene3D().SequenceEqual(added))throw new Exception("Rotation-lock rejection mutated current world");
            }
            bool supported=EngineRuntimeService.QueryNativeAbiMinor()>=22 &&
                Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
            bool capsuleSupported=EngineRuntimeService.QueryNativeAbiMinor()>=23 &&
                Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
            try
            {
                world.ConfigureScene3D([capsule]);
                if(!capsuleSupported||!world.TryQueryScene3DSegment(new(.8f,4,0),new(.8f,-4,0),1,null,out var rounded)||
                    rounded.Entity!=capsule.Id||Math.Abs(rounded.Point.Y-2.6f)>.005f)
                    throw new Exception("Capsule runtime shape");
            }
            catch(NotSupportedException ex) when(!capsuleSupported)
            {
                if(EngineRuntimeService.QueryNativeAbiMinor() is >=17 and <23 &&
                    ex.Message!=EditorLocalization.Get("Scene3DPhysicsCapsuleUnavailable"))throw new Exception("Legacy capsule diagnostic",ex);
                if(!world.CaptureScene3D().SequenceEqual(added))throw new Exception("Capsule rejection mutated current world");
            }
            try {world.ConfigureScene3D([physical]);}
            catch(NotSupportedException ex) when(!supported)
            {
                if(EngineRuntimeService.QueryNativeAbiMinor() is >=17 and <22 &&
                    ex.Message!=EditorLocalization.Get("Scene3DPhysicsCylinderUnavailable"))
                    throw new Exception("Legacy cylinder diagnostic",ex);
                if(!world.CaptureScene3D().SequenceEqual(added))
                    throw new Exception("Cylinder rejection mutated current world");
                return;
            }
            if(!supported||!world.TryQueryScene3DSegment(new(0,3,0),new(0,-3,0),1,null,out var cap)||
                cap.Entity!=physical.Id||Math.Abs(cap.Point.Y-2)>.005f||
                !world.TryQueryScene3DSegment(new(.9f,3,.9f),new(.9f,-3,.9f),1,null,out var corner)||corner.Entity is not null||
                !world.TryQueryScene3DSphere(new(new(.9f,0,.9f),.1f,Raycast3DMask.Static),out var hits)||hits.Length!=0)
                throw new Exception("Cylinder runtime geometry or ABI gating");
        }
        finally
        {
            foreach(var dialog in OwnedWindows.OfType<Scene3DWindow>().ToArray())dialog.Close();
            _currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();
        }
        Console.WriteLine("Built-in 3D sphere/cylinder: closed geometry, budget, authoring, history, save and runtime PASS");
    }

    /// <summary>Author mutual masks in the real inspector, roundtrip v12, and exercise the live Jolt and exported scene.</summary>
    private async Task VerifyScene3DCollisionFiltersAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Категории 3D");
        var baseline=await _projectService.LoadMainSceneAsync(project);
        var floor=new ScenePrimitive3D(Guid.NewGuid(),"Пол",true,"cube",new(0,-.5f,0),Vector3.Zero,new(8,1,8),0x445566);
        floor=floor with {Body=SceneBody3D.DefaultFor(floor)};
        var allowed=new ScenePrimitive3D(Guid.NewGuid(),"Разрешён",true,"cube",new(-3,1.05f,0),Vector3.Zero,Vector3.One,0x68C69B);
        allowed=allowed with {Body=SceneBody3D.DefaultFor(allowed) with {Motion="dynamic",RotationLocks=7}};
        var blocked=allowed with {Id=Guid.NewGuid(),Name="Запрет исходящий",Position=new(0,1.05f,0),Rgb=0xE4A870};
        var reverse=allowed with {Id=Guid.NewGuid(),Name="Запрет встречный",Position=new(3,1.05f,0),Rgb=0xEE8899};
        var free=allowed with {Id=Guid.NewGuid(),Name="Декор",Enabled=false,Body=null};
        var old=ScenePrimitives3D.Write(baseline,[floor,allowed,blocked,reverse,free]);
        int Version(ForgeSceneManifest m)=>((JsonElement)m.Settings![ScenePrimitives3D.Key]!).GetProperty("version").GetInt32();
        if(Version(old)!=7||ScenePrimitives3D.Read(old).Any(p=>p.Body is {HasCollisionFilter:true})||
            System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiPhysics3DFilterDesc>()!=16)
            throw new Exception("Legacy scenes must preserve default masks and ABI layout");
        var desired=new[]{floor with{Body=floor.Body!.Value with{CollisionLayer=7,CollisionMask=4}},
            allowed with{Body=allowed.Body!.Value with{CollisionLayer=2,CollisionMask=128}},
            blocked with{Body=blocked.Body!.Value with{CollisionLayer=2,CollisionMask=0}},
            reverse with{Body=reverse.Body!.Value with{CollisionLayer=1,CollisionMask=128}},free};
        var priorProject=_currentProject;var priorScene=_currentScene;
        _currentProject=project;_currentScene=old;
        bool supported=EngineRuntimeService.QueryNativeAbiMinor()>=27&&Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        try
        {
            OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(150);
            var modal=OwnedWindows.OfType<Scene3DWindow>().Single();
            T Control<T>(string name) where T:Control=>modal.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            void Click(string name)=>Control<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var canvas=Control<Scene3DCanvas>("Scene3DPreview");
            var list=Control<ListBox>("Scene3DObjects");
            var category=Control<ComboBox>("Scene3DBodyCollisionLayer");
            CheckBox Mask(int i)=>Control<CheckBox>("Scene3DBodyCollisionMask"+i);
            if(category.SelectedIndex!=0||Enumerable.Range(0,8).Any(i=>Mask(i).IsChecked!=true))
                throw new Exception("Old scene showed nondefault collision filters");
            category.SelectedIndex=7;
            Click("Scene3DBodyCollisionNone");Mask(2).IsChecked=true;
            await Task.Delay(50);
            if(canvas.Items[0]!=desired[0])throw new Exception("Static category and bitmask not authored");
            Click("Scene3DBodyCollisionAll");await Task.Delay(40);
            if(canvas.Items[0].Body is not{CollisionMask:255})throw new Exception("Select all collision filters");
            Click("Scene3DUndo");await Task.Delay(40);
            if(canvas.Items[0]!=desired[0]||Mask(2).IsChecked!=true||Mask(7).IsChecked==true)
                throw new Exception("Bulk mask undo was not one reversible operation");
            Click("Scene3DRedo");await Task.Delay(40);
            if(canvas.Items[0].Body is not{CollisionMask:255})throw new Exception("Bulk mask redo");
            Click("Scene3DUndo");
            for(int index=1;index<=3;index++)
            {
                list.SelectedIndex=index;await Task.Delay(40);
                category.SelectedIndex=(int)desired[index].Body!.Value.CollisionLayer;
                Click("Scene3DBodyCollisionNone");
                if(index!=2)Mask(7).IsChecked=true;
                await Task.Delay(40);
                if(canvas.Items[index]!=desired[index])throw new Exception("Dynamic filter inspector: "+index);
            }
            list.SelectedIndex=4;await Task.Delay(40);
            if(category.IsEffectivelyVisible)throw new Exception("Body-less object showed collision controls");
            Click("Scene3DApply");await Task.Delay(100);
            var scene=_currentScene!;
            if(Version(scene)!=12||!ScenePrimitives3D.Read(scene).SequenceEqual(desired))
                throw new Exception("Scene v12 save from inspector");
            await _projectService.SaveSceneAsync(project,scene);
            var reopened=await _projectService.LoadMainSceneAsync(project);
            if(Version(reopened)!=12||!ScenePrimitives3D.Read(reopened).SequenceEqual(desired))
                throw new Exception("Scene v12 reload changed a collision filter");
            var character=desired[1] with{Body=desired[1].Body!.Value with{Shape="capsule"},Character=new SceneCharacter3D(4,5,20,30,100,100,true)};
            var characterScene=ScenePrimitives3D.Write(baseline,[character,desired[0],free]);
            if(Version(characterScene)!=12||ScenePrimitives3D.Read(characterScene)[0]!=character)
                throw new Exception("v12 lost character motion settings");
            var defaultFilter=character with{Body=character.Body!.Value with{CollisionLayer=0,CollisionMask=255}};
            if(Version(ScenePrimitives3D.Write(baseline,[defaultFilter]))!=11)
                throw new Exception("Default masks should not force the new scene version");
            foreach(var bad in new[]{character with{Body=character.Body!.Value with{CollisionLayer=8}},
                character with{Body=character.Body!.Value with{CollisionMask=256}}})
            {
                if(bad.IsValid)throw new Exception("Invalid category/mask passed authoring validation");
                try{ScenePrimitives3D.Write(baseline,[bad]);throw new Exception("Invalid category/mask serialized");}
                catch(InvalidDataException){}
            }
            var invalid=System.Text.Json.Nodes.JsonNode.Parse(((JsonElement)scene.Settings![ScenePrimitives3D.Key]!).GetRawText())!;
            invalid["items"]![0]!["body"]!.AsObject().Remove("collision_mask");
            var invalidSettings=new Dictionary<string,object?>(scene.Settings){[ScenePrimitives3D.Key]=JsonSerializer.SerializeToElement(invalid)};
            try{ScenePrimitives3D.Read(scene with{Settings=invalidSettings});throw new Exception("v12 missing field loaded");}
            catch(InvalidDataException){}
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            using var runtime=EngineRuntimeService.StartScene(directory,baseline.Entities,null,100,"WASD",scene3D:[free with{Enabled=true}]);
            var before=runtime.CaptureScene3D();
            try{runtime.ConfigureScene3D(desired);}
            catch(NotSupportedException ex) when(!supported)
            {
                if(EngineRuntimeService.QueryNativeAbiMinor() is >=24 and <27&&ex.Message!=EditorLocalization.Get("Scene3DPhysicsCollisionFilterUnavailable"))
                    throw new Exception("Legacy filtered body diagnostic",ex);
                if(!runtime.CaptureScene3D().SequenceEqual(before))throw new Exception("Rejected filter changed the previous world");
                Console.WriteLine("3D collision filters: authoring, v12 and unsupported backend PASS");
                return;
            }
            if(!supported)throw new Exception("Filtered physics started without ABI 1.27/Jolt");
            var probe=new GroundProbe3DQuery(new(allowed.Id),.7f,.5f,Raycast3DMask.Static);
            if(!runtime.TryQueryScene3DGround(probe,out var support)||!support.HasHit||support.Object.Value!=floor.Id||
                !runtime.TryQueryScene3DGround(probe with{Source=new(blocked.Id)},out support)||support.HasHit||
                !runtime.TryQueryScene3DGround(probe with{Source=new(reverse.Id)},out support)||support.HasHit||
                !runtime.TryQueryScene3DSegment(new(0,4,0),new(0,-1,0),2,null,out var ray)||ray.Entity!=blocked.Id)
                throw new Exception("Support masks or independent geometric query");
            void AssertSolved(EngineRuntimeService r)
            {
                if(!r.TryReadScene3DBody(new(allowed.Id),out var a)||Math.Abs(a.Position.Y-.5f)>.07f||
                    !r.TryReadScene3DBody(new(blocked.Id),out var b)||b.Position.Y>=-1||
                    !r.TryReadScene3DBody(new(reverse.Id),out var c)||c.Position.Y>=-1||
                    !r.TryQueryScene3DContacts(new(floor.Id),Physics3DContactSet.Active,out var pairs)||
                    pairs.Length!=1||pairs[0].Value!=allowed.Id)
                    throw new Exception("Filtered bodies did not produce only one actual solver pair");
            }
            runtime.SetPaused(true);for(int i=0;i<90;i++)runtime.Step();AssertSolved(runtime);
            runtime.Dispose(); // The native API permits one Engine session per process.
            StartPreview(directory,reopened.Entities,false,runtimeScene:reopened);
            try
            {
                await Task.Delay(100);
                var view=_runtimePreview!;var previewWorld=_runtimeService!;
                previewWorld.SetPaused(true);for(int i=0;i<90;i++)previewWorld.Step();AssertSolved(previewWorld);
                view.Render(previewWorld.CaptureSnapshot());
                view.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Avalonia.Input.Key.F8});
                var toggle=view.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Physics3DContactToggle");
                toggle.IsChecked=true;
                var choice=view.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Physics3DContactBody");
                choice.SelectedItem=choice.Items.OfType<ComboBoxItem>().Single(i=>Equals(i.Tag,floor.Id));
                var text=view.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="Physics3DCollisionFilterResult");
                if(text.Text!=EditorLocalization.Format("Physics3DCollisionFilterResult",8,"3",1,2,0))
                    throw new Exception("F8 category/mask eligibility confused with solver contact count: "+text.Text);
                choice.SelectedItem=choice.Items.OfType<ComboBoxItem>().Single(i=>Equals(i.Tag,blocked.Id));
                if(text.Text!=EditorLocalization.Format("Physics3DCollisionFilterResult",3,EditorLocalization.Get("Scene3DBodyCollisionNone"),0,3,0))
                    throw new Exception("F8 zero-mask explanation");
                toggle.IsChecked=false;
                if(!string.IsNullOrEmpty(text.Text))throw new Exception("F8 filter result persisted when dismissed");
                CaptureTestWindow(view,"3d-collision-filter");
            }
            finally{StopRuntime();}
            string package=Path.Combine(root.FullName,"Collision filter package"),output=Path.Combine(root.FullName,"Collision filter export");
            Directory.CreateDirectory(Path.Combine(package,"Engine"));Directory.CreateDirectory(Path.Combine(package,"Editor"));Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(package,"Project Forge.exe"),"fixture");
            File.WriteAllText(Path.Combine(package,"Engine","forge_abi.dll"),"fixture");
            File.WriteAllText(Path.Combine(package,"Engine","runtime-files.txt"),"");
            File.WriteAllText(Path.Combine(package,"jolt.txt"),"MIT test fixture");
            string exe=await ProjectService.ExportGameAsync(package,output,project,reopened);
            var exported=await _projectService.OpenAsync(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"));
            var exportedScene=await _projectService.LoadMainSceneAsync(exported);
            if(!ScenePrimitives3D.Read(exportedScene).SequenceEqual(desired))throw new Exception("Export dropped collision filters");
            var game=RuntimePreviewWindow.OpenGame(exported.ProjectFilePath,Path.Combine(root.FullName,"Collision filter saves"));
            try
            {
                game.Show();
                var gameCanvas=game.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
                bool Solved()=>gameCanvas.Items.Any(p=>p.Id==blocked.Id&&p.Position.Y<-1)&&
                    gameCanvas.Items.Any(p=>p.Id==reverse.Id&&p.Position.Y<-1)&&
                    gameCanvas.Items.Any(p=>p.Id==allowed.Id&&Math.Abs(p.Position.Y-.5f)<.07f);
                for(int i=0;i<100&&!Solved();i++)await Task.Delay(50);
                if(!Solved())throw new Exception("Standalone filtered collision scene mismatch");
            }
            finally{game.Close();}
        }
        finally
        {
            foreach(var dialog in OwnedWindows.OfType<Scene3DWindow>().ToArray())dialog.Close();
            StopRuntime();_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();
        }
        Console.WriteLine("3D collision filters: authoring, undo, v12, Jolt, F5 and standalone PASS");
    }

    /// <summary>Real 3D joint inspector, strict v14 copy/undo and the shared native F5/standalone entry points.</summary>
    private async Task VerifyAuthoredDistanceJoints3DAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"3D шарниры");
        var baseline=await _projectService.LoadMainSceneAsync(project);
        var pin=new ScenePrimitive3D(Guid.NewGuid(),"Опора",true,"cube",new(0,5,0),Vector3.Zero,new(.4f),0x445566);
        pin=pin with{Body=SceneBody3D.DefaultFor(pin)};
        var bob=new ScenePrimitive3D(Guid.NewGuid(),"Маятник",true,"sphere",new(0,3,0),Vector3.Zero,new(.6f),0xCC8844);
        bob=bob with{Body=SceneBody3D.DefaultFor(bob) with{Motion="dynamic",Density=1,Velocity=new(2,0,0)}};
        var sensor=pin with{Id=Guid.NewGuid(),Name="Триггер",Position=new(4,4,0),Body=pin.Body!.Value with{Sensor=true}};
        var priorProject=_currentProject;var priorScene=_currentScene;
        _currentProject=project;_currentScene=ScenePrimitives3D.Write(baseline,[pin,bob,sensor]);
        int Version(ForgeSceneManifest scene)=>((JsonElement)scene.Settings![ScenePrimitives3D.Key]!).GetProperty("version").GetInt32();
        var link=new SceneDistanceJoint3D(bob.Id,2);
        var desired=new[]{pin with{Joint=link},bob,sensor};
        bool supported=EngineRuntimeService.QueryNativeAbiMinor()>=29&&Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        try
        {
            OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(150);
            var modal=OwnedWindows.OfType<Scene3DWindow>().Single();
            T Control<T>(string name) where T:Control=>modal.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            void Click(string name)=>Control<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var canvas=Control<Scene3DCanvas>("Scene3DPreview");
            var list=Control<ListBox>("Scene3DObjects");
            async Task Edit(bool spring)
            {
                Click("Scene3DJointEdit");
                for(int n=0;n<40&&!modal.OwnedWindows.OfType<SceneDistanceJoint3DWindow>().Any();n++)await Task.Delay(25);
                var dialog=modal.OwnedWindows.OfType<SceneDistanceJoint3DWindow>().Single();
                T Field<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
                var target=Field<ComboBox>("Scene3DJointTarget");
                if(target.ItemCount!=1||target.SelectedIndex!=0)throw new Exception("Incompatible joint target available");
                var length=Field<TextBox>("Scene3DJointLength");
                length.Text="0";
                Field<Button>("Scene3DJointApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!dialog.IsVisible)throw new Exception("Invalid length applied");
                Field<Button>("Scene3DJointFit").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(length.Text!="2")throw new Exception("3D joint fit distance");
                Field<CheckBox>("Scene3DJointSpring").IsChecked=spring;
                Field<Button>("Scene3DJointApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for(int n=0;n<40&&modal.OwnedWindows.OfType<SceneDistanceJoint3DWindow>().Any();n++)await Task.Delay(25);
                await Task.Delay(40);
            }
            await Edit(false);
            if(canvas.Items[0]!=desired[0])throw new Exception("Rigid joint authoring");
            await Edit(true);
            if(canvas.Items[0].Joint is not {Hertz:3,DampingRatio:.7f})throw new Exception("Spring authoring");
            Click("Scene3DUndo");if(canvas.Items[0]!=desired[0])throw new Exception("Joint edit undo");
            Click("Scene3DRedo");if(canvas.Items[0].Joint is not {Hertz:3})throw new Exception("Joint edit redo");
            Click("Scene3DUndo");
            Control<CheckBox>("Scene3DShowBodies").IsChecked=true;await Task.Delay(50);
            using(var bitmap=new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize((int)modal.Bounds.Width,(int)modal.Bounds.Height)))
                bitmap.Render(modal);
            CaptureTestWindow(modal,"3d-authored-joint");
            if(canvas.VisibleJointSegments!=1)throw new Exception("No wire for authored link");
            Click("Scene3DCopy");
            if(canvas.Items.Length!=4||canvas.Items[^1].Joint is not null)throw new Exception("Single copy retained an outgoing link");
            Click("Scene3DUndo");
            list.SelectedIndex=1;await Task.Delay(50);
            Control<ComboBox>("Scene3DBodyMode").SelectedIndex=0;await Task.Delay(50);
            if(canvas.Items[0].Joint is not null)throw new Exception("Joint survived removal of endpoint body");
            Click("Scene3DUndo");if(canvas.Items[0]!=desired[0]||canvas.Items[1]!=bob)throw new Exception("Endpoint undo did not recover link");
            Click("Scene3DDelete");if(canvas.Items[0].Joint is not null||canvas.Items.Length!=2)throw new Exception("Joint survived endpoint deletion");
            Click("Scene3DUndo");if(!canvas.Items.SequenceEqual(desired))throw new Exception("Delete undo did not recover link");
            Click("Scene3DApply");await Task.Delay(80);
            var authored=_currentScene!;
            if(Version(authored)!=14||!ScenePrimitives3D.Read(authored).SequenceEqual(desired))throw new Exception("v14 authored roundtrip");
            await _projectService.SaveSceneAsync(project,authored);
            var reopened=await _projectService.LoadMainSceneAsync(project);
            if(!ScenePrimitives3D.Read(reopened).SequenceEqual(desired))throw new Exception("Saved joint changed");
            var copied=ScenePrimitives3D.Read(await _projectService.DuplicateSceneAsync(project,"Main.forgeScene","Копия шарниров"));
            if(copied[0].Joint!=(link with{Target=copied[1].Id})||copied.Select(p=>p.Id).Intersect(desired.Select(p=>p.Id)).Any())
                throw new Exception("Scene copy failed joint UUID remap");
            var legacy=ScenePrimitives3D.Write(baseline,[pin,bob,sensor]);if(Version(legacy)!=13||ScenePrimitives3D.Read(legacy).Any(p=>p.Joint.HasValue))
                throw new Exception("No joint should retain previous scene format");
            foreach(var bad in new[]{desired[0] with{Joint=link with{Target=pin.Id}},desired[0] with{Joint=link with{Target=sensor.Id}},
                desired[0] with{Joint=link with{Target=Guid.NewGuid()}},desired[0] with{Joint=link with{RestLength=float.NaN}}})
            {
                try{ScenePrimitives3D.Write(baseline,[bad,bob,sensor]);throw new Exception("Invalid joint accepted");}
                catch(InvalidDataException){}
            }
            var invalid=System.Text.Json.Nodes.JsonNode.Parse(((JsonElement)authored.Settings![ScenePrimitives3D.Key]!).GetRawText())!;
            invalid["items"]![1]!.AsObject().Remove("joint");
            try{ScenePrimitives3D.Read(authored with{Settings=new(authored.Settings){[ScenePrimitives3D.Key]=JsonSerializer.SerializeToElement(invalid)}});throw new Exception("Missing v14 joint field accepted");}
            catch(InvalidDataException){}
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            using var runtime=EngineRuntimeService.StartScene(directory,baseline.Entities,null,100,"WASD",scene3D:[pin with{Body=null}]);
            var before=runtime.CaptureScene3D();
            try{runtime.ConfigureScene3D(desired);}
            catch(NotSupportedException) when(!supported)
            {
                if(!runtime.CaptureScene3D().SequenceEqual(before)||runtime.TryReadAuthoredJoint3D(pin.Id,out _))
                    throw new Exception("Unsupported joint destroyed prior scene");
                Console.WriteLine("3D authored joints: v14 editor/copy/undo and unavailable Jolt/ABI PASS");return;
            }
            if(!supported)throw new Exception("Joint launched without ABI 1.29/Jolt");
            runtime.SetPaused(true);
            if(!runtime.TryReadAuthoredJoint3D(pin.Id,out var state)||MathF.Abs(state.CurrentLength-2)>.001f)
                throw new Exception("Missing staged joint");
            for(int i=0;i<45;i++)runtime.Step();
            if(!runtime.TryReadAuthoredJoint3D(pin.Id,out state)||MathF.Abs(state.CurrentLength-2)>.05f||MathF.Abs(state.WorldAnchorSecond.X)<.2f)
                throw new Exception("Staged pendulum not constrained");
            try{runtime.ConfigureScene3D([desired[0],bob with{Body=null},sensor]);throw new Exception("Invalid target staged");}
            catch(InvalidDataException){}
            if(!runtime.TryReadAuthoredJoint3D(pin.Id,out _))throw new Exception("Rejected joint destroyed the existing scene");
            runtime.ConfigureScene3D([desired[0],bob with{Enabled=false},sensor]);
            if(runtime.TryReadAuthoredJoint3D(pin.Id,out _)||runtime.CaptureScene3D()[0].Joint!=link)
                throw new Exception("Disabled endpoint discarded authoring or remained live");
            runtime.Dispose();
            StartPreview(directory,reopened.Entities,false,runtimeScene:reopened);
            try
            {
                var world=_runtimeService!;world.SetPaused(true);
                if(!world.TryReadAuthoredJoint3D(pin.Id,out _))throw new Exception("F5 failed to create authored joint");
                for(int i=0;i<45;i++)world.Step();
                if(!world.TryReadAuthoredJoint3D(pin.Id,out state)||MathF.Abs(state.CurrentLength-2)>.05f)throw new Exception("F5 joint solve");
                var preview=_runtimePreview!;preview.Render(world.CaptureSnapshot());
                preview.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Avalonia.Input.Key.F8});
                var panel=preview.GetVisualDescendants().OfType<StackPanel>().Single(c=>c.Name=="Physics3DJointPanel");
                var toggle=preview.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Physics3DJointToggle");
                var picker=preview.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Physics3DJointChoice");
                var result=preview.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="Physics3DJointResult");
                var runtimeCanvas=preview.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
                if(!panel.IsVisible||picker.IsEnabled||runtimeCanvas.LiveJointProbe.HasValue)throw new Exception("F8 joint panel initial state");
                toggle.IsChecked=true;
                if(!picker.IsEnabled||picker.Items.OfType<ComboBoxItem>().Single().Tag is not Guid owner||owner!=pin.Id||
                    runtimeCanvas.LiveJointProbe!=state||result.Text!=EditorLocalization.Format("Physics3DJointResult",EditorLocalization.Get("Scene3DJointRigid"),
                        state.CurrentLength,state.RestLength,state.CurrentLength-state.RestLength,state.Hertz,state.DampingRatio))
                    throw new Exception("F8 joint readback or owner UUID");
                for(int i=0;i<8;i++)world.Step();
                preview.Render(world.CaptureSnapshot());
                if(!world.TryReadAuthoredJoint3D(pin.Id,out state)||runtimeCanvas.LiveJointProbe!=state||
                    !Equals((picker.SelectedItem as ComboBoxItem)?.Tag,pin.Id))throw new Exception("F8 selected joint not updated");
                using(var bitmap=new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize((int)preview.Bounds.Width,(int)preview.Bounds.Height)))
                    bitmap.Render(preview);
                if(runtimeCanvas.VisibleJointSegments!=1||runtimeCanvas.ShowAuthoredJointWires)throw new Exception("F8 not drawing actual anchors");
                CaptureTestWindow(preview,"3d-joint-f8");
                preview.SetScene3D(ScenePrimitives3D.Write(baseline,[pin with{Joint=link with{Hertz=3,DampingRatio=.7f}},bob,sensor]));
                preview.Render(world.CaptureSnapshot());
                if(toggle.IsChecked==true||runtimeCanvas.LiveJointProbe.HasValue||!string.IsNullOrEmpty(result.Text))throw new Exception("F8 joint leaked across scene replacement");
                toggle.IsChecked=true;
                if(runtimeCanvas.LiveJointProbe is not {Hertz:3,DampingRatio:.7f})throw new Exception("F8 spring state missing");
                preview.SetScene3D(ScenePrimitives3D.Write(baseline,[desired[0],bob with{Enabled=false},sensor]));
                preview.Render(world.CaptureSnapshot());toggle.IsChecked=true;
                if(runtimeCanvas.LiveJointProbe.HasValue||result.Text!=EditorLocalization.Get("Physics3DJointDisabled"))
                    throw new Exception("F8 inactive joint reported a live sample");
                preview.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Avalonia.Input.Key.F8});
                if(panel.IsVisible||runtimeCanvas.LiveJointProbe.HasValue||!string.IsNullOrEmpty(result.Text))
                    throw new Exception("F8 joint panel stale when closed");
            }
            finally{StopRuntime();}
            string package=Path.Combine(root.FullName,"Joint package"),output=Path.Combine(root.FullName,"Joint export");
            Directory.CreateDirectory(Path.Combine(package,"Engine"));Directory.CreateDirectory(Path.Combine(package,"Editor"));Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(package,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(package,"Engine","forge_abi.dll"),"fixture");
            File.WriteAllText(Path.Combine(package,"Engine","runtime-files.txt"),"");File.WriteAllText(Path.Combine(package,"jolt.txt"),"MIT test fixture");
            string exe=await ProjectService.ExportGameAsync(package,output,project,reopened);
            var exported=await _projectService.OpenAsync(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"));
            if(!ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(exported)).SequenceEqual(desired))
                throw new Exception("Standalone lost authored joint");
            var game=RuntimePreviewWindow.OpenGame(exported.ProjectFilePath,Path.Combine(root.FullName,"Joint saves"));
            try
            {
                game.Show();var gameCanvas=game.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
                bool Solved()=>gameCanvas.Items.Any(p=>p.Id==bob.Id&&MathF.Abs(p.Position.X)>.2f&&MathF.Abs(Vector3.Distance(pin.Position,p.Position)-2)<.06f);
                for(int i=0;i<100&&!Solved();i++)await Task.Delay(40);
                if(!Solved()||game.GetVisualDescendants().OfType<StackPanel>().Any(p=>p.Name=="Physics3DJointPanel")||gameCanvas.LiveJointProbe.HasValue)
                    throw new Exception("Standalone joint solve or leaked editor diagnostic");
            }
            finally{game.Close();}
        }
        finally
        {
            foreach(var dialog in OwnedWindows.OfType<Scene3DWindow>().ToArray())dialog.Close();
            StopRuntime();_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();
        }
        Console.WriteLine("3D authored joints: v14 inspector, wire, undo, UUID remap, staged native, F5/F8 and standalone PASS");
    }

    /// <summary>Author a static trigger in the real inspector, save strict v13 and verify native/F5/export behaviour.</summary>
    private async Task VerifyScene3DSensorsAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"3D триггеры");
        var baseline=await _projectService.LoadMainSceneAsync(project);
        var volume=new ScenePrimitive3D(Guid.NewGuid(),"Зона",true,"cube",new(0,2,0),Vector3.Zero,new(8,.6f,4),0x9875CF);
        volume=volume with{Body=SceneBody3D.DefaultFor(volume) with{CollisionLayer=7,CollisionMask=4}};
        var floor=new ScenePrimitive3D(Guid.NewGuid(),"Пол",true,"cube",new(0,-.5f,0),Vector3.Zero,new(8,1,8),0x465968);
        floor=floor with{Body=SceneBody3D.DefaultFor(floor)};
        var visitor=new ScenePrimitive3D(Guid.NewGuid(),"Посетитель",true,"cube",new(-2,3.05f,0),Vector3.Zero,Vector3.One,0x68C69B);
        visitor=visitor with{Body=SceneBody3D.DefaultFor(visitor) with{Motion="dynamic",CollisionLayer=2}};
        var masked=visitor with{Id=Guid.NewGuid(),Name="Запрет",Position=new(2,3.05f,0),Body=visitor.Body!.Value with{CollisionMask=1}};
        var old=ScenePrimitives3D.Write(baseline,[volume,floor,visitor,masked]);
        var desired=new[]{volume with{Body=volume.Body!.Value with{Sensor=true}},floor,visitor,masked};
        int Version(ForgeSceneManifest scene)=>((JsonElement)scene.Settings![ScenePrimitives3D.Key]!).GetProperty("version").GetInt32();
        if(Version(old)!=12||ScenePrimitives3D.Read(old).Any(p=>p.Body is {Sensor:true}))throw new Exception("Legacy body acquired sensor");
        var priorProject=_currentProject;var priorScene=_currentScene;
        _currentProject=project;_currentScene=old;
        bool supported=EngineRuntimeService.QueryNativeAbiMinor()>=28&&Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
        try
        {
            OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(150);
            var modal=OwnedWindows.OfType<Scene3DWindow>().Single();
            T Control<T>(string name) where T:Control=>modal.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            void Click(string name)=>Control<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var canvas=Control<Scene3DCanvas>("Scene3DPreview");
            var list=Control<ListBox>("Scene3DObjects");
            var sensor=Control<CheckBox>("Scene3DBodySensor");var mode=Control<ComboBox>("Scene3DBodyMode");
            if(!sensor.IsEffectivelyVisible||sensor.IsChecked==true)throw new Exception("Legacy/static trigger checkbox");
            sensor.IsChecked=true;await Task.Delay(40);
            if(canvas.Items[0]!=desired[0]||!list.Items.OfType<ListBoxItem>().First().Content!.ToString()!.Contains(EditorLocalization.Get("Scene3DBodySensorShort")))
                throw new Exception("Trigger checkbox or label");
            Click("Scene3DUndo");if(canvas.Items[0]!=volume||sensor.IsChecked==true)throw new Exception("Trigger undo");
            Click("Scene3DRedo");if(canvas.Items[0]!=desired[0]||sensor.IsChecked!=true)throw new Exception("Trigger redo");
            mode.SelectedIndex=2;await Task.Delay(40);
            if(sensor.IsEffectivelyVisible||canvas.Items[0].Body is not{Motion:"dynamic",Sensor:false})throw new Exception("Dynamic conversion retained trigger");
            Click("Scene3DUndo");if(canvas.Items[0]!=desired[0]||sensor.IsChecked!=true)throw new Exception("Conversion undo did not recover sensor");
            list.SelectedIndex=2;await Task.Delay(40);
            if(sensor.IsEffectivelyVisible)throw new Exception("Dynamic body shows trigger checkbox");
            Click("Scene3DApply");await Task.Delay(100);
            var authored=_currentScene!;
            if(Version(authored)!=13||!ScenePrimitives3D.Read(authored).SequenceEqual(desired))throw new Exception("v13 authored data");
            await _projectService.SaveSceneAsync(project,authored);
            var reopened=await _projectService.LoadMainSceneAsync(project);
            if(!ScenePrimitives3D.Read(reopened).SequenceEqual(desired)||Version(reopened)!=13)throw new Exception("Trigger roundtrip");
            var copy=await _projectService.DuplicateSceneAsync(project,"Main.forgeScene","Копия триггеров");
            if(!ScenePrimitives3D.Read(copy).Select(p=>p.Body).SequenceEqual(desired.Select(p=>p.Body))||
                ScenePrimitives3D.Read(copy).Select(p=>p.Id).Intersect(desired.Select(p=>p.Id)).Any())throw new Exception("Trigger copy");
            if(Version(ScenePrimitives3D.Write(baseline,[volume,floor,visitor]))!=12)throw new Exception("False sensor should preserve older version");
            var invalid=System.Text.Json.Nodes.JsonNode.Parse(((JsonElement)authored.Settings![ScenePrimitives3D.Key]!).GetRawText())!;
            invalid["items"]![0]!["body"]!.AsObject().Remove("sensor");
            try{ScenePrimitives3D.Read(authored with{Settings=new(authored.Settings){[ScenePrimitives3D.Key]=JsonSerializer.SerializeToElement(invalid)}});throw new Exception("v13 missing field accepted");}
            catch(InvalidDataException){}
            if((visitor with{Body=visitor.Body!.Value with{Sensor=true}}).IsValid)throw new Exception("Dynamic sensor accepted");
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            using var runtime=EngineRuntimeService.StartScene(directory,baseline.Entities,null,100,"WASD",scene3D:[visitor with{Body=null}]);
            var initial=runtime.CaptureScene3D();
            try{runtime.ConfigureScene3D(desired);}
            catch(NotSupportedException ex) when(!supported)
            {
                if(EngineRuntimeService.QueryNativeAbiMinor() is >=27 and <28&&ex.Message!=EditorLocalization.Get("Scene3DPhysicsSensorUnavailable"))
                    throw new Exception("Legacy sensor diagnostic",ex);
                if(!runtime.CaptureScene3D().SequenceEqual(initial))throw new Exception("Rejected trigger replaced prior world");
                Console.WriteLine("3D triggers: v13, modal and unsupported backend PASS");return;
            }
            if(!supported)throw new Exception("Trigger started without ABI 1.28/Jolt");
            if(!runtime.TryQueryScene3DSegment(new(0,3,0),new(0,-1,0),1,null,out var ray)||ray.Entity!=floor.Id||
                !runtime.TryQueryScene3DSphere(new(new(0,2,0),.2f,Raycast3DMask.Static),out var hits)||hits.Length!=0)
                throw new Exception("Trigger obstructed solid queries");
            var query=new GroundProbe3DQuery(new(visitor.Id),.7f,.5f,Raycast3DMask.Static);
            if(!runtime.TryQueryScene3DGround(query,out var ground)||ground.HasHit||runtime.TryQueryScene3DGround(query with{Source=new(volume.Id)},out _))
                throw new Exception("Trigger was physical support");
            runtime.Dispose();
            StartPreview(directory,reopened.Entities,false,runtimeScene:reopened);
            try
            {
                await Task.Delay(100);var view=_runtimePreview!;var world=_runtimeService!;world.SetPaused(true);
                view.Render(world.CaptureSnapshot());view.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Avalonia.Input.Key.F8});
                var toggle=view.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Physics3DContactToggle");toggle.IsChecked=true;
                var picker=view.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Physics3DContactBody");
                var set=view.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Physics3DContactMode");
                picker.SelectedItem=picker.Items.OfType<ComboBoxItem>().Single(i=>Equals(i.Tag,volume.Id));
                var previewCanvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
                var groundText=view.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="Physics3DGroundResult");
                if(groundText.Text!=EditorLocalization.Get("Physics3DSensorNoSupport"))throw new Exception("F8 trigger support explanation");
                int began=0,ended=0;bool active=false;
                for(int i=0;i<150;i++)
                {
                    world.Step();
                    if(!world.TryQueryScene3DSensorContacts(new(volume.Id),Physics3DContactSet.Began,out var enters)||
                        !world.TryQueryScene3DSensorContacts(new(volume.Id),Physics3DContactSet.Ended,out var exits)||
                        !world.TryQueryScene3DSensorContacts(new(volume.Id),Physics3DContactSet.Active,out var inside))throw new Exception("Trigger native snapshot");
                    if(enters.Length>0)
                    {
                        began++;if(!enters.Select(x=>x.Value).SequenceEqual([visitor.Id]))throw new Exception("Mask ignored during entry");
                        view.Render(world.CaptureSnapshot());set.SelectedIndex=5;
                        if(previewCanvas.ContactProbe is not{Mode:5} started||!started.Hits.SequenceEqual([visitor.Id]))throw new Exception("F8 trigger entry");
                    }
                    if(inside.Length>0)
                    {
                        active=true;view.Render(world.CaptureSnapshot());set.SelectedIndex=4;
                        if(previewCanvas.ContactProbe is not{Mode:4} overlap||!overlap.Hits.SequenceEqual([visitor.Id]))throw new Exception("F8 trigger active");
                    }
                    if(exits.Length>0)
                    {
                        ended++;view.Render(world.CaptureSnapshot());set.SelectedIndex=6;
                        if(previewCanvas.ContactProbe is not{Mode:6} exited||!exited.Hits.SequenceEqual([visitor.Id]))throw new Exception("F8 trigger exit");
                    }
                }
                if(began!=1||ended!=1||!active||!world.TryReadScene3DBody(new(visitor.Id),out var a)||Math.Abs(a.Position.Y-.5f)>.07f||
                    !world.TryReadScene3DBody(new(masked.Id),out var b)||Math.Abs(b.Position.Y-.5f)>.07f||
                    !world.TryQueryScene3DContacts(new(volume.Id),Physics3DContactSet.Active,out var solids)||solids.Length!=0)
                    throw new Exception("Trigger did not pass through to real floor");
                CaptureTestWindow(view,"3d-sensor-f8");
            }
            finally{StopRuntime();}
            string package=Path.Combine(root.FullName,"Sensor package"),output=Path.Combine(root.FullName,"Sensor export");
            Directory.CreateDirectory(Path.Combine(package,"Engine"));Directory.CreateDirectory(Path.Combine(package,"Editor"));Directory.CreateDirectory(output);
            File.WriteAllText(Path.Combine(package,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(package,"Engine","forge_abi.dll"),"fixture");
            File.WriteAllText(Path.Combine(package,"Engine","runtime-files.txt"),"");File.WriteAllText(Path.Combine(package,"jolt.txt"),"MIT test fixture");
            string exe=await ProjectService.ExportGameAsync(package,output,project,reopened);
            var exported=await _projectService.OpenAsync(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"));
            if(!ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(exported)).SequenceEqual(desired))throw new Exception("Sensor export data");
            var game=RuntimePreviewWindow.OpenGame(exported.ProjectFilePath,Path.Combine(root.FullName,"Sensor saves"));
            try
            {
                game.Show();var gameCanvas=game.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
                bool Solved()=>gameCanvas.Items.Any(p=>p.Id==visitor.Id&&Math.Abs(p.Position.Y-.5f)<.07f)&&
                    gameCanvas.Items.Any(p=>p.Id==masked.Id&&Math.Abs(p.Position.Y-.5f)<.07f);
                for(int i=0;i<100&&!Solved();i++)await Task.Delay(50);
                if(!Solved()||game.GetVisualDescendants().OfType<StackPanel>().Any(p=>p.Name=="Physics3DContactPanel"))
                    throw new Exception("Standalone trigger or leaked diagnostic");
            }
            finally{game.Close();}
        }
        finally
        {
            foreach(var dialog in OwnedWindows.OfType<Scene3DWindow>().ToArray())dialog.Close();
            StopRuntime();_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();
        }
        Console.WriteLine("3D triggers: v13, inspector, undo, Jolt events, F8 and standalone PASS");
    }

    /// <summary>Exercise filtered 3D selection by UUID, invalid-input guards and editing the correct draft.</summary>
    private async Task VerifyScene3DSearchAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"3D поиск");
        var baseline=await _projectService.LoadMainSceneAsync(project);
        var cube=new ScenePrimitive3D(Guid.NewGuid(),"Куб",true,"cube",Vector3.Zero,Vector3.Zero,Vector3.One,0xF08040);
        var floor=new ScenePrimitive3D(Guid.NewGuid(),"Пол",true,"plane",new(0,-.52f,0),Vector3.Zero,new(5,1,5),0x637789);
        var disabled=cube with {Id=Guid.NewGuid(),Enabled=false,Position=new(2,0,0)};
        var scene=ScenePrimitives3D.Write(baseline,[cube,floor,disabled]);
        var priorProject=_currentProject;var priorScene=_currentScene;
        _currentProject=project;_currentScene=scene;
        try
        {
            OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(150);
            var dialog=OwnedWindows.OfType<Scene3DWindow>().Single();
            T Control<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            void Click(string name)=>Control<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var search=Control<TextBox>("Scene3DSearch");var list=Control<ListBox>("Scene3DObjects");
            var name=Control<TextBox>("Scene3DName");var enabled=Control<CheckBox>("Scene3DEnabled");
            var canvas=Control<Scene3DCanvas>("Scene3DPreview");
            var count=Control<TextBlock>("Scene3DObjectCount");var scale=Control<TextBox>("Scene3DNumber6");
            var apply=Control<Button>("Scene3DApply");
            search.Text="пОЛ";await Task.Delay(60);
            if(list.Items.Count!=1||canvas.Items.Length!=3||canvas.Selected is not null||!count.Text!.Contains("1")||
                !count.Text.Contains("3"))throw new Exception("Filtered list must not alter geometry");
            list.SelectedIndex=0;await Task.Delay(30);
            if(canvas.Selected!=floor.Id||name.Text!="Пол")throw new Exception("Filtered index selected wrong draft");
            search.Text="нет такого объекта";await Task.Delay(30);
            if(list.Items.Count!=0||canvas.Selected is not null||!apply.IsEnabled)throw new Exception($"Empty 3D filter: rows={list.Items.Count}, selected={canvas.Selected}, apply={apply.IsEnabled}");
            search.Text="plane";await Task.Delay(30);
            if(list.Items.Count!=1)throw new Exception("Search by raw primitive type");
            Click("Scene3DClearSearch");await Task.Delay(30);
            if(list.Items.Count!=3)throw new Exception("Clear 3D filter");
            list.SelectedIndex=1;await Task.Delay(30);scale.Text="0";await Task.Delay(30);
            if(apply.IsEnabled)throw new Exception("Invalid draft allowed Apply");
            list.SelectedIndex=0;await Task.Delay(30);
            if(canvas.Selected!=floor.Id||list.SelectedIndex!=1||scale.Text!="0"||apply.IsEnabled)
                throw new Exception("List selection lost invalid draft");
            search.Text="Куб";await Task.Delay(30);
            if(list.Items.Count!=3||canvas.Selected!=floor.Id||scale.Text!="0"||apply.IsEnabled||!string.IsNullOrEmpty(search.Text))
                throw new Exception("Filter lost invalid draft");
            scale.Text="5";await Task.Delay(30);
            search.Text=disabled.Id.ToString();await Task.Delay(30);
            if(list.Items.Count!=1)throw new Exception("Search by stable 3D UUID");
            list.SelectedIndex=0;await Task.Delay(30);
            if(canvas.Selected!=disabled.Id||enabled.IsChecked!=false)throw new Exception("Disabled object not selectable");
            name.Text="Скрытый куб";await Task.Delay(30);
            if(canvas.Selected!=disabled.Id||list.Items.Count!=1)throw new Exception("UUID selection after rename");
            // Canvas picking is independent of the filtered list; it reveals its selected row.
            Point? pick=null;
            for(double y=8;y<canvas.Bounds.Height&&pick is null;y+=8)
                for(double x=8;x<canvas.Bounds.Width;x+=8)
                    if(canvas.Pick(new Point(x,y))==cube.Id){pick=new Point(x,y);break;}
            if(pick is null)throw new Exception("No visible cube for search test");
            dialog.SelectAt(pick.Value);await Task.Delay(30);
            if(canvas.Selected!=cube.Id||list.Items.Count!=3||!string.IsNullOrEmpty(search.Text))throw new Exception("Canvas did not reveal filtered object");
            search.Text="Пол";await Task.Delay(30);list.SelectedIndex=0;await Task.Delay(30);name.Text="Основание";await Task.Delay(30);
            if(canvas.Selected!=floor.Id||list.Items.Count!=3||!string.IsNullOrEmpty(search.Text))
                throw new Exception("Rename hid the current editor selection");
            search.Text="Основание";await Task.Delay(30);Click("Scene3DCopy");await Task.Delay(30);
            if(canvas.Items.Length!=4||list.Items.Count!=2||canvas.Selected==floor.Id)throw new Exception("Filtered duplicate");
            var duplicateId=canvas.Selected!.Value;
            Click("Scene3DDelete");await Task.Delay(30);
            if(canvas.Items.Length!=3||list.Items.Count!=1||canvas.Selected!=floor.Id)throw new Exception("Filtered delete");
            Click("Scene3DUndo");await Task.Delay(30);
            if(canvas.Items.Length!=4||canvas.Selected!=duplicateId||!canvas.Items.Any(p=>p.Id==duplicateId))
                throw new Exception("Local delete undo lost UUID/selection");
            Click("Scene3DUndo");await Task.Delay(30);
            if(canvas.Items.Length!=3||canvas.Selected!=floor.Id)throw new Exception("Local duplicate undo");
            Click("Scene3DRedo");await Task.Delay(30);
            if(canvas.Items.Length!=4||canvas.Selected!=duplicateId)throw new Exception("Local duplicate redo");
            Click("Scene3DRedo");await Task.Delay(30);
            if(canvas.Items.Length!=3||canvas.Selected!=floor.Id||Control<Button>("Scene3DRedo").IsEnabled)
                throw new Exception("Local delete redo");
            Click("Scene3DApply");await Task.Delay(100);
            var result=ScenePrimitives3D.Read(_currentScene!);
            if(result.Length!=3||result[0]!=cube||result[1]!=(floor with {Name="Основание"})||
                result[2]!=(disabled with{Name="Скрытый куб"}))throw new Exception("Filtered edits touched wrong object");
            MoveHistory(false);
            if(!ReferenceEquals(_currentScene,scene))throw new Exception("3D search edits undo");
            MoveHistory(true);
            if(!ScenePrimitives3D.Read(_currentScene!).SequenceEqual(result))throw new Exception("3D search edits redo");
            if(!ScenePrimitives3D.Read(scene).SequenceEqual([cube,floor,disabled]))throw new Exception("Search mutated source");
        }
        finally
        {
            foreach(var dialog in OwnedWindows.OfType<Scene3DWindow>().ToArray())dialog.Close();
            _currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();
        }
    }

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
        foreach(var bad in new object?[]{null,JsonSerializer.SerializeToElement(new { version=int.MaxValue,items=Array.Empty<object>() }),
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
        var nameBox=Control<TextBox>("Scene3DName");
        var oldName=nameBox.Text;
        var authorCanvas=Control<Scene3DCanvas>("Scene3DPreview");
        var addedId=authorCanvas.Selected;
        // Simulate one actual text-focus session and wait for each live draft edit rather than
        // assuming the Windows dispatcher delivered TextChanged within a fixed sleep.
        nameBox.Focus();
        async Task Rename(string value)
        {
            nameBox.Text=value;
            for(int n=0;n<80&&!authorCanvas.Items.Any(p=>p.Id==addedId&&p.Name==value);n++)await Task.Delay(25);
            if(!authorCanvas.Items.Any(p=>p.Id==addedId&&p.Name==value))throw new Exception("Live text edit was not committed");
        }
        await Rename("Новый");await Rename("Новый объект");
        Click("Scene3DUndo");await Task.Delay(30);
        if(Control<TextBox>("Scene3DName").Text!=oldName||Control<Scene3DCanvas>("Scene3DPreview").Selected!=addedId)
            throw new Exception("Local text edit was not coalesced");
        Click("Scene3DRedo");await Task.Delay(30);
        if(Control<TextBox>("Scene3DName").Text!="Новый объект")throw new Exception("Local text redo");
        Control<TextBox>("Scene3DNumber6").Text="0";
        await Task.Delay(70);
        if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Invalid scale allowed Apply");
        Click("Scene3DUndo");await Task.Delay(40);
        if(!Control<Button>("Scene3DApply").IsEnabled||Control<TextBox>("Scene3DNumber6").Text!="1"||
            Control<TextBox>("Scene3DName").Text!="Новый объект")throw new Exception("Local undo of rejected incomplete value");
        Control<TextBox>("Scene3DNumber6").Text="1,5";await Task.Delay(40);
        Control<TextBox>("Scene3DNumber10").Text="361";await Task.Delay(40);
        if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Invalid angular velocity allowed Apply");
        Control<TextBox>("Scene3DNumber10").Text="-90,5";await Task.Delay(40);
        Control<TextBox>("Scene3DControlSpeed").Text="-1";await Task.Delay(40);
        if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Invalid control speed allowed Apply");
        Control<TextBox>("Scene3DControlSpeed").Text="2,5";
        await Task.Delay(70);
        if(!Control<Button>("Scene3DApply").IsEnabled||Control<Scene3DCanvas>("Scene3DPreview").Items.Length!=4)
            throw new Exception("3D live editor preview");
        Click("Scene3DUndo");await Task.Delay(30);
        if(Control<TextBox>("Scene3DControlSpeed").Text!="0"||!Control<Button>("Scene3DRedo").IsEnabled)
            throw new Exception("Local property undo");
        Control<TextBox>("Scene3DControlSpeed").Text="2,5";await Task.Delay(30);
        if(Control<Button>("Scene3DRedo").IsEnabled)throw new Exception("New local edit retained stale redo");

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
            if(canvas.Items.Length!=4||canvas.Bounds.Width<=0||canvas.Lighting!=exportLight||!ReferenceEquals(view.PreparedSceneMesh,canvas.PreparedMesh))throw new Exception("F5 did not show 3D draft");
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
    /// <summary>Exercise 3D graph authoring, source isolation, scene-copy remap and live start/fixed-step behavior.</summary>
    private async Task VerifyRay3DGraphAsync(DirectoryInfo root)
    {
        var project = await _projectService.CreateAsync(root.FullName, "3D графы");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var origin3D = new ScenePrimitive3D(Guid.NewGuid(),"Начало",true,"cube",Vector3.Zero,Vector3.Zero,Vector3.One,0x88AACC);
        origin3D = origin3D with {Body=SceneBody3D.DefaultFor(origin3D)};
        var to = origin3D with {Id=Guid.NewGuid(),Name="Цель",Position=new(5,0,0),Body=null};
        var blocker = origin3D with {Id=Guid.NewGuid(),Name="Препятствие",Position=new(2.5f,0,0)};
        var disabled = to with {Id=Guid.NewGuid(),Name="Выключен",Enabled=false};
        var items = new[]{origin3D,to,blocker,disabled};
        // Intentionally reuse a 3D UUID in the 2D world; graph references still resolve only in the 3D namespace.
        var twoD = ForgeSceneTransform2D.Write(new ForgeSceneEntity {Id=origin3D.Id,Name="2D alias",Enabled=true},
            new ForgeTransform2D(0,0,0,1,1));
        scene = ScenePrimitives3D.Write(scene with {Entities=[twoD]},items);
        await _projectService.SaveSceneAsync(project,scene);
        var draft = SceneGraphDraft.Create("Отрезок 3D",[],sceneEntities:ProjectService.GraphEntities(scene),
            sceneObjects3D:ProjectService.GraphObjects3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var yes=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        var ray=draft.AddNode(GraphNodeTypes.BranchRay3D,276,220);
        var no=draft.AddNode(GraphNodeTypes.Message,520,260);
        var timer=draft.AddNode(GraphNodeTypes.Timer,40,220);
        draft.SetProperties(ray,"",origin3D.Id,1,otherEntity:to.Id);
        draft.SetProperties(yes,"Попадание 3D",null,0);draft.SetProperties(no,"Промах 3D",null,0);
        draft.SetProperties(timer,"",null,1,repeat:true);
        draft.Disconnect(start,"out");draft.Connect(start,"out",ray);draft.Connect(timer,"out",ray);
        draft.Connect(ray,"true",yes);draft.Connect(ray,"false",no);draft.Connect(no,"out",end);
        var saved=draft.Document;
        try {draft.SetProperties(ray,"",origin3D.Id,0,otherEntity:to.Id);throw new Exception("Invalid 3D ray mask accepted");}
        catch(InvalidOperationException e) when(e.Message==EditorLocalization.Get("GraphRay3DInvalid")){}
        try {draft.SetProperties(ray,"",origin3D.Id,1,otherEntity:disabled.Id);throw new Exception("Disabled 3D object accepted");}
        catch(InvalidOperationException e) when(e.Message==EditorLocalization.Get("GraphRay3DInvalid")){}
        if(!ReferenceEquals(saved,draft.Document))throw new Exception("Invalid 3D graph edit changed draft");
        draft.SetProperties(ray,"",origin3D.Id,2,otherEntity:to.Id);
        draft.Undo(false);if(!ReferenceEquals(saved,draft.Document))throw new Exception("3D graph undo");
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,saved,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(source is null || !ProjectService.GraphReferences3D(source.Document).SetEquals([origin3D.Id,to.Id]))
            throw new Exception("3D reference catalogue");
        var dialog=new GraphEditorWindow(project,scene,source);
        var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            Button Find(string key)=>dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
            var search=dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText");
            search.Text=ray.ToString("D");await Task.Delay(80);
            Find("GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(80);
            var first=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Ray3DFromInput");
            var second=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Ray3DToInput");
            if(first.Items.Count!=3||second.Items.Count!=2||!first.SelectedItem!.ToString()!.Contains("Начало")||
                !second.SelectedItem!.ToString()!.Contains("Цель"))throw new Exception("3D inspector reference namespace");
            ComboBox Mask()=>dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Ray3DMaskInput");
            Mask().SelectedIndex=1;Find("GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Mask().SelectedIndex!=1)throw new Exception("3D mask apply");
            Find("GraphUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(Mask().SelectedIndex!=0)throw new Exception("3D mask undo");
        }
        finally{dialog.Close(false);await opened;}
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source.Digest)
            throw new Exception("3D graph dialog modified source");
        // A real authoring dialog may not disable an endpoint of a stored graph.
        var authorProject = _currentProject; var authorScene = _currentScene;
        try
        {
            _currentProject=project;_currentScene=scene;
            OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(150);
            var modal=OwnedWindows.OfType<Scene3DWindow>().Single();
            T Control<T>(string name) where T:Control => modal.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            var list=Control<ListBox>("Scene3DObjects");list.SelectedIndex=0;
            Control<CheckBox>("Scene3DEnabled").IsChecked=false;
            await Task.Delay(50);
            Control<Button>("Scene3DApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<30 && StatusText.Text!=EditorLocalization.Get("GraphRay3DReferenced");i++)await Task.Delay(30);
            if(!ReferenceEquals(scene,_currentScene)||StatusText.Text!=EditorLocalization.Get("GraphRay3DReferenced"))
                throw new Exception("3D graph endpoint disable guard");
        }
        finally
        {
            _currentProject=authorProject;_currentScene=authorScene;ResetHistory();RefreshHierarchy();
        }
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"3D копия");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy);
        var copiedRay=copied?.Document.Nodes.Single(n=>n.Id==ray)??throw new Exception("Missing copied 3D graph");
        var objects=ScenePrimitives3D.Read(copy);
        if(SceneGraphDraft.ReadId(copiedRay,"from_3d_id")!=objects.Single(p=>p.Name=="Начало").Id||
            SceneGraphDraft.ReadId(copiedRay,"to_3d_id")!=objects.Single(p=>p.Name=="Цель").Id||
            SceneGraphDraft.ReadId(copiedRay,"from_3d_id")==copy.Entities.Single(e=>e.Name=="2D alias").Id)
            throw new Exception("3D scene copy used the 2D UUID map");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        using(var absent=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,
            scene3D:items.Select(p=>p with {Body=null}).ToArray()))
            if(absent.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS")!=true)
                throw new Exception("Unavailable 3D solver interpreted as miss");
        if(Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")!="1")return;
        using(var world=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:asset.Compiled,scene3D:items))
        {
            if(world.LogicStatus!="Попадание 3D"||world.InspectLogic()?.Trace.Any(n=>n.Id==ray)!=true)
                throw new Exception("Start callback did not see live 3D geometry");
            world.SetPaused(true);
            if(!world.TrySetScene3DPose(to.Id,new(0,5,0),Vector3.Zero,Vector3.One))throw new Exception("3D live endpoint move");
            world.Step();
            if(world.LogicStatus!="Промах 3D")throw new Exception("3D segment did not follow live pose or exclude start collider");
            var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Default);
            try
            {
                preview.ShowPreparedScene3D(scene);
                if(world.CaptureScene3D().Single(p=>p.Id==to.Id).Position!=new Vector3(0,5,0))
                    throw new Exception("Binding preview reset the staged scene");
            }
            finally{preview.Close();}
        }
        draft.SetProperties(ray,"",origin3D.Id,2,otherEntity:to.Id);
        using(var filtered=EngineRuntimeService.StartScene(directory,scene.Entities,null,100,"WASD",graph:draft.Compile(),scene3D:items))
            if(filtered.LogicStatus!="Промах 3D")throw new Exception("3D dynamic-only mask hit static collider");
        // Exercise the real F5 production start, then export a separate game and verify Start there too.
        var priorProject=_currentProject;var priorScene=_currentScene;
        try
        {
            _currentProject=project;_currentScene=scene;
            StartRuntimeLevel(scene,[scene,copy],null,new Dictionary<Guid,SceneGraphAsset>{{scene.SceneId,asset}});
            await Task.Delay(100);
            if(_runtimeService?.LogicStatus!="Попадание 3D"||_runtimePreview?.NativeScene3DCount!=3)
                throw new Exception("F5 3D graph start or prepared world");
        }
        finally{StopRuntime();_currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();}
        string fixture=Path.Combine(root.FullName,"Ray3D runtime fixture"),output=Path.Combine(root.FullName,"Ray3D export");
        Directory.CreateDirectory(Path.Combine(fixture,"Engine"));Directory.CreateDirectory(Path.Combine(fixture,"Editor"));
        Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(fixture,"Project Forge.exe"),"fixture");
        File.WriteAllText(Path.Combine(fixture,"Engine","forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(fixture,"Engine","runtime-files.txt"),"");
        File.WriteAllText(Path.Combine(fixture,"jolt.txt"),"MIT test fixture");
        string exe=await ProjectService.ExportGameAsync(fixture,output,project,scene,scene.SceneId);
        var game=RuntimePreviewWindow.OpenGame(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),Path.Combine(root.FullName,"Ray3D saves"));
        try
        {
            game.Show();
            for(int i=0;i<80&&!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text=="Попадание 3D");i++)await Task.Delay(50);
            if(!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text=="Попадание 3D"))
                throw new Exception("Exported game graph start missed 3D geometry");
        }
        finally{game.Close();}
        if((await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=source.Digest)
            throw new Exception("Runtime changed original graph");
    }

    /// <summary>Test v5 authoring in the real modal, old builds, and actual Jolt ECS preview.</summary>
    /// <summary>Exercise the one-click character authoring, v8, actual solver motion, jump edge and legacy gates.</summary>
    private async Task VerifyScene3DCharacterAsync(DirectoryInfo root)
    {
        // Pure fixed-tick contract: a missed legacy press is not latched; grace is bounded and single-use.
        var grace=new CharacterJumpGrace3D();
        if(grace.Advance(true,false,true,0,0)||grace.Advance(false,true,true,0,0))
            throw new Exception("Legacy missed jump was buffered");
        if(grace.Advance(true,false,false,100,0)||!grace.HasPending||
            !grace.Advance(false,true,true,100,0)||grace.Advance(false,true,true,100,0))
            throw new Exception("Buffered jump did not consume once");
        grace=default;
        if(grace.Advance(false,true,true,0,50)||!grace.Advance(true,false,true,0,50)||
            grace.Advance(true,false,true,0,50))throw new Exception("Coyote jump did not consume once");
        grace=default;
        grace.Advance(false,true,true,0,50);
        for(int i=0;i<3;i++)grace.Advance(false,false,true,0,50);
        if(grace.Advance(true,false,true,0,50))throw new Exception("Coyote grace did not expire");
        grace=default;grace.Advance(true,false,false,50,0);
        for(int i=0;i<3;i++)grace.Advance(false,false,false,50,0);
        if(grace.HasPending||grace.Advance(false,true,true,50,0))throw new Exception("Jump buffer did not expire");
        var example=await _projectService.Create3DCharacterLabAsync(root.FullName,"Character course");
        var exampleScene=await _projectService.LoadMainSceneAsync(example);
        if(ScenePrimitives3D.Read(exampleScene).Count(p=>p.Character.HasValue)!=1||
            ScenePrimitives3D.Read(exampleScene).Count(p=>p.Body.HasValue)<8||
            SceneCamera3D.Read(exampleScene) is null||SceneHud.Read(exampleScene).Texts.Length!=6)
            throw new Exception("Character course template");
        var exampleGraph=await ProjectService.LoadSceneGraphAsync(example,exampleScene)??throw new Exception("Character course support graph");
        var examplePlayer=ScenePrimitives3D.Read(exampleScene).Single(p=>p.Character.HasValue);
        if(SceneCamera3D.Read(exampleScene) is not {HorizontalFollow:true,SmoothSeconds:.18f} follow||follow.FollowId!=examplePlayer.Id)
            throw new Exception("Character camera preset");
        if(examplePlayer.Character is not {Acceleration:24,Braking:36,JumpBufferMs:120,CoyoteMs:100,CameraRelative:true}||
            ((JsonElement)exampleScene.Settings[ScenePrimitives3D.Key]!).GetProperty("version").GetInt32()!=11)
            throw new Exception("Camera-relative character template v11");
        var v10Items=ScenePrimitives3D.Read(exampleScene).Select(p=>p.Id==examplePlayer.Id?
            p with{Character=p.Character!.Value with{CameraRelative=false}}:p).ToArray();
        var v10Scene=ScenePrimitives3D.Write(exampleScene,v10Items);
        if(((JsonElement)v10Scene.Settings[ScenePrimitives3D.Key]!).GetProperty("version").GetInt32()!=10||
            !ScenePrimitives3D.Read(v10Scene).SequenceEqual(v10Items))throw new Exception("Legacy jump grace v10 changed");
        var camera=SceneCamera3D.Read(exampleScene)!.Value;
        var flatForward=Vector3.Normalize(new Vector3(camera.Target.X-camera.Eye.X,0,camera.Target.Z-camera.Eye.Z));
        var flatRight=Vector3.Cross(flatForward,Vector3.UnitY);
        var diagonal=Vector3.Normalize(new Vector3(1,0,-1));
        if(Vector3.Distance(camera.HorizontalMovement(-Vector3.UnitZ),flatForward)>.00001f||
            Vector3.Distance(camera.HorizontalMovement(Vector3.UnitX),flatRight)>.00001f||
            Math.Abs(camera.HorizontalMovement(diagonal).Length()-1)>.00001f||
            camera.HorizontalMovement(Vector3.Zero)!=Vector3.Zero||
            Vector3.Distance(camera.FollowDisplacement(new(2,3,4)).HorizontalMovement(diagonal),camera.HorizontalMovement(diagonal))>.00001f)
            throw new Exception("Camera-relative basis");
        var legacyItems=ScenePrimitives3D.Read(exampleScene).Select(p=>p.Id==examplePlayer.Id?
            p with{Character=p.Character!.Value with{JumpBufferMs=0,CoyoteMs=0,CameraRelative=false}}:p).ToArray();
        var legacyScene=ScenePrimitives3D.Write(exampleScene,legacyItems);
        if(((JsonElement)legacyScene.Settings[ScenePrimitives3D.Key]!).GetProperty("version").GetInt32()!=9||
            !ScenePrimitives3D.Read(legacyScene).SequenceEqual(legacyItems))
            throw new Exception("Legacy acceleration v9 changed");
        var supportVariable=exampleGraph.Document.Variables.Single(v=>v.Name==EditorLocalization.Get("Character3DLabSupport"));
        if(!ProjectService.GraphContactReferences3D(exampleGraph.Document).SetEquals([examplePlayer.Id])||
            !SceneHud.Read(exampleScene).Texts.Any(t=>t.Binding?.VariableId==supportVariable.Id))
            throw new Exception("Character course support binding");
        var positionNodes=exampleGraph.Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.ReadPosition3D).ToArray();
        var positionVariables=positionNodes.ToDictionary(n=>SceneGraphDraft.ReadValue(n,"source"),n=>SceneGraphDraft.ReadId(n,"variable_id")!.Value);
        if(positionVariables.Count!=3||positionNodes.Any(n=>SceneGraphDraft.ReadId(n,"object_3d_id")!=examplePlayer.Id)||
            positionVariables.Values.Any(id=>!SceneHud.Read(exampleScene).Texts.Any(t=>t.Binding?.VariableId==id)))
            throw new Exception("Character coordinate HUD graph bindings");
        if(EngineRuntimeService.QueryNativeAbiMinor()>=25&&Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1")
        {
            using var exampleWorld=EngineRuntimeService.StartScene(Path.GetDirectoryName(example.ProjectFilePath)!,exampleScene.Entities,null,100,"WASD",
                graph:exampleGraph.Compiled,scene3D:ScenePrimitives3D.Read(exampleScene),camera3D:camera);
            int Support()=>exampleWorld.InspectLogic()!.Variables.Single(v=>v.Name==supportVariable.Name).Value;
            void VerifyPositionHud()
            {
                var pose=exampleWorld.CaptureScene3D().Single(p=>p.Id==examplePlayer.Id).Position;
                foreach(var (axis,coordinate) in new[]{("position_x",pose.X),("position_y",pose.Y),("position_z",pose.Z)})
                {
                    var value=exampleWorld.InspectLogic()!.Variables.Single(v=>v.Id==positionVariables[axis]).Value;
                    if(Math.Abs(value-Math.Round((double)coordinate*10,MidpointRounding.AwayFromZero))>1)
                        throw new Exception("Character HUD coordinate did not follow live pose");
                }
            }
            VerifyPositionHud();
            exampleWorld.SetPaused(true);exampleWorld.SetPreviewFocus(true);
            for(int i=0;i<80;i++)exampleWorld.Step();
            if(Support()!=1)throw new Exception("Character lab HUD did not report support");
            VerifyPositionHud();
            var exampleId=new Scene3DObjectId(examplePlayer.Id);
            exampleWorld.SetMovementKey(0,true);exampleWorld.Step();
            if(!exampleWorld.TryReadScene3DBody(exampleId,out var smooth)||Vector3.Dot(smooth.Velocity,flatForward)<=0||Vector3.Dot(smooth.Velocity,flatForward)>.5f)
                throw new Exception("Character acceleration first fixed step");
            for(int i=0;i<30;i++)exampleWorld.Step();
            if(!exampleWorld.TryReadScene3DBody(exampleId,out smooth)||Vector3.Dot(smooth.Velocity,flatForward)<3.6f||Vector3.Dot(smooth.Velocity,flatForward)>4.05f||Math.Abs(Vector3.Dot(smooth.Velocity,flatRight))>.1f)
                throw new Exception("Character did not accelerate to walk speed");
            exampleWorld.SetMovementKey(0,false);exampleWorld.Step();
            if(!exampleWorld.TryReadScene3DBody(exampleId,out smooth)||Vector3.Dot(smooth.Velocity,flatForward)<=0||Vector3.Dot(smooth.Velocity,flatForward)>=3.9f)
                throw new Exception("Character braking first fixed step");
            for(int i=0;i<20;i++)exampleWorld.Step();
            if(!exampleWorld.TryReadScene3DBody(exampleId,out smooth)||new Vector2(smooth.Velocity.X,smooth.Velocity.Z).Length()>.05f)
                throw new Exception("Character did not brake to rest");
            exampleWorld.SetMovementKey(0,true);
            for(int i=0;i<5;i++)exampleWorld.Step();
            exampleWorld.SetPreviewFocus(false);exampleWorld.Step();
            if(!exampleWorld.TryReadScene3DBody(exampleId,out smooth)||new Vector2(smooth.Velocity.X,smooth.Velocity.Z).Length()>.05f)
                throw new Exception("Smooth character did not stop on focus loss");
            exampleWorld.SetPreviewFocus(true);
            exampleWorld.SetJumpKey(true);exampleWorld.SetJumpKey(false);
            for(int i=0;i<20&&Support()!=0;i++)exampleWorld.Step();
            if(Support()!=0)throw new Exception("Character lab HUD did not report jump");
            VerifyPositionHud();
            // Press while falling, slightly above the real ground probe; the next support consumes this press.
            bool buffered=false;
            for(int i=0;i<150;i++)
            {
                if(!exampleWorld.TryReadScene3DBody(exampleId,out var airborne))throw new Exception("Character body unavailable");
                var probe=new GroundProbe3DQuery(exampleId,.12f,.65f);
                if(!exampleWorld.TryQueryScene3DGround(in probe,out var support))throw new Exception("Character support unavailable");
                if(airborne.Velocity.Y<-.5f&&!support.HasHit&&airborne.Position.Y<1.38f)
                {
                    exampleWorld.SetJumpKey(true);exampleWorld.SetJumpKey(false);
                    if(!exampleWorld.TryReadScene3DCharacterJump(exampleId,out var queued)||!queued.PressQueued||
                        queued.BufferMs!=120||queued.CoyoteMs!=100)
                        throw new Exception("Jump diagnostic did not read queued press");
                    exampleWorld.Step();
                    if(!exampleWorld.TryReadScene3DCharacterJump(exampleId,out var pending)||pending.PressQueued||pending.BufferTicks<=0)
                        throw new Exception("Jump diagnostic did not read live buffer");
                    if(!exampleWorld.TryReadScene3DBody(exampleId,out airborne)||airborne.Velocity.Y>0)
                        throw new Exception("Buffered jump launched before support");
                    for(int j=0;j<10;j++)
                    {
                        exampleWorld.Step();
                        if(exampleWorld.TryReadScene3DBody(exampleId,out airborne)&&airborne.Velocity.Y>3)
                        {buffered=true;break;}
                    }
                    break;
                }
                exampleWorld.Step();
            }
            if(!buffered)throw new Exception("Buffered press did not launch after actual support");
            if(!exampleWorld.TryReadScene3DCharacterJump(exampleId,out var consumed)||consumed.BufferTicks!=0||consumed.CoyoteTicks!=0)
                throw new Exception("Jump diagnostic retained consumed input");
            for(int i=0;i<150&&Support()!=1;i++)exampleWorld.Step();
            if(Support()!=1)throw new Exception("Character lab HUD did not report landing");
            exampleWorld.SetJumpKey(true);exampleWorld.SetJumpKey(false);exampleWorld.SetPreviewFocus(false);
            if(!exampleWorld.TryReadScene3DCharacterJump(exampleId,out var cleared)||cleared.PressQueued||cleared.BufferTicks!=0||cleared.CoyoteTicks!=0)
                throw new Exception("Character jump diagnostic retained focus-lost state");
            if(exampleWorld.TryReadScene3DCharacterJump(new Scene3DObjectId(Guid.NewGuid()),out _))
                throw new Exception("Character jump diagnostic accepted an unknown UUID");
        }
        if(EngineRuntimeService.QueryNativeAbiMinor()>=25&&Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1")
        {
            // A real narrow elevated ledge, followed by a low floor, proves coyote time is not a fake ground hit.
            var ledge=new ScenePrimitive3D(Guid.NewGuid(),"Ledge",true,"cube",new(0,.5f,0),Vector3.Zero,new(2,1,2),0x445566);
            ledge=ledge with{Body=SceneBody3D.DefaultFor(ledge)};
            var lower=new ScenePrimitive3D(Guid.NewGuid(),"Lower floor",true,"cube",new(0,-2.5f,0),Vector3.Zero,new(16,1,16),0x445566);
            lower=lower with{Body=SceneBody3D.DefaultFor(lower)};
            var walker=examplePlayer with{Position=new(0,2.05f,0)};
            using var edgeWorld=new EngineRuntimeService(Path.GetDirectoryName(example.ProjectFilePath)!,[]);
            edgeWorld.ConfigureScene3D([walker,ledge,lower]);edgeWorld.SetPaused(true);edgeWorld.SetPreviewFocus(true);
            var walkerId=new Scene3DObjectId(walker.Id);
            var query=new GroundProbe3DQuery(walkerId,.12f,.65f);
            for(int i=0;i<60;i++)edgeWorld.Step();
            if(!edgeWorld.TryQueryScene3DGround(in query,out var ground)||!ground.HasHit)
                throw new Exception("Coyote lab did not settle on ledge");
            edgeWorld.SetMovementKey(3,true);
            bool left=false;
            for(int i=0;i<90;i++)
            {
                edgeWorld.Step();
                if(!edgeWorld.TryQueryScene3DGround(in query,out ground))throw new Exception("Coyote ground query unavailable");
                if(!ground.HasHit){left=true;break;}
            }
            if(!left)throw new Exception("Coyote lab did not leave ledge");
            if(!edgeWorld.TryReadScene3DCharacterJump(walkerId,out var edgeStatus)||edgeStatus.CoyoteTicks<=0||
                edgeWorld.TryReadScene3DCharacterJump(new Scene3DObjectId(ledge.Id),out _))
                throw new Exception("Coyote diagnostic or non-character filter");
            edgeWorld.SetMovementKey(3,false);
            edgeWorld.SetJumpKey(true);edgeWorld.SetJumpKey(false);edgeWorld.Step();
            if(!edgeWorld.TryReadScene3DBody(walkerId,out var jumped)||jumped.Velocity.Y<3.5f)
                throw new Exception("Coyote press did not launch after actual support loss");
        }
        var project=await _projectService.CreateAsync(root.FullName,"3D character");
        var baseline=await _projectService.LoadMainSceneAsync(project);
        var player=new ScenePrimitive3D(Guid.NewGuid(),"Персонаж",true,"cylinder",new(0,1.05f,0),Vector3.Zero,Vector3.One,0x77EEFF);
        var floor=new ScenePrimitive3D(Guid.NewGuid(),"Пол",true,"cube",new(0,-.5f,0),Vector3.Zero,new(16,1,16),0x445566);
        floor=floor with {Body=SceneBody3D.DefaultFor(floor)};
        var wall=new ScenePrimitive3D(Guid.NewGuid(),"Стена",true,"cube",new(2,1.5f,0),Vector3.Zero,new(.3f,3,10),0x778899);
        wall=wall with{Body=SceneBody3D.DefaultFor(wall)};
        var previousProject=_currentProject;var previousScene=_currentScene;
        _currentProject=project;_currentScene=ScenePrimitives3D.Write(baseline,[player,floor,wall]);
        try
        {
            OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(150);
            var modal=OwnedWindows.OfType<Scene3DWindow>().Single();
            T Control<T>(string name) where T:Control=>modal.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            void Click(string name)=>Control<Button>(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Click("Scene3DCharacterToggle");await Task.Delay(50);
            var canvas=Control<Scene3DCanvas>("Scene3DPreview");
            if(canvas.Items[0].Character!=SceneCharacter3D.Default||canvas.Items[0].Body is not{Shape:"capsule",Motion:"dynamic",RotationLocks:5})
                throw new Exception("Character preset did not create an upright physical capsule");
            Click("Scene3DUndo");await Task.Delay(50);
            if(canvas.Items[0]!=player)throw new Exception("Character preset undo");
            Click("Scene3DRedo");await Task.Delay(50);
            if(canvas.Items[0].Character!=SceneCharacter3D.Default)throw new Exception("Character preset redo");
            var walk=Control<TextBox>("Scene3DCharacterWalk");
            walk.Text="0";await Task.Delay(50);
            if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Invalid character speed accepted");
            walk.Text="4";await Task.Delay(50);
            var acceleration=Control<TextBox>("Scene3DCharacterAcceleration");
            acceleration.Text="101";await Task.Delay(50);
            if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Invalid acceleration accepted");
            acceleration.Text="24";await Task.Delay(50);
            if(canvas.Items[0].Character is not {Acceleration:24})throw new Exception("Acceleration draft field");
            var buffer=Control<TextBox>("Scene3DCharacterBuffer");
            var coyote=Control<TextBox>("Scene3DCharacterCoyote");
            buffer.Text="251";await Task.Delay(50);
            if(Control<Button>("Scene3DApply").IsEnabled)throw new Exception("Invalid jump buffer accepted");
            buffer.Text="120";coyote.Text="100";await Task.Delay(50);
            if(canvas.Items[0].Character is not {JumpBufferMs:120,CoyoteMs:100})throw new Exception("Jump grace draft fields");
            var cameraMode=Control<CheckBox>("Scene3DCharacterCameraRelative");
            cameraMode.IsChecked=true;await Task.Delay(50);
            if(canvas.Items[0].Character is not {CameraRelative:true})throw new Exception("Camera-relative draft");
            Click("Scene3DUndo");await Task.Delay(50);
            if(canvas.Items[0].Character is not {CameraRelative:false})throw new Exception("Camera-relative undo");
            Click("Scene3DRedo");await Task.Delay(50);
            if(canvas.Items[0].Character is not {CameraRelative:true})throw new Exception("Camera-relative redo");
            cameraMode.IsChecked=false;
            buffer.Text="0";coyote.Text="0";acceleration.Text="0";await Task.Delay(50);
            Click("Scene3DApply");await Task.Delay(80);
            var authored=ScenePrimitives3D.Read(_currentScene!);
            if(authored[0].Character!=SceneCharacter3D.Default||
                ((JsonElement)_currentScene!.Settings[ScenePrimitives3D.Key]!).GetProperty("version").GetInt32()!=8)
                throw new Exception("Character v8 authoring");
            var tracking=new SceneCamera3D(new(5,6,9),new(0,1,0),52,.1f,80,player.Id,HorizontalFollow:true,SmoothSeconds:.2f);
            _currentScene=SceneCamera3D.Write(_currentScene!,tracking);
            await _projectService.SaveSceneAsync(project,_currentScene!);
            if(!ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).SequenceEqual(authored))
                throw new Exception("Character v8 persistence");
            foreach(var bad in new[]{authored[0] with{Rotation=new(30,0,0)},
                authored[0] with{Body=authored[0].Body!.Value with{RotationLocks=1}},
                authored[0] with{Character=new SceneCharacter3D(4,16)}})
            {
                try{ScenePrimitives3D.Write(baseline,[bad]);throw new Exception("Invalid character accepted");}
                catch(InvalidDataException){}
            }
            using var runtime=new EngineRuntimeService(Path.GetDirectoryName(project.ProjectFilePath)!,[]);
            bool supported=EngineRuntimeService.QueryNativeAbiMinor()>=25&&Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
            try{runtime.ConfigureScene3D(authored);}
            catch(NotSupportedException) when(!supported)
            {if(runtime.NativeScene3DCount!=0)throw new Exception("Unavailable character published staged world");return;}
            if(!supported||!runtime.HasScene3DCharacter||!runtime.CanJump||!runtime.HasScene3DMovement)
                throw new Exception("Character capability");
            runtime.SetPreviewFocus(true);
            var id=new Scene3DObjectId(player.Id);
            for(int j=0;j<90;j++)runtime.Update(1.0/60);
            if(!runtime.TryReadScene3DBody(id,out var body)||Math.Abs(body.Position.Y-1)>.07f)
                throw new Exception("Character did not settle on actual ground");
            var origin=body.Position;
            runtime.SetMovementKey(3,true);runtime.SetMovementKey(0,true);
            runtime.Update(1.0/120);
            if(!runtime.TryReadScene3DBody(id,out body)||body.Position!=origin)
                throw new Exception("3D character moved on zero fixed steps");
            for(int j=0;j<12;j++)runtime.Update(1.0/60);
            if(!runtime.TryReadScene3DBody(id,out body)||body.Position.X<.25f||body.Position.Z>-.25f||
                new Vector2(body.Velocity.X,body.Velocity.Z).Length()>4.07f)
                throw new Exception("Character diagonal movement not normalized");
            runtime.SetPreviewFocus(false);runtime.Update(1.0/60);
            if(!runtime.TryReadScene3DBody(id,out body)||Math.Abs(body.Velocity.X)>.05f||Math.Abs(body.Velocity.Z)>.05f)
                throw new Exception("Character held keys survived focus loss");
            runtime.SetPreviewFocus(true);runtime.SetJumpKey(true);runtime.SetJumpKey(false);
            runtime.Update(1.0/240);
            runtime.Update(1.0/60);
            if(!runtime.TryReadScene3DBody(id,out body)||body.Velocity.Y<4||body.Position.Y<1.01f)
                throw new Exception("Character tapped jump did not launch");
            for(int j=0;j<9;j++)runtime.Update(1.0/60);
            runtime.SetJumpKey(true);runtime.SetJumpKey(false);
            if(!runtime.TryReadScene3DBody(id,out body))throw new Exception("Character body unavailable");
            float rising=body.Velocity.Y;runtime.Update(1.0/60);
            if(!runtime.TryReadScene3DBody(id,out body)||body.Velocity.Y>=rising)
                throw new Exception("Airborne double jump");
            for(int j=0;j<120;j++)runtime.Update(1.0/60);
            if(!runtime.TryReadScene3DBody(id,out body)||Math.Abs(body.Position.Y-1)>.07f)
                throw new Exception("Character did not land");
            runtime.SetMovementKey(3,true);
            for(int j=0;j<90;j++)runtime.Update(1.0/60);
            if(!runtime.TryReadScene3DBody(id,out body)||body.Position.X<1.1f||body.Position.X>1.45f)
                throw new Exception("Character failed physical wall collision");
            runtime.SetMovementKey(3,false);
            if(!ScenePrimitives3D.Read(_currentScene!).SequenceEqual(authored))throw new Exception("Live character changed source scene");
            runtime.Dispose(); // Native Engine allows one active session per process.
            // Preserve the v8 world-axis regression above, then test the v11 authored camera in both real visual entry points.
            authored[0]=authored[0] with{Character=SceneCharacter3D.Default with{CameraRelative=true}};
            _currentScene=ScenePrimitives3D.Write(_currentScene!,authored);
            await _projectService.SaveSceneAsync(project,_currentScene);
            var reloaded=await _projectService.LoadMainSceneAsync(project);
            if(((JsonElement)reloaded.Settings[ScenePrimitives3D.Key]!).GetProperty("version").GetInt32()!=11||
                !ScenePrimitives3D.Read(reloaded).SequenceEqual(authored))throw new Exception("Camera-relative persistence");
            // Both actual F5 and exported Game use the common input path and the serialized controller.
            string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            StartPreview(directory,_currentScene!.Entities,false,runtimeScene:_currentScene);
            try
            {
                await Task.Delay(150);
                var view=_runtimePreview!;var previewRuntime=_runtimeService!;
                previewRuntime.SetPreviewFocus(true);
                view.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=Avalonia.Input.PhysicalKey.D});
                for(int j=0;j<20;j++)previewRuntime.Update(1.0/60);
                view.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=Avalonia.Input.PhysicalKey.D});
                if(!previewRuntime.TryReadScene3DBody(id,out var actual)||actual.Position.X<.5f||actual.Position.Z>-.15f)
                    throw new Exception("F5 camera-relative character key path");
                var cameraCanvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
                var before=cameraCanvas.Camera!.Value;
                view.Render(previewRuntime.CaptureSnapshot());
                if(cameraCanvas.Camera!=before)throw new Exception("F5 manual redraw advanced camera");
                var mesh=cameraCanvas.PreparedMesh;
                view.Render(previewRuntime.CaptureSnapshot(),.2);
                var desired=tracking.FollowDisplacement(actual.Position-authored[0].Position);
                var liveCamera=cameraCanvas.Camera!.Value;
                if(Vector3.Distance(liveCamera.Eye,Vector3.Lerp(before.Eye,desired.Eye,.5f))>.0001f||
                    liveCamera.Eye.Y!=tracking.Eye.Y||!ReferenceEquals(mesh,cameraCanvas.PreparedMesh))
                    throw new Exception("F5 camera did not advance without a mesh change");
                view.Render(previewRuntime.CaptureSnapshot(),.2);
                if(Vector3.Distance(cameraCanvas.Camera!.Value.Eye,desired.Eye)>=Vector3.Distance(liveCamera.Eye,desired.Eye))
                    throw new Exception("F5 camera did not converge while target stationary");
                view.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Avalonia.Input.Key.F8});
                var toggle=view.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Name=="Physics3DContactToggle");
                var choice=view.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Physics3DContactBody");
                var jumpTiming=view.GetVisualDescendants().OfType<TextBlock>().Single(c=>c.Name=="Physics3DCharacterJumpResult");
                toggle.IsChecked=true;choice.SelectedItem=choice.Items.OfType<ComboBoxItem>().Single(i=>Equals(i.Tag,player.Id));
                view.Render(previewRuntime.CaptureSnapshot());
                if(!jumpTiming.IsVisible||jumpTiming.Text!=EditorLocalization.Format("Physics3DCharacterJumpTiming",0,0,0,0,EditorLocalization.Get("Physics3DCharacterJumpNotQueued")))
                    throw new Exception("F8 selected character timing");
                choice.SelectedItem=choice.Items.OfType<ComboBoxItem>().Single(i=>Equals(i.Tag,floor.Id));
                view.Render(previewRuntime.CaptureSnapshot());
                if(jumpTiming.IsVisible||jumpTiming.Text!="")throw new Exception("F8 stale non-character jump timing");
                view.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Avalonia.Input.Key.F8});
                previewRuntime.SetPreviewFocus(true);
                previewRuntime.SetJumpKey(true);previewRuntime.SetJumpKey(false);
                for(int j=0;j<20;j++)previewRuntime.Update(1.0/60);
                view.Render(previewRuntime.CaptureSnapshot());
                if(view.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Camera is not { } airborneCamera||
                    airborneCamera.Eye.Y!=tracking.Eye.Y||airborneCamera.Target.Y!=tracking.Target.Y)
                    throw new Exception("F5 camera changed height during jump");
            }
            finally{StopRuntime();}
            string fixture=Path.Combine(root.FullName,"character-runtime-fixture"),output=Path.Combine(root.FullName,"character-export");
            Directory.CreateDirectory(Path.Combine(fixture,"Engine"));Directory.CreateDirectory(Path.Combine(fixture,"Editor"));
            Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(fixture,"Project Forge.exe"),"fixture");
            File.WriteAllText(Path.Combine(fixture,"Engine","forge_abi.dll"),"fixture");
            File.WriteAllText(Path.Combine(fixture,"Engine","runtime-files.txt"),"");
            File.WriteAllText(Path.Combine(fixture,"jolt.txt"),"MIT test fixture");
            string exe=await ProjectService.ExportGameAsync(fixture,output,project,_currentScene!);
            var game=RuntimePreviewWindow.OpenGame(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),
                Path.Combine(root.FullName,"Character saves"));
            try
            {
                game.Show();
                if(game.GetVisualDescendants().OfType<TextBlock>().Any(c=>c.Name=="Physics3DCharacterJumpResult"))
                    throw new Exception("F8 jump timing leaked into standalone game");
                for(int j=0;j<80&&!game.GetVisualDescendants().OfType<Scene3DCanvas>().Any();j++)await Task.Delay(50);
                var gameCanvas=game.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
                game.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=Avalonia.Input.PhysicalKey.D});
                for(int j=0;j<40&&!gameCanvas.Items.Any(p=>p.Id==player.Id&&p.Position.X>.35f);j++)await Task.Delay(50);
                game.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=Avalonia.Input.PhysicalKey.D});
                if(!gameCanvas.Items.Any(p=>p.Id==player.Id&&p.Position.X>.35f&&p.Position.Z<-.1f&&p.Character is {CameraRelative:true}))
                    throw new Exception("Exported game character key path");
                var gamePlayer=gameCanvas.Items.Single(p=>p.Id==player.Id);
                var targetCamera=tracking.FollowDisplacement(gamePlayer.Position-authored[0].Position);
                if(gameCanvas.Camera is not { } actualCamera||actualCamera.Eye.X<=tracking.Eye.X||
                    actualCamera.Eye.X>targetCamera.Eye.X+.0001f||actualCamera.Eye.Y!=tracking.Eye.Y||actualCamera.Target.Y!=tracking.Target.Y)
                    throw new Exception("Exported game smooth horizontal follow camera");
            }
            finally{game.Close();}
        }
        finally
        {
            foreach(var window in OwnedWindows.OfType<Scene3DWindow>().ToArray())window.Close();
            _currentProject=previousProject;_currentScene=previousScene;
        }
    }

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
            var alias2D=ForgeSceneTransform2D.Write(new ForgeSceneEntity {Id=cube.Id,Name="2D alias",Enabled=true},
                new ForgeTransform2D(9,7,0,1,1));
            using var runtime=new EngineRuntimeService(directory,[sdkAnchor,alias2D]);
            var sdk=new NativeBehaviourProbe();
            runtime.AttachTrustedBehaviour(sdkAnchor.Id,sdk);
            var sdkWorld=sdk.WorldAccess;
            var sdkQuery=new Raycast3DQuery(new(0,8,0),new(0,-2,0));
            if(sdkWorld.TryRaycast3D(sdkQuery,out var absent3D)||absent3D!=default)
                throw new Exception("SDK 3D query without scene world");
            var overlapQuery=new SphereOverlap3DQuery(new(0,2,0),3);
            var overlapSentinel=new Scene3DObjectId(Guid.NewGuid());
            var overlapOutput=new Scene3DObjectId[]{overlapSentinel,overlapSentinel,overlapSentinel};
            if(sdkWorld.TryOverlapSphere3D(overlapQuery,overlapOutput,out int overlapCount)||overlapCount!=0||
                overlapOutput[0]!=overlapSentinel)throw new Exception("SDK overlap before world");
            var body3D=new Scene3DObjectId(cube.Id);
            var supportQuery=new GroundProbe3DQuery(body3D,.15f,.5f,Raycast3DMask.Static);
            if(sdkWorld.TryProbeGround3D(supportQuery,out var support)||support!=default)
                throw new Exception("SDK ground query before 3D world");
            var contactOutput=new Scene3DObjectId[]{overlapSentinel,overlapSentinel};
            if(sdkWorld.TryGetLastStepContacts3D(body3D,contactOutput,out int contactCount)||contactCount!=0||contactOutput[0]!=overlapSentinel)
                throw new Exception("SDK contacts before 3D world");
            if(sdkWorld.TryGetPhysicsBody3D(body3D,out var missingBody)||missingBody!=default||
                sdkWorld.TrySetPhysicsVelocity3D(body3D,Vector3.One))throw new Exception("SDK body without scene world");
            bool expected=Environment.GetEnvironmentVariable("FORGE_TEST_JOLT")=="1";
            try {runtime.ConfigureScene3D(ScenePrimitives3D.Read(_currentScene!));}
            catch(NotSupportedException) when(!expected)
            {
                if(runtime.NativeScene3DCount!=0||sdkWorld.TryRaycast3D(sdkQuery,out absent3D)||absent3D!=default||
                    sdkWorld.TryGetPhysicsBody3D(body3D,out missingBody)||missingBody!=default||
                    sdkWorld.TryApplyPhysicsImpulse3D(body3D,Vector3.One)||
                    sdkWorld.TryOverlapSphere3D(overlapQuery,overlapOutput,out overlapCount)||overlapCount!=0||overlapOutput[0]!=overlapSentinel)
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
            bool overlapSupported=EngineRuntimeService.QueryNativeAbiMinor()>=20;
            if(System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiPhysics3DSphereQuery>()!=32||
                sdkWorld.TryOverlapSphere3D(overlapQuery,overlapOutput,out overlapCount)!=overlapSupported)
                throw new Exception("ABI 1.20 sphere layout/capability");
            if(overlapSupported)
            {
                if(overlapCount!=2||!overlapOutput.Take(2).Select(v=>v.Value).ToHashSet().SetEquals([cube.Id,floor.Id])||
                    overlapOutput[2]!=overlapSentinel)throw new Exception("SDK sphere live identities");
                var snapshot=overlapOutput.ToArray();
                if(sdkWorld.TryOverlapSphere3D(overlapQuery,overlapOutput.AsSpan(0,1),out overlapCount)||overlapCount!=2||
                    !overlapOutput.SequenceEqual(snapshot)||
                    sdkWorld.TryOverlapSphere3D(overlapQuery with{Ignore=new Scene3DObjectId(disabled.Id)},overlapOutput,out overlapCount)||
                    overlapCount!=0||!overlapOutput.SequenceEqual(snapshot)||
                    sdkWorld.TryOverlapSphere3D(overlapQuery with{Ignore=new Scene3DObjectId(sdkAnchor.Id)},overlapOutput,out overlapCount)||
                    overlapCount!=0||!sdkWorld.TryOverlapSphere3D(overlapQuery with{Mask=Raycast3DMask.Dynamic},overlapOutput,out overlapCount)||
                    overlapCount!=1||overlapOutput[0]!=body3D||
                    !sdkWorld.TryOverlapSphere3D(overlapQuery with{Ignore=body3D},overlapOutput,out overlapCount)||
                    overlapCount!=1||overlapOutput[0].Value!=floor.Id||
                    !sdkWorld.TryOverlapSphere3D(overlapQuery with{Center=new(30,2,0)},overlapOutput,out overlapCount)||overlapCount!=0)
                    throw new Exception("SDK sphere count, ignored/mask/invalid/miss");
            }
            // The SDK exposes actual solver state and native commands, not the authoring mirror.
            runtime.SetPaused(true);
            var floor3D=new Scene3DObjectId(floor.Id);
            bool groundSupported=EngineRuntimeService.QueryNativeAbiMinor()>=25;
            if(System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiPhysics3DGroundQuery>()!=24||
                System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiPhysics3DGroundHit>()!=48||
                sdkWorld.TryProbeGround3D(supportQuery,out support)!=groundSupported||support!=default||
                sdkWorld.TryProbeGround3D(supportQuery with{Distance=0},out support)||support!=default||
                sdkWorld.TryProbeGround3D(supportQuery with{Source=new(disabled.Id)},out support)||support!=default||
                sdkWorld.TryProbeGround3D(supportQuery with{Source=new(sdkAnchor.Id)},out support)||support!=default)
                throw new Exception("SDK ground query capability/airborne/invalid/disabled/2D source");
            bool contactsSupported=EngineRuntimeService.QueryNativeAbiMinor()>=21;
            if(sdkWorld.TryGetLastStepContacts3D(body3D,contactOutput,out contactCount)!=contactsSupported||
                contactCount!=0||contactOutput[0]!=overlapSentinel||
                sdkWorld.TryGetLastStepContacts3D(new(disabled.Id),contactOutput,out contactCount)||contactCount!=0||
                sdkWorld.TryGetLastStepContacts3D(new(sdkAnchor.Id),contactOutput,out contactCount)||contactCount!=0)
                throw new Exception("SDK contacts capability/initial/disabled/2D source");
            if(!sdkWorld.TryGetPhysicsBody3D(body3D,out var liveBody)||liveBody.Motion!=PhysicsBody3DMotion.Dynamic||
                liveBody.Position!=cube.Position||liveBody.Velocity!=Vector3.Zero||liveBody.Orientation!=Quaternion.Identity||
                !sdkWorld.TryGetPhysicsBody3D(floor3D,out var liveFloor)||liveFloor.Motion!=PhysicsBody3DMotion.Static||
                sdkWorld.TrySetPhysicsVelocity3D(floor3D,Vector3.One)||sdkWorld.TryApplyPhysicsImpulse3D(new(disabled.Id),Vector3.One)||
                sdkWorld.TryGetPhysicsBody3D(new(sdkAnchor.Id),out missingBody)||missingBody!=default||
                sdkWorld.TrySetPhysicsVelocity3D(body3D,new(float.NaN,0,0))||
                !sdkWorld.TrySetPhysicsVelocity3D(body3D,new(2,0,0))||
                !sdkWorld.TryGetPhysicsBody3D(body3D,out liveBody)||liveBody.Velocity!=new Vector3(2,0,0)||
                !sdkWorld.TryApplyPhysicsImpulse3D(body3D,new(10,0,0))||
                !sdkWorld.TryGetPhysicsBody3D(body3D,out liveBody)||liveBody.Velocity.X<=2||
                !sdkWorld.TrySetPhysicsVelocity3D(body3D,Vector3.Zero))
                throw new Exception("Live SDK 3D linear commands/readback or target rejection");
            bool angularSupported=EngineRuntimeService.QueryNativeAbiMinor()>=18;
            if(sdkWorld.TrySetPhysicsAngularVelocity3D(body3D,new(0,0,2))!=angularSupported)
                throw new Exception("SDK 3D angular capability");
            if(angularSupported && (!sdkWorld.TryGetPhysicsBody3D(body3D,out liveBody)||liveBody.AngularVelocity.Z!=2||
                !sdkWorld.TryApplyPhysicsAngularImpulse3D(body3D,new(0,0,10))||
                !sdkWorld.TryGetPhysicsBody3D(body3D,out liveBody)||liveBody.AngularVelocity.Z<=2||
                !sdkWorld.TrySetPhysicsAngularVelocity3D(body3D,Vector3.Zero)))
                throw new Exception("Live SDK 3D angular commands/readback");
            if(!sdkWorld.TryGetPhysicsBody3D(body3D,out liveBody)||liveBody.Position!=cube.Position||
                liveBody.Velocity!=Vector3.Zero||liveBody.AngularVelocity!=Vector3.Zero||
                ScenePrimitives3D.Read(_currentScene!).Single(p=>p.Id==cube.Id).Body!.Value.Velocity!=Vector3.Zero||
                !sdkWorld.TryGetEntity(new EntityId(cube.Id),out var sameId2D)||
                !sameId2D.TryGet<Transform2D>(out var unchanged2D)||unchanged2D.X!=9||unchanged2D.Y!=7)
                throw new Exception("SDK 3D command changed source or advanced simulation");
            runtime.SetPaused(true); runtime.Step();
            var step=runtime.CaptureScene3D().Single(p=>p.Id==cube.Id);
            if(!(step.Position.Y<4 && step.Position.Y>3.9f))throw new Exception("Physics3D paused step");
            if(!sdkWorld.TryGetPhysicsBody3D(body3D,out liveBody)||Vector3.Distance(liveBody.Position,step.Position)>.001f||
                liveBody.Velocity.Y>=0)throw new Exception("SDK body snapshot after fixed step");
            if(segmentSupported && (!runtime.TryQueryScene3DSegment(from,to,3,null,out var movedSegment) ||
                movedSegment.Entity!=cube.Id || Math.Abs(movedSegment.Point.Y-(step.Position.Y+.6f))>.005f))
                throw new Exception("Physics3D segment query used stale geometry after fixed step");
            if(segmentSupported && (!sdkWorld.TryRaycast3D(sdkQuery,out var sdkMoved) ||
                sdkMoved.Object.Value!=cube.Id || Math.Abs(sdkMoved.Point.Y-step.Position.Y-.6f)>.005f))
                throw new Exception("SDK 3D query did not observe fixed step");
            runtime.SetPaused(false);
            bool contactsSeen=false;
            for(int i=0;i<180;i++)
            {
                runtime.Update(1.0/60);
                if(!contactsSupported||contactsSeen)continue;
                if(!sdkWorld.TryGetLastStepContacts3D(body3D,contactOutput,out contactCount))
                    throw new Exception("Live 3D contact query failed");
                if(contactCount==0)continue;
                if(contactCount!=1||contactOutput[0]!=floor3D||contactOutput[1]!=overlapSentinel||
                    sdkWorld.TryGetLastStepContacts3D(body3D,Span<Scene3DObjectId>.Empty,out contactCount)||contactCount!=1||
                    !sdkWorld.TryGetLastStepContacts3D(floor3D,contactOutput,out contactCount)||contactCount!=1||
                    contactOutput[0]!=body3D||contactOutput[1]!=overlapSentinel)
                    throw new Exception("Live 3D contact count/atomic output/symmetry");
                contactsSeen=true;
            }
            if(contactsSupported&&!contactsSeen)throw new Exception("No real Jolt contact observed in drop");
            var landed=runtime.CaptureScene3D().Single(p=>p.Id==cube.Id);
            if(Math.Abs(landed.Position.Y-.6f)>.05f || landed.Scale!=Vector3.One)
                throw new Exception("Physics3D sphere did not land on the cube floor");
            if(overlapSupported && (!sdkWorld.TryOverlapSphere3D(new(new(0,4,0),.1f,Raycast3DMask.Dynamic),overlapOutput,out overlapCount)||
                overlapCount!=0||!sdkWorld.TryOverlapSphere3D(new(landed.Position,.1f,Raycast3DMask.Dynamic),overlapOutput,out overlapCount)||
                overlapCount!=1||overlapOutput[0]!=body3D))throw new Exception("SDK sphere did not observe live moved geometry");
            if(groundSupported&&(!sdkWorld.TryProbeGround3D(supportQuery,out support)||!support.HasHit||
                support.Object!=floor3D||support.Normal.Y<.99f||Math.Abs(support.Point.Y)>.005f||
                !sdkWorld.TryProbeGround3D(supportQuery with{Mask=Raycast3DMask.Dynamic},out support)||support!=default))
                throw new Exception("SDK ground probe did not see live resting sphere or apply mask");
            runtime.ConfigureScene3D([]);
            if(runtime.NativeScene3DCount!=0||sdkWorld.TryRaycast3D(sdkQuery,out absent3D)||absent3D!=default||
                sdkWorld.TryGetPhysicsBody3D(body3D,out missingBody)||missingBody!=default||sdkWorld.TrySetPhysicsVelocity3D(body3D,Vector3.One)||
                sdkWorld.TryOverlapSphere3D(overlapQuery,overlapOutput,out overlapCount)||overlapCount!=0||
                sdkWorld.TryGetLastStepContacts3D(body3D,contactOutput,out contactCount)||contactCount!=0||
                sdkWorld.TryProbeGround3D(supportQuery,out support)||support!=default)
                throw new Exception("Physics3D world did not clear");
            runtime.Dispose();
            if(sdkWorld.TryRaycast3D(sdkQuery,out absent3D)||absent3D!=default||
                sdkWorld.TryGetPhysicsBody3D(body3D,out missingBody)||missingBody!=default||sdkWorld.TryApplyPhysicsAngularImpulse3D(body3D,Vector3.One)||
                sdkWorld.TryOverlapSphere3D(overlapQuery,overlapOutput,out overlapCount)||overlapCount!=0||
                sdkWorld.TryGetLastStepContacts3D(body3D,contactOutput,out contactCount)||contactCount!=0||
                sdkWorld.TryProbeGround3D(supportQuery,out support)||support!=default)
                throw new Exception("Disposed SDK 3D world");
            await VerifyContactInspectorAsync(directory,_currentScene!,floor.Id,cube.Id,contactsSupported);
            await VerifyContactGraphAsync(project,_currentScene!,floor.Id,cube.Id,contactsSupported);
            await VerifyGroundGraphAsync(project,_currentScene!,cube.Id,groundSupported);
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
                if(game.GetVisualDescendants().OfType<Control>().Any(c=>c.Name=="Physics3DContactPanel"))
                    throw new Exception("Contact diagnostics leaked into standalone game");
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

    /// <summary>Author, copy, inspect and execute a last-step contact branch with real Jolt and legacy diagnostics.</summary>
    private async Task VerifyContactGraphAsync(ForgeProjectManifest project,ForgeSceneManifest scene,Guid floor,Guid cube,bool supported)
    {
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create("Контакты 3D",[],sceneObjects3D:ProjectService.GraphObjects3D(scene),
            physicalBodies3D:ProjectService.GraphPhysicalBodies3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var yes=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        var branch=draft.AddNode(GraphNodeTypes.BranchLastContact3D,260,200);
        var no=draft.AddNode(GraphNodeTypes.Message,520,260);var timer=draft.AddNode(GraphNodeTypes.Timer,40,220);
        draft.SetProperties(branch,"",cube,0,otherEntity:floor);
        draft.SetProperties(yes,"Контакт есть",null,0);draft.SetProperties(no,"Нет контакта",null,0);
        draft.SetProperties(timer,"",null,1,repeat:true);
        draft.Disconnect(start,"out");draft.Connect(start,"out",branch);draft.Connect(timer,"out",branch);
        draft.Connect(branch,"true",yes);draft.Connect(branch,"false",no);draft.Connect(no,"out",end);
        var saved=draft.Document;
        try{draft.SetProperties(branch,"",cube,0,otherEntity:cube);throw new Exception("Self contact accepted");}
        catch(InvalidOperationException e) when(e.Message==EditorLocalization.Get("GraphContact3DInvalid")){}
        if(!ReferenceEquals(saved,draft.Document))throw new Exception("Invalid contact draft mutated");
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,saved,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Contact graph source");
        if(!ProjectService.GraphContactReferences3D(source.Document).SetEquals([floor,cube]))throw new Exception("Contact graph references");
        var dialog=new GraphEditorWindow(project,scene,source);var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText").Text=branch.ToString("D");
            await Task.Delay(45);dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphFindGo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            var first=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Contact3DFromInput");
            var second=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Contact3DToInput");
            if(first.Items.Count!=2||second.Items.Count!=1||!first.SelectedItem!.ToString()!.Contains("Падающий куб")||
                !second.SelectedItem!.ToString()!.Contains("Пол"))throw new Exception("Contact graph inspector body restriction");
        }
        finally{dialog.Close(false);await opened;}
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия контактов");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Contact graph copy");
        if(!ProjectService.GraphContactReferences3D(copied.Document).SetEquals(ProjectService.GraphPhysicalBodies3D(copy)))
            throw new Exception("Contact graph copy UUID references");
        using var world=EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!,scene.Entities,null,100,"WASD",
            graph:asset.Compiled,scene3D:ScenePrimitives3D.Read(scene));
        if(!supported)
        {if(world.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS")!=true)throw new Exception("Old ABI contact graph did not diagnose");return;}
        if(world.LogicStatus!="Нет контакта")throw new Exception("Initial last-contact graph false branch");
        world.SetPaused(true);bool hit=false;
        for(int i=0;i<150&&!hit;i++){world.Step();hit=world.LogicStatus=="Контакт есть";}
        if(!hit)throw new Exception("Last-contact graph real Jolt true branch");
    }

    /// <summary>Exercise the persisted support condition with the real live collider, including unavailable ABI.</summary>
    private async Task VerifyGroundGraphAsync(ForgeProjectManifest project,ForgeSceneManifest scene,Guid cube,bool supported)
    {
        var draft=SceneGraphDraft.Create("Опора 3D",[],sceneObjects3D:ProjectService.GraphObjects3D(scene),
            physicalBodies3D:ProjectService.GraphPhysicalBodies3D(scene));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var yes=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        var branch=draft.AddNode(GraphNodeTypes.BranchGround3D,260,200);
        var no=draft.AddNode(GraphNodeTypes.Message,520,260);var timer=draft.AddNode(GraphNodeTypes.Timer,40,220);
        draft.SetProperties(branch,"",cube,1,secondaryValue:120,tertiaryValue:65);
        draft.SetProperties(yes,"Есть опора",null,0);draft.SetProperties(no,"Нет опоры",null,0);
        draft.SetProperties(timer,"",null,1,repeat:true);
        draft.Disconnect(start,"out");draft.Connect(start,"out",branch);draft.Connect(timer,"out",branch);
        draft.Connect(branch,"true",yes);draft.Connect(branch,"false",no);draft.Connect(no,"out",end);
        var saved=draft.Document;
        try{draft.SetProperties(branch,"",cube,1,secondaryValue:4,tertiaryValue:65);throw new Exception("Invalid support accepted");}
        catch(InvalidOperationException e) when(e.Message==EditorLocalization.Get("GraphGround3DInvalid")){}
        if(!ReferenceEquals(saved,draft.Document)||!ProjectService.GraphContactReferences3D(saved).SetEquals([cube])||
            !ProjectService.GraphReferences3D(saved).SetEquals([cube]))throw new Exception("Ground graph reference/invalid mutation");
        var prior=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        var asset=await ProjectService.SaveSceneGraphAsync(project,scene,saved,prior?.Digest);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Ground graph source");
        var dialog=new GraphEditorWindow(project,scene,source);var opened=dialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="FindGraphNodeText").Text=branch.ToString("D");
            await Task.Delay(45);dialog.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphFindGo")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            var bodies=dialog.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="Ground3DSourceInput");
            if(bodies.Items.Count!=2||!bodies.SelectedItem!.ToString()!.Contains("Падающий куб")||
                dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="Ground3DDistanceInput").Text!="120"||
                dialog.GetVisualDescendants().OfType<TextBox>().Single(b=>b.Name=="Ground3DNormalInput").Text!="65")
                throw new Exception("Ground graph inspector values");
        }
        finally{dialog.Close(false);await opened;}
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия опоры");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Ground graph copy");
        var copiedId=ScenePrimitives3D.Read(copy).Single(p=>p.Enabled&&p.Name=="Падающий куб").Id;
        if(copiedId==cube||!ProjectService.GraphContactReferences3D(copied.Document).SetEquals([copiedId]))
            throw new Exception("Ground graph copy UUID");
        using var world=EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!,scene.Entities,null,100,"WASD",
            graph:asset.Compiled,scene3D:ScenePrimitives3D.Read(scene));
        if(!supported)
        {if(world.InspectLogic()?.Error?.Contains("GRAPH_PHYSICS")!=true)throw new Exception("Unavailable ground graph did not diagnose");return;}
        if(world.LogicStatus!="Нет опоры")throw new Exception("Initial ground graph false branch");
        world.SetPaused(true);bool hit=false;
        for(int i=0;i<150&&!hit;i++){world.Step();hit=world.LogicStatus=="Есть опора";}
        if(!hit)throw new Exception("Ground graph real Jolt true branch");
        var live=(IGraphGround3DReader)world;
        if(!live.TryReadGround3D(new GraphGround3DQuery(cube,120,65,2),out var dynamicSupport)||dynamicSupport)
            throw new Exception("Ground graph dynamic-only filter");
    }

    /// <summary>Exercise the editor-only contact picker and real paused Jolt output, including old ABI and reset.</summary>
    private async Task VerifyContactInspectorAsync(string directory,ForgeSceneManifest scene,Guid floor,Guid cube,bool supported)
    {
        using var world=new EngineRuntimeService(directory,scene.Entities);
        var preview=new RuntimePreviewWindow(directory,world,SceneCamera.Default);
        try
        {
            preview.SetScene3D(scene);preview.Show();world.SetPaused(true);
            preview.Render(world.CaptureSnapshot());
            preview.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Avalonia.Input.Key.F8});
            T Find<T>(string name) where T:Control=>preview.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            var toggle=Find<CheckBox>("Physics3DContactToggle");var body=Find<ComboBox>("Physics3DContactBody");
            var mode=Find<ComboBox>("Physics3DContactMode");
            var result=Find<TextBlock>("Physics3DContactResult");var groundResult=Find<TextBlock>("Physics3DGroundResult");var panel=Find<StackPanel>("Physics3DContactPanel");
            var canvas=preview.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
            toggle.IsChecked=true;await Task.Delay(50);
            if(!panel.IsVisible||body.Items.Count!=2||mode.Items.Count!=7||mode.SelectedIndex!=0)throw new Exception("Contact inspector enabled bodies only");
            body.SelectedItem=body.Items.OfType<ComboBoxItem>().Single(item=>Equals(item.Tag,cube));
            await Task.Delay(50);
            bool groundSupported=EngineRuntimeService.QueryNativeAbiMinor()>=25;
            if(groundResult.Text!=EditorLocalization.Get(groundSupported?"Physics3DGroundEmpty":"Physics3DGroundUnavailable")||canvas.GroundProbe.HasValue)
                throw new Exception("Initial support diagnostics");
            if(!supported)
            {
                if(result.Text!=EditorLocalization.Get("Physics3DContactUnavailable")||canvas.ContactProbe.HasValue)
                    throw new Exception("Old ABI contact diagnostics falsely reported a miss");
            }
            else
            {
                if(result.Text!=EditorLocalization.Get("Physics3DContactEmpty")||canvas.ContactProbe is not {Hits.Length:0} initial||initial.Source!=cube)
                    throw new Exception("Initial contact diagnostics");
                bool hit=false;
                for(int i=0;i<150&&!hit;i++)
                {
                    world.Step();
                    if(!world.TryQueryScene3DLastStepContacts(new Scene3DObjectId(cube),out var contacts))
                        throw new Exception("Contact inspector solver unavailable");
                    hit=contacts.Any(p=>p.Value==floor);
                }
                if(!hit)throw new Exception("No real contact for F8 inspection");
                preview.Render(world.CaptureSnapshot());
                var expectedName=ScenePrimitives3D.Read(scene).Single(p=>p.Id==floor).Name;
                Paint(canvas);
                if(canvas.ContactProbe is not { } sample||sample.Source!=cube||!sample.Hits.SequenceEqual([floor])||
                    canvas.VisibleContactSegments==0||!(result.Text??"").Contains(expectedName)||
                    !Equals((body.SelectedItem as ComboBoxItem)?.Tag,cube))
                    throw new Exception("Contact inspector live names, wire or selection");
                if(groundSupported&&(canvas.GroundProbe is not {HasHit:true} ground||ground.Object.Value!=floor||
                    canvas.VisibleGroundSegments==0||!(groundResult.Text??"").Contains(expectedName)))
                    throw new Exception("Support diagnostic did not show actual point and counterpart");
                body.SelectedItem=body.Items.OfType<ComboBoxItem>().Single(item=>Equals(item.Tag,floor));
                await Task.Delay(30);
                if(canvas.ContactProbe is not { } reversed||reversed.Source!=floor||!reversed.Hits.SequenceEqual([cube]))
                    throw new Exception("Contact inspector counterpart selection");
                if(EngineRuntimeService.QueryNativeAbiMinor()>=26)
                {
                    body.SelectedItem=body.Items.OfType<ComboBoxItem>().Single(item=>Equals(item.Tag,cube));
                    mode.SelectedIndex=2;
                    if(canvas.ContactProbe is not {Mode:2} began||!began.Hits.SequenceEqual([floor]))
                        throw new Exception("Persistent F8 begin snapshot");
                    mode.SelectedIndex=1;
                    for(int i=0;i<360;i++)world.Step();
                    preview.Render(world.CaptureSnapshot());Paint(canvas);
                    if(canvas.ContactProbe is not {Mode:1} active||!active.Hits.SequenceEqual([floor])||canvas.VisibleContactSegments==0||
                        !(result.Text??"").Contains(expectedName)||mode.SelectedIndex!=1)
                        throw new Exception("Persistent F8 lost sleeping pair");
                    mode.SelectedIndex=0;
                    if(canvas.ContactProbe is not {Mode:0,Hits.Length:0})throw new Exception("Raw F8 no longer distinguishes sleep");
                    mode.SelectedIndex=2;
                    if(canvas.ContactProbe is not {Mode:2,Hits.Length:0})throw new Exception("Persistent F8 repeated begin during sleep");
                    mode.SelectedIndex=3;
                    if(!world.TryWriteScene3DBody(new Scene3DObjectId(cube),ProjectForge.ManagedRuntime.ScenePhysics3DCommandKind.Velocity,new(0,8,0)))
                        throw new Exception("Persistent F8 wake failed");
                    bool ended=false;
                    for(int i=0;i<12&&!ended;i++)
                    {
                        world.Step();preview.Render(world.CaptureSnapshot());
                        ended=canvas.ContactProbe is {Mode:3} exited&&exited.Hits.SequenceEqual([floor]);
                    }
                    if(!ended)throw new Exception("Persistent F8 did not show real exit");
                    world.Step();preview.Render(world.CaptureSnapshot());
                    if(canvas.ContactProbe is not {Mode:3,Hits.Length:0})throw new Exception("Persistent F8 stale exit");
                }
            }
            if(EngineRuntimeService.QueryNativeAbiMinor()<26)
            {
                mode.SelectedIndex=1;
                if(result.Text!=EditorLocalization.Get("Physics3DPersistentContactUnavailable")||canvas.ContactProbe.HasValue)
                    throw new Exception("Old ABI persistent diagnostics falsely reported a miss");
            }
            preview.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Avalonia.Input.Key.F8});
            Paint(canvas);
            if(panel.IsVisible||canvas.ContactProbe.HasValue||canvas.VisibleContactSegments!=0||result.Text!=""||canvas.GroundProbe.HasValue||canvas.VisibleGroundSegments!=0||groundResult.Text!="")
                throw new Exception("Contact inspector hidden stale result");
            preview.RaiseEvent(new Avalonia.Input.KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Avalonia.Input.Key.F8});
            preview.SetScene3D(scene);preview.Render(world.CaptureSnapshot());
            if(toggle.IsChecked==true||mode.SelectedIndex!=0||result.Text!=""||groundResult.Text!=""||preview.GetVisualDescendants().OfType<Scene3DCanvas>().Single().ContactProbe.HasValue)
                throw new Exception("Contact inspector scene reset");
        }
        finally{preview.Close();}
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
