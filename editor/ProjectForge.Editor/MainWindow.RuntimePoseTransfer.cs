namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Restrict live trials to the currently authored, unprotected object in this exact paused preview.</summary>
    private bool CanTrialRuntimePose(ForgeProjectManifest project,ForgeSceneManifest baseline,EngineRuntimeService runtime,Guid id)=>
        ReferenceEquals(_currentProject,project)&&ReferenceEquals(_runtimeService,runtime)&&_runtimePaused&&
        _currentScene is {} scene&&scene.SceneId==baseline.SceneId&&!_saving&&!_switching&&!_confirming&&
        !_dragEntityId.HasValue&&_marquee is null&&!_fixedObjects.Contains(id)&&
        baseline.Entities.Any(e=>e.Id==id&&e.Enabled)&&scene.Entities.Any(e=>e.Id==id&&ProjectService.IsGraphTransformTarget(e))&&
        ScenePlayer.Read(scene).Id!=id;

    /// <summary>Preserve the single-object transfer entry for direct callers and tests.</summary>
    private RuntimePoseTransferResult ApplyCapturedRuntimePose(ForgeProjectManifest project,ForgeSceneManifest baseline,
        EngineRuntimeService runtime,RuntimePoseTransfer transfer)=>ApplyCapturedRuntimePoses(project,baseline,runtime,[transfer]);

    /// <summary>Validate the entire explicitly selected batch against one live snapshot, then publish one undoable edit.</summary>
    private RuntimePoseTransferResult ApplyCapturedRuntimePoses(ForgeProjectManifest project,ForgeSceneManifest baseline,
        EngineRuntimeService runtime,IReadOnlyList<RuntimePoseTransfer> transfers)
    {
        if(!ReferenceEquals(_currentProject,project)||!ReferenceEquals(_runtimeService,runtime)||!_runtimePaused||
            _currentScene is not {} scene||scene.SceneId!=baseline.SceneId||_saving||_switching||_confirming||
            _dragEntityId.HasValue||_marquee is not null||transfers.Count is <1 or >RuntimePoseTransferPlan.BatchLimit||
            transfers.Any(t=>_fixedObjects.Contains(t.Id))||transfers.Select(t=>t.Id).Distinct().Count()!=transfers.Count)
            return RuntimePoseTransferResult.Rejected;
        var source=baseline.Entities.ToDictionary(e=>e.Id);
        var authored=scene.Entities.ToDictionary(e=>e.Id);
        var live=runtime.CaptureSnapshot().ToDictionary(e=>e.Id);
        var changed=new Dictionary<Guid,ForgeSceneEntity>();
        foreach(var transfer in transfers)
        {
            if(!source.TryGetValue(transfer.Id,out var original)||!original.Enabled||
                !authored.TryGetValue(transfer.Id,out var entity)||!entity.Enabled||
                ForgeSceneTransform2D.Read(original)!=transfer.Authored||
                !live.TryGetValue(transfer.Id,out var captured)||captured.Transform!=transfer.Live||
                !RuntimePoseTransferPlan.TryPlan(ForgeSceneTransform2D.Read(entity),transfer,out var pose))
                return RuntimePoseTransferResult.Rejected;
            if(pose!=ForgeSceneTransform2D.Read(entity))changed.Add(entity.Id,ForgeSceneTransform2D.Write(entity,pose));
        }
        if(changed.Count==0)return RuntimePoseTransferResult.Unchanged;
        var next=scene.Entities.Select(e=>changed.GetValueOrDefault(e.Id,e)).ToArray();
        RememberScene();
        _currentScene=scene with{Entities=next};
        RefreshHierarchy(preserveFilter:true,selectionIds:scene.Entities.Where(e=>changed.ContainsKey(e.Id)).Select(e=>e.Id).ToArray());
        SetStatus(EditorLocalization.Get("RuntimePoseTransferApplied"));
        return RuntimePoseTransferResult.Applied;
    }
}
