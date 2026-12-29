using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal enum DecorativeMotionAxis { Horizontal,Vertical,Rotation }

/// <summary>One linear outbound/return cycle in fixed ticks, relative to the authored free sprite pose.</summary>
internal sealed record DecorativeMotionRecipeSettings(Guid Target,DecorativeMotionAxis Axis,int Amplitude,int Period,bool Positive)
{
    internal bool IsValid=>Target!=Guid.Empty&&Enum.IsDefined(Axis)&&Amplitude>=1&&Amplitude<=(Axis==DecorativeMotionAxis.Rotation?180:500)&&
        Period is >=30 and <=600&&Period%2==0;
    internal int Half=>Period/2;

    /// <summary>Exclude all other known pose owners and hierarchy relationships, without claiming to analyze arbitrary external C#.</summary>
    internal static ForgeSceneEntity[] AvailableTargets(ForgeSceneManifest scene,GraphDocument graph)
    {
        Guid? player=ScenePlayer.Read(scene).Id;
        var writers=graph.Nodes.Where(n=>GraphNodeTypes.IsTransformCommand(n.NodeTypeId)).Select(n=>SceneGraphDraft.ReadId(n,"entity_id")).OfType<Guid>().ToHashSet();
        var parents=scene.Entities.Select(e=>e.ParentId).OfType<Guid>().ToHashSet();
        return scene.Entities.Where(e=>e.Id!=player&&e.ParentId is null&&!parents.Contains(e.Id)&&
            ProjectService.IsGraphTransformTarget(e)&&ForgeSceneSprite2D.ReadAssetPath(e) is not null&&SceneCSharpBehaviour.Read(e) is null&&!writers.Contains(e.Id))
            .OrderBy(e=>e.Name,StringComparer.OrdinalIgnoreCase).ThenBy(e=>e.Id).ToArray();
    }

    /// <summary>Relative translation clamps both axes in the runtime; reject paths that would hit that clamp.</summary>
    internal bool TargetAvailable(ForgeSceneManifest scene,GraphDocument graph)
    {
        if(!IsValid||AvailableTargets(scene,graph).SingleOrDefault(e=>e.Id==Target) is not {} entity)return false;
        if(Axis==DecorativeMotionAxis.Rotation)return true;
        var pose=ForgeSceneTransform2D.Read(entity);double delta=Positive?Amplitude:-Amplitude;
        // A small margin avoids round-off clamping exactly at the native endpoint limit.
        bool Safe(double n)=>double.IsFinite(n)&&n is >-9999.99 and <9999.99;
        return Safe(pose.PositionX)&&Safe(pose.PositionY)&&Safe(Axis==DecorativeMotionAxis.Horizontal?pose.PositionX+delta:pose.PositionY+delta);
    }
}
