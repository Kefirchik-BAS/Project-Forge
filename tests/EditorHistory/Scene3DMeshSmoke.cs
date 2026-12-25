using System.Numerics;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise bounded OBJ decoding, non-overwriting asset imports, editor history and game/export linkage.</summary>
    private async Task VerifyObjMeshAsync(DirectoryInfo root)
    {
        const string quad="mtllib ../../not-read.mtl\nv -1 0 -1\nv 1 0 -1\nv 1 0 1\nv -1 0 1\nf -4/1 -3/2 -2/3 -1/4\n";
        const string triangle="v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 3\n";
        if(ProjectMeshAssets.Parse(Encoding.UTF8.GetBytes(quad)).Length!=2 ||
            ProjectMeshAssets.Parse(Encoding.UTF8.GetBytes(triangle)).Length!=1)
            throw new Exception("OBJ polygon triangulation and relative vertex indices");
        foreach(var bad in new[]{"v NaN 0 0\nf 1 1 1", "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 2 99", "v 0 0 0\nv 1 0 0\nv 0 1 0\nf 1 1 2",
            "v 0 0 0\nv 2 0 0\nv 1 .1 0\nv 0 2 0\nf 1 2 3 4","v 0 0 0\nf 1 1 1 1 1"})
        {
            try{ProjectMeshAssets.Parse(Encoding.UTF8.GetBytes(bad));throw new Exception("Malformed OBJ accepted");}
            catch(InvalidDataException){}
        }
        foreach(var bad in new[]{"Assets/Meshes/../evil.obj","Assets/Meshes/sub/a.obj","Assets/Meshes/CON.obj","Assets/Meshes/a.png","Assets/Meshes/../a.obj"})
            if(ProjectMeshAssets.IsPath(bad))throw new Exception("Unsafe OBJ path accepted");
        var project=await _projectService.CreateAsync(root.FullName,"OBJ mesh smoke");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string source=Path.Combine(root.FullName,"Модель.obj"),otherDirectory=Path.Combine(root.FullName,"MeshOther");
        Directory.CreateDirectory(otherDirectory);
        string other=Path.Combine(otherDirectory,"Модель.obj");File.WriteAllText(source,quad);File.WriteAllText(other,triangle);
        var first=ProjectMeshAssets.Import(directory,source);
        var second=ProjectMeshAssets.Import(directory,other);
        if(first.Path==second.Path||first.Triangles.Length!=2||second.Triangles.Length!=1||
            File.ReadAllText(Path.Combine(directory,first.Path))!=quad||File.ReadAllText(source)!=quad)
            throw new Exception("OBJ import collision or overwrote original");
        var reused=ProjectMeshAssets.Import(directory,Path.Combine(directory,first.Path));
        if(reused.Path!=first.Path)throw new Exception("Existing local mesh must be reused");
        string meshDirectory=Path.Combine(directory,"Assets","Meshes");
        File.WriteAllText(Path.Combine(meshDirectory,"broken.obj"),"not a mesh");
        File.WriteAllText(Path.Combine(meshDirectory,"ignored.txt"),"not OBJ");
        Directory.CreateDirectory(Path.Combine(meshDirectory,"nested.obj"));
        if(!ProjectMeshAssets.ListCatalog(directory).ToHashSet().SetEquals([first.Path,second.Path,ProjectMeshAssets.Prefix+"broken.obj"]))
            throw new Exception("OBJ catalog direct portable resource listing");
        var baseline=await _projectService.LoadMainSceneAsync(project);
        var oldProject=_currentProject;var oldScene=_currentScene;
        _currentProject=project;_currentScene=baseline;
        OnScene3DClick(this,new RoutedEventArgs());await Task.Delay(150);
        var dialog=OwnedWindows.OfType<Scene3DWindow>().Single();
        T Find<T>(string name) where T:Control=>dialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        Find<Button>("Scene3DMeshLibrary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
        var catalog=dialog.OwnedWindows.OfType<SceneMeshLibraryWindow>().Single();
        T Item<T>(string name) where T:Control=>catalog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        var search=Item<TextBox>("MeshLibrarySearch");var list=Item<ListBox>("MeshLibraryList");
        var insert=Item<Button>("MeshLibraryInsert");var assetPreview=Item<Scene3DCanvas>("MeshLibraryPreview");
        search.Text="broken";await Task.Delay(50);
        if(list.Items.Count!=1||insert.IsEnabled||assetPreview.Items.Length!=0)throw new Exception("Malformed OBJ catalog selection");
        search.Text=Path.GetFileName(first.Path);await Task.Delay(50);
        if(list.Items.Count!=1||!insert.IsEnabled||assetPreview.Items.Single().AssetPath!=first.Path||
            assetPreview.Assets?[first.Path].Length!=2)throw new Exception("OBJ library preview");
        insert.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(90);
        var preview=Find<Scene3DCanvas>("Scene3DPreview");
        if(preview.Items.Length!=1||preview.Items[0].AssetPath!=first.Path)throw new Exception("Existing OBJ insertion");
        var instanceId=preview.Items[0].Id;
        Find<Button>("Scene3DUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(40);
        if(preview.Items.Length!=0||File.ReadAllText(Path.Combine(directory,first.Path))!=quad)throw new Exception("OBJ reuse undo deleted asset");
        Find<Button>("Scene3DRedo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(40);
        if(preview.Items.Single().Id!=instanceId||ProjectMeshAssets.ListCatalog(directory).Length!=3)
            throw new Exception("OBJ reuse redo changed asset count/instance identity");
        if(preview.Items is not [{Kind:"obj"}]||preview.Assets?[first.Path].Length!=2)
            throw new Exception("Imported OBJ unavailable in authoring viewport");
        dialog.SelectAt(new Point(2,2));
        if(Find<ListBox>("Scene3DObjects").SelectedIndex!=-1)throw new Exception("OBJ blank viewport selection");
        dialog.SelectAt(new Point(preview.Bounds.Width/2,preview.Bounds.Height/2));
        if(Find<ListBox>("Scene3DObjects").SelectedIndex!=0||preview.Selected!=preview.Items[0].Id)
            throw new Exception("OBJ surface picking");
        Find<TextBox>("Scene3DColor").Text="AABBCC";Find<TextBox>("Scene3DNumber6").Text="2";
        Find<ComboBox>("Scene3DBodyMode").SelectedIndex=2;await Task.Delay(60);
        var beforeReplace=preview.Items.Single();
        if(beforeReplace.Body is null||!Find<Button>("Scene3DReplaceMesh").IsVisible||
            !(Find<TextBlock>("Scene3DMeshPath").Text??"").Contains(first.Path))throw new Exception("OBJ replacement inspector");
        Find<Button>("Scene3DReplaceMesh").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
        var replacement=dialog.OwnedWindows.OfType<SceneMeshLibraryWindow>().Single();
        T ReplaceControl<T>(string name) where T:Control=>replacement.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        if(ReplaceControl<Button>("MeshLibraryInsert").IsEnabled||
            ReplaceControl<Scene3DCanvas>("MeshLibraryPreview").Items.Single().AssetPath!=first.Path)
            throw new Exception("OBJ replacement current model selection");
        ReplaceControl<TextBox>("MeshLibrarySearch").Text="broken";await Task.Delay(30);
        if(ReplaceControl<Button>("MeshLibraryInsert").IsEnabled)throw new Exception("Damaged replacement selectable");
        ReplaceControl<TextBox>("MeshLibrarySearch").Text=Path.GetFileName(second.Path);await Task.Delay(50);
        if(!ReplaceControl<Button>("MeshLibraryInsert").IsEnabled)throw new Exception("Valid replacement not selectable");
        ReplaceControl<Button>("MeshLibraryInsert").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(90);
        var afterReplace=preview.Items.Single();
        if(afterReplace!=(beforeReplace with{AssetPath=second.Path})||preview.Assets?[second.Path].Length!=1||
            !(Find<TextBlock>("Scene3DMeshPath").Text??"").Contains(second.Path))
            throw new Exception("OBJ replacement changed identity, transform, physics or resource preview");
        foreach(string invalid in new[]{ProjectMeshAssets.Prefix+"broken.obj",ProjectMeshAssets.Prefix+"missing.obj","../other.obj"})
        {try{dialog.ReplaceSelectedMesh(invalid);throw new Exception("Invalid replacement accepted");}catch(InvalidDataException){}}
        if(!dialog.ReplaceSelectedMesh(second.Path)||preview.Items.Single()!=afterReplace)throw new Exception("OBJ failed/no-op replacement mutated draft");
        Find<Button>("Scene3DUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(35);
        if(preview.Items.Single()!=beforeReplace||preview.Assets?[first.Path].Length!=2)throw new Exception("OBJ replacement local undo");
        Find<Button>("Scene3DRedo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(35);
        if(preview.Items.Single()!=afterReplace)throw new Exception("OBJ replacement local redo");
        Find<Button>("Scene3DUndo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(35);
        if(File.ReadAllText(Path.Combine(directory,first.Path))!=quad||File.ReadAllText(Path.Combine(directory,second.Path))!=triangle)
            throw new Exception("OBJ replacement modified resource bytes");
        Find<ComboBox>("Scene3DBodyMode").SelectedIndex=0;
        await Task.Delay(70);CaptureTestWindow(dialog,"3d-obj-authoring");
        Find<Button>("Scene3DApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(100);
        var authored=_currentScene!;
        var mesh=ScenePrimitives3D.Read(authored).Single();
        if(mesh.AssetPath!=first.Path||mesh.Rgb!=0xAABBCC||mesh.Scale.X!=2||
            ((JsonElement)authored.Settings[ScenePrimitives3D.Key]!).GetProperty("version").GetInt32()!=2)
            throw new Exception("OBJ authoring values not persisted");
        var baked=new SceneMeshBatch([mesh],ProjectMeshAssets.Load(directory,[mesh]));
        if(baked.Indices.Length!=6||baked.Vertices.Max(v=>v.X)<1.9f)
            throw new Exception("OBJ world-space triangle transform");
        if(ProjectMeshAssets.WithinBudget([mesh,mesh,mesh],new Dictionary<string,ObjTriangle[]> { [first.Path]=new ObjTriangle[4096] }))
            throw new Exception("Scene mesh triangle limit ignored");
        MoveHistory(false);if(ScenePrimitives3D.Read(_currentScene!).Length!=0)throw new Exception("OBJ undo");
        MoveHistory(true);if(ScenePrimitives3D.Read(_currentScene!).Single()!=mesh)throw new Exception("OBJ redo");
        await _projectService.SaveSceneAsync(project,authored);
        var saved=await _projectService.LoadMainSceneAsync(project);
        if(ScenePrimitives3D.Read(saved).Single()!=mesh)throw new Exception("OBJ v2 load");
        // Project audit sees current unsaved references without changing saved scenes or resource files.
        byte[] sourceScene=File.ReadAllBytes(saved.SceneFilePath);
        var savedAudit=await _projectService.InspectMeshAssetsAsync(project);
        AssetAuditEntry AuditRow(AssetAuditEntry[] rows,string path)=>rows.Single(row=>row.AssetPath==path);
        string broken=ProjectMeshAssets.Prefix+"broken.obj",nested=ProjectMeshAssets.Prefix+"nested.obj",missing=ProjectMeshAssets.Prefix+"missing.obj";
        if(AuditRow(savedAudit,first.Path).Status!=AssetAuditStatus.Used||
            AuditRow(savedAudit,second.Path).Status!=AssetAuditStatus.NoKnownReferences||
            AuditRow(savedAudit,broken).Status!=AssetAuditStatus.MissingOrUnsafe||
            AuditRow(savedAudit,nested).Status!=AssetAuditStatus.MissingOrUnsafe||
            AuditRow(savedAudit,first.Path).Diagnostic!=EditorLocalization.Format("MeshLibraryTriangles",2))
            throw new Exception("OBJ audit used/unlinked/damaged/directory classification");
        var unsaved=ScenePrimitives3D.Write(saved,[mesh with{AssetPath=second.Path,Enabled=false},
            mesh with{Id=Guid.NewGuid(),Name="Отсутствующая",AssetPath=missing}]);
        var activeAudit=await _projectService.InspectMeshAssetsAsync(project,unsaved);
        if(AuditRow(activeAudit,first.Path).Status!=AssetAuditStatus.NoKnownReferences||
            AuditRow(activeAudit,second.Path).Status!=AssetAuditStatus.Used||
            !AuditRow(activeAudit,second.Path).References.Single().Contains(mesh.Id.ToString("D"))||
            AuditRow(activeAudit,missing).Status!=AssetAuditStatus.MissingOrUnsafe||
            AuditRow(activeAudit,missing).References.Length!=1||
            !sourceScene.SequenceEqual(File.ReadAllBytes(saved.SceneFilePath))||
            File.ReadAllText(Path.Combine(directory,first.Path))!=quad)
            throw new Exception("OBJ audit unsaved/disabled scope or source mutation");
        var casePath=ProjectMeshAssets.Prefix+Path.GetFileName(first.Path).ToUpperInvariant();
        var caseAudit=await _projectService.InspectMeshAssetsAsync(project,ScenePrimitives3D.Write(saved,[mesh with{AssetPath=casePath}]));
        if(AuditRow(caseAudit,first.Path).Status!=AssetAuditStatus.MissingOrUnsafe||
            AuditRow(caseAudit,casePath).Diagnostic!=EditorLocalization.Get("MeshAuditCaseConflict"))
            throw new Exception("OBJ audit portable case conflict");
        var auditDialog=new AssetAuditWindow(activeAudit,AssetAuditKind.Mesh);
        auditDialog.Show(this);await Task.Delay(70);
        try
        {
            T AuditControl<T>(string name) where T:Control=>auditDialog.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
            AuditControl<ComboBox>("AssetAuditFilter").SelectedIndex=1;await Task.Delay(40);
            if(AuditControl<ListBox>("AssetAuditList").Items.Count!=3)throw new Exception("OBJ audit missing filter");
            AuditControl<TextBox>("AssetAuditSearch").Text="missing.obj";await Task.Delay(40);
            if(AuditControl<ListBox>("AssetAuditList").Items.Count!=1||
               !(AuditControl<TextBox>("AssetAuditDetail").Text??"").Contains("Отсутствующая"))
               throw new Exception("OBJ audit search/reference detail");
        }
        finally{auditDialog.Close();}
        string meshPath=Path.Combine(directory,first.Path),held=meshPath+".held";
        File.Move(meshPath,held);
        try
        {
            try{ProjectMeshAssets.ValidateCatalog(directory,[saved]);throw new Exception("Missing mesh accepted");}
            catch(InvalidDataException){}
        }
        finally{File.Move(held,meshPath);}
        StartPreview(directory,saved.Entities,false,runtimeScene:saved);
        try
        {
            await Task.Delay(130);
            var view=_runtimePreview!;
            if(view.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Assets?[first.Path].Length!=2)
                throw new Exception("F5 did not load OBJ asset");
            if(Environment.GetEnvironmentVariable("FORGE_TEST_NATIVE_PREVIEW")=="1")
            {
                view.ToggleNativePreview();await Task.Delay(1300);
                if(!view.IsNativeRendererVisible||view.SubmittedMeshIndices!=6)throw new Exception("Native OBJ mesh submission");
            }
        }
        finally{StopRuntime();}
        string fixture=Path.Combine(root.FullName,"OBJ runtime fixture"),output=Path.Combine(root.FullName,"OBJ export");
        Directory.CreateDirectory(Path.Combine(fixture,"Engine"));Directory.CreateDirectory(Path.Combine(fixture,"Editor"));Directory.CreateDirectory(output);
        File.WriteAllText(Path.Combine(fixture,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(fixture,"Engine","forge_abi.dll"),"fixture");
        File.WriteAllText(Path.Combine(fixture,"Engine","runtime-files.txt"),"");
        string exe=await ProjectService.ExportGameAsync(fixture,output,project,saved);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data");
        if(File.ReadAllText(Path.Combine(data,first.Path))!=quad||File.Exists(Path.Combine(data,second.Path)))
            throw new Exception("OBJ export did not select exactly referenced asset");
        var game=RuntimePreviewWindow.OpenGame(Path.Combine(data,"Project.forgeproj"),Path.Combine(root.FullName,"OBJ saves"));
        try
        {
            game.Show();
            for(int i=0;i<80&&!game.GetVisualDescendants().OfType<Scene3DCanvas>().Any();i++)await Task.Delay(50);
            if(game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Assets?[first.Path].Length!=2)
                throw new Exception("Exported game OBJ resource unavailable");
        }
        finally{game.Close();}
        _currentProject=oldProject;_currentScene=oldScene;ResetHistory();RefreshHierarchy();
    }
}
