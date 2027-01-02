using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private bool CanOpenBreakable()=>TryInspectorHeaderTarget(out var scene,out var entity)&&
        !ProtectedSelection()&&!_fixedObjects.Contains(entity.Id)&&!_hiddenObjects.Contains(entity.Id)&&
        (SceneBreakable2D.Read(entity).HasValue||SceneBreakable2D.CanAttach(scene,entity));

    private async void OnBreakableClick(object? sender,RoutedEventArgs args)
    {
        if(TryInspectorHeaderTarget(out var scene,out var entity))await OpenObjectBreakableAsync(scene,entity);
    }

    /// <summary>Selected object command, stale-source protection, one ordinary scene Undo. No graph or project auto-save.</summary>
    private async Task OpenObjectBreakableAsync(ForgeSceneManifest scene,ForgeSceneEntity entity)
    {
        if(_currentProject is not {} project||!ReferenceEquals(scene,_currentScene)||_selectedEntityId!=entity.Id||
            _fixedObjects.Contains(entity.Id)||_hiddenObjects.Contains(entity.Id)||ProtectedSelection()||_groupSelection.Length>1||
            _switching||_saving||_confirming)return;
        string L(string ru,string en)=>SceneBreakable2D.L(ru,en);
        bool showGraph=false,showDestroyedEvent=false;
        _confirming=true;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&
                acquired.SourceRevision==_savedSceneRevision&&_selectedEntityId==entity.Id&&_groupSelection.Length<=1&&
                !_fixedObjects.Contains(entity.Id)&&!_hiddenObjects.Contains(entity.Id)&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            if(!Current())return;
            string? reason=SceneBreakable2D.UnavailableReason(scene,entity);
            if(SceneBreakable2D.HasGraphJointReference(source?.Document,entity.Id))
                reason=L("Сначала удалите действие создания физического соединения с этим объектом.",
                    "Remove the graph action creating a physical joint to this object first.");
            bool HasReaction(ProjectForge.VisualLogic.GraphDocument? graph)=>graph?.Nodes.Any(n=>
                n.NodeTypeId==ProjectForge.VisualLogic.GraphNodeTypes.SessionIntChanged&&
                SceneGraphDraft.ReadValue(n,"key")==SceneBreakable2D.LatchKey(entity.Id))==true;
            var edit=await new BreakableWindow(entity,reason,HasReaction(source?.Document)).ShowDialog<BreakableEdit?>(this);
            if(edit is null||!Current())return;
            showDestroyedEvent=edit.OpenDestroyedEvent;
            var old=SceneBreakable2D.Read(entity);
            if(old==edit.Settings){showGraph=edit.OpenGraph&&old.HasValue;return;}
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            if(!Current()||latest?.Digest!=source?.Digest)throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
            if(!edit.Settings.HasValue&&HasReaction(latest?.Document))throw new InvalidOperationException(L("Сначала удалите событие разрушения в графе.","Remove the destruction event from the graph first."));
            if(edit.Settings.HasValue&&(!SceneBreakable2D.CanAttach(scene,entity)||SceneBreakable2D.HasGraphJointReference(latest?.Document,entity.Id)))
                throw new InvalidOperationException(L("Объект больше не подходит для разрушения.","Object is no longer eligible for breakage."));
            var replacement=SceneBreakable2D.Write(entity,edit.Settings);
            var entities=scene.Entities.Select(e=>e.Id==entity.Id?replacement:e).ToArray();
            SceneBreakable2D.ValidateScene(entities,ScenePlayer.Read(scene).Id);
            ProjectService.ValidateLinkedPrefabScene(entities);
            RememberScene();_currentScene=scene with{Entities=entities};RefreshHierarchy(entity.Id);
            SetStatus(edit.Settings.HasValue?L("Разрушаемый объект настроен. Сохраните сцену.",
                "Breakable object configured. Save the scene."):L("Свойство убрано. Старые игровые сохранения не изменены.",
                "Property removed. Existing game saves are unchanged."));
            showGraph=edit.OpenGraph&&edit.Settings.HasValue;
        }
        catch(Exception error){ReportError(L("Разрушаемый объект","Breakable object"),error);}
        finally
        {
            _confirming=false;
            if(showGraph&&ReferenceEquals(project,_currentProject)&&_selectedEntityId==entity.Id&&
                _currentScene?.Entities.Any(e=>e.Id==entity.Id&&SceneBreakable2D.Read(e).HasValue)==true)
                await ShowSceneGraphAsync(initialObject:entity.Id,initialBreakableEvent:showDestroyedEvent);
        }
    }
}
