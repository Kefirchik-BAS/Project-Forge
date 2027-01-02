namespace ProjectForge.VisualLogic;

/// <summary>Only these bounded game commands can leave the graph runtime.</summary>
public enum GraphGameCommandKind { ChangeHealth, Win, Lose, ChangeScene, SetVisible, SetHudVisible, PlayAudio, StopAudio, SetAudioVolume, FollowCamera, ZoomCamera, ResetCamera, ControlAnimation, SelectAnimation, PlayerSpeed, ApplyImpulse2D, SetOpacity, BreakJoint2D, CreateJoint2D, SetVelocity2D, SetAngularVelocity2D, ApplyAngularImpulse2D, SetPosition2D, SetRotation2D, Translate2D, Rotate2D, SetScale2D, SetLightIntensity, SetAmbientLight, SetMirror, ParticleBurst, SetTint, SetColor3D, SetVisible3D, SetVelocity3D, SetAngularVelocity3D, ApplyImpulse3D, ApplyAngularImpulse3D, SetPosition3D, Translate3D, SetScale3D, SetRotation3D, Rotate3D, SetLightCone, SetLightRadius, SetLightColor, SetLightTint, PlayMaterialAudio, SetHudText, SetHudButtonText, SetHudButtonEnabled, SendBehaviourInt }

/// <summary>Allowlisted sprite playback actions, independent of entity pose, visibility and game pause.</summary>
public enum GraphAnimationAction { Pause = 0, Resume = 1, Restart = 2 }

/// <summary>Typed command produced by a successful graph event, not an arbitrary engine procedure.</summary>
public readonly record struct GraphGameCommand(GraphGameCommandKind Kind, int Value = 0, Guid? SceneId = null, Guid? EntityId = null, bool Visible = true, Guid? HudElementId = null, string? AudioAsset = null, bool LoopAudio = false, Guid? AnimationClipId = null, int SecondaryValue = 0, GraphJointCreation? Joint = null, int TertiaryValue = 0, string? HudText = null, string? BehaviourSignal = null);

/// <summary>Center-to-center creation descriptor. Frequency is tenths of Hz, damping is a percentage.</summary>
public readonly record struct GraphJointCreation(Guid Owner, Guid Target, int Length, bool Spring,
    int HertzTenths, int DampingPercent, bool CollideConnected)
{
    /// <summary>Valid parameters; live body membership is checked by the compiler and native host.</summary>
    public bool IsValid => Owner != Guid.Empty && Target != Guid.Empty && Owner != Target &&
        GraphNodeTypes.ValidJointThreshold(Length) && HertzTenths is >= 0 and <= 300 &&
        (!Spring || HertzTenths >= 1) && DampingPercent is >= 0 and <= 100;
}

/// <summary>Bounded dispatch result for the HUD, validated gameplay actions and a future debugger.</summary>
public sealed record GraphDispatchResult(string? Message, Guid[] Trace)
{
    public GraphGameCommand[] Commands { get; init; } = [];
    public GraphFunctionCallTrace[] FunctionCalls { get; init; } = [];
    public int OmittedFunctionCalls { get; init; }
    public GraphNodeValueTrace[] NodeValues { get; init; } = [];
    public int OmittedNodeValues { get; init; }
}

/// <summary>A copied variable value and stable identity for read-only debugging.</summary>
public readonly record struct GraphVariableValue(Guid Id, string Name, int Value);

/// <summary>Actual integer state observed at one successfully dispatched node, not an end-of-event reconstruction.</summary>
public readonly record struct GraphNodeValueTrace(int Step, Guid NodeId, Guid? VariableId, string Subject,
    bool IsSession, int Before, int? Operand, int After, bool? Condition)
{
    /// <summary>The actual entry (also for a function reached by successive input listeners).</summary>
    public Guid EventEntryId { get; init; }
    public Guid? EventOwnerId { get; init; }
    public bool EventOwnershipKnown { get; init; }
    /// <summary>Exact resolved operand source, not a reconstruction from post-event variables.</summary>
    public bool OperandFromVariable { get; init; }
    public Guid? OperandVariableId { get; init; }
    public string? OperandVariableName { get; init; }
}

/// <summary>One completed invocation in entry order; arguments are copied before its body runs, results before returning.</summary>
public sealed record GraphFunctionCallTrace(Guid CallNodeId, Guid FunctionId, string Name, int Depth,
    GraphVariableValue[] Inputs, GraphVariableValue[] Outputs);

/// <summary>Maps a traced node UUID to its source node type without exposing compiled instructions.</summary>
public readonly record struct GraphTraceNode(Guid Id, string Type);

/// <summary>Route between current 2D positions within endpoint bounds plus the authored padding.</summary>
public readonly record struct GraphTileRouteQuery(Guid From,Guid To,int PaddingCells);

/// <summary>Optional bounded read-only tile navigation provider, independent of native physics.</summary>
public interface IGraphTileRouteReader
{
    /// <summary>True means the search completed; steps is -1 for a miss or 0–16383 for a complete shortest route.</summary>
    bool TryReadTileRoute(in GraphTileRouteQuery query,out int steps);
}

/// <summary>Finite segment between the current world positions of two authored entities.</summary>
public readonly record struct GraphRayQuery(Guid From, Guid To, int Layer, int Mask, bool IncludeSensors)
{
    /// <summary>For generated game NPC proximity checks, equal centers have no intervening segment.</summary>
    public bool CoincidentClear { get; init; }
}

/// <summary>Optional host-only reader of actual native physics; no mutable engine access.</summary>
public interface IGraphRayReader
{
    /// <summary>True means completed, hit indicates intersection. False is unavailability, not a miss.</summary>
    bool TryReadRay(in GraphRayQuery query, out bool hit);
}

/// <summary>Finite segment between scene-local 3D object identities, not 2D entities.</summary>
public readonly record struct GraphRay3DQuery(Guid From, Guid To, int Mask);

/// <summary>Two authored physical 3D objects, queried against the last completed solver step.</summary>
public readonly record struct GraphLastContact3DQuery(Guid From,Guid To);

/// <summary>Read completed Jolt solve contacts; not a persistent overlap or enter/exit event.</summary>
public interface IGraphLastContact3DReader
{
    /// <summary>Return true for a completed query and distinguish absence from unavailable backend.</summary>
    bool TryReadLastContact3D(in GraphLastContact3DQuery query,out bool contacting);
}

/// <summary>Two live physical scene objects and a non-consuming persistent contact set (0/1/2).</summary>
public readonly record struct GraphPersistentContact3DQuery(Guid From,Guid To,int Set);

/// <summary>Optional ABI 1.26 solver pair provider; unavailable does not mean separated.</summary>
public interface IGraphPersistentContact3DReader
{
    /// <summary>Return true only for a completed query of the selected set.</summary>
    bool TryReadPersistentContact3D(in GraphPersistentContact3DQuery query,out bool contacting);
}

/// <summary>Two live physical scene objects and a non-consuming non-solid trigger snapshot (0/1/2).</summary>
public readonly record struct GraphSensorContact3DQuery(Guid From,Guid To,int Set);

/// <summary>Independent trigger pair provider (ABI 1.28+); unavailable is not a miss.</summary>
public interface IGraphSensorContact3DReader
{
    /// <summary>Return true only for the completed selected sensor set.</summary>
    bool TryReadSensorContact3D(in GraphSensorContact3DQuery query,out bool contacting);
}

/// <summary>Actual collider support sweep beneath a live physical object.</summary>
public readonly record struct GraphGround3DQuery(Guid Source,int DistanceMm,int NormalPercent,int Mask);

/// <summary>Read-only support query; unavailable is not a negative result.</summary>
public interface IGraphGround3DReader
{
    /// <summary>True means completed, supported distinguishes a hit from a miss.</summary>
    bool TryReadGround3D(in GraphGround3DQuery query,out bool supported);
}

/// <summary>Sphere centred on a live 3D object; attached source collider is ignored by the host.</summary>
public readonly record struct GraphSphere3DQuery(Guid Center,int RadiusTenths,int Mask);

/// <summary>Read-only complete count from the scene's Jolt solver; unavailable is not empty.</summary>
public interface IGraphSphere3DReader
{
    /// <summary>Returns the number of unique overlapping live colliders, in range 0–256.</summary>
    bool TryReadSphere3D(in GraphSphere3DQuery query,out int count);
}


/// <summary>Optional immutable read-only adapter for the owning native 3D solver.</summary>
public interface IGraphRay3DReader
{
    /// <summary>True means completed; hit distinguishes intersection from a miss. False means unavailable.</summary>
    bool TryReadRay3D(in GraphRay3DQuery query, out bool hit);
}

/// <summary>Oriented rectangle centered on a live entity, with world-unit half extents.</summary>
public readonly record struct GraphAreaQuery(Guid Center, int HalfWidth, int HalfHeight, int Layer, int Mask, bool IncludeSensors);

/// <summary>Optional read-only host adapter for the native geometric area query.</summary>
public interface IGraphAreaReader
{
    /// <summary>True means completed, overlap distinguishes a nonempty snapshot from an empty one.</summary>
    bool TryReadArea(in GraphAreaQuery query, out bool overlap);
}

/// <summary>Live constraint sample; an available missing joint is default.</summary>
public readonly record struct GraphJointSample(bool Exists, double Length);

/// <summary>Optional read-only host adapter for the owning solver's current distance joint.</summary>
public interface IGraphJointReader
{
    /// <summary>Returns true on an available query, false on unsupported or invalid physics.</summary>
    bool TryReadJoint(Guid owner, out GraphJointSample sample);
}

/// <summary>Optional read-only provider of actual dynamic-body speed, in metres per second.</summary>
public interface IGraphBodySpeedReader
{
    /// <summary>Returns true for an available live body, including zero speed; false if unavailable.</summary>
    bool TryReadBodySpeed(Guid entity,out double speed);
}

/// <summary>Separately identifies 3D dynamic bodies and chooses linear m/s or angular rad/s magnitude.</summary>
public interface IGraphBodySpeed3DReader
{
    /// <summary>True for finite available native speed (including zero); false cannot substitute for a low speed.</summary>
    bool TryReadBodySpeed3D(Guid objectId,bool angular,out double speed);
}

/// <summary>Read-only native world pose. Positions and angle use world units and degrees; scales are factors.</summary>
public readonly record struct GraphTransformSample(double X,double Y,double Degrees,double ScaleX,double ScaleY)
{
    /// <summary>Convert one known finite field to Int32, using nearest integer, ties away from zero.</summary>
    internal bool TryReadInt(string? source,out int result)
    {
        result=0;
        double raw=source switch
        {
            "position_x"=>X, "position_y"=>Y, "rotation_degrees"=>Degrees,
            "scale_x_percent"=>ScaleX*100, "scale_y_percent"=>ScaleY*100, _=>double.NaN
        };
        double rounded=Math.Round(raw,MidpointRounding.AwayFromZero);
        if (!double.IsFinite(rounded) || rounded<int.MinValue || rounded>int.MaxValue) return false;
        result=(int)rounded;
        return true;
    }
}

/// <summary>Optional gameplay eligibility for proximity without hiding an object's last readable pose.</summary>
public interface IGraphProximityFilter
{
    bool IsProximityTarget(Guid entity);
}

/// <summary>World-local reader of committed native pose; graph commands remain deferred until dispatch succeeds.</summary>
public interface IGraphTransformReader
{
    /// <summary>Returns false for a missing object or unavailable native transform.</summary>
    bool TryReadTransform(Guid entity,out GraphTransformSample sample);
}

/// <summary>Committed world position in metres, independent of the 2D entity namespace and physics backend.</summary>
public readonly record struct GraphPosition3DSample(double X,double Y,double Z)
{
    /// <summary>Round the selected coordinate to signed tenths of a metre, rejecting invalid or overflowing poses.</summary>
    internal bool TryReadInt(string? source,out int result)
    {
        result=0;
        if(!double.IsFinite(X)||!double.IsFinite(Y)||!double.IsFinite(Z))return false;
        double raw=source switch {"position_x"=>X,"position_y"=>Y,"position_z"=>Z,_=>double.NaN};
        double rounded=Math.Round(raw*10,MidpointRounding.AwayFromZero);
        if(!double.IsFinite(rounded)||rounded<int.MinValue||rounded>int.MaxValue)return false;
        result=(int)rounded;return true;
    }
}

/// <summary>Read-only native spatial position provider; no authored fallback.</summary>
public interface IGraphPosition3DReader
{
    /// <summary>False for missing, disabled or unavailable native objects.</summary>
    bool TryReadPosition3D(Guid objectId,out GraphPosition3DSample sample);
}

/// <summary>Native Euler angles in degrees and dimensionless scale, independent of world position.</summary>
public readonly record struct GraphPose3DSample(double RotationX,double RotationY,double RotationZ,double ScaleX,double ScaleY,double ScaleZ)
{
    /// <summary>Round angles to signed degrees or scale to percent; reject invalid and overflowing poses.</summary>
    internal bool TryReadInt(string? source,out int result)
    {
        result=0;
        if(!double.IsFinite(RotationX)||!double.IsFinite(RotationY)||!double.IsFinite(RotationZ)||
            !double.IsFinite(ScaleX)||!double.IsFinite(ScaleY)||!double.IsFinite(ScaleZ)||
            ScaleX<=0||ScaleY<=0||ScaleZ<=0)return false;
        double raw=source switch
        {
            "rotation_x_degrees"=>RotationX,"rotation_y_degrees"=>RotationY,"rotation_z_degrees"=>RotationZ,
            "scale_x_percent"=>ScaleX*100,"scale_y_percent"=>ScaleY*100,"scale_z_percent"=>ScaleZ*100,_=>double.NaN
        };
        double rounded=Math.Round(raw,MidpointRounding.AwayFromZero);
        if(!double.IsFinite(rounded)||rounded<int.MinValue||rounded>int.MaxValue)return false;
        result=(int)rounded;return true;
    }
}

/// <summary>Read-only native spatial orientation/scale provider with no authored fallback.</summary>
public interface IGraphPose3DReader
{
    /// <summary>Read a live enabled object; false if its native pose is unavailable.</summary>
    bool TryReadPose3D(Guid objectId,out GraphPose3DSample sample);
}

/// <summary>Reads the committed entity-local active animation clip before deferred commands are applied.</summary>
public interface IGraphAnimationReader
{
    bool TryReadActiveAnimation(Guid entity, out Guid clip);
}

/// <summary>Exact committed cursor state; frame and sequence positions are one-based.</summary>
public readonly record struct GraphAnimationSample(Guid ClipId,int FrameNumber,int FrameCount,int SequenceNumber,
    int SequenceLength,int ProgressPercent,bool Paused,bool Finished)
{
    /// <summary>Read a bounded integer field; malformed snapshots or unknown fields are unavailable.</summary>
    public bool TryReadInt(string? source,out int value)
    {
        value=0;
        if(ClipId==Guid.Empty || FrameNumber<1 || FrameNumber>FrameCount || SequenceNumber<1 ||
            SequenceNumber>SequenceLength || ProgressPercent<0 || ProgressPercent>100 ||
            Finished!=(ProgressPercent==100) || !GraphNodeTypes.IsAnimationReadSource(source))
            return false;
        value=source switch
        {
            "frame"=>FrameNumber,"frame_count"=>FrameCount,"sequence"=>SequenceNumber,
            "sequence_length"=>SequenceLength,"progress_percent"=>ProgressPercent,
            "paused"=>Paused?1:0,"finished"=>Finished?1:0,_=>0
        };
        return true;
    }
}

/// <summary>Optional extension for live cursor samples; existing identity-only providers remain compatible.</summary>
public interface IGraphAnimationStateReader : IGraphAnimationReader
{
    bool TryReadAnimationState(Guid entity,out GraphAnimationSample sample);
}

/// <summary>Immutable host counters captured at the start of one event, before deferred game commands.</summary>
public readonly record struct GraphGameSnapshot(int Health, int Collected, int Goal, int SpeedPercent = 100, bool PlayerMoving = false)
{
    /// <summary>Optional world-local read-only physics provider for the duration of dispatch.</summary>
    public IGraphRayReader? RayReader { get; init; }

    /// <summary>Current scene tile map and live entity poses, with no mutable world access.</summary>
    public IGraphTileRouteReader? TileRouteReader { get; init; }


    /// <summary>Separate provider for 3D scene-local geometry.</summary>
    public IGraphRay3DReader? Ray3DReader { get; init; }

    /// <summary>Optional spherical overlap provider from the scene's live 3D solver.</summary>
    public IGraphSphere3DReader? Sphere3DReader { get; init; }
    public IGraphLastContact3DReader? LastContact3DReader { get; init; }
    /// <summary>Persistent pair state and last-tick transitions from the same world.</summary>
    public IGraphPersistentContact3DReader? PersistentContact3DReader { get; init; }
    /// <summary>Optional native non-solid trigger reader, never used for ordinary contacts.</summary>
    public IGraphSensorContact3DReader? SensorContact3DReader { get; init; }
    public IGraphGround3DReader? Ground3DReader { get; init; }

    /// <summary>Optional world-local area provider; unavailable does not mean empty.</summary>
    public IGraphAreaReader? AreaReader { get; init; }

    /// <summary>Optional joint reader; unavailable must not be interpreted as a broken joint.</summary>
    public IGraphJointReader? JointReader { get; init; }

    /// <summary>Optional exact solver speed reader, before the event commits deferred game commands.</summary>
    public IGraphBodySpeedReader? BodySpeedReader { get; init; }

    /// <summary>Optional 3D solver provider, isolated from the 2D entity namespace.</summary>
    public IGraphBodySpeed3DReader? BodySpeed3DReader { get; init; }

    /// <summary>Optional committed live pose reader, independent of the physics backend.</summary>
    public IGraphTransformReader? TransformReader { get; init; }

    /// <summary>Optional local animation state provider, independent of the renderer or physics.</summary>
    public IGraphAnimationReader? AnimationReader { get; init; }

    /// <summary>Optional live native 3D position provider, including nonphysical objects.</summary>
    public IGraphPosition3DReader? Position3DReader { get; init; }
    public IGraphPose3DReader? Pose3DReader { get; init; }

    /// <summary>Retain the original three-counter constructor for callers of the earlier graph surface.</summary>
    public GraphGameSnapshot(int health, int collected, int goal) : this(health, collected, goal, 100, false) { }

    /// <summary>Retain three-counter deconstruction for earlier graph clients.</summary>
    public void Deconstruct(out int health, out int collected, out int goal)
    {
        health = Health; collected = Collected; goal = Goal;
    }

    /// <summary>Reads an allowlisted valid counter without granting write access to gameplay state.</summary>
    internal bool TryRead(string? source, out int value)
    {
        value = source switch { "health" => Health, "collected" => Collected, "goal" => Goal, "speed_percent" => SpeedPercent, "player_moving" => PlayerMoving ? 1 : 0, _ => -1 };
        return value >= 0 && (source != "health" || value <= 100) && (source != "speed_percent" || value <= 400);
    }
}

/// <summary>One world's state. No file, network, process, reflection or external execution capability.</summary>
public sealed class GraphInstance
{
    private readonly CompiledGraph _graph;
    private readonly GraphSessionState _session;
    private readonly int _maxSteps;
    private int[] _values;
    private readonly int[] _timerRemaining;
    private readonly int[] _watchedValues;
    // Only due entries are stored; consuming one also yields its compiled instruction.
    private Dictionary<Guid, int>? _dueTimers;
    public Guid GraphId => _graph.GraphId;
    public bool HasTimers => _graph.HasTimers;
    public bool HasKeyBindings => _graph.HasKeyBindings;
    public bool HasUiBindings => _graph.HasUiBindings;
    public bool HasMovementBindings => _graph.HasMovementBindings;
    public bool HasAnimationCompletionBindings => _graph.HasAnimationCompletionBindings;
    public bool HasAnimationMarkerBindings => _graph.HasAnimationMarkerBindings;
    private bool _started;
    public const int MaxFunctionCallTrace = 16;
    /// <summary>Opt-in debugger capture; no per-call snapshot allocation when disabled.</summary>
    public bool CaptureFunctionCalls { get; set; }
    public const int MaxNodeValueTrace = 64;
    /// <summary>Opt-in recording of selected integer writes and comparisons; no snapshot allocation by default.</summary>
    public bool CaptureNodeValues { get; set; }

    internal GraphInstance(CompiledGraph graph, int maxSteps, GraphSessionState? session)
    {
        if (maxSteps is < 1 or > GraphCompiler.MaxExecutionSteps) throw new ArgumentOutOfRangeException(nameof(maxSteps));
        _graph = graph;
        _session = session ?? new GraphSessionState();
        _maxSteps = maxSteps;
        _values = (int[])graph.InitialValues.Clone();
        _timerRemaining = graph.Timers.Select(timer => timer.IntervalTicks).ToArray();
        _watchedValues=graph.SessionWatchKeys is not null||graph.Timers.Any(t=>t.WatchSlot>=0)
            ? graph.Timers.Select(t=>t.WatchKey is string key?_session.Read(key):t.WatchSlot<0?0:_values[t.WatchSlot]).ToArray() : [];
    }

    /// <summary>Dispatches the world start event at most once.</summary>
    public GraphDispatchResult Start(GraphGameSnapshot? game = null)
    {
        if (_started) return new(null, []);
        var result = Dispatch(_graph.Start, _maxSteps, game);
        _started = true;
        return result;
    }

    /// <summary>Dispatches an authored trigger entry; absent event bindings perform no work.</summary>
    public GraphDispatchResult Enter(Guid triggerId, int? remainingBudget = null, GraphGameSnapshot? game = null)
    {
        if (remainingBudget is < 0 or > GraphCompiler.MaxExecutionSteps) throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        return _graph.TriggerEntries.TryGetValue(triggerId, out int index)
            ? Dispatch(index, Math.Min(_maxSteps, remainingBudget ?? _maxSteps), game) : new(null, []);
    }

    /// <summary>Dispatches a recorded trigger exit, with the same shared tick budget as entry.</summary>
    public GraphDispatchResult Exit(Guid triggerId, int? remainingBudget = null, GraphGameSnapshot? game = null)
    {
        if (remainingBudget is < 0 or > GraphCompiler.MaxExecutionSteps) throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        return _graph.TriggerExits.TryGetValue(triggerId, out int index)
            ? Dispatch(index, Math.Min(_maxSteps, remainingBudget ?? _maxSteps), game) : new(null, []);
    }

    /// <summary>Dispatches a host-observed solid-contact or sensor transition with the same shared tick budget.</summary>
    public GraphDispatchResult ContactChanged(GraphContactPair pair, bool entered, int remainingBudget, GraphGameSnapshot? game = null)
    {
        if (remainingBudget is < 0 or > GraphCompiler.MaxExecutionSteps) throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        var entries = entered ? _graph.ContactEntries : _graph.ContactExits;
        return entries.TryGetValue(GraphContactPair.Create(pair.First, pair.Second, pair.Sensor), out int index)
            ? Dispatch(index, Math.Min(_maxSteps, remainingBudget), game) : new(null, []);
    }

    /// <summary>Check a specific canonical 3D contact binding without considering any 2D pair.</summary>
    public bool HasContactEvent3D(GraphContactPair pair,bool entered)=>
        (entered?_graph.ContactEntries3D:_graph.ContactExits3D).ContainsKey(GraphContactPair.Create3D(pair.First,pair.Second,pair.Sensor));

    /// <summary>Dispatch a solver-observed 3D begin/end transition, using the shared event budget.</summary>
    public GraphDispatchResult ContactChanged3D(GraphContactPair pair,bool entered,int remainingBudget,GraphGameSnapshot? game=null)
    {
        if(remainingBudget is <0 or >GraphCompiler.MaxExecutionSteps)throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        var entries=entered?_graph.ContactEntries3D:_graph.ContactExits3D;
        return entries.TryGetValue(GraphContactPair.Create3D(pair.First,pair.Second,pair.Sensor),out int index)
            ?Dispatch(index,Math.Min(_maxSteps,remainingBudget),game):new(null,[]);
    }

    /// <summary>Checks whether the world has an event for the given physical key edge.</summary>
    public bool HasKeyEvent(string key, bool pressed) =>
        (pressed ? _graph.KeyDownEntries : _graph.KeyUpEntries).ContainsKey(key);

    /// <summary>Dispatches a host-coalesced physical key transition at the simulation boundary.</summary>
    public GraphDispatchResult KeyChanged(string key, bool pressed, int remainingBudget, GraphGameSnapshot? game = null)
    {
        if (remainingBudget is < 0 or > GraphCompiler.MaxExecutionSteps) throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        var entries = pressed ? _graph.KeyDownEntries : _graph.KeyUpEntries;
        return entries.TryGetValue(key, out var listeners) ? DispatchInputs(listeners,Math.Min(_maxSteps,remainingBudget),game) : new(null, []);
    }

    /// <summary>Dispatches a genuine host-observed movement edge, sharing the current simulation budget.</summary>
    public GraphDispatchResult MovementChanged(bool moving, int remainingBudget, GraphGameSnapshot? game = null)
    {
        if (remainingBudget is < 0 or > GraphCompiler.MaxExecutionSteps) throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        return DispatchInputs(moving ? _graph.MovementStart : _graph.MovementStop,Math.Min(_maxSteps,remainingBudget),game);
    }

    /// <summary>Checks the exact entity/clip pair, rather than a clip name or shared asset.</summary>
    public bool HasAnimationCompletion(Guid entity, Guid clip) => _graph.AnimationCompletionEntries.ContainsKey((entity, clip));

    /// <summary>Dispatch a host-observed completed one-shot clip under the shared fixed-tick budget.</summary>
    public GraphDispatchResult AnimationCompleted(Guid entity, Guid clip, int remainingBudget, GraphGameSnapshot? game = null)
    {
        if (remainingBudget is < 0 or > GraphCompiler.MaxExecutionSteps) throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        return _graph.AnimationCompletionEntries.TryGetValue((entity, clip), out int index)
            ? Dispatch(index, Math.Min(_maxSteps, remainingBudget), game) : new(null, []);
    }

    /// <summary>Check an exact authored marker identity on the animated entity.</summary>
    public bool HasAnimationMarker(Guid entity, Guid marker) => _graph.AnimationMarkerEntries.ContainsKey((entity, marker));

    /// <summary>Dispatch a host-observed frame visit with the shared fixed-tick execution budget.</summary>
    public GraphDispatchResult AnimationMarker(Guid entity, Guid marker, int remainingBudget, GraphGameSnapshot? game = null)
    {
        if (remainingBudget is < 0 or > GraphCompiler.MaxExecutionSteps) throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        return _graph.AnimationMarkerEntries.TryGetValue((entity, marker), out int index)
            ? Dispatch(index, Math.Min(_maxSteps, remainingBudget), game) : new(null, []);
    }

    /// <summary>Checks whether the authored HUD button has a graph listener.</summary>
    public bool HasUiEvent(Guid id) => _graph.UiClickEntries.ContainsKey(id);

    /// <summary>True for an exact authored event source and allowlisted name.</summary>
    public bool HasBehaviourEvent(Guid entity,string name)=>_graph.BehaviourEventEntries.ContainsKey((entity,name));

    /// <summary>Dispatch a committed C# callback event with its payload inside the graph transaction.</summary>
    public GraphDispatchResult BehaviourEvent(Guid entity,string name,int value,int remainingBudget,GraphGameSnapshot? game=null)
    {
        if(remainingBudget is <0 or >GraphCompiler.MaxExecutionSteps)throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        return HasBehaviourEvent(entity,name)&&_graph.BehaviourEventEntries.TryGetValue((entity,name),out int index)?
            Dispatch(index,Math.Min(_maxSteps,remainingBudget),game,value):new(null,[]);
    }

    /// <summary>Dispatches a single user activation, with the shared execution budget.</summary>
    public GraphDispatchResult ClickUi(Guid id, int remainingBudget, GraphGameSnapshot? game = null)
    {
        if (remainingBudget is < 0 or > GraphCompiler.MaxExecutionSteps) throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        return _graph.UiClickEntries.TryGetValue(id, out int index) ? Dispatch(index, Math.Min(_maxSteps, remainingBudget), game) : new(null, []);
    }

    /// <summary>Advances exactly one executed simulation tick. Returns newly due timer entries in authored event order.</summary>
    public Guid[] AdvanceTimerTick()
    {
        _dueTimers?.Clear();
        if (!_started || !_graph.HasTimers) return [];
        // Compiled graphs admit at most 64 events. The temporary ordered IDs fit in
        // 1 KiB of stack; only the exact, caller-owned due schedule escapes.
        Span<Guid> due = stackalloc Guid[_timerRemaining.Length];
        int count = 0;
        for (int i = 0; i < _timerRemaining.Length; i++)
        {
            if (_timerRemaining[i] == 0 || --_timerRemaining[i] != 0) continue;
            var timer = _graph.Timers[i];
            if (timer.Repeat) _timerRemaining[i] = timer.IntervalTicks;
            // Sample every watcher before dispatch. Changes inside handlers become eligible next tick.
            if(timer.WatchSlot>=0||timer.WatchKey is not null)
            {
                int current=timer.WatchKey is string key?_session.Read(key):_values[timer.WatchSlot];
                int previous=_watchedValues[i];
                _watchedValues[i]=current;
                // Inclusive entry, strict rearming. Never subtract two Int32 values.
                bool fire=timer.Direction switch
                {
                    2 or 3=>previous<timer.Threshold && current>=timer.Threshold,
                    -2 or -3=>previous>timer.Threshold && current<=timer.Threshold,
                    1=>current>previous,
                    -1=>current<previous,
                    _=>current!=previous
                };
                if(!fire)continue;
            }
            (_dueTimers ??= new()).Add(timer.Node, timer.Instruction);
            due[count++] = timer.Node;
        }
        return due[..count].ToArray();
    }

    /// <summary>Identify a shared-value observation in the host debugger; ordinary timers return null.</summary>
    public string? SessionWatchKey(Guid timerNode)=>_graph.SessionWatchKeys?.GetValueOrDefault(timerNode);

    /// <summary>Runs a due timer at most once in its current tick, using the same execution budget as other events.</summary>
    public GraphDispatchResult FireTimer(Guid timerNode, int remainingBudget, GraphGameSnapshot? game = null)
    {
        if (remainingBudget is < 0 or > GraphCompiler.MaxExecutionSteps) throw new ArgumentOutOfRangeException(nameof(remainingBudget));
        if (_dueTimers is null || !_dueTimers.Remove(timerNode, out int instruction)) return new(null, []);
        return Dispatch(instruction, Math.Min(_maxSteps, remainingBudget), game);
    }

    /// <summary>Gets a graph-local Int32 value for inspection, not mutation.</summary>
    public int ReadInt(Guid variableId) => _values[_graph.VariableSlots[variableId]];

    /// <summary>Reads a bound local integer without allocating a debugger snapshot.</summary>
    public bool TryReadInt(Guid variableId, out int value)
    {
        if (_graph.VariableSlots.TryGetValue(variableId, out int slot)) { value = _values[slot]; return true; }
        value = 0;
        return false;
    }

    /// <summary>Returns a fresh copy of the world's local values; callers cannot mutate the graph.</summary>
    public GraphVariableValue[] InspectVariables() => _graph.VariableSlots
        .OrderBy(item => item.Value)
        .Select(item => new GraphVariableValue(item.Key, _graph.VariableNames[item.Key], _values[item.Value])).ToArray();

    /// <summary>Returns a copy of the compiled catalog for editor-only node selection.</summary>
    public GraphTraceNode[] DescribeNodes() => _graph.NodeTypes.OrderBy(item => item.Key)
        .Select(item => new GraphTraceNode(item.Key, item.Value)).ToArray();

    /// <summary>Describes only known graph-local trace IDs, preserving the execution order.</summary>
    public GraphTraceNode[] DescribeTrace(IReadOnlyList<Guid> trace) => trace.Take(GraphCompiler.MaxExecutionSteps)
        .Where(id => _graph.NodeTypes.ContainsKey(id)).Select(id => new GraphTraceNode(id, _graph.NodeTypes[id])).ToArray();

    /// <summary>Only operations with a true destination variable, never arbitrary instruction slots.</summary>
    private static bool IsObservedLocalWrite(Op code) => code is Op.RandomInt or Op.SetInt or Op.AddInt or Op.SubtractInt or
        Op.MultiplyInt or Op.DivideInt or Op.ModuloInt or Op.LoadSessionInt or Op.ReadGameInt or
        Op.ReadLinearSpeed3D or Op.ReadAngularSpeed3D or Op.ReadPosition3D or Op.ReadPose3D or
        Op.ReadTransform2D or Op.ReadAnimationState or Op.ReadTileRouteLength or Op.ReadSphereCount3D;

    /// <summary>Only math operations use the resolved integer operand; a read's result is the actual after value.</summary>
    private static bool HasObservedMathOperand(Op code) => code is Op.SetInt or Op.AddInt or Op.SubtractInt or
        Op.MultiplyInt or Op.DivideInt or Op.ModuloInt;

    /// <summary>Copy a record with its exact variable identity, including function-local parameters.</summary>
    private void RecordLocalValue(ref List<GraphNodeValueTrace>? records, ref int omitted, int step,
        Instruction instruction, Guid entry, int before, int? operand, int after, bool? condition = null)
    {
        // A compiler-internal slot is not an authored variable; do not invent a name or value identity.
        if (!_graph.DebugSlots.TryGetValue(instruction.Slot, out var slot)) return;
        if ((records?.Count ?? 0) >= MaxNodeValueTrace) { omitted++; return; }
        (records ??= new()).Add(WithValueContext(new(step, instruction.Node, slot.Id, slot.Name, false, before, operand, after, condition), entry, instruction.OperandSlot));
    }

    /// <summary>Session keys are distinct from graph-local variables and use the same bounded record queue.</summary>
    private void RecordSessionValue(ref List<GraphNodeValueTrace>? records, ref int omitted, int step,
        Instruction instruction, Guid entry, int before, int? operand, int after, bool? condition = null)
    {
        if ((records?.Count ?? 0) >= MaxNodeValueTrace) { omitted++; return; }
        (records ??= new()).Add(WithValueContext(new(step, instruction.Node, null, instruction.Message!, true,
            before, operand, after, condition), entry, instruction.Code == Op.StoreSessionInt ? instruction.Slot : instruction.OperandSlot));
    }

    /// <summary>Attach the listener's explicitly authored owner and the actual operand binding only when recording is enabled.</summary>
    private GraphNodeValueTrace WithValueContext(GraphNodeValueTrace value, Guid entry, int sourceSlot)
    {
        bool fromVariable = value.Operand.HasValue && sourceSlot >= 0;
        var source = fromVariable && _graph.DebugSlots.TryGetValue(sourceSlot, out var slot) ? slot : default;
        return value with { EventEntryId=entry, EventOwnershipKnown=_graph.EventOwnershipKnown, EventOwnerId=_graph.EventOwners.TryGetValue(entry,out var owner)?owner:null,
            OperandFromVariable=fromVariable, OperandVariableId=source.Id==Guid.Empty?null:source.Id,
            OperandVariableName=source.Name };
    }

    /// <summary>Executes a bounded acyclic chain; state commits only after a successful event.</summary>
    /// <summary>All listeners of one physical input run in one bounded transaction and stable authored order.</summary>
    private GraphDispatchResult DispatchInputs(int[] listeners,int budget,GraphGameSnapshot? game)=>
        listeners.Length==0?new(null,[]):Dispatch(listeners[0],budget,game,following:listeners.AsSpan(1));

    private GraphDispatchResult Dispatch(int index, int budget, GraphGameSnapshot? game,int? eventPayload=null,ReadOnlySpan<int> following=default)
    {
        if (index < 0) return new(null, []);
        var values = (int[])_values.Clone();
        if(eventPayload is int payload)values[_graph.Instructions[index].Slot]=payload;
        var session = _graph.HasSessionCommands ? _session.Snapshot() : null;
        // The validated event budget is at most 256 nodes (4 KiB). Keep the transient
        // trace on this dispatch's stack, then publish an independent exact-length copy.
        Span<Guid> trace = stackalloc Guid[budget];
        int traceCount = 0;
        // Pure integer and timer events need no command staging buffer.
        List<GraphGameCommand>? commands = null;
        void EmitCommand(GraphGameCommand command) => (commands ??= new()).Add(command);
        string? message = null;
        Span<int> returns = stackalloc int[GraphFunction.MaxFunctions];
        Span<int> traceIndexes = stackalloc int[GraphFunction.MaxFunctions];
        bool captureCalls = CaptureFunctionCalls;
        bool captureValues = CaptureNodeValues;
        List<GraphNodeValueTrace>? nodeValues = null;
        int omittedValues = 0;
        List<GraphFunctionCallTrace>? functionTrace = null;
        int omittedCalls = 0, depth = 0;
        int listener=0;
        // A named send records each occurrence, not a sampled shared key. The FIFO is
        // local to this transaction; later physical listeners complete before queued receivers.
        Queue<int>? userEvents=null;
        int emittedEvents=0;
        Guid? lastEmission=null;
        Guid currentEntry = captureValues ? _graph.Instructions[index].Node : Guid.Empty;
        while (index >= 0||listener<following.Length||userEvents is {Count:>0})
        {
            if(index<0)
            {
                if(depth!=0)throw new GraphDiagnosticException("GRAPH_FUNCTION_SCOPE",_graph.GraphId,null,"Function ended without returning.");
                index=listener<following.Length?following[listener++]:userEvents!.Dequeue();
                if(captureValues)currentEntry=_graph.Instructions[index].Node;
            }
            var instruction = _graph.Instructions[index];
            if (traceCount >= budget)
                throw new GraphDiagnosticException("GRAPH_BUDGET", _graph.GraphId, instruction.Node, "Execution budget exceeded.");
            trace[traceCount++] = instruction.Node;
            try
            {
                // Both sides are read from the current transaction, so earlier nodes are visible within the same event.
                int operand = instruction.OperandSlot >= 0 ? values[instruction.OperandSlot] : instruction.Value;
                int secondary = instruction.SecondaryOperandSlot >= 0 ? values[instruction.SecondaryOperandSlot] : instruction.SecondaryValue;
                int tertiary = instruction.TertiaryOperandSlot >= 0 ? values[instruction.TertiaryOperandSlot] : instruction.TertiaryValue;
                bool observeWrite = captureValues && IsObservedLocalWrite(instruction.Code);
                int beforeWrite = observeWrite ? values[instruction.Slot] : 0;
                switch (instruction.Code)
                {
                    case Op.EmitUserEvent:
                        if(instruction.FalseNext<0||++emittedEvents>GraphNodeTypes.MaxUserEventEmissions)
                            throw new GraphDiagnosticException("GRAPH_USER_EVENT_QUEUE",_graph.GraphId,instruction.Node,"Named event dispatch limit exceeded.");
                        (userEvents??=new()).Enqueue(instruction.FalseNext);
                        lastEmission=instruction.Node;
                        break;
                    case Op.CallFunction:
                        if (depth >= returns.Length || (depth > 0 && instruction.Next < 0) || instruction.FalseNext < 0)
                            throw new GraphDiagnosticException("GRAPH_FUNCTION", _graph.GraphId, instruction.Node, "Invalid function call or return stack limit.");
                        // Inputs are copied by value; result slots begin at their declared defaults for each call.
                        if(instruction.FunctionBindings is { } bindings)
                        {
                            foreach(var input in bindings.Inputs)
                                values[input.ParameterSlot]=input.SourceSlot<0?input.Literal:values[input.SourceSlot];
                            foreach(var output in bindings.Outputs)
                                values[output.ParameterSlot]=output.DefaultValue;
                            if (captureCalls)
                            {
                                functionTrace ??= new(MaxFunctionCallTrace);
                                traceIndexes[depth] = -1;
                                if (functionTrace.Count >= MaxFunctionCallTrace) omittedCalls++;
                                else
                                {
                                    traceIndexes[depth] = functionTrace.Count;
                                    var declaration = bindings.Declaration;
                                    var inputs = new GraphVariableValue[bindings.Inputs.Length];
                                    for (int i = 0; i < inputs.Length; i++)
                                    {
                                        var parameter = declaration.Inputs[i];
                                        inputs[i] = new(parameter.Id, parameter.Name, values[bindings.Inputs[i].ParameterSlot]);
                                    }
                                    functionTrace.Add(new(instruction.Node, declaration.Id, declaration.Name, depth + 1, inputs, []));
                                }
                            }
                        }
                        else if (captureCalls) traceIndexes[depth] = -1;
                        returns[depth++] = index;
                        index = instruction.FalseNext;
                        continue;
                    case Op.ReturnFunction:
                        if (depth == 0)
                            throw new GraphDiagnosticException("GRAPH_FUNCTION_SCOPE", _graph.GraphId, instruction.Node, "Return outside a function.");
                        var caller=_graph.Instructions[returns[--depth]];
                        if(caller.FunctionBindings is { } results)
                        {
                            if (captureCalls && traceIndexes[depth] >= 0 && functionTrace is not null)
                            {
                                var outputs = new GraphVariableValue[results.Outputs.Length];
                                for (int i = 0; i < outputs.Length; i++)
                                {
                                    var parameter = results.Declaration.Outputs[i];
                                    outputs[i] = new(parameter.Id, parameter.Name, values[results.Outputs[i].ParameterSlot]);
                                }
                                int traceIndex = traceIndexes[depth];
                                functionTrace[traceIndex] = functionTrace[traceIndex] with { Outputs = outputs };
                            }
                            foreach(var output in results.Outputs)
                                if(output.DestinationSlot>=0)values[output.DestinationSlot]=values[output.ParameterSlot];
                        }
                        index = caller.Next;
                        continue;
                    case Op.Message: message = instruction.Message; break;
                    case Op.MessageInt:
                        message = instruction.Message + values[instruction.Slot].ToString(System.Globalization.CultureInfo.InvariantCulture);
                        break;
                    case Op.ClearMessage: message = ""; break;
                    case Op.ChangeHealth: EmitCommand(new(GraphGameCommandKind.ChangeHealth, instruction.Value)); break;
                    case Op.PlayerSpeed: EmitCommand(new(GraphGameCommandKind.PlayerSpeed, instruction.Value)); break;
                    case Op.SetPosition2D:
                        EmitCommand(new(GraphGameCommandKind.SetPosition2D, Math.Clamp(operand,-10000,10000), EntityId:instruction.Target, SecondaryValue:Math.Clamp(secondary,-10000,10000))); break;
                    case Op.SetRotation2D:
                        EmitCommand(new(GraphGameCommandKind.SetRotation2D, Math.Clamp(operand,-360,360), EntityId:instruction.Target)); break;
                    case Op.Translate2D:
                        // A variable may deliberately resolve to a zero step. Do not send an invalid motion command.
                        if (operand != 0 || secondary != 0)
                            EmitCommand(new(GraphGameCommandKind.Translate2D, Math.Clamp(operand,-10000,10000), EntityId:instruction.Target, SecondaryValue:Math.Clamp(secondary,-10000,10000)));
                        break;
                    case Op.Rotate2D:
                        if (operand != 0) EmitCommand(new(GraphGameCommandKind.Rotate2D, Math.Clamp(operand,-3600,3600), EntityId:instruction.Target));
                        break;
                    case Op.SetScale2D:
                        EmitCommand(new(GraphGameCommandKind.SetScale2D, Math.Clamp(operand,1,1000), EntityId:instruction.Target, SecondaryValue:Math.Clamp(secondary,1,1000))); break;
                    case Op.SetOpacity: EmitCommand(new(GraphGameCommandKind.SetOpacity, Math.Clamp(operand, 0, 100), EntityId: instruction.Target)); break;
                    case Op.SetMirror: EmitCommand(new(GraphGameCommandKind.SetMirror, Math.Clamp(operand, 0, 3), EntityId: instruction.Target)); break;
                    case Op.SetTint: EmitCommand(new(GraphGameCommandKind.SetTint, Math.Clamp(operand, 0, GraphNodeTypes.MaxSpriteTint), EntityId: instruction.Target)); break;
                    case Op.SetColor3D: EmitCommand(new(GraphGameCommandKind.SetColor3D, Math.Clamp(operand, 0, GraphNodeTypes.MaxSpriteTint), EntityId: instruction.Target)); break;
                    case Op.ParticleBurst: EmitCommand(new(GraphGameCommandKind.ParticleBurst, Math.Clamp(operand, 0, GraphNodeTypes.MaxParticleBurst), EntityId: instruction.Target)); break;
                    case Op.SetLightIntensity: EmitCommand(new(GraphGameCommandKind.SetLightIntensity, Math.Clamp(operand, 0, 100), EntityId: instruction.Target)); break;
                    case Op.SetLightCone: EmitCommand(new(GraphGameCommandKind.SetLightCone, Math.Clamp(operand, 10, 360), EntityId: instruction.Target)); break;
                    case Op.SetLightRadius: EmitCommand(new(GraphGameCommandKind.SetLightRadius, Math.Clamp(operand, 16, 2000), EntityId: instruction.Target)); break;
                    case Op.SetLightColor: EmitCommand(new(GraphGameCommandKind.SetLightColor, Math.Clamp(operand, 0, GraphNodeTypes.MaxSpriteTint), EntityId: instruction.Target)); break;
                    case Op.SetLightTint: EmitCommand(new(GraphGameCommandKind.SetLightTint, Math.Clamp(operand, 0, 100), EntityId: instruction.Target)); break;
                    case Op.SetAmbientLight: EmitCommand(new(GraphGameCommandKind.SetAmbientLight, Math.Clamp(operand, 0, 100))); break;
                    case Op.SetPosition3D:
                    case Op.Translate3D:
                        // A variable may intentionally resolve to a zero step. Bounds are applied before publishing the command.
                        if(instruction.Code==Op.SetPosition3D||operand!=0||secondary!=0||tertiary!=0)
                            EmitCommand(new(instruction.Code==Op.Translate3D?GraphGameCommandKind.Translate3D:GraphGameCommandKind.SetPosition3D,
                                Math.Clamp(operand,-1000,1000),EntityId:instruction.Target,SecondaryValue:Math.Clamp(secondary,-1000,1000),TertiaryValue:Math.Clamp(tertiary,-1000,1000)));
                        break;
                    case Op.SetRotation3D:
                    case Op.Rotate3D:
                        if(instruction.Code==Op.SetRotation3D||operand!=0||secondary!=0||tertiary!=0)
                            EmitCommand(new(instruction.Code==Op.Rotate3D?GraphGameCommandKind.Rotate3D:GraphGameCommandKind.SetRotation3D,
                                Math.Clamp(operand,-3600,3600),EntityId:instruction.Target,SecondaryValue:Math.Clamp(secondary,-3600,3600),TertiaryValue:Math.Clamp(tertiary,-3600,3600)));
                        break;
                    case Op.SetScale3D:
                        EmitCommand(new(GraphGameCommandKind.SetScale3D,Math.Clamp(operand,5,2000),EntityId:instruction.Target,
                            SecondaryValue:Math.Clamp(secondary,5,2000),TertiaryValue:Math.Clamp(tertiary,5,2000)));break;
                    case Op.SetVelocity3D: EmitCommand(new(GraphGameCommandKind.SetVelocity3D, instruction.Value, EntityId: instruction.Target, SecondaryValue: instruction.SecondaryValue, TertiaryValue: instruction.TertiaryValue)); break;
                    case Op.SetAngularVelocity3D: EmitCommand(new(GraphGameCommandKind.SetAngularVelocity3D, instruction.Value, EntityId: instruction.Target, SecondaryValue: instruction.SecondaryValue, TertiaryValue: instruction.TertiaryValue)); break;
                    case Op.ApplyImpulse3D: EmitCommand(new(GraphGameCommandKind.ApplyImpulse3D, instruction.Value, EntityId: instruction.Target, SecondaryValue: instruction.SecondaryValue, TertiaryValue: instruction.TertiaryValue)); break;
                    case Op.ApplyAngularImpulse3D: EmitCommand(new(GraphGameCommandKind.ApplyAngularImpulse3D, instruction.Value, EntityId: instruction.Target, SecondaryValue: instruction.SecondaryValue, TertiaryValue: instruction.TertiaryValue)); break;
                    case Op.SetVelocity2D: EmitCommand(new(GraphGameCommandKind.SetVelocity2D,Math.Clamp(operand,-GraphNodeTypes.MaxVelocityTenths,GraphNodeTypes.MaxVelocityTenths),EntityId:instruction.Target,SecondaryValue:Math.Clamp(secondary,-GraphNodeTypes.MaxVelocityTenths,GraphNodeTypes.MaxVelocityTenths)));break;
                    case Op.SetAngularVelocity2D: EmitCommand(new(GraphGameCommandKind.SetAngularVelocity2D,Math.Clamp(operand,-1000,1000),EntityId:instruction.Target));break;
                    case Op.ApplyAngularImpulse2D:
                        if(operand!=0)EmitCommand(new(GraphGameCommandKind.ApplyAngularImpulse2D,Math.Clamp(operand,-1000,1000),EntityId:instruction.Target));break;
                    case Op.ApplyImpulse2D:
                        if(operand!=0||secondary!=0)EmitCommand(new(GraphGameCommandKind.ApplyImpulse2D,Math.Clamp(operand,-GraphNodeTypes.MaxImpulseTenths,GraphNodeTypes.MaxImpulseTenths),EntityId:instruction.Target,SecondaryValue:Math.Clamp(secondary,-GraphNodeTypes.MaxImpulseTenths,GraphNodeTypes.MaxImpulseTenths)));break;
                    case Op.Win: EmitCommand(new(GraphGameCommandKind.Win)); break;
                    case Op.Lose: EmitCommand(new(GraphGameCommandKind.Lose)); break;
                    case Op.ChangeScene: EmitCommand(new(GraphGameCommandKind.ChangeScene, SceneId: instruction.Target)); break;
                    case Op.FollowCamera: EmitCommand(new(GraphGameCommandKind.FollowCamera, EntityId: instruction.Target)); break;
                    case Op.ZoomCamera: EmitCommand(new(GraphGameCommandKind.ZoomCamera, instruction.Value)); break;
                    case Op.ResetCamera: EmitCommand(new(GraphGameCommandKind.ResetCamera)); break;
                    case Op.SelectAnimation: EmitCommand(new(GraphGameCommandKind.SelectAnimation, EntityId: instruction.Target, AnimationClipId: instruction.SecondaryTarget)); break;
                    case Op.ControlAnimation: EmitCommand(new(GraphGameCommandKind.ControlAnimation, instruction.Value, EntityId: instruction.Target)); break;
                    case Op.SetVisible: EmitCommand(new(GraphGameCommandKind.SetVisible, EntityId: instruction.Target, Visible: instruction.Value != 0)); break;
                    case Op.SetVisible3D: EmitCommand(new(GraphGameCommandKind.SetVisible3D, EntityId: instruction.Target, Visible: instruction.Value != 0)); break;
                    case Op.PlayMaterialAudio: EmitCommand(new(GraphGameCommandKind.PlayMaterialAudio, EntityId: instruction.Target)); break;
                    case Op.PlayAudio: EmitCommand(new(GraphGameCommandKind.PlayAudio, instruction.Value, AudioAsset: instruction.Message, LoopAudio: instruction.LoopAudio)); break;
                    case Op.SetAudioVolume: EmitCommand(new(GraphGameCommandKind.SetAudioVolume, instruction.Value, AudioAsset: instruction.Message)); break;
                    case Op.StopAudio: EmitCommand(new(GraphGameCommandKind.StopAudio, AudioAsset: instruction.Message)); break;
                    case Op.SetHudVisible: EmitCommand(new(GraphGameCommandKind.SetHudVisible, Visible: instruction.Value != 0, HudElementId: instruction.Target)); break;
                    case Op.SetHudText: EmitCommand(new(GraphGameCommandKind.SetHudText, HudElementId: instruction.Target, HudText: instruction.Message)); break;
                    case Op.SetHudButtonText: EmitCommand(new(GraphGameCommandKind.SetHudButtonText, HudElementId: instruction.Target, HudText: instruction.Message)); break;
                    case Op.SetHudButtonEnabled: EmitCommand(new(GraphGameCommandKind.SetHudButtonEnabled, Value: instruction.Value, HudElementId: instruction.Target)); break;
                    case Op.SendBehaviourInt:
                        EmitCommand(new(GraphGameCommandKind.SendBehaviourInt,operand,EntityId:instruction.Target,BehaviourSignal:instruction.Message));
                        break;
                    case Op.CommandSessionInt:
                    case Op.StoreSessionInt:
                    {
                        var sessionValues = session!;
                        if (!sessionValues.ContainsKey(instruction.Message!) && sessionValues.Count >= GraphSessionState.MaxKeys)
                            throw new GraphDiagnosticException("GRAPH_SESSION_LIMIT", _graph.GraphId, instruction.Node, "Session key limit exceeded.");
                        var old = sessionValues.GetValueOrDefault(instruction.Message!);
                        sessionValues[instruction.Message!] = instruction.Code == Op.StoreSessionInt ? values[instruction.Slot] :
                            instruction.SecondaryValue switch { 0 => operand, 1 => checked(old+operand), 2 => checked(old-operand), _ => throw new InvalidOperationException() };
                        if (captureValues)
                            RecordSessionValue(ref nodeValues, ref omittedValues, traceCount, instruction, currentEntry, old,
                                instruction.Code == Op.StoreSessionInt ? values[instruction.Slot] : operand,
                                sessionValues[instruction.Message!]);
                        break;
                    }
                    case Op.BranchSessionInt:
                    {
                        int current = session!.GetValueOrDefault(instruction.Message!);
                        bool matches = instruction.SecondaryValue switch
                        {
                            0 => current == operand, 1 => current != operand, 2 => current < operand,
                            3 => current <= operand, 4 => current > operand, 5 => current >= operand, _ => false
                        };
                        if (captureValues)
                            RecordSessionValue(ref nodeValues, ref omittedValues, traceCount, instruction, currentEntry, current, operand, current, matches);
                        index = matches ? instruction.Next : instruction.FalseNext;
                        continue;
                    }
                    case Op.LoadSessionInt: values[instruction.Slot] = session!.GetValueOrDefault(instruction.Message!); break;
                    case Op.ReadLinearSpeed3D:
                    case Op.ReadAngularSpeed3D:
                    {
                        if(game?.BodySpeed3DReader is not { } spatial ||
                            !spatial.TryReadBodySpeed3D(instruction.Target,instruction.Code==Op.ReadAngularSpeed3D,out double magnitude) ||
                            !double.IsFinite(magnitude) || magnitude<0)
                            throw new GraphDiagnosticException("GRAPH_PHYSICS",_graph.GraphId,instruction.Node,"3D body speed unavailable.");
                        double rounded=Math.Round(magnitude*10,MidpointRounding.AwayFromZero);
                        if(!double.IsFinite(rounded) || rounded>int.MaxValue)
                            throw new GraphDiagnosticException("GRAPH_PHYSICS",_graph.GraphId,instruction.Node,"3D body speed outside Int32 range.");
                        values[instruction.Slot]=(int)rounded;
                        break;
                    }
                    case Op.ReadPosition3D:
                    {
                        if(game?.Position3DReader is not { } spatial ||
                            !spatial.TryReadPosition3D(instruction.Target,out var position) ||
                            !position.TryReadInt(instruction.Message,out int coordinate))
                            throw new GraphDiagnosticException("GRAPH_TRANSFORM",_graph.GraphId,instruction.Node,"Live 3D position unavailable or outside Int32 range.");
                        values[instruction.Slot]=coordinate;
                        break;
                    }
                    case Op.ReadPose3D:
                    {
                        if(game?.Pose3DReader is not { } spatial ||
                            !spatial.TryReadPose3D(instruction.Target,out var pose) ||
                            !pose.TryReadInt(instruction.Message,out int value))
                            throw new GraphDiagnosticException("GRAPH_TRANSFORM",_graph.GraphId,instruction.Node,"Live 3D orientation/scale unavailable or outside Int32 range.");
                        values[instruction.Slot]=value;
                        break;
                    }
                    case Op.ReadTransform2D:
                    {
                        if (game?.TransformReader is not { } transformReader ||
                            !transformReader.TryReadTransform(instruction.Target,out var pose) ||
                            !pose.TryReadInt(instruction.Message,out int poseValue))
                            throw new GraphDiagnosticException("GRAPH_TRANSFORM",_graph.GraphId,instruction.Node,"Live 2D transform field unavailable or out of Int32 range.");
                        values[instruction.Slot]=poseValue;
                        break;
                    }
                    case Op.ReadAnimationState:
                    {
                        if(game?.AnimationReader is not IGraphAnimationStateReader reader ||
                            !reader.TryReadAnimationState(instruction.Target,out var sample) ||
                            !sample.TryReadInt(instruction.Message,out int value))
                            throw new GraphDiagnosticException("GRAPH_ANIMATION",_graph.GraphId,instruction.Node,"Live animation state unavailable or invalid.");
                        values[instruction.Slot]=value;
                        break;
                    }
                    case Op.ReadGameInt:
                        if (game is not { } snapshot || !snapshot.TryRead(instruction.Message, out int counter))
                            throw new GraphDiagnosticException("GRAPH_CONTEXT", _graph.GraphId, instruction.Node, "Game counter snapshot is unavailable or invalid.");
                        values[instruction.Slot] = counter;
                        break;
                    case Op.RandomInt: values[instruction.Slot]=System.Security.Cryptography.RandomNumberGenerator.GetInt32(instruction.Value);break;
                    case Op.SetInt: values[instruction.Slot] = operand; break;
                    case Op.AddInt: values[instruction.Slot] = checked(values[instruction.Slot] + operand); break;
                    case Op.SubtractInt: values[instruction.Slot] = checked(values[instruction.Slot] - operand); break;
                    case Op.MultiplyInt: values[instruction.Slot] = checked(values[instruction.Slot] * operand); break;
                    case Op.DivideInt: values[instruction.Slot] = checked(values[instruction.Slot] / operand); break;
                    case Op.ModuloInt: values[instruction.Slot] = operand == -1 ? 0 : values[instruction.Slot] % operand; break;
                    case Op.BranchTileRoute:
                    case Op.ReadTileRouteLength:
                    {
                        var query=new GraphTileRouteQuery(instruction.Target,instruction.SecondaryTarget,instruction.Value);
                        if(game?.TileRouteReader is not {} reader||!reader.TryReadTileRoute(in query,out int steps)||steps is <-1 or >16383)
                            throw new GraphDiagnosticException("GRAPH_NAVIGATION",_graph.GraphId,instruction.Node,"Tile route query unavailable or larger than 128×128 cells.");
                        if(instruction.Code==Op.ReadTileRouteLength)
                        {
                            values[instruction.Slot]=steps;
                            break;
                        }
                        index=steps>=0?instruction.Next:instruction.FalseNext;
                        continue;
                    }
                    case Op.BranchDistance2D:
                    {
                        bool near=false;
                        if(game?.TransformReader is {} reader&&
                            (reader is not IGraphProximityFilter filter||(filter.IsProximityTarget(instruction.Target)&&filter.IsProximityTarget(instruction.SecondaryTarget)))&&
                            reader.TryReadTransform(instruction.Target,out var first)&&
                            reader.TryReadTransform(instruction.SecondaryTarget,out var second)&&
                            double.IsFinite(first.X)&&double.IsFinite(first.Y)&&double.IsFinite(second.X)&&double.IsFinite(second.Y))
                        {
                            double dx=first.X-second.X,dy=first.Y-second.Y;
                            double radius=instruction.Value;
                            // Reject large or overflowing differences before squaring.
                            near=Math.Abs(dx)<=radius&&Math.Abs(dy)<=radius&&dx*dx+dy*dy<=radius*radius;
                        }
                        index=near?instruction.Next:instruction.FalseNext;
                        continue;
                    }
                    case Op.BranchRay:
                    {
                        var query = new GraphRayQuery(instruction.Target, instruction.SecondaryTarget,
                            instruction.Value, instruction.SecondaryValue, instruction.IncludeRaySensors)
                            { CoincidentClear=instruction.CoincidentClear };
                        if (game?.RayReader is not { } reader || !reader.TryReadRay(in query, out bool intersected))
                            throw new GraphDiagnosticException("GRAPH_PHYSICS", _graph.GraphId, instruction.Node, "2D segment query unavailable.");
                        index = intersected ? instruction.Next : instruction.FalseNext;
                        continue;
                    }
                    case Op.BranchRay3D:
                    {
                        var query = new GraphRay3DQuery(instruction.Target, instruction.SecondaryTarget, instruction.Value);
                        if (game?.Ray3DReader is not { } reader || !reader.TryReadRay3D(in query, out bool intersected))
                            throw new GraphDiagnosticException("GRAPH_PHYSICS", _graph.GraphId, instruction.Node, "3D segment query unavailable.");
                        index = intersected ? instruction.Next : instruction.FalseNext;
                        continue;
                    }
                    case Op.BranchAnimationClip:
                    {
                        if(game?.AnimationReader is not { } reader || !reader.TryReadActiveAnimation(instruction.Target,out Guid active))
                            throw new GraphDiagnosticException("GRAPH_ANIMATION",_graph.GraphId,instruction.Node,"Active animation state unavailable.");
                        index=active==instruction.SecondaryTarget?instruction.Next:instruction.FalseNext;continue;
                    }
                    case Op.BranchGround3D:
                    {
                        var query=new GraphGround3DQuery(instruction.Target,instruction.SecondaryValue,instruction.TertiaryValue,instruction.Value);
                        if(game?.Ground3DReader is not { } reader||!reader.TryReadGround3D(in query,out bool supported))
                            throw new GraphDiagnosticException("GRAPH_PHYSICS",_graph.GraphId,instruction.Node,"3D ground support unavailable.");
                        index=supported?instruction.Next:instruction.FalseNext;continue;
                    }
                    case Op.BranchLastContact3D:
                    {
                        var query=new GraphLastContact3DQuery(instruction.Target,instruction.SecondaryTarget);
                        if(game?.LastContact3DReader is not { } reader||!reader.TryReadLastContact3D(in query,out bool contacting))
                            throw new GraphDiagnosticException("GRAPH_PHYSICS",_graph.GraphId,instruction.Node,"3D last-step contacts unavailable.");
                        index=contacting?instruction.Next:instruction.FalseNext;continue;
                    }
                    case Op.BranchPersistentContact3D:
                    {
                        var query=new GraphPersistentContact3DQuery(instruction.Target,instruction.SecondaryTarget,instruction.Value);
                        if(game?.PersistentContact3DReader is not { } reader||!reader.TryReadPersistentContact3D(in query,out bool contacting))
                            throw new GraphDiagnosticException("GRAPH_PHYSICS",_graph.GraphId,instruction.Node,"3D persistent contacts unavailable.");
                        index=contacting?instruction.Next:instruction.FalseNext;continue;
                    }
                    case Op.BranchSensorContact3D:
                    {
                        var query=new GraphSensorContact3DQuery(instruction.Target,instruction.SecondaryTarget,instruction.Value);
                        if(game?.SensorContact3DReader is not { } reader||!reader.TryReadSensorContact3D(in query,out bool contacting))
                            throw new GraphDiagnosticException("GRAPH_PHYSICS",_graph.GraphId,instruction.Node,"3D trigger contacts unavailable.");
                        index=contacting?instruction.Next:instruction.FalseNext;continue;
                    }
                    case Op.BranchSphere3D:
                    case Op.ReadSphereCount3D:
                    {
                        var query=new GraphSphere3DQuery(instruction.Target,instruction.SecondaryValue,instruction.Value);
                        if(game?.Sphere3DReader is not { } reader||!reader.TryReadSphere3D(in query,out int count)||count is <0 or >256)
                            throw new GraphDiagnosticException("GRAPH_PHYSICS",_graph.GraphId,instruction.Node,"3D sphere overlap unavailable.");
                        if(instruction.Code==Op.BranchSphere3D)
                        {index=count>0?instruction.Next:instruction.FalseNext;continue;}
                        values[instruction.Slot]=count;break;
                    }
                    case Op.BranchArea:
                    {
                        var query = new GraphAreaQuery(instruction.Target, instruction.AreaHalfWidth,
                            instruction.AreaHalfHeight, instruction.Value, instruction.SecondaryValue, instruction.IncludeRaySensors);
                        if (game?.AreaReader is not { } reader || !reader.TryReadArea(in query, out bool overlap))
                            throw new GraphDiagnosticException("GRAPH_PHYSICS", _graph.GraphId, instruction.Node, "2D area query unavailable.");
                        index = overlap ? instruction.Next : instruction.FalseNext;
                        continue;
                    }
                    case Op.CreateJoint:
                    {
                        if (instruction.JointCreation is not { IsValid: true } creation ||
                            game?.JointReader is not { } reader || !reader.TryReadJoint(creation.Owner, out _) ||
                            !reader.TryReadJoint(creation.Target, out _))
                            throw new GraphDiagnosticException("GRAPH_PHYSICS", _graph.GraphId, instruction.Node, "2D joint creation unavailable.");
                        // The host applies commands in order: a preceding break can free the owner.
                        EmitCommand(new(GraphGameCommandKind.CreateJoint2D, Joint: creation));
                        break;
                    }
                    case Op.BranchLinearSpeed3D:
                    case Op.BranchAngularSpeed3D:
                    {
                        if(game?.BodySpeed3DReader is not { } spatial ||
                            !spatial.TryReadBodySpeed3D(instruction.Target,instruction.Code==Op.BranchAngularSpeed3D,out double magnitude) ||
                            !double.IsFinite(magnitude) || magnitude<0)
                            throw new GraphDiagnosticException("GRAPH_PHYSICS",_graph.GraphId,instruction.Node,"3D body speed unavailable.");
                        index=magnitude>=instruction.Value/10.0?instruction.Next:instruction.FalseNext;
                        continue;
                    }
                    case Op.BranchBodySpeed:
                    {
                        if (game?.BodySpeedReader is not { } reader || !reader.TryReadBodySpeed(instruction.Target,out double speed) ||
                            !double.IsFinite(speed) || speed < 0)
                            throw new GraphDiagnosticException("GRAPH_PHYSICS",_graph.GraphId,instruction.Node,"2D body speed unavailable.");
                        index = speed >= instruction.Value / 10.0 ? instruction.Next : instruction.FalseNext;
                        continue;
                    }
                    case Op.BranchJointLength:
                    case Op.BreakJoint:
                    {
                        if (game?.JointReader is not { } reader || !reader.TryReadJoint(instruction.Target, out var joint) ||
                            !double.IsFinite(joint.Length) || joint.Length < 0 || !joint.Exists && joint != default)
                            throw new GraphDiagnosticException("GRAPH_PHYSICS", _graph.GraphId, instruction.Node, "2D distance joint query unavailable.");
                        if (instruction.Code == Op.BranchJointLength)
                        {
                            index = joint.Exists && joint.Length >= instruction.Value ? instruction.Next : instruction.FalseNext;
                            continue;
                        }
                        // Commands are published only after the entire graph event succeeds.
                        if (joint.Exists) EmitCommand(new(GraphGameCommandKind.BreakJoint2D, EntityId: instruction.Target));
                        break;
                    }
                    case Op.BranchGe:
                    case Op.BranchGt:
                    case Op.BranchLe:
                    case Op.BranchLt:
                    case Op.BranchEq:
                    case Op.BranchNe:
                        var left = values[instruction.Slot];
                        var right = operand;
                        var condition = instruction.Code switch
                        {
                            Op.BranchGe => left >= right, Op.BranchGt => left > right,
                            Op.BranchLe => left <= right, Op.BranchLt => left < right,
                            Op.BranchEq => left == right, Op.BranchNe => left != right,
                            _ => false
                        };
                        if (captureValues)
                            RecordLocalValue(ref nodeValues, ref omittedValues, traceCount, instruction, currentEntry, left, right, left, condition);
                        index = condition ? instruction.Next : instruction.FalseNext;
                        continue;
                }
                if (observeWrite)
                    RecordLocalValue(ref nodeValues, ref omittedValues, traceCount, instruction, currentEntry, beforeWrite,
                        HasObservedMathOperand(instruction.Code) ? operand : null, values[instruction.Slot]);
            }
            catch (DivideByZeroException)
            {
                throw new GraphDiagnosticException("GRAPH_DIVIDE_ZERO", _graph.GraphId, instruction.Node, "Divisor must not be zero.");
            }
            catch (OverflowException)
            {
                throw new GraphDiagnosticException("GRAPH_OVERFLOW", _graph.GraphId, instruction.Node, "Int32 arithmetic overflow.");
            }
            index = instruction.Next;
        }
        if (depth != 0)
            throw new GraphDiagnosticException("GRAPH_FUNCTION_SCOPE", _graph.GraphId, null, "Function ended without returning.");
        // A combined physical input can run several independent source events. Do not
        // silently drop queued host reactions after a terminal command from another listener.
        if(emittedEvents>0&&commands?.Any(command=>command.Kind is GraphGameCommandKind.Win or GraphGameCommandKind.Lose or GraphGameCommandKind.ChangeScene)==true)
            throw new GraphDiagnosticException("GRAPH_USER_EVENT_TERMINAL",_graph.GraphId,lastEmission,"Named event dispatch cannot stage an explicit game end or scene transition.");
        // Allocate the result before publishing either transaction.
        var result = new GraphDispatchResult(message, trace[..traceCount].ToArray())
        { Commands = commands?.ToArray() ?? [], FunctionCalls = functionTrace?.ToArray() ?? [], OmittedFunctionCalls = omittedCalls,
            NodeValues = nodeValues?.ToArray() ?? [], OmittedNodeValues = omittedValues };
        if (session is not null) _session.Commit(session);
        _values = values;
        return result;
    }
}
