using Avalonia;
using ProjectForge.Gameplay;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Maps persistent checkpoint data to the existing native-world restart contract.</summary>
internal static class GameCheckpointPersistence
{
    /// <summary>Copies the reached checkpoint, not the current partially simulated world.</summary>
    internal static CheckpointSave Capture(Guid project, Guid scene, PreviewCheckpoint checkpoint) => new()
    {
        Format = CheckpointSaveCodec.Format, Version = checkpoint.WorldObjects is {Length:>0} savedObjects ?
            (savedObjects.Any(x=>x.Pose is not null)?CheckpointSaveCodec.WorldPoseVersion:CheckpointSaveCodec.WorldVersion) : checkpoint.Health.HasValue ? CheckpointSaveCodec.HealthVersion : CheckpointSaveCodec.Version,
        WorldObjects = checkpoint.WorldObjects is {Length:>0} objects ? objects.ToArray() : null,
        Health = checkpoint.Health,
        ProjectId = project, SceneId = scene, PlayerId = checkpoint.Player, ZoneId = checkpoint.Zone,
        X = checkpoint.Position.X, Y = checkpoint.Position.Y,
        Collected = checkpoint.Collected.Order().ToArray(), UsedHealing = checkpoint.UsedHealing.Order().ToArray(),
        Session = (checkpoint.SharedState?.Inspect() ?? []).Select(pair => new SavedSessionValue
        { Key = pair.Key, Value = pair.Value }).ToArray()
    };

    /// <summary>Checks scene and collider identities before disposing the currently running World.</summary>
    internal static (ForgeSceneManifest Scene, PreviewCheckpoint Checkpoint) Restore(Guid project,
        ForgeSceneManifest[] catalog, CheckpointSave save)
    {
        CheckpointSaveCodec.Validate(save, project);
        var scene = catalog.FirstOrDefault(level => level.SceneId == save.SceneId) ??
            throw new InvalidDataException("Saved scene no longer exists.");
        var player = scene.Entities.FirstOrDefault(entity => entity.Enabled && entity.Id == save.PlayerId);
        if (player is null || ScenePlayer.Read(scene).Id != player.Id || SceneBox2D.Read(player) is not { } playerShape)
            throw new InvalidDataException("Saved player no longer exists.");
        bool Compatible(Guid id, int action)
        {
            var entity = scene.Entities.FirstOrDefault(e => e.Enabled && e.Id == id);
            return entity is not null && SceneBox2D.Read(entity) is { IsTrigger: true } zone &&
                zone.TriggerAction == action && playerShape.CanCollide(zone);
        }
        var checkpoint = scene.Entities.FirstOrDefault(e => e.Enabled && e.Id == save.ZoneId);
        if (checkpoint is null || SceneBox2D.Read(checkpoint) is not { IsTrigger: true, TriggerAction: 6 } checkpointShape ||
            !playerShape.CanCollide(checkpointShape) || save.Collected.Any(id => !Compatible(id, 1)) ||
            save.UsedHealing.Any(id => !Compatible(id, 5)))
            throw new InvalidDataException("Saved checkpoint or pickup identities changed.");
        // Save v1 has no live player rotation. Refuse only contact that is impossible
        // in any orientation, without rejecting legitimate swept boundary captures.
        if (ImpossibleCheckpointContact(save, player, playerShape, checkpoint, checkpointShape))
            throw new InvalidDataException(EditorLocalization.Get("GameCheckpointPositionIncompatible"));
        var savedKeys=save.Session.ToDictionary(value=>value.Key,value=>value.Value,StringComparer.Ordinal);
        EngineRuntimeService.ValidateReservedWorldState(scene.Entities,savedKeys);
        foreach(var value in save.WorldObjects??[])
        {
            var level=catalog.SingleOrDefault(s=>s.SceneId==value.SceneId);
            var target=level?.Entities.SingleOrDefault(e=>e.Id==value.EntityId);
            if(level is null||target is null||!ForgeSceneTransform2D.PersistWorld(target)||!SceneWorldPersistence.Eligible(level.Entities,ScenePlayer.Read(level).Id,target)||
                !SceneWorldPersistence.ValidSaved(target,ScenePlayer.Read(level).Id,value,key=>savedKeys.GetValueOrDefault(key)))
                throw new InvalidDataException(ProjectItems.L("Сохраняемый объект изменился или отсутствует.","Saved world object changed or is missing."));
        }
        var session = GraphSessionState.FromValues(save.Session.Select(value => new KeyValuePair<string, int>(value.Key, value.Value)));
        return (scene, new(save.PlayerId, save.ZoneId, new Vector(save.X, save.Y),
            save.Collected.ToArray(), save.UsedHealing.ToArray(), session, save.Health,save.WorldObjects?.ToArray()));
    }

    /// <summary>Conservative full-collider envelopes reject a stale pose only if contact is impossible.</summary>
    private static bool ImpossibleCheckpointContact(CheckpointSave save, ForgeSceneEntity player, SceneBox2D playerShape,
        ForgeSceneEntity checkpoint, SceneBox2D checkpointShape)
    {
        static double Radius(SceneBox2D shape, ForgeTransform2D pose)
        {
            double x=(Math.Abs(shape.OffsetX)+shape.Width/2)*Math.Abs(pose.ScaleX);
            double y=(Math.Abs(shape.OffsetY)+shape.Height/2)*Math.Abs(pose.ScaleY);
            return Math.Sqrt(x*x+y*y);
        }
        var playerPose=ForgeSceneTransform2D.Read(player);
        var zonePose=ForgeSceneTransform2D.Read(checkpoint);
        double reach=Radius(playerShape,playerPose)+Radius(checkpointShape,zonePose);
        double dx=save.X-zonePose.PositionX,dy=save.Y-zonePose.PositionY;
        double distance=Math.Sqrt(dx*dx+dy*dy);
        // Unknown/overflowed envelope is not proof; ordinary scene validation still applies.
        return double.IsFinite(distance)&&double.IsFinite(reach)&&distance>reach+.01;
    }
}
