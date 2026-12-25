using System.Text.Json;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Author opt-in on each scene; old scenes and malformed values default to no disk writes.</summary>
internal static class SceneCheckpointAutosave
{
    private const string Key = "forge.game.autosaveCheckpoint";

    internal static bool Read(ForgeSceneManifest? scene) =>
        scene?.Settings is { } settings && settings.TryGetValue(Key, out var value) &&
        (value is true || value is JsonElement { ValueKind: JsonValueKind.True });

    /// <summary>Copy scene settings to preserve undo history.</summary>
    internal static ForgeSceneManifest Write(ForgeSceneManifest scene, bool enabled)
    {
        var settings = new Dictionary<string, object?>(scene.Settings ?? new());
        if (enabled) settings[Key] = true;
        else settings.Remove(Key);
        return scene with { Settings = settings };
    }
}

/// <summary>Standalone-only checkpoint observer; processes each new reach once, even on a failed write.</summary>
internal sealed class GameCheckpointAutosave(CheckpointSaveStore store, Guid project)
{
    private EngineRuntimeService? _world;
    private ulong _revision;

    /// <summary>Returns true only when a new checkpoint was written. Errors propagate for UI reporting.</summary>
    internal bool Observe(EngineRuntimeService world, ForgeSceneManifest scene)
    {
        if (!ReferenceEquals(world, _world))
        {
            _world = world;
            _revision = 0;
        }
        if (_revision == world.CheckpointRevision) return false;
        _revision = world.CheckpointRevision;
        if (!SceneCheckpointAutosave.Read(scene) || world.CaptureCheckpoint() is not { } checkpoint)
            return false;
        store.Save(GameCheckpointPersistence.Capture(project, scene.SceneId, checkpoint));
        return true;
    }
}
