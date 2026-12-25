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
        foreach(var bad in new object?[]{null,JsonSerializer.SerializeToElement(new { version=5,items=Array.Empty<object>() }),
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
        StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,mixed.Entities,false,runtimeScene:mixed);
        try
        {
            await Task.Delay(150);
            var view=_runtimePreview??throw new Exception("Missing F5 window");
            var canvas=view.GetVisualDescendants().OfType<Scene3DCanvas>().Single();
            if(canvas.Items.Length!=4||canvas.Bounds.Width<=0)throw new Exception("F5 did not show 3D draft");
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
            !ScenePrimitives3D.Read(exportedLevels.Single(level=>level.SceneId==clone.SceneId)).SequenceEqual(copied)||
            !ScenePrimitives3D.Read(await _projectService.LoadMainSceneAsync(project)).SequenceEqual([cube,floor,disabled]))
            throw new Exception("3D export draft or source isolation");
        var exportedGame=RuntimePreviewWindow.OpenGame(data,Path.Combine(root.FullName,"3D exported saves"));
        try
        {
            exportedGame.Show();
            for(int i=0;i<80&&!exportedGame.GetVisualDescendants().OfType<Scene3DCanvas>().Any();i++)await Task.Delay(50);
            if(exportedGame.GetVisualDescendants().OfType<Scene3DCanvas>().Single() is not { Items.Length:4 } exportView || exportView.Camera!=exportCamera)
                throw new Exception("Exported game did not show draft");
            exportedGame.SetScene3D(baseline);
            await Task.Delay(120);
            if(exportedGame.GetVisualDescendants().OfType<Scene3DCanvas>().Any())throw new Exception("3D scene replacement retained old mesh");
        }
        finally{exportedGame.Close();}
        _currentProject=priorProject;_currentScene=priorScene;ResetHistory();RefreshHierarchy();
    }
}
