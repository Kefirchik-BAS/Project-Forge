using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open a project-scoped local assistant for the current editor scene without contacting a model automatically.</summary>
    private async void OnLocalAiClick(object? sender,RoutedEventArgs args)
    {
        if(_currentProject is not { } project||_currentScene is not { } scene||_switching||_saving||_confirming)return;
        await new LocalAiWindow(scene,new LocalAiClient(),_selectedEntityId,
            applyPosition:proposal=>ApplyLocalAiPosition(project,proposal),
            applyCreate:proposal=>ApplyLocalAiCreate(project,proposal),
            applyLayout:proposal=>ApplyLocalAiLayout(project,proposal),endpointPreferences:LocalAiEndpointPreferenceStore.Default,
            applyCreate3D:proposal=>ApplyLocalAiCreate3D(project,proposal),
            applyLayout3D:proposal=>ApplyLocalAiLayout3D(project,proposal),
            applyMove3D:proposal=>ApplyLocalAiMove3D(project,proposal)).ShowDialog(this);
    }
    /// <summary>Trusted editor-owned Apply boundary: recheck context and protection; one normal undoable in-memory edit.</summary>
    private bool ApplyLocalAiPosition(ForgeProjectManifest project,LocalAiPositionProposal proposal)
    {
        if(!ReferenceEquals(_currentProject,project)||_currentScene is not { } current||_switching||_saving||_confirming||
            _dragEntityId.HasValue||_isPanning||_marquee is not null||_brushStroke is not null||
            !proposal.TryPlan(current,_fixedObjects,_hiddenObjects,out var result))return false;
        RememberScene();_currentScene=result;
        RefreshHierarchy(proposal.TargetId,preserveFilter:true);
        SetStatus(EditorLocalization.Get("LocalAiAppliedPosition"));
        return true;
    }

    /// <summary>Confirm one stationary visual 3D position, preserving 2D and all other primitive properties.</summary>
    private bool ApplyLocalAiMove3D(ForgeProjectManifest project,LocalAiMove3DProposal proposal)
    {
        if(!ReferenceEquals(_currentProject,project)||_currentScene is not { } current||_switching||_saving||_confirming||
            _dragEntityId.HasValue||_isPanning||_marquee is not null||_brushStroke is not null||_runtimeService is not null||
            !proposal.TryPlan(current,_fixedObjects,_hiddenObjects,out var result))return false;
        RememberScene();_currentScene=result;RefreshHierarchy(selectionIds:SelectedIds());
        SetStatus(EditorLocalization.Get("LocalAiAppliedMove3D"));return true;
    }

    /// <summary>Trusted host creates one root entity only after explicit confirmation, using normal undo history.</summary>
    private bool ApplyLocalAiCreate(ForgeProjectManifest project,LocalAiCreateProposal proposal)
    {
        if(!ReferenceEquals(_currentProject,project)||_currentScene is not { } current||_switching||_saving||_confirming||
            _dragEntityId.HasValue||_isPanning||_marquee is not null||_brushStroke is not null||
            !proposal.TryPlan(current,out var result,out var id))return false;
        RememberScene();_currentScene=result;
        RefreshHierarchy(id);
        SetStatus(EditorLocalization.Get("LocalAiCreatedObject"));
        return true;
    }

    /// <summary>Apply a whole group in one normal undoable scene edit, with no partial output or automatic save.</summary>
    private bool ApplyLocalAiLayout(ForgeProjectManifest project,LocalAiLayoutProposal proposal)
    {
        if(!ReferenceEquals(_currentProject,project)||_currentScene is not { } current||_switching||_saving||_confirming||
            _dragEntityId.HasValue||_isPanning||_marquee is not null||_brushStroke is not null||
            !proposal.TryPlan(current,out var result,out var ids))return false;
        RememberScene();_currentScene=result;
        RefreshHierarchy(selectionIds:ids);
        SetStatus(EditorLocalization.Get("LocalAiAppliedLayout"));
        return true;
    }

    /// <summary>Insert one visual primitive using the ordinary scene history; preserve selected 2D objects and reject a running preview.</summary>
    private bool ApplyLocalAiCreate3D(ForgeProjectManifest project,LocalAiCreate3DProposal proposal)
    {
        if(!ReferenceEquals(_currentProject,project)||_currentScene is not { } current||_switching||_saving||_confirming||
            _dragEntityId.HasValue||_isPanning||_marquee is not null||_brushStroke is not null||_runtimeService is not null||
            !proposal.TryPlan(current,out var result,out _,Path.GetDirectoryName(project.ProjectFilePath)))return false;
        RememberScene();_currentScene=result;RefreshHierarchy(selectionIds:SelectedIds());
        SetStatus(EditorLocalization.Get("LocalAiCreated3D"));
        return true;
    }

    /// <summary>Commit a checked 3D group atomically in one ordinary editor history entry.</summary>
    private bool ApplyLocalAiLayout3D(ForgeProjectManifest project,LocalAiLayout3DProposal proposal)
    {
        if(!ReferenceEquals(_currentProject,project)||_currentScene is not { } current||_switching||_saving||_confirming||
            _dragEntityId.HasValue||_isPanning||_marquee is not null||_brushStroke is not null||_runtimeService is not null||
            !proposal.TryPlan(current,out var result,out _,Path.GetDirectoryName(project.ProjectFilePath)))return false;
        RememberScene();_currentScene=result;RefreshHierarchy(selectionIds:SelectedIds());
        SetStatus(EditorLocalization.Get("LocalAiAppliedLayout3D"));return true;
    }

}
