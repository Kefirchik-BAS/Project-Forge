using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Read-only snapshot of the last successful dispatch and any subsequent graph fault.</summary>
internal sealed record LogicDebugSnapshot(string EventType, Guid? EntityId, GraphTraceNode[] Trace,
    GraphVariableValue[] Variables, string? Message, string? Error, string? Key = null);

internal sealed partial class EngineRuntimeService
{
    private GraphInstance? _logic;
    private (bool Reset, Guid? Target, int? Percent) _pendingCamera;

    /// <summary>Consume only the latest camera changes since the last paint, scoped to this world.</summary>
    internal (bool Reset, Guid? Target, int? Percent) TakeCameraChanges()
    {
        var pending = _pendingCamera;
        _pendingCamera = default;
        return pending;
    }

    private SceneAudioPlayback? _sceneAudio;
    private readonly HashSet<Guid> _hiddenVisuals = new();
    private int _logicBudget = GraphCompiler.MaxNodes;
    private string? _logicMessage, _logicFault;
    private bool _logicHasHealth;
    private GraphDispatchResult? _logicLast;
    private string _logicEvent = "";
    private Guid? _logicEventEntity;
    private string? _logicEventKey;
    private LogicDebugSnapshot? _logicStoppedSnapshot;
    internal GraphSessionState SessionState { get; private set; } = new();
    internal bool HasLogicGraph { get; private set; }
    internal long LogicRevision { get; private set; }

    /// <summary>Copies the current graph state only when the editor debugger requests it.</summary>
    internal LogicDebugSnapshot? InspectLogic() => _logicStoppedSnapshot ?? (_logic is { } graph
        ? new(_logicEvent, _logicEventEntity, graph.DescribeTrace(_logicLast?.Trace ?? []),
            graph.InspectVariables(), _logicMessage, _logicFault, _logicEventKey) : null);

    /// <summary>Last graph-authored text or the isolated runtime fault, visible in the preview and standalone HUD.</summary>
    internal string? LogicStatus => _logicFault ?? _logicMessage;

    /// <summary>Creates one graph instance per world before movement/trigger configuration.</summary>
    private void InitializeLogic(CompiledGraph? graph)
    {
        _logic = graph?.Instantiate(session: SessionState);
        HasLogicGraph = graph is not null;
        _logicHasHealth = graph?.HasHealthCommands == true;
    }

    /// <summary>One event sees current committed gameplay counters, never a partial deferred command sequence.</summary>
    private GraphGameSnapshot CaptureGraphGameSnapshot() => new(PlayerHealth, CollectedCount, GoalCount, _controlledEntity == 0 ? 0 : _movementSpeedPercent, _playerWasMoving);

    /// <summary>Executes Start after gameplay initialization but before the first trigger observation.</summary>
    private void StartLogic()
    {
        if (_logic is null) return;
        try { ApplyLogicResult(_logic.Start(CaptureGraphGameSnapshot()), "GraphStart", null); }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }

    /// <summary>Resets a shared budget once per managed update or explicit F6 step.</summary>
    private void ResetLogicBudget() => _logicBudget = GraphCompiler.MaxNodes;

    /// <summary>Dispatches a trigger event without exposing any native or editor authority to the graph.</summary>
    private void ObserveLogicTrigger(Guid other, bool entered)
    {
        if (_logic is null) return;
        try { ApplyLogicResult(entered ? _logic.Enter(other, _logicBudget, CaptureGraphGameSnapshot()) : _logic.Exit(other, _logicBudget, CaptureGraphGameSnapshot()),
            entered ? "GraphTrigger" : "GraphTriggerExit", other); }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }

    private bool _graphPlayerMoving;

    /// <summary>Emit one real controlled-player movement edge after animation changes and before timers.</summary>
    private void ObserveLogicMovement(uint executedSteps, bool moving)
    {
        if (executedSteps == 0 || _controlledEntity == 0 || GameEnded || PendingScene is not null ||
            _logic is not { HasMovementBindings: true } graph || moving == _graphPlayerMoving) return;
        _graphPlayerMoving = moving;
        try { ApplyLogicResult(graph.MovementChanged(moving, _logicBudget, CaptureGraphGameSnapshot()),
            moving ? "GraphMovementStart" : "GraphMovementStop", null); }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }

    /// <summary>Advances graph timers by actual fixed ticks, not wall time. All events consume the shared update budget.</summary>
    private void AdvanceLogicTimers(uint steps)
    {
        if (_logic is not { HasTimers: true } graph || GameEnded || PendingScene is not null) return;
        try
        {
            for (uint tick = 0; tick < steps && !GameEnded && PendingScene is null; tick++)
                foreach (var timer in graph.AdvanceTimerTick())
                {
                    if (GameEnded || PendingScene is not null) break;
                    ApplyLogicResult(graph.FireTimer(timer, _logicBudget, CaptureGraphGameSnapshot()), "GraphTimer", null);
                }
        }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }

    /// <summary>Commits the graph presentation result only after the compiler runtime accepts the whole event.</summary>
    private void ApplyLogicResult(GraphDispatchResult result, string eventType, Guid? entity, string? key = null)
    {
        _logicBudget -= result.Trace.Length;
        if (result.Trace.Length != 0)
        {
            _logicLast = result;
            _logicEvent = eventType;
            _logicEventEntity = entity;
            _logicEventKey = key;
            LogicRevision++;
        }
        if (result.Message is not null) _logicMessage = result.Message;
        // Only a successful event publishes commands. The first terminal outcome wins.
        foreach (var command in result.Commands)
        {
            if (GameEnded || PendingScene is not null) break;
            switch (command.Kind)
            {
                case GraphGameCommandKind.PlayAudio:
                case GraphGameCommandKind.StopAudio:
                case GraphGameCommandKind.SetAudioVolume:
                    _sceneAudio?.Apply(command);
                    break;
                case GraphGameCommandKind.ResetCamera:
                    _pendingCamera = (true, null, null);
                    break;
                case GraphGameCommandKind.FollowCamera:
                    _pendingCamera.Target = command.EntityId;
                    break;
                case GraphGameCommandKind.ZoomCamera:
                    _pendingCamera.Percent = command.Value;
                    break;
                case GraphGameCommandKind.ApplyImpulse2D:
                    ApplyGraphImpulse(command);
                    break;
                case GraphGameCommandKind.PlayerSpeed:
                    SetPlayerSpeedPercent(command.Value);
                    break;
                case GraphGameCommandKind.ChangeHealth:
                    PlayerHealth = Math.Clamp(PlayerHealth + command.Value, 0, 100);
                    GameLost = PlayerHealth == 0;
                    break;
                case GraphGameCommandKind.Win: GameWon = true; _lockedFinish = false; break;
                case GraphGameCommandKind.Lose: PlayerHealth = 0; GameLost = true; break;
                case GraphGameCommandKind.ChangeScene: PendingScene = command.SceneId; break;
                case GraphGameCommandKind.SelectAnimation when command.EntityId is Guid animationTarget && command.AnimationClipId is Guid clipId:
                    SelectSpriteAnimation(animationTarget, clipId);
                    break;
                case GraphGameCommandKind.ControlAnimation when command.EntityId is Guid animationId:
                    ControlSpriteAnimation(animationId, (GraphAnimationAction)command.Value);
                    break;
                case GraphGameCommandKind.SetHudVisible when command.HudElementId is Guid hudId:
                    SetHudVisible(hudId, command.Visible);
                    break;
                case GraphGameCommandKind.SetOpacity when command.EntityId is Guid opacityTarget:
                    // Keep the authored parallax and change only this world's visual alpha.
                    var appearance = _presentations.GetValueOrDefault(opacityTarget, SceneSpritePresentation.Default);
                    _presentations[opacityTarget] = appearance with { OpacityPercent = Math.Clamp(command.Value, 0, 100) };
                    break;
                case GraphGameCommandKind.SetVisible when command.EntityId is Guid entityId:
                    // Rendering only: ECS identity, camera target, physics and trigger state are unchanged.
                    if (command.Visible) _hiddenVisuals.Remove(entityId);
                    else _hiddenVisuals.Add(entityId);
                    break;
            }
        }
    }

    /// <summary>Applies an accepted graph impulse at an event boundary; solver remains pose authority.</summary>
    private void ApplyGraphImpulse(GraphGameCommand command)
    {
        if (!_physicsEnabled || command.EntityId is not Guid id || !_boxes.TryGetValue(id, out var box) ||
            !box.Shape.Dynamic || box.Shape.IsTrigger || box.Shape.Moving ||
            !GraphNodeTypes.ValidImpulse(command.Value, command.SecondaryValue) ||
            !TryFindGraphBody(id, out ulong handle) ||
            ForgeNative.ApplyPhysicsImpulse2D(_engine, _world, handle, command.Value / 10f, command.SecondaryValue / 10f) != 0)
            throw new GraphDiagnosticException("GRAPH_PHYSICS", _logic?.GraphId ?? Guid.Empty, null, "Dynamic 2D body impulse unavailable.");
    }

    /// <summary>Resolve a scene-local entity to its current opaque solver handle.</summary>
    private bool TryFindGraphBody(Guid id, out ulong handle)
    {
        handle = _entityHandles.FirstOrDefault(entity => entity.Key == id).Value;
        return handle != 0;
    }

    /// <summary>Terminates only the faulty graph instance, never the existing native game world.</summary>
    private void StopFaultedLogic(GraphDiagnosticException error)
    {
        _logicFault = EditorLocalization.Format("LogicFault", error.Code, error.NodeId?.ToString("D") ?? "-");
        _logicStoppedSnapshot = InspectLogic();
        _logic = null;
        ClearGraphInput();
        LogicRevision++;
        Console.Error.WriteLine(error);
    }
}
