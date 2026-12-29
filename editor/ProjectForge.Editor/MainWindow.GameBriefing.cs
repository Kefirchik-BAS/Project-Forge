using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Edit only presentation on the exact active authored scene as one Undo.</summary>
    private async void OnGameBriefingClick(object? sender,RoutedEventArgs args)
    {
        if(_currentProject is not {} project||_currentScene is not {} scene||_saving||_switching||_confirming||
            _dragEntityId.HasValue||_runtimeService is not null||_boundPreviewBusy||_bindingBusy)return;
        var value=await new GameBriefingWindow(scene).ShowDialog<SceneGameBriefing?>(this);
        if(value is null||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||_runtimeService is not null||_saving||_switching)return;
        var next=value.Write(scene);if(ReferenceEquals(next,scene))return;
        RememberScene();_currentScene=next;SetStatus(EditorLocalization.Get("GameBriefingApplied"));RefreshFirstProjectGuideContext();
    }
}
