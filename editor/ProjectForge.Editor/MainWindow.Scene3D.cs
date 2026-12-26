using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public sealed partial class MainWindow
{
    /// <summary>Open a scene-local 3D draft and apply one history entry, without changing 2D objects.</summary>
    private async void OnScene3DClick(object? sender,RoutedEventArgs args)
    {
        if(_currentScene is not { } scene||_switching||_confirming||_saving||_dragEntityId.HasValue||_runtimeService is not null)return;
        var result=await new Scene3DWindow(scene,_currentProject is null?null:Path.GetDirectoryName(_currentProject.ProjectFilePath),_scene3DClipboard,_currentProject?.ProjectId).ShowDialog<ForgeSceneManifest?>(this);
        if(result is null||!ReferenceEquals(scene,_currentScene)||
            (ScenePrimitives3D.Read(scene).SequenceEqual(ScenePrimitives3D.Read(result))&&SceneCamera3D.Read(scene)==SceneCamera3D.Read(result)&&SceneLighting3D.Read(scene)==SceneLighting3D.Read(result)))return;
        // A 3D object can now be an authored graph endpoint. Never silently disable or delete such a reference.
        var removed = ProjectService.GraphObjects3D(scene);
        removed.ExceptWith(ProjectService.GraphObjects3D(result));
        var demoted = ProjectService.GraphDynamicBodies3D(scene);
        demoted.ExceptWith(ProjectService.GraphDynamicBodies3D(result));
        var detached=ProjectService.GraphPhysicalBodies3D(scene);
        detached.ExceptWith(ProjectService.GraphPhysicalBodies3D(result));
        var positionOwned=ProjectService.GraphPositionTargets3D(scene);
        positionOwned.ExceptWith(ProjectService.GraphPositionTargets3D(result));
        if ((removed.Count != 0 || demoted.Count != 0 || detached.Count != 0 || positionOwned.Count!=0) && _currentProject is { } project)
        {
            try
            {
                var source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
                if (!ReferenceEquals(scene, _currentScene) || !ReferenceEquals(project, _currentProject)) return;
                if(source is not null&&ProjectService.GraphPositionReferences3D(source.Document).Overlaps(positionOwned))
                {SetStatus(EditorLocalization.Get("GraphPosition3DReferenced"));return;}
                if(source is not null&&ProjectService.GraphContactReferences3D(source.Document).Overlaps(detached))
                { SetStatus(EditorLocalization.Get("GraphContact3DReferenced")); return; }
                if (source is not null && ProjectService.GraphMotionReferences3D(source.Document).Overlaps(demoted))
                {
                    SetStatus(EditorLocalization.Get("GraphMotion3DReferenced"));
                    return;
                }
                if (source is not null && ProjectService.GraphReferences3D(source.Document).Overlaps(removed))
                {
                    SetStatus(EditorLocalization.Get("GraphRay3DReferenced"));
                    return;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or System.Text.Json.JsonException)
            {
                SetStatus(EditorLocalization.Format("GraphRay3DReferenceCheck", error.Message));
                return;
            }
        }
        RememberScene();_currentScene=result;RefreshHierarchy(selectionIds:SelectedIds());
        SetStatus(EditorLocalization.Get("Scene3DSaved"));
    }
}
