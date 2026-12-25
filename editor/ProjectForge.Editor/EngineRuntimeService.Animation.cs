using System.Text;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private readonly Dictionary<ulong, SpriteAnimationCursor> _spriteAnimations = new();

    /// <summary>Registers a playback cursor and submits frame zero through the native Sprite2D ABI.</summary>
    private void InitializeSprite(ForgeSceneEntity sceneEntity, ulong handle)
    {
        if (SceneSpriteAnimation.Read(sceneEntity) is { } clip)
        {
            var cursor = new SpriteAnimationCursor(clip);
            _spriteAnimations.Add(handle, cursor);
            SetSpriteFrame(handle, cursor.Current);
        }
        else if (ForgeSceneSprite2D.ReadAssetPath(sceneEntity) is { Length: > 0 } sprite)
            SetSpriteFrame(handle, sprite);
    }

    /// <summary>Updates the live ECS component only when its visible frame actually changes.</summary>
    private void AdvanceSpriteAnimations(uint executedSteps, bool moving)
    {
        if (executedSteps == 0) return;
        foreach (var (handle, cursor) in _spriteAnimations)
        {
            var previous = cursor.Current;
            cursor.Advance(executedSteps, moving && handle == _controlledEntity);
            if (previous != cursor.Current) SetSpriteFrame(handle, cursor.Current);
        }
    }

    /// <summary>Apply a graph's validated animation action to the same live native Sprite2D cursor.</summary>
    private void ControlSpriteAnimation(Guid target, GraphAnimationAction action)
    {
        var handle = _entityHandles.FirstOrDefault(item => item.Key == target).Value;
        if (!_spriteAnimations.TryGetValue(handle, out var cursor)) return;
        switch (action)
        {
            case GraphAnimationAction.Pause: cursor.Pause(); break;
            case GraphAnimationAction.Resume: cursor.Resume(); break;
            case GraphAnimationAction.Restart:
                string previous = cursor.Current;
                cursor.Restart();
                if (previous != cursor.Current) SetSpriteFrame(handle, cursor.Current);
                break;
        }
    }

    /// <summary>Copies the bounded UTF-8 asset reference through the ABI; both render paths consume ECS snapshots.</summary>
    private unsafe void SetSpriteFrame(ulong entity, string path)
    {
        var bytes = Encoding.UTF8.GetBytes(path);
        fixed (byte* pointer = bytes)
            ThrowIfFailed(ForgeNative.SetEntitySprite2D(_engine, _world, entity, (IntPtr)pointer,
                checked((uint)bytes.Length)), "Forge_SetEntitySprite2D");
    }
}
