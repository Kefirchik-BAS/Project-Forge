using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public sealed partial class MainWindow
{
    /// <summary>Open a scene-local 3D draft and apply one history entry, without changing 2D objects.</summary>
    private async void OnScene3DClick(object? sender,RoutedEventArgs args)
    {
        if(_currentScene is not { } scene||_switching||_confirming||_saving||_dragEntityId.HasValue||_runtimeService is not null)return;
        var result=await new Scene3DWindow(scene,_currentProject is null?null:Path.GetDirectoryName(_currentProject.ProjectFilePath)).ShowDialog<ForgeSceneManifest?>(this);
        if(result is null||!ReferenceEquals(scene,_currentScene)||
            (ScenePrimitives3D.Read(scene).SequenceEqual(ScenePrimitives3D.Read(result))&&SceneCamera3D.Read(scene)==SceneCamera3D.Read(result)&&SceneLighting3D.Read(scene)==SceneLighting3D.Read(result)))return;
        RememberScene();_currentScene=result;RefreshHierarchy(selectionIds:SelectedIds());
        SetStatus(EditorLocalization.Get("Scene3DSaved"));
    }
}
