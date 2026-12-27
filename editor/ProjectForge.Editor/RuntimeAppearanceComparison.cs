namespace ProjectForge.Editor;

/// <summary>Exact visual state at scene startup or one paused runtime snapshot; no asset or material mutation.</summary>
internal readonly record struct RuntimeAppearanceValue(SceneSpritePresentation Presentation,bool Visible,bool HasMaterial);
internal sealed record RuntimeAppearanceBaseline(Guid Id,string Name,bool Enabled,RuntimeAppearanceValue Value);
internal sealed record RuntimeAppearanceRow(RuntimeAppearanceBaseline Source,RuntimeAppearanceValue? Live,RuntimePoseStatus Status);

/// <summary>Compare effective appearance by UUID, independently of position, animation, physics and source material edits.</summary>
internal static class RuntimeAppearanceComparison
{
    /// <summary>The author's cached presentation is the same one passed to the runtime; null means the legacy default.</summary>
    internal static RuntimeAppearanceBaseline[] Baseline(IEnumerable<ForgeSceneEntity> entities)=>
        entities.Select(e=>new RuntimeAppearanceBaseline(e.Id,e.Name,e.Enabled,
            new(SceneSpritePresentation.Read(e)??SceneSpritePresentation.Default,true,SceneMaterials.Read(e).HasValue))).ToArray();

    /// <summary>Keep hidden objects, distinguish disabled and consumed/missing ones, and ignore internal runtime-only bodies.</summary>
    internal static RuntimeAppearanceRow[] Compare(IReadOnlyList<RuntimeAppearanceBaseline> baseline,IReadOnlyList<RuntimeEntitySnapshot> live)
    {
        var snapshots=live.ToDictionary(e=>e.Id);
        return baseline.Select(source=>
        {
            if(!source.Enabled)return new RuntimeAppearanceRow(source,null,RuntimePoseStatus.Disabled);
            if(!snapshots.TryGetValue(source.Id,out var entity))return new RuntimeAppearanceRow(source,null,RuntimePoseStatus.Missing);
            var value=new RuntimeAppearanceValue(entity.Presentation??SceneSpritePresentation.Default,entity.Visible,entity.HasMaterial);
            return new RuntimeAppearanceRow(source,value,!value.Presentation.IsValid?RuntimePoseStatus.OutOfBounds:
                value==source.Value?RuntimePoseStatus.Unchanged:RuntimePoseStatus.Changed);
        }).ToArray();
    }
}
