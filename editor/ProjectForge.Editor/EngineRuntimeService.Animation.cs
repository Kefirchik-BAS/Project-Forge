using System.Text;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private bool _hasCompletionTransitions;
    private readonly List<(Guid Entity, Guid Clip)> _completedAnimationEvents = new();
    private readonly List<(Guid Entity, Guid Clip, Guid Marker, int Order)> _markedAnimationEvents = new();
    private readonly Dictionary<ulong, SpriteAnimationCursor> _spriteAnimations = new();
    private readonly Dictionary<ulong, (SceneAnimationLibrary Library, Guid Active)> _animationLibraries = new();

    /// <summary>Motion edges need individual simulation slices to preserve transitions at collision boundaries.</summary>
    private bool HasAutomaticMotionClip => _animationLibraries.TryGetValue(_controlledEntity, out var state) &&
        state.Library.MovingId.HasValue;

    /// <summary>Registers a playback cursor and submits frame zero through the native Sprite2D ABI.
    /// Return whether the validated animation owns the live source rectangle.</summary>
    private bool InitializeSprite(ForgeSceneEntity sceneEntity, ulong handle,SceneAnimationLibrary? validatedLibrary)
    {
        if (validatedLibrary is { } library)
        {
            var cursor = new SpriteAnimationCursor(library.Default.Clip);
            _animationLibraries.Add(handle, (library, library.DefaultId));
            _hasCompletionTransitions |= library.Clips.Any(clip => clip.NextId.HasValue && !clip.Clip.Loop);
            _spriteAnimations.Add(handle, cursor);
            SetSpriteFrame(handle, cursor.Current);
            return true;
        }
        if (ForgeSceneSprite2D.ReadAssetPath(sceneEntity) is { Length: > 0 } sprite)
            SetSpriteFrame(handle, sprite);
        return false;
    }

    /// <summary>Updates the live ECS component only when its visible frame actually changes.</summary>
    private void AdvanceSpriteAnimations(uint executedSteps, bool moving)
    {
        _completedAnimationEvents.Clear();
        _markedAnimationEvents.Clear();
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
            bool finishedBefore = cursor.Finished;
            if (executedSteps == 1 && cursor.HasMarkers && _logic is { HasAnimationMarkerBindings: true } markerGraph)
            {
                var visits = cursor.AdvanceMarked(moving && handle == _controlledEntity);
                if (visits.Initial is not null || visits.Entered is not null)
                {
                    Guid entity = _entityIndex.IdOrDefault(handle);
                    if (entity != Guid.Empty && _animationLibraries.TryGetValue(handle, out var marked))
                    {
                        if (visits.Initial is {} initial && markerGraph.HasAnimationMarker(entity, initial.Id))
                            _markedAnimationEvents.Add((entity, marked.Active, initial.Id, 0));
                        if (visits.Entered is {} entered && markerGraph.HasAnimationMarker(entity, entered.Id))
                            _markedAnimationEvents.Add((entity, marked.Active, entered.Id, 1));
                    }
                }
            }
            else cursor.Advance(executedSteps, moving && handle == _controlledEntity);
            if (previous != cursor.Current) SetSpriteFrame(handle, cursor.Current);
            if (!finishedBefore && cursor.Finished && _animationLibraries.TryGetValue(handle, out var current))
            {
                if (current.Library.Find(current.Active)?.NextId is Guid next)
                    (transitions ??= new()).Add((handle, next));
                if (_logic is { HasAnimationCompletionBindings: true } graph)
                {
                    Guid entity = _entityIndex.IdOrDefault(handle);
                    if (entity != Guid.Empty && graph.HasAnimationCompletion(entity, current.Active))
                        _completedAnimationEvents.Add((entity, current.Active));
                }
            }
        }
        // Replace cursors only after enumeration. A new clip displays its initial frame on this tick.
        if (transitions is not null)
            foreach (var transition in transitions)
                SelectSpriteAnimation(transition.Handle, transition.Clip);
    }

    /// <summary>Dispatch ordered marker visits before completion events; commands cannot change already observed visits.</summary>
    private void ObserveLogicAnimationMarkers()
    {
        if (_markedAnimationEvents.Count == 0 || _logic is not { } graph) return;
        _markedAnimationEvents.Sort((a,b) => a.Entity != b.Entity ? a.Entity.CompareTo(b.Entity) : a.Order.CompareTo(b.Order));
        try
        {
            foreach (var visit in _markedAnimationEvents)
            {
                if (GameEnded || PendingScene is not null || _logic != graph) break;
                ApplyLogicResult(graph.AnimationMarker(visit.Entity, visit.Marker, _logicBudget, CaptureGraphGameSnapshot()),
                    "GraphAnimationMarker", visit.Entity, sourceClipId: visit.Clip, sourceMarkerId: visit.Marker);
            }
        }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
        finally { _markedAnimationEvents.Clear(); }
    }

    /// <summary>Dispatch recorded one-shot edges after all animation cursors and movement have advanced.</summary>
    private void ObserveLogicAnimationCompleted()
    {
        if (_completedAnimationEvents.Count == 0 || _logic is not { } graph) return;
        _completedAnimationEvents.Sort((a,b) => a.Entity != b.Entity ? a.Entity.CompareTo(b.Entity) : a.Clip.CompareTo(b.Clip));
        try
        {
            foreach (var completion in _completedAnimationEvents)
            {
                if (GameEnded || PendingScene is not null || _logic != graph) break;
                ApplyLogicResult(graph.AnimationCompleted(completion.Entity, completion.Clip, _logicBudget, CaptureGraphGameSnapshot()),
                    "GraphAnimationCompleted", completion.Entity, sourceClipId: completion.Clip);
            }
        }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
        finally { _completedAnimationEvents.Clear(); }
    }

    /// <summary>Apply a graph's validated animation action to the same live native Sprite2D cursor.</summary>
    private void ControlSpriteAnimation(Guid target, GraphAnimationAction action)
    {
        var handle = _entityIndex.HandleOrDefault(target);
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

    /// <summary>Expose only live committed cursor identity to the graph; missing or retired entities are unavailable.</summary>
    bool ProjectForge.VisualLogic.IGraphAnimationReader.TryReadActiveAnimation(Guid entity, out Guid clip)
    {
        clip=Guid.Empty;
        if(_disposed||!TryFindGraphBody(entity,out ulong handle)||!_spriteAnimations.ContainsKey(handle)||
            !_animationLibraries.TryGetValue(handle,out var state)) return false;
        clip=state.Active; return true;
    }

    /// <summary>Read the current fixed-tick cursor without changing playback or dispatching commands.</summary>
    bool IGraphAnimationStateReader.TryReadAnimationState(Guid entity,out GraphAnimationSample sample)
    {
        sample=default;
        return !_disposed && TryFindGraphBody(entity,out ulong handle) && TryReadAnimationSample(handle,out sample);
    }

    /// <summary>Share the exact committed cursor sample with read-only graph and preview diagnostics.</summary>
    private bool TryReadAnimationSample(ulong handle,out GraphAnimationSample sample)
    {
        sample=default;
        if(!_spriteAnimations.TryGetValue(handle,out var cursor) ||
            !_animationLibraries.TryGetValue(handle,out var state)) return false;
        sample=new(state.Active,cursor.CurrentIndex+1,cursor.FrameCount,cursor.SequenceIndex+1,
            cursor.SequenceLength,cursor.ProgressPercent,cursor.Paused,cursor.Finished);
        return true;
    }

    /// <summary>Number of live named cursors; independent of renderer visibility.</summary>
    internal int AnimationInspectionCount => _disposed ? 0 : _animationLibraries.Count;

    /// <summary>Bounded read-only view in scene order; no enumeration or allocation when the inspector is hidden.</summary>
    internal AnimationInspectionRow[] InspectAnimationStates(int limit)
    {
        if(_disposed || limit<=0 || _animationLibraries.Count==0)return [];
        var result=new List<AnimationInspectionRow>(Math.Min(Math.Min(limit,32),_animationLibraries.Count));
        foreach(var entity in _entityHandles)
        {
            if(!TryReadAnimationSample(entity.Value,out var sample))continue;
            var library=_animationLibraries[entity.Value].Library;
            var clip=library.Find(sample.ClipId);
            if(clip is null)continue;
            result.Add(new(entity.Key,entity.Name,clip.Name,sample));
            if(result.Count>=Math.Min(limit,32))break;
        }
        return result.ToArray();
    }

    /// <summary>A bounded live diagnostic row, not persisted scene state.</summary>
    internal readonly record struct AnimationInspectionRow(Guid EntityId,string EntityName,string ClipName,GraphAnimationSample Sample);

    /// <summary>Switch only to an authored clip on this entity; repeat selections are idempotent.</summary>
    private void SelectSpriteAnimation(Guid target, Guid clipId)
    {
        var handle = _entityIndex.HandleOrDefault(target);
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
