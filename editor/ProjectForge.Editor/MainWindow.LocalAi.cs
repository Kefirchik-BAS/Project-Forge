using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open a project-scoped read-only assistant for the current editor scene without contacting a model automatically.</summary>
    private async void OnLocalAiClick(object? sender,RoutedEventArgs args)
    {
        if(_currentProject is null||_currentScene is not { } scene||_switching||_saving||_confirming)return;
        await new LocalAiWindow(scene,new LocalAiClient(),_selectedEntityId).ShowDialog(this);
    }
}
