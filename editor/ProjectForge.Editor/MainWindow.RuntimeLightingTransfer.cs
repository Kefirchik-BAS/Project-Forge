namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Allow ambient or unlocked authored light trials only in this exact paused scene and runtime.</summary>
    private bool CanTrialRuntimeLighting(ForgeProjectManifest project,ForgeSceneManifest baseline,EngineRuntimeService runtime,RuntimeLightingTrialTarget target)=>
        ReferenceEquals(_currentProject,project)&&ReferenceEquals(_runtimeService,runtime)&&_runtimePaused&&
        _currentScene is {} scene&&scene.SceneId==baseline.SceneId&&!_saving&&!_switching&&!_confirming&&
        !_dragEntityId.HasValue&&_marquee is null&&
        (target.Light is not Guid id||!_fixedObjects.Contains(id)&&
            baseline.Entities.Any(e=>e.Id==id&&e.Enabled&&SceneLighting2D.Read(e).HasValue)&&
            scene.Entities.Any(e=>e.Id==id&&e.Enabled&&SceneLighting2D.Read(e).HasValue));

    /// <summary>Validate the complete ambient/light request against the exact paused scene and current world, then record one authoring undo.</summary>
    private RuntimePoseTransferResult ApplyCapturedRuntimeLighting(ForgeProjectManifest project,ForgeSceneManifest baseline,
        EngineRuntimeService runtime,RuntimeLightingTransfer request)
    {
        if(!ReferenceEquals(_currentProject,project)||!ReferenceEquals(_runtimeService,runtime)||!_runtimePaused||
            _currentScene is not {} scene||scene.SceneId!=baseline.SceneId||_saving||_switching||_confirming||
            _dragEntityId.HasValue||_marquee is not null||request.Lights.Length>SceneLighting2D.Limit||
            request.Ambient is null&&request.Lights.Length==0||request.Lights.Any(t=>_fixedObjects.Contains(t.Id))||
            request.Lights.Select(t=>t.Id).Distinct().Count()!=request.Lights.Length)
            return RuntimePoseTransferResult.Rejected;
        var source=baseline.Entities.ToDictionary(e=>e.Id);var authored=scene.Entities.ToDictionary(e=>e.Id);
        var live=runtime.CaptureLightingComparison();int ambient=SceneLighting2D.Ambient(scene),nextAmbient=ambient;
        if(request.Ambient is {} transferAmbient&&(transferAmbient.Authored!=SceneLighting2D.Ambient(baseline)||
            transferAmbient.Live!=live.Ambient||!RuntimeLightingComparison.TryPlanAmbient(ambient,transferAmbient,out nextAmbient)))
            return RuntimePoseTransferResult.Rejected;
        var changes=new Dictionary<Guid,ForgeSceneEntity>();
        foreach(var transfer in request.Lights)
        {
            if(!source.TryGetValue(transfer.Id,out var original)||!original.Enabled||SceneLighting2D.Read(original)!=transfer.Authored||
                !authored.TryGetValue(transfer.Id,out var entity)||!entity.Enabled||SceneLighting2D.Read(entity) is not {} current||
                !live.Lights.TryGetValue(transfer.Id,out var captured)||captured!=transfer.Live||
                !RuntimeLightingComparison.TryPlan(current,transfer,out var next))
                return RuntimePoseTransferResult.Rejected;
            if(next!=current)changes.Add(entity.Id,SceneLighting2D.Write(entity,next));
        }
        if(changes.Count==0&&ambient==nextAmbient)return RuntimePoseTransferResult.Unchanged;
        var nextScene=changes.Count==0?scene:scene with{Entities=scene.Entities.Select(e=>changes.GetValueOrDefault(e.Id,e)).ToArray()};
        if(ambient!=nextAmbient)nextScene=SceneLighting2D.WriteAmbient(nextScene,nextAmbient);
        RememberScene();_currentScene=nextScene;
        if(changes.Count>0)RefreshHierarchy(preserveFilter:true,selectionIds:scene.Entities.Where(e=>changes.ContainsKey(e.Id)).Select(e=>e.Id).ToArray());
        else RefreshHierarchy(preserveFilter:true);
        SetStatus(EditorLocalization.Get("RuntimeLightingTransferApplied"));
        return RuntimePoseTransferResult.Applied;
    }
}
