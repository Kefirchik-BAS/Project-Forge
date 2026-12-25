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
        Format = CheckpointSaveCodec.Format, Version = CheckpointSaveCodec.Version,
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
        if (!Compatible(save.ZoneId, 6) || save.Collected.Any(id => !Compatible(id, 1)) ||
            save.UsedHealing.Any(id => !Compatible(id, 5)))
            throw new InvalidDataException("Saved checkpoint or pickup identities changed.");
        var session = GraphSessionState.FromValues(save.Session.Select(value => new KeyValuePair<string, int>(value.Key, value.Value)));
        return (scene, new(save.PlayerId, save.ZoneId, new Vector(save.X, save.Y),
            save.Collected.ToArray(), save.UsedHealing.ToArray(), session));
    }
}
