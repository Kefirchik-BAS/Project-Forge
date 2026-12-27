namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Publish only explicitly selected captured fields to the still-active authored scene in one undo entry.</summary>
    private RuntimePoseTransferResult ApplyCapturedRuntimePose(ForgeProjectManifest project,ForgeSceneManifest baseline,
        EngineRuntimeService runtime,RuntimePoseTransfer transfer)
    {
        if(!ReferenceEquals(_currentProject,project)||!ReferenceEquals(_runtimeService,runtime)||!_runtimePaused||
            _currentScene is not {} scene||scene.SceneId!=baseline.SceneId||_saving||_switching||_confirming||
            _dragEntityId.HasValue||_marquee is not null||_fixedObjects.Contains(transfer.Id))
            return RuntimePoseTransferResult.Rejected;
        var original=baseline.Entities.SingleOrDefault(e=>e.Id==transfer.Id);
        var entity=scene.Entities.SingleOrDefault(e=>e.Id==transfer.Id);
        if(original is not {Enabled:true}||entity is not {Enabled:true}||ForgeSceneTransform2D.Read(original)!=transfer.Authored||
            runtime.CaptureSnapshot().SingleOrDefault(e=>e.Id==transfer.Id)?.Transform!=transfer.Live||
            !RuntimePoseTransferPlan.TryPlan(ForgeSceneTransform2D.Read(entity),transfer,out var pose))
            return RuntimePoseTransferResult.Rejected;
        if(pose==ForgeSceneTransform2D.Read(entity))return RuntimePoseTransferResult.Unchanged;
        var next=scene.Entities.Select(e=>e.Id==entity.Id?ForgeSceneTransform2D.Write(e,pose):e).ToArray();
        RememberScene();
        _currentScene=scene with{Entities=next};
        RefreshHierarchy(preserveFilter:true,selectionIds:[entity.Id]);
        SetStatus(EditorLocalization.Get("RuntimePoseTransferApplied"));
        return RuntimePoseTransferResult.Applied;
    }
}
