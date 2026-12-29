namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Review the saved graph, edit labels in a private draft, then recheck its exact bytes before one scene Undo.</summary>
    private async Task EditGameInputLabelsAsync(ForgeProjectManifest project,ForgeSceneManifest scene,string digest)
    {
        var graph=await ProjectService.LoadSceneGraphAsync(project,scene);
        if(graph is null||graph.Digest!=digest||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))
        {SetStatus(EditorLocalization.Get("InspectGraphSourceChanged"));return;}
        if(GameInputLabels.Bindings(graph.Document).Length==0)return;
        var values=await new GameInputLabelsWindow(scene,graph.Document).ShowDialog<GameInputLabel[]?>(this);
        if(values is null||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||_runtimeService is not null||_saving||_switching)return;
        var current=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(current is null||current.Digest!=digest||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene))
        {SetStatus(EditorLocalization.Get("InspectGraphSourceChanged"));return;}
        var next=GameInputLabels.Write(scene,current.Document,values);
        if(ReferenceEquals(next,scene))return;
        RememberScene();_currentScene=next;
        SetStatus(EditorLocalization.Get("GameInputLabelsApplied"));RefreshFirstProjectGuideContext();
    }
}
