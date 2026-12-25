using System.Numerics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise camera validation and six-plane clipping, nested authoring, history and game framing.</summary>
    private async Task VerifyScene3DCameraAsync(DirectoryInfo root)
    {
        var p=new SceneCamera3D(new(0,0,5),Vector3.Zero,60,1,10);
        var projection=new SceneProjection3D(p.Native(),800,600);
        var clipped=projection.Triangle(new(-1,-1,3),new(1,-1,3),new(0,.1f,4.9f));
        if(clipped is null||clipped.Value.Points.Length<3||
            clipped.Value.Points.Any(v=>!double.IsFinite(v.X)||!double.IsFinite(v.Y)||v.X<0||v.X>800||v.Y<0||v.Y>600)||
            projection.Triangle(new(0,0,6),new(1,0,6),new(0,1,6)) is not null||
            projection.Triangle(new(100,0,0),new(101,0,0),new(100,1,0)) is not null||
            projection.Triangle(new(0,0,-6),new(1,0,-6),new(0,1,-6)) is not null)
            throw new Exception("3D camera frustum clipping");
        var project=await _projectService.CreateAsync(root.FullName,"Камера 3D");
        var initial=await _projectService.LoadMainSceneAsync(project);
        var cube=new ScenePrimitive3D(Guid.NewGuid(),"Куб камеры",true,"cube",Vector3.Zero,Vector3.Zero,Vector3.One,0xF5A040);
        var baseline=ScenePrimitives3D.Write(initial,[cube]);
        var authored=SceneCamera3D.Write(baseline,p);
        if(SceneCamera3D.Read(initial) is not null||SceneCamera3D.Read(authored)!=p||
            SceneCamera3D.Read(SceneCamera3D.Write(authored,null)) is not null)
            throw new Exception("Camera default/explicit roundtrip");
        foreach(var invalid in new[]{p with { Eye=Vector3.Zero },p with { Eye=new(0,5,0) },p with { Fov=1 },
            p with { Far=.5f },p with { Eye=new(float.NaN,0,0) }})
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
        Click(dialog,"Scene3DOpenCamera");await Task.Delay(120);
        var camera=dialog.OwnedWindows.OfType<SceneCamera3DWindow>().Single();
        Find<TextBox>(camera,"Scene3DCameraNumber6").Text="10";await Task.Delay(60);
        if(Find<Button>(camera,"Scene3DCameraApply").IsEnabled)throw new Exception("Camera dialog accepted invalid FOV");
        Find<TextBox>(camera,"Scene3DCameraNumber6").Text="75";await Task.Delay(60);
        var draft=p with { Fov=75 };
        if(!Find<Button>(camera,"Scene3DCameraApply").IsEnabled||Find<Scene3DCanvas>(camera,"Scene3DCameraPreview").Camera!=draft)
            throw new Exception("Camera preview did not update");
        Click(camera,"Scene3DCameraApply");await Task.Delay(100);
        if(Find<Scene3DCanvas>(dialog,"Scene3DPreview").Camera!=draft||Find<Slider>(dialog,"Scene3DOrbit").IsEnabled)
            throw new Exception("Fixed camera not shown in authoring");
        Click(dialog,"Scene3DApply");await Task.Delay(100);
        if(SceneCamera3D.Read(_currentScene!)!=draft||ScenePrimitives3D.Read(_currentScene!).Length!=1)
            throw new Exception("Camera-only edit was not applied");
        MoveHistory(false);if(SceneCamera3D.Read(_currentScene!)!=p)throw new Exception("Camera undo");
        MoveHistory(true);if(SceneCamera3D.Read(_currentScene!)!=draft)throw new Exception("Camera redo");
        var mesh=new SceneMeshBatch(ScenePrimitives3D.Read(_currentScene!));
        if(mesh.Camera(800,600,authored:draft).VerticalFovDegrees!=75||
            mesh.Camera(400,800,authored:draft).EyeZ!=5)throw new Exception("Custom native framing");
        StartPreview(Path.GetDirectoryName(project.ProjectFilePath)!,_currentScene!.Entities,false,runtimeScene:_currentScene);
        try
        {
            await Task.Delay(120);
            if(_runtimePreview!.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Camera!=draft)
                throw new Exception("F5 ignored authored 3D camera");
            CaptureTestWindow(_runtimePreview!,"3d-authored-camera");
        }
        finally{StopRuntime();}
        var game=RuntimePreviewWindow.OpenGame(project.ProjectFilePath,Path.Combine(root.FullName,"Camera saves"));
        try
        {
            game.Show();
            for(int i=0;i<80&&!game.GetVisualDescendants().OfType<Scene3DCanvas>().Any();i++)await Task.Delay(50);
            if(game.GetVisualDescendants().OfType<Scene3DCanvas>().Single().Camera!=p)
                throw new Exception("Standalone camera ignored saved framing");
        }
        finally{game.Close();}
        _currentProject=oldProject;_currentScene=oldScene;ResetHistory();RefreshHierarchy();
    }
}
