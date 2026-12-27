using System.Text;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private bool _hasCompletionTransitions;
    private readonly Dictionary<ulong, SpriteAnimationCursor> _spriteAnimations = new();
    private readonly Dictionary<ulong, (SceneAnimationLibrary Library, Guid Active)> _animationLibraries = new();

    /// <summary>Motion edges need individual simulation slices to preserve transitions at collision boundaries.</summary>
    private bool HasAutomaticMotionClip => _animationLibraries.TryGetValue(_controlledEntity, out var state) &&
        state.Library.MovingId.HasValue;

    /// <summary>Registers a playback cursor and submits frame zero through the native Sprite2D ABI.</summary>
    private void InitializeSprite(ForgeSceneEntity sceneEntity, ulong handle)
    {
        if (SceneAnimationLibrary.Read(sceneEntity) is { } library)
        {
            var cursor = new SpriteAnimationCursor(library.Default.Clip);
            _animationLibraries.Add(handle, (library, library.DefaultId));
            _hasCompletionTransitions |= library.Clips.Any(clip => clip.NextId.HasValue && !clip.Clip.Loop);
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
        // An edge displays the new clip's initial pose for this tick. Explicit graph selection
        // is preserved until the next edge, rather than overwritten on every held input tick.
        bool switched = false;
        if (_animationLibraries.TryGetValue(_controlledEntity, out var state) && state.Library.MovingId is Guid moveId &&
            moving != _playerWasMoving)
            switched = SelectSpriteAnimation(_controlledEntity, moving ? moveId : state.Library.DefaultId);
        List<(ulong Handle, Guid Clip)>? transitions = null;
        foreach (var (handle, cursor) in _spriteAnimations)
        {
            if (switched && handle == _controlledEntity) continue;
            var previous = cursor.Current;
            cursor.Advance(executedSteps, moving && handle == _controlledEntity);
            if (previous != cursor.Current) SetSpriteFrame(handle, cursor.Current);
            if (cursor.Finished && _animationLibraries.TryGetValue(handle, out var current) &&
                current.Library.Find(current.Active)?.NextId is Guid next)
                (transitions ??= new()).Add((handle, next));
        }
        // Replace cursors only after enumeration. A new clip displays its initial frame on this tick.
        if (transitions is not null)
            foreach (var transition in transitions)
                SelectSpriteAnimation(transition.Handle, transition.Clip);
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

    /// <summary>Switch only to an authored clip on this entity; repeat selections are idempotent.</summary>
    private void SelectSpriteAnimation(Guid target, Guid clipId)
    {
        var handle = _entityHandles.FirstOrDefault(item => item.Key == target).Value;
        _ = SelectSpriteAnimation(handle, clipId);
    }

    /// <summary>Returns true only when a new live cursor was installed.</summary>
    private bool SelectSpriteAnimation(ulong handle, Guid clipId)
    {
        if (!_animationLibraries.TryGetValue(handle, out var state) || state.Active == clipId ||
            state.Library.Find(clipId) is not { } clip || !_spriteAnimations.TryGetValue(handle, out var previous)) return false;
        var cursor = new SpriteAnimationCursor(clip.Clip);
        _spriteAnimations[handle] = cursor;
        _animationLibraries[handle] = (state.Library, clip.Id);
        if (previous.Current != cursor.Current) SetSpriteFrame(handle, cursor.Current);
        return true;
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
