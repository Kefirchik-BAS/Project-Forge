using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Drive only the rendering visibility of an independent decorative 2D sprite from a shared Int32.</summary>
internal sealed record StateIndicatorRecipeSettings(string StateKey,int Threshold,Guid TargetId,bool ShowWhenMet)
{
    internal const int RefreshTicks=15;
    internal bool IsValid=>CollectibleScriptSettings.IsCounterKey(StateKey)&&Threshold is >=1 and <=1_000_000&&TargetId!=Guid.Empty;

    /// <summary>Exclude physical/acting objects and any existing explicit visibility writer, including local function nodes.</summary>
    internal static ForgeSceneEntity[] AvailableTargets(ForgeSceneManifest scene,GraphDocument graph)
    {
        if(ScenePrimitives3D.Read(scene).Length!=0)return [];
        var owned=graph.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetVisible)
            .Select(n=>SceneGraphDraft.ReadId(n,"entity_id")).OfType<Guid>().ToHashSet();
        Guid? player=ScenePlayer.Read(scene).Id;
        return scene.Entities.Where(e=>e.Enabled&&e.Id!=player&&!owned.Contains(e.Id)&&ForgeSceneSprite2D.ReadAssetPath(e) is not null&&
            SceneBox2D.Read(e) is null&&SceneDecorBehaviour.Read(e) is null&&SceneCSharpBehaviour.Read(e) is null).ToArray();
    }

    /// <summary>Revalidate exact state key, threshold and chosen UUID against the current draft and scene.</summary>
    internal bool TargetAvailable(ForgeSceneManifest scene,GraphDocument graph)=>IsValid&&AvailableTargets(scene,graph).Any(e=>e.Id==TargetId);
}
