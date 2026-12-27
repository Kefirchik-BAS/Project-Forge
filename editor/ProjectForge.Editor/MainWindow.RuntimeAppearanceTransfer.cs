namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Visual trials may include physical/player objects but only an unlocked authored UUID in this exact paused project scene.</summary>
    private bool CanTrialRuntimeAppearance(ForgeProjectManifest project,ForgeSceneManifest baseline,EngineRuntimeService runtime,Guid id)=>
        ReferenceEquals(_currentProject,project)&&ReferenceEquals(_runtimeService,runtime)&&_runtimePaused&&
        _currentScene is {} scene&&scene.SceneId==baseline.SceneId&&!_saving&&!_switching&&!_confirming&&
        !_dragEntityId.HasValue&&_marquee is null&&!_fixedObjects.Contains(id)&&
        baseline.Entities.Any(e=>e.Id==id&&e.Enabled)&&scene.Entities.Any(e=>e.Id==id&&e.Enabled);

    /// <summary>Validate all explicitly marked appearance fields against the same paused world and authored material identities before one undoable edit.</summary>
    private RuntimePoseTransferResult ApplyCapturedRuntimeAppearances(ForgeProjectManifest project,ForgeSceneManifest baseline,
        EngineRuntimeService runtime,IReadOnlyList<RuntimeAppearanceTransfer> transfers)
    {
        if(!ReferenceEquals(_currentProject,project)||!ReferenceEquals(_runtimeService,runtime)||!_runtimePaused||
            _currentScene is not {} scene||scene.SceneId!=baseline.SceneId||_saving||_switching||_confirming||
            _dragEntityId.HasValue||_marquee is not null||transfers.Count is <1 or >RuntimeAppearanceTransferPlan.BatchLimit||
            transfers.Any(t=>_fixedObjects.Contains(t.Id))||transfers.Select(t=>t.Id).Distinct().Count()!=transfers.Count)
            return RuntimePoseTransferResult.Rejected;
        var source=baseline.Entities.ToDictionary(e=>e.Id);
        var authored=scene.Entities.ToDictionary(e=>e.Id);
        var live=runtime.CaptureSnapshot().ToDictionary(e=>e.Id);
        var changes=new Dictionary<Guid,ForgeSceneEntity>();
        foreach(var transfer in transfers)
        {
            if(!source.TryGetValue(transfer.Id,out var original)||!original.Enabled||
                !authored.TryGetValue(transfer.Id,out var entity)||!entity.Enabled||
                SceneMaterials.Read(original)!=SceneMaterials.Read(entity)||
                RuntimeAppearanceComparison.Baseline([original])[0].Value!=transfer.Authored||
                !live.TryGetValue(transfer.Id,out var captured)||
                new RuntimeAppearanceValue(captured.Presentation??SceneSpritePresentation.Default,captured.Visible,captured.HasMaterial)!=transfer.Live)
                return RuntimePoseTransferResult.Rejected;
            var current=SceneSpritePresentation.Read(entity)??SceneSpritePresentation.Default;
            if(!RuntimeAppearanceTransferPlan.TryPlan(current,SceneMaterials.Read(entity).HasValue,transfer,out var next))
                return RuntimePoseTransferResult.Rejected;
            if(next!=current)changes.Add(entity.Id,next.Write(entity));
        }
        if(changes.Count==0)return RuntimePoseTransferResult.Unchanged;
        RememberScene();
        _currentScene=scene with{Entities=scene.Entities.Select(e=>changes.GetValueOrDefault(e.Id,e)).ToArray()};
        RefreshHierarchy(preserveFilter:true,selectionIds:scene.Entities.Where(e=>changes.ContainsKey(e.Id)).Select(e=>e.Id).ToArray());
        SetStatus(EditorLocalization.Get("RuntimeAppearanceTransferApplied"));
        return RuntimePoseTransferResult.Applied;
    }
}
