using System.Numerics;
using ProjectForge.VisualLogic;
using ProjectForge.GameSdk;
using ProjectForge.ManagedRuntime;

namespace ProjectForge.Editor;

/// <summary>Read-only snapshot of the last successful dispatch and any subsequent graph fault.</summary>
internal sealed record LogicDebugSnapshot(string EventType, Guid? EntityId, GraphTraceNode[] Trace,
    GraphVariableValue[] Variables, string? Message, string? Error, string? Key = null, Guid? OtherEntityId = null, Guid? ClipId = null, Guid? MarkerId = null)
{
    public GraphFunctionCallTrace[] FunctionCalls { get; init; } = [];
    public int OmittedFunctionCalls { get; init; }
    public GraphNodeValueTrace[] NodeValues { get; init; } = [];
    public int OmittedNodeValues { get; init; }
}

internal sealed partial class EngineRuntimeService : IGraphTileRouteReader, IGraphRayReader, IGraphRay3DReader, IGraphSphere3DReader, IGraphLastContact3DReader, IGraphPersistentContact3DReader, IGraphSensorContact3DReader, IGraphGround3DReader, IGraphAreaReader, IGraphJointReader, IGraphBodySpeedReader, IGraphBodySpeed3DReader, IGraphTransformReader, IGraphProximityFilter, IGraphPosition3DReader, IGraphPose3DReader, IGraphAnimationStateReader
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
    internal int MasterAudioVolume { get; private set; }=100;

    /// <summary>Set player master gain independently of gameplay state and authored audio commands.</summary>
    internal void SetMasterAudioVolume(int volume)
    {
        ThrowIfDisposed();
        if(volume is <0 or >100)throw new ArgumentOutOfRangeException(nameof(volume));
        MasterAudioVolume=volume;_sceneAudio?.SetMasterVolume(volume);
    }
    private readonly HashSet<Guid> _hiddenVisuals = new();
    /// <summary>Change only preview visibility for a known entity, leaving authored data untouched.</summary>
    internal void SetPreviewVisibility(Guid id, bool visible)
    {
        if (!_entityHandles.Any(entity => entity.Key == id)) return;
        if (visible && !_brokenIds.Contains(id)) _hiddenVisuals.Remove(id); else _hiddenVisuals.Add(id);
    }

    /// <summary>Reveal preview visuals without exposing internal tile bodies.</summary>
    internal void RevealPreviewObjects()
    {
        foreach (var id in _entityHandles.Select(entity => entity.Key)) if (!_brokenIds.Contains(id)) _hiddenVisuals.Remove(id);
    }

    private int _logicBudget = GraphCompiler.MaxExecutionSteps;
    private string? _logicMessage, _logicFault;
    private bool _logicHasHealth;
    private GraphDispatchResult? _logicLast;
    private string _logicEvent = "";
    private Guid? _logicEventEntity, _logicOtherEntity, _logicClipId, _logicMarkerId;
    private GraphContactPair[] _graphContactPairs = [];
    private GraphContactPair[] _graphContactPairs3D = [];
    private readonly Dictionary<(Guid,Physics3DContactSet,bool),Scene3DObjectId[]> _contactSnapshots3D = new();
    private readonly List<(GraphContactPair Pair,bool Entered)> _contactTransitions3D = new();
    private HashSet<GraphContactPair> _activeGraphContacts = [];
    private bool HasGraphContactBindings3D => _logic is not null && _graphContactPairs3D.Length != 0;
    private bool HasGraphContactBindings => _logic is not null && _graphContactPairs.Length != 0;
    private string? _logicEventKey;
    private LogicDebugSnapshot? _logicStoppedSnapshot;
    internal GraphSessionState SessionState { get; private set; } = new();
    internal bool HasLogicGraph { get; private set; }
    internal long LogicRevision { get; private set; }

    /// <summary>Copies the current graph state only when the editor debugger requests it.</summary>
    internal LogicDebugSnapshot? InspectLogic() => _logicStoppedSnapshot ?? (_logic is { } graph
        ? new LogicDebugSnapshot(_logicEvent, _logicEventEntity, graph.DescribeTrace(_logicLast?.Trace ?? []),
            graph.InspectVariables(), _logicMessage, _logicFault, _logicEventKey, _logicOtherEntity, _logicClipId, _logicMarkerId)
        { FunctionCalls = _logicLast?.FunctionCalls ?? [], OmittedFunctionCalls = _logicLast?.OmittedFunctionCalls ?? 0,
        NodeValues = _logicLast?.NodeValues ?? [], OmittedNodeValues = _logicLast?.OmittedNodeValues ?? 0 } : null);

    /// <summary>Last graph-authored text or the isolated runtime fault, visible in the preview and standalone HUD.</summary>
    internal string? LogicStatus => _logicFault ?? _logicMessage;

    /// <summary>Creates one graph instance per world before movement/trigger configuration.</summary>
    private void InitializeLogic(CompiledGraph? graph)
    {
        _logic = graph?.Instantiate(session: SessionState);
        _latestNodeValues = null;
        UpdateLogicFunctionTraceCapture();
        if (_logic is { } instance) instance.CaptureNodeValues = LogicNodeValueTraceEnabled;
        HasLogicGraph = graph is not null;
        _logicHasHealth = graph?.HasHealthCommands == true;
        _graphContactPairs = graph?.ContactPairs ?? [];
        _graphContactPairs3D = graph?.ContactPairs3D ?? [];
        _activeGraphContacts = [];
    }

    /// <summary>One event sees current committed gameplay counters, never a partial deferred command sequence.</summary>
    private GraphGameSnapshot CaptureGraphGameSnapshot() => new(PlayerHealth, CollectedCount, GoalCount, _controlledEntity == 0 ? 0 : _movementSpeedPercent, _playerWasMoving)
        { TileRouteReader = this, RayReader = _physicsEnabled ? this : null, Ray3DReader = _world3D != 0 ? this : null, Sphere3DReader = _world3D != 0 ? this : null, LastContact3DReader = _world3D != 0 ? this : null, PersistentContact3DReader = _world3D != 0 ? this : null, SensorContact3DReader = _world3D != 0 ? this : null, Ground3DReader = _world3D != 0 ? this : null, AreaReader = _physicsEnabled ? this : null, JointReader = _physicsEnabled ? this : null, BodySpeedReader = _physicsEnabled ? this : null, BodySpeed3DReader = _world3D != 0 ? this : null, TransformReader = this, AnimationReader = this, Position3DReader = _world3D != 0 ? this : null, Pose3DReader = _world3D != 0 ? this : null };

    /// <summary>Defeated NPCs do not participate in proximity while their last pose remains readable for rewards and effects.</summary>
    bool IGraphProximityFilter.IsProximityTarget(Guid entity)=>!_npcHealth.ContainsKey(entity)||!_brokenIds.Contains(entity);

    /// <summary>Read any existing native object pose, without taking ownership away from physics, input or scripts.</summary>
    bool IGraphTransformReader.TryReadTransform(Guid entity,out GraphTransformSample sample)
    {
        sample=default;
        if (_disposed || !TryFindGraphBody(entity,out ulong handle)) return false;
        var native=new ForgeAbiTransform2D { StructSize=(uint)System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiTransform2D>() };
        if (ForgeNative.GetEntityTransform2D(_engine,_world,handle,ref native)!=0) return false;
        sample=new(native.PositionX,native.PositionY,native.RotationDegrees,native.ScaleX,native.ScaleY);
        return true;
    }

    /// <summary>Read live object positions and current authored tile solidity; no native physics dependency or movement command.</summary>
    bool IGraphTileRouteReader.TryReadTileRoute(in GraphTileRouteQuery query,out int steps)
    {
        steps=0;
        var reader=(IGraphTransformReader)this;
        if(_disposed||query.From==query.To||!GraphNodeTypes.ValidTileRoutePadding(query.PaddingCells)||
            !reader.TryReadTransform(query.From,out var a)||!reader.TryReadTransform(query.To,out var b)||
            !SceneTileNavigation.TryAround(TileMap,a.X,a.Y,b.X,b.Y,query.PaddingCells,out var area)||
            !SceneTileNavigation.TryFind(TileMap,in area,out _,out var info))return false;
        steps=info.Status==ProjectForge.GameSdk.TileNavigationStatus.Found?info.RequiredCount-1:-1;
        return true;
    }

    /// <summary>Read the current ECS positions and native solver geometry, excluding the source's body.</summary>
    bool IGraphRayReader.TryReadRay(in GraphRayQuery query, out bool hit)
    {
        hit = false;
        if (_disposed || !_physicsEnabled || query.From == query.To ||
            !TryFindGraphBody(query.From, out ulong from) ||
            !TryFindGraphBody(query.To, out ulong to)) return false;
        var a = new ForgeAbiTransform2D { StructSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiTransform2D>() };
        var b = a;
        if (ForgeNative.GetEntityTransform2D(_engine, _world, from, ref a) != 0 ||
            ForgeNative.GetEntityTransform2D(_engine, _world, to, ref b) != 0) return false;
        if(query.CoincidentClear)
        {
            if(!double.IsFinite(a.PositionX)||!double.IsFinite(a.PositionY)||!double.IsFinite(b.PositionX)||!double.IsFinite(b.PositionY))return false;
            if(a.PositionX==b.PositionX&&a.PositionY==b.PositionY)return true;
            // The dynamic player's live native pose has already passed through solver floats;
            // two authored coincident centres can differ in double precision after that round trip.
            float ax=(float)(a.PositionX/UnitsPerMetre),ay=(float)(a.PositionY/UnitsPerMetre);
            float bx=(float)(b.PositionX/UnitsPerMetre),by=(float)(b.PositionY/UnitsPerMetre);
            if(!float.IsFinite(ax)||!float.IsFinite(ay)||!float.IsFinite(bx)||!float.IsFinite(by))return false;
            if(ax==bx&&ay==by)return true; // same representable solver position has no segment
            // A distinct but unresolvable segment is conservatively obstructed.
            float dx=bx-ax,dy=by-ay;
            if(MathF.Sqrt(dx*dx+dy*dy)<.000101f){hit=true;return true;}
        }
        var ray = new ProjectForge.GameSdk.Raycast2DQuery(a.PositionX, a.PositionY,
            b.PositionX, b.PositionY, query.Layer, query.Mask, query.IncludeSensors);
        if (!TryReadPhysicsRay(in ray, from, out var result)) return false;
        hit = result.Hit == 1;
        return true;
    }

    /// <summary>Read two live 3D poses and the actual Jolt segment; exclude the origin collider if attached.</summary>
    bool IGraphRay3DReader.TryReadRay3D(in GraphRay3DQuery query, out bool hit)
    {
        hit = false;
        if (_disposed || _world3D == 0 || query.From == query.To || !GraphNodeTypes.ValidRay3DMask(query.Mask) ||
            !TryReadGraphPosition3D(query.From, out var from, out bool excludeSource) ||
            !TryReadGraphPosition3D(query.To, out var to, out _) ||
            !TryQueryScene3DSegment(from, to, (uint)query.Mask, excludeSource ? query.From : null, out var result))
            return false;
        hit = result.Entity.HasValue;
        return true;
    }

    /// <summary>Read actual support at the current solver pose, rather than a centre ray or stale contact.</summary>
    bool IGraphGround3DReader.TryReadGround3D(in GraphGround3DQuery query,out bool supported)
    {
        supported=false;
        if(_disposed||!GraphNodeTypes.ValidGround3D(query.DistanceMm,query.NormalPercent,query.Mask))return false;
        var probe=new GroundProbe3DQuery(new Scene3DObjectId(query.Source),query.DistanceMm/1000f,
            query.NormalPercent/100f,(Raycast3DMask)query.Mask);
        if(!TryQueryScene3DGround(in probe,out var hit))return false;
        supported=hit.HasHit;return true;
    }

    /// <summary>Check two physical 3D UUIDs against the last completed native solver contact snapshot.</summary>
    bool IGraphLastContact3DReader.TryReadLastContact3D(in GraphLastContact3DQuery query,out bool contacting)
    {
        contacting=false;
        if(_disposed||query.From==query.To||!TryResolveScene3DBody(new Scene3DObjectId(query.To),out _,out _)||
            !TryQueryScene3DLastStepContacts(new Scene3DObjectId(query.From),out var hits))return false;
        contacting=hits.Contains(new Scene3DObjectId(query.To));return true;
    }

    /// <summary>Read the selected persistent pair set using the actual ABI-backed scene identities.</summary>
    bool IGraphPersistentContact3DReader.TryReadPersistentContact3D(in GraphPersistentContact3DQuery query,out bool contacting)
    {
        contacting=false;
        if(_disposed||query.From==query.To||!GraphNodeTypes.ValidPersistentContactSet(query.Set)||
            !TryResolveScene3DBody(new Scene3DObjectId(query.To),out _,out _)||
            !TryQueryScene3DContacts(new Scene3DObjectId(query.From),(Physics3DContactSet)query.Set,out var hits))return false;
        contacting=hits.Contains(new Scene3DObjectId(query.To));return true;
    }

    /// <summary>Read the separate sensor pair set, validating both current physical UUIDs.</summary>
    bool IGraphSensorContact3DReader.TryReadSensorContact3D(in GraphSensorContact3DQuery query,out bool contacting)
    {
        contacting=false;
        if(_disposed||query.From==query.To||!GraphNodeTypes.ValidPersistentContactSet(query.Set)||
            !TryResolveScene3DBody(new Scene3DObjectId(query.To),out _,out _)||
            !TryQueryScene3DSensorContacts(new Scene3DObjectId(query.From),(Physics3DContactSet)query.Set,out var hits))return false;
        contacting=hits.Contains(new Scene3DObjectId(query.To));return true;
    }

    /// <summary>Read the current centre pose and Jolt sphere count, excluding the centre's own collider.</summary>
    bool IGraphSphere3DReader.TryReadSphere3D(in GraphSphere3DQuery query,out int count)
    {
        count=0;
        if(_disposed||_world3D==0||!GraphNodeTypes.ValidRay3DMask(query.Mask)||!GraphNodeTypes.ValidSphere3DRadius(query.RadiusTenths)||
            !TryReadGraphPosition3D(query.Center,out var center,out bool hasBody))return false;
        var sphere=new SphereOverlap3DQuery(center,query.RadiusTenths*.1f,(Raycast3DMask)query.Mask,
            hasBody?new Scene3DObjectId(query.Center):null);
        if(!TryQueryScene3DSphere(in sphere,out var objects))return false;
        count=objects.Length;return true;
    }

    /// <summary>Resolve only currently enabled 3D objects; read pose from their separate native world.</summary>
    private bool TryReadGraphPosition3D(Guid id, out Vector3 position, out bool hasBody)
    {
        position = default;
        if(!TryReadGraphPosition3DNative(id,out var sample,out hasBody))return false;
        position = new((float)sample.X,(float)sample.Y,(float)sample.Z);
        return FiniteDiagnostic(position);
    }

    /// <summary>Validate the scene identity and read committed double-precision native 3D transform, never authored data.</summary>
    private bool TryReadGraphTransform3DNative(Guid id,out ForgeAbiTransform3D native,out bool hasBody)
    {
        native=default;hasBody=false;
        if(_disposed||_world3D==0||!_scene3DHandles.TryGetValue(id,out ulong handle))return false;
        var item=_scene3DSnapshot.FirstOrDefault(p=>p.Id==id&&p.Enabled);
        if(item.Id==Guid.Empty)return false;
        native=new ForgeAbiTransform3D{StructSize=(uint)System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiTransform3D>()};
        if(ForgeNative.GetEntityTransform3D(_engine,_world3D,handle,ref native)!=0||
            native.StructSize!=System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiTransform3D>()||native.Reserved!=0||
            !double.IsFinite(native.X)||!double.IsFinite(native.Y)||!double.IsFinite(native.Z))return false;
        hasBody=item.Body.HasValue;return true;
    }

    /// <summary>Read spatial coordinates for both graph and geometry queries with the same identity validation.</summary>
    private bool TryReadGraphPosition3DNative(Guid id,out GraphPosition3DSample sample,out bool hasBody)
    {
        sample=default;
        if(!TryReadGraphTransform3DNative(id,out var native,out hasBody))return false;
        sample=new(native.X,native.Y,native.Z);return true;
    }

    /// <summary>Read current Euler angles and scale, including nonphysical objects and visually hidden meshes.</summary>
    bool IGraphPose3DReader.TryReadPose3D(Guid objectId,out GraphPose3DSample sample)
    {
        sample=default;
        if(!TryReadGraphTransform3DNative(objectId,out var native,out _))return false;
        sample=new(native.RotationX,native.RotationY,native.RotationZ,native.ScaleX,native.ScaleY,native.ScaleZ);
        return true;
    }

    /// <summary>Expose only the live native position, including nonphysical objects and visually hidden meshes.</summary>
    bool IGraphPosition3DReader.TryReadPosition3D(Guid objectId,out GraphPosition3DSample sample)
        =>TryReadGraphPosition3DNative(objectId,out sample,out _);

    /// <summary>Read the current ECS pose and exact area geometry; the center entity is excluded.</summary>
    bool IGraphAreaReader.TryReadArea(in GraphAreaQuery query, out bool overlap)
    {
        overlap = false;
        if (_disposed || !_physicsEnabled || !TryFindGraphBody(query.Center, out ulong center)) return false;
        var pose = new ForgeAbiTransform2D { StructSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiTransform2D>() };
        if (ForgeNative.GetEntityTransform2D(_engine, _world, center, ref pose) != 0) return false;
        var area = new ProjectForge.GameSdk.OverlapArea2DQuery(pose.PositionX, pose.PositionY,
            query.HalfWidth, query.HalfHeight, (pose.RotationDegrees % 360) * Math.PI / 180,
            query.Layer, query.Mask, query.IncludeSensors);
        if (!TryReadPhysicsArea(in area, center, out var entities)) return false;
        overlap = entities.Length != 0;
        return true;
    }

    /// <summary>Read actual velocity magnitude from the separate 3D solver; no authored or 2D fallback.</summary>
    bool IGraphBodySpeed3DReader.TryReadBodySpeed3D(Guid objectId,bool angular,out double speed)
    {
        speed=0;
        if(!TryReadScene3DBody(new Scene3DObjectId(objectId),out var state) ||
            state.Motion!=PhysicsBody3DMotion.Dynamic)return false;
        Vector3 v=angular?state.AngularVelocity:state.Velocity;
        speed=Math.Sqrt((double)v.X*v.X+(double)v.Y*v.Y+(double)v.Z*v.Z);
        return double.IsFinite(speed);
    }

    /// <summary>Reads native linear speed for a current dynamic body, in SI.</summary>
    bool IGraphBodySpeedReader.TryReadBodySpeed(Guid entity,out double speed)
    {
        speed=0;
        if (!_physicsEnabled || !_boxes.TryGetValue(entity,out var body) ||
            !body.Shape.Dynamic || body.Shape.IsTrigger || !TryFindGraphBody(entity,out ulong handle) ||
            !TryReadPhysicsState(handle,out var state)) return false;
        speed=Math.Sqrt((double)state.X*state.X+(double)state.Y*state.Y);
        return true;
    }

    /// <summary>A completed query distinguishes a missing joint from unavailable native support.</summary>
    bool IGraphJointReader.TryReadJoint(Guid id, out GraphJointSample sample)
    {
        sample = default;
        if (_disposed || !_physicsEnabled || !SupportsDistanceJointAbi() ||
            !TryFindGraphBody(id, out _) || !_boxes.TryGetValue(id, out var body) || body.Shape.IsTrigger) return false;
        if (!_distanceJoints.ContainsKey(id)) return true;
        if (!TryReadDistanceJoint(id, out _, out double length)) return false;
        sample = new(true, length);
        return true;
    }

    /// <summary>Executes Start after gameplay initialization but before the first trigger observation.</summary>
    private void StartLogic()
    {
        if (_logic is null) return;
        try { ApplyLogicResult(_logic.Start(CaptureGraphGameSnapshot()), "GraphStart", null); }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }

    /// <summary>Resets a shared budget once per managed update or explicit F6 step.</summary>
    private void ResetLogicBudget() => _logicBudget = GraphCompiler.MaxExecutionSteps;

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

    /// <summary>Observes authored body pairs after real fixed steps: native contacts and exact independent-zone overlap.</summary>
    private void ObserveLogicContacts(uint executedSteps)
    {
        if (executedSteps == 0 || !HasGraphContactBindings || GameEnded || PendingScene is not null ||
            _logic is not { } graph) return;
        try
        {
            // Complete the read of every pair before dispatch: an unavailable snapshot cannot synthesize exits.
            var snapshots = new Dictionary<(Guid, bool), ulong[]>();
            var current = new HashSet<GraphContactPair>();
            // Independent zones retain their own geometry and do not register a native sensor.
            // Share the live pose and compound geometry for repeated participants in this snapshot.
            Dictionary<Guid,ForgeTransform2D>? poses = null;
            Dictionary<Guid,WorldBox[]>? visitorParts = null;
            Dictionary<Guid,WorldBox>? zoneParts = null;
            ForgeTransform2D ReadPose(Guid id)
            {
                poses ??= new();
                if (poses.TryGetValue(id,out var pose)) return pose;
                if (!((IGraphTransformReader)this).TryReadTransform(id,out var sample))
                    throw new GraphDiagnosticException("GRAPH_PHYSICS",graph.GraphId,null,"Independent zone pose unavailable.");
                pose = new(sample.X,sample.Y,sample.Degrees,sample.ScaleX,sample.ScaleY);
                poses.Add(id,pose);
                return pose;
            }
            foreach (var pair in _graphContactPairs)
            {
                if (_brokenIds.Contains(pair.First) || _brokenIds.Contains(pair.Second)) continue;
                if (pair.Sensor && _separateTriggerZones.TryGetValue(pair.First,out var zone))
                {
                    if (!_boxes.TryGetValue(pair.Second,out var visitor) ||
                        visitor.Shape is not { Dynamic:true, Moving:false, IsTrigger:false } || pair.First==pair.Second)
                        throw new GraphDiagnosticException("GRAPH_PHYSICS",graph.GraphId,null,"Independent zone needs a different dynamic body.");
                    if (!zone.SensorShape().CanCollide(visitor.Shape)) continue;
                    zoneParts ??= new();
                    if (!zoneParts.TryGetValue(pair.First,out var zonePart))
                    {
                        zonePart=zone.Parts(ReadPose(pair.First))[0];
                        zoneParts.Add(pair.First,zonePart);
                    }
                    var visitorPose=ReadPose(pair.Second);
                    // Cheap exact outer rectangle rejection before decomposing a potentially masked visitor.
                    if (!zonePart.Overlaps((visitor.Shape with { Mask=null }).Parts(visitorPose)[0],default)) continue;
                    visitorParts ??= new();
                    if (!visitorParts.TryGetValue(pair.Second,out var parts))
                    {
                        parts=visitor.Shape.Parts(visitorPose);
                        visitorParts.Add(pair.Second,parts);
                    }
                    if (parts.Any(part=>zonePart.Overlaps(part,default))) current.Add(pair);
                    continue;
                }
                if (!_boxes.TryGetValue(pair.First, out var firstBox) ||
                    !_boxes.TryGetValue(pair.Second, out var secondBox) || secondBox.Shape.IsTrigger ||
                    firstBox.Shape.IsTrigger != pair.Sensor)
                    throw new GraphDiagnosticException("GRAPH_PHYSICS", graph.GraphId, null, "Physics event body unavailable.");
                bool firstDynamic = firstBox.Shape is { Dynamic: true, Moving: false };
                bool secondDynamic = secondBox.Shape is { Dynamic: true, Moving: false };
                if (pair.Sensor ? !secondDynamic : !firstDynamic && !secondDynamic)
                    throw new GraphDiagnosticException("GRAPH_PHYSICS", graph.GraphId, null, "Physics event needs a dynamic body.");
                // Query the sensor itself, or the dynamic half of a canonical solid pair.
                bool queryFirst = pair.Sensor || firstDynamic;
                Guid queryId = queryFirst ? pair.First : pair.Second;
                Guid otherId = queryFirst ? pair.Second : pair.First;
                if (!TryFindGraphBody(queryId, out ulong first) || !TryFindGraphBody(otherId, out ulong second))
                    throw new GraphDiagnosticException("GRAPH_PHYSICS", graph.GraphId, null, "Physics event body unavailable.");
                var key = (queryId, pair.Sensor);
                if (!snapshots.TryGetValue(key, out var contacts))
                {
                    bool read = pair.Sensor ? TryReadPhysicsSensorHandles(first, out contacts) : TryReadPhysicsContactHandles(first, out contacts);
                    if (!read)
                        throw new GraphDiagnosticException("GRAPH_PHYSICS", graph.GraphId, null, "Physics event snapshot unavailable.");
                    snapshots.Add(key, contacts);
                }
                if (Array.BinarySearch(contacts, second) >= 0) current.Add(pair);
            }
            var previous = _activeGraphContacts;
            _activeGraphContacts = current;
            // Exit first, then enter, each in the compiler's stable pair order. All share this update's budget.
            foreach (bool entered in new[] { false, true })
                foreach (var pair in _graphContactPairs)
                {
                    if (GameEnded || PendingScene is not null) return;
                    if (entered ? !current.Contains(pair) || previous.Contains(pair)
                                : current.Contains(pair) || !previous.Contains(pair)) continue;
                    ApplyLogicResult(graph.ContactChanged(pair, entered, _logicBudget, CaptureGraphGameSnapshot()),
                        pair.Sensor ? (entered ? "GraphSensorEnter" : "GraphSensorExit") : (entered ? "GraphContactEnter" : "GraphContactExit"), pair.First, otherEntity: pair.Second);
                }
        }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }

    /// <summary>Read real native transition snapshots before dispatching any 3D pair event, with exits first.</summary>
    private void ObserveLogicContacts3D(uint steps)
    {
        if(steps==0||!HasGraphContactBindings3D||GameEnded||PendingScene is not null||_logic is not {} graph)return;
        try
        {
            // Complete the read phase before effects can mutate the world. One query per selected source/set.
            for(int phase=0;phase<2;phase++)
            {
                bool entered=phase==1;
                var set=entered?Physics3DContactSet.Began:Physics3DContactSet.Ended;
                foreach(var pair in _graphContactPairs3D)
                {
                    if(!graph.HasContactEvent3D(pair,entered))continue;
                    if(!TryResolveScene3DBody(new Scene3DObjectId(pair.Second),out _,out _))
                        throw new GraphDiagnosticException("GRAPH_PHYSICS",graph.GraphId,null,"3D contact event body unavailable.");
                    var key=(pair.First,set,pair.Sensor);
                    if(!_contactSnapshots3D.TryGetValue(key,out var contacts))
                    {
                        if(!(pair.Sensor?TryQueryScene3DSensorContacts(new Scene3DObjectId(pair.First),set,out contacts):TryQueryScene3DContacts(new Scene3DObjectId(pair.First),set,out contacts)))
                            throw new GraphDiagnosticException("GRAPH_PHYSICS",graph.GraphId,null,"3D contact event snapshot unavailable.");
                        _contactSnapshots3D.Add(key,contacts);
                    }
                    if(contacts.Contains(new Scene3DObjectId(pair.Second)))_contactTransitions3D.Add((pair,entered));
                }
            }
            foreach(var (pair,entered) in _contactTransitions3D)
            {
                if(GameEnded||PendingScene is not null)return;
                ApplyLogicResult(graph.ContactChanged3D(pair,entered,_logicBudget,CaptureGraphGameSnapshot()),
                    pair.Sensor?(entered?"GraphSensorEnter3D":"GraphSensorExit3D"):(entered?"GraphContactEnter3D":"GraphContactExit3D"),pair.First,otherEntity:pair.Second);
            }
        }
        catch(GraphDiagnosticException error){StopFaultedLogic(error);}
        finally{_contactSnapshots3D.Clear();_contactTransitions3D.Clear();}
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
                    string? key=graph.SessionWatchKey(timer);
                    ApplyLogicResult(graph.FireTimer(timer, _logicBudget, CaptureGraphGameSnapshot()), key is null ? "GraphTimer" : "GraphSessionIntChanged", null, key:key);
                }
        }
        catch (GraphDiagnosticException error) { StopFaultedLogic(error); }
    }

    /// <summary>Commits the graph presentation result only after the compiler runtime accepts the whole event.</summary>
    private void ApplyLogicResult(GraphDispatchResult result, string eventType, Guid? entity, string? key = null, Guid? otherEntity = null, Guid? sourceClipId = null, Guid? sourceMarkerId = null)
    {
        _logicBudget -= result.Trace.Length;
        if (result.Trace.Length != 0)
        {
            _logicLast = result;
            _logicEvent = eventType;
            _logicEventEntity = entity;
            _logicEventKey = key;
            _logicOtherEntity = otherEntity;
            _logicClipId = sourceClipId;
            _logicMarkerId = sourceMarkerId;
            LogicRevision++;
            ObserveLatestNodeValues(result,eventType);
        }
        if (result.Message is not null) _logicMessage = result.Message;
        SyncBreakables();
        // Only a successful event publishes commands. The first terminal outcome wins.
        foreach (var command in result.Commands)
        {
            if (GameEnded || PendingScene is not null) break;
            switch (command.Kind)
            {
                case GraphGameCommandKind.SendBehaviourInt:
                    ApplyBehaviourSignal(command);
                    break;
                case GraphGameCommandKind.PlayMaterialAudio:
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
                case GraphGameCommandKind.CreateJoint2D:
                    if (command.Joint is not { IsValid: true } creation || !_physicsEnabled ||
                        (!_distanceJoints.ContainsKey(creation.Owner) && !TryCreateRuntimeJoint(creation.Owner,
                            new SceneDistanceJoint2D(creation.Target, Length: creation.Length, Spring: creation.Spring,
                                Hertz: creation.HertzTenths/10.0, Damping: creation.DampingPercent/100.0,
                                CollideConnected: creation.CollideConnected), out _)))
                        throw new GraphDiagnosticException("GRAPH_PHYSICS", _logic?.GraphId ?? Guid.Empty, null, "Distance joint creation unavailable.");
                    break;
                case GraphGameCommandKind.BreakJoint2D:
                    if (command.EntityId is not Guid jointOwner || !_physicsEnabled ||
                        (_distanceJoints.TryGetValue(jointOwner, out var joint) && !TryDestroyRuntimeJoint(joint.Token)))
                        throw new GraphDiagnosticException("GRAPH_PHYSICS", _logic?.GraphId ?? Guid.Empty, null, "Distance joint break unavailable.");
                    break;
                case GraphGameCommandKind.SetVelocity3D:
                case GraphGameCommandKind.SetAngularVelocity3D:
                case GraphGameCommandKind.ApplyImpulse3D:
                case GraphGameCommandKind.ApplyAngularImpulse3D:
                    ApplyGraphMotion3D(command);
                    break;
                case GraphGameCommandKind.ApplyImpulse2D:
                case GraphGameCommandKind.SetVelocity2D:
                    ApplyGraphMotion(command);
                    break;
                case GraphGameCommandKind.SetAngularVelocity2D:
                case GraphGameCommandKind.ApplyAngularImpulse2D:
                    ApplyGraphAngularMotion(command);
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
                case GraphGameCommandKind.SetHudText when command.HudElementId is Guid textId && command.HudText is { } caption:
                    SetHudText(textId, caption);
                    break;
                case GraphGameCommandKind.SetHudButtonText when command.HudElementId is Guid buttonId && command.HudText is { } buttonCaption:
                    SetHudButtonText(buttonId, buttonCaption);
                    break;
                case GraphGameCommandKind.SetHudButtonEnabled when command.HudElementId is Guid enabledButton:
                    SetHudButtonEnabled(enabledButton, command.Value != 0);
                    break;
                case GraphGameCommandKind.SetPosition3D:
                case GraphGameCommandKind.Translate3D:
                case GraphGameCommandKind.SetScale3D:
                case GraphGameCommandKind.SetRotation3D:
                case GraphGameCommandKind.Rotate3D:
                    ApplyGraphFreeTransform3D(command);
                    break;
                case GraphGameCommandKind.SetPosition2D:
                case GraphGameCommandKind.SetRotation2D:
                case GraphGameCommandKind.Translate2D:
                case GraphGameCommandKind.Rotate2D:
                case GraphGameCommandKind.SetScale2D:
                    ApplyGraphTransform(command);
                    break;
                case GraphGameCommandKind.SetOpacity when command.EntityId is Guid opacityTarget:
                    // Keep the authored parallax and change only this world's visual alpha.
                    var appearance = _presentations.GetValueOrDefault(opacityTarget, SceneSpritePresentation.Default);
                    _presentations[opacityTarget] = appearance with { OpacityPercent = Math.Clamp(command.Value, 0, 100) };
                    break;
                case GraphGameCommandKind.SetMirror when command.EntityId is Guid mirrorTarget:
                    // Only visual reflection; the ECS pose, collider, shadow and source asset remain unchanged.
                    var mirrorAppearance = _presentations.GetValueOrDefault(mirrorTarget, SceneSpritePresentation.Default);
                    _presentations[mirrorTarget] = mirrorAppearance with { MirrorFlags = Math.Clamp(command.Value, 0, 3) };
                    break;
                case GraphGameCommandKind.SetTint when command.EntityId is Guid tintTarget:
                    // Runtime-local color only; independent alpha, mirror, transform, collision and source identity remain intact.
                    var tintAppearance = _presentations.GetValueOrDefault(tintTarget, SceneSpritePresentation.Default);
                    _presentations[tintTarget] = tintAppearance with { TintRgb = Math.Clamp(command.Value, 0, GraphNodeTypes.MaxSpriteTint) };
                    break;
                case GraphGameCommandKind.SetColor3D when command.EntityId is Guid colorTarget:
                    // Separate 3D identity namespace; replace only the runtime-local base RGB.
                    int colorIndex = Array.FindIndex(_scene3DSnapshot,p=>p.Id==colorTarget&&p.Enabled);
                    if (colorIndex < 0)
                        throw new GraphDiagnosticException("GRAPH_VISUAL", _logic?.GraphId ?? Guid.Empty, null, "3D color target unavailable.");
                    int rgb = Math.Clamp(command.Value, 0, GraphNodeTypes.MaxSpriteTint);
                    if (_scene3DSnapshot[colorIndex].Rgb != rgb)
                    {
                        var recolored = _scene3DSnapshot.ToArray();
                        recolored[colorIndex] = recolored[colorIndex] with { Rgb = rgb };
                        _scene3DSnapshot = recolored;
                    }
                    break;
                case GraphGameCommandKind.SetVisible3D when command.EntityId is Guid spatialTarget:
                    // Visibility changes only rendering; enabled bodies, physics queries and camera targets remain live.
                    int spatialIndex = Array.FindIndex(_scene3DSnapshot,p=>p.Id==spatialTarget&&p.Enabled);
                    if (spatialIndex < 0)
                        throw new GraphDiagnosticException("GRAPH_VISUAL", _logic?.GraphId ?? Guid.Empty, null, "3D visibility target unavailable.");
                    bool hidden = !command.Visible;
                    if (_scene3DSnapshot[spatialIndex].RenderHidden != hidden)
                    {
                        var presented = _scene3DSnapshot.ToArray();
                        presented[spatialIndex] = presented[spatialIndex] with { RenderHidden = hidden };
                        _scene3DSnapshot = presented;
                    }
                    break;
                case GraphGameCommandKind.ParticleBurst when command.EntityId is Guid emitter:
                    // The next executed fixed tick samples the live source pose and consumes the burst once.
                    if (!_particles.QueueBurst(emitter, Math.Clamp(command.Value, 0, GraphNodeTypes.MaxParticleBurst)))
                        throw new GraphDiagnosticException("GRAPH_PARTICLE", _logic?.GraphId ?? Guid.Empty, null, "Particle emitter target unavailable.");
                    break;
                case GraphGameCommandKind.SetAmbientLight:
                    // Runtime-local override; fresh scene load restores authoring values before Start.
                    AmbientLight = Math.Clamp(command.Value, 0, 100);
                    break;
                case GraphGameCommandKind.SetLightIntensity when command.EntityId is Guid lightTarget:
                    if (!_pointLights.TryGetValue(lightTarget, out var light))
                        throw new GraphDiagnosticException("GRAPH_LIGHT", _logic?.GraphId ?? Guid.Empty, null, "Point light target unavailable.");
                    _pointLights[lightTarget] = light with { Intensity = Math.Clamp(command.Value, 0, 100) };
                    break;
                case GraphGameCommandKind.SetLightCone when command.EntityId is Guid coneTarget:
                    if (!_pointLights.TryGetValue(coneTarget, out var coneLight))
                        throw new GraphDiagnosticException("GRAPH_LIGHT", _logic?.GraphId ?? Guid.Empty, null, "Point light target unavailable.");
                    // Only the live cone changes; CaptureLights uses actual ECS rotation for a directional cone.
                    _pointLights[coneTarget] = coneLight with { ConeDegrees = Math.Clamp(command.Value, 10, 360) };
                    break;
                case GraphGameCommandKind.SetLightRadius or GraphGameCommandKind.SetLightColor or GraphGameCommandKind.SetLightTint when command.EntityId is Guid propertyTarget:
                    if (!_pointLights.TryGetValue(propertyTarget, out var propertyLight))
                        throw new GraphDiagnosticException("GRAPH_LIGHT", _logic?.GraphId ?? Guid.Empty, null, "Point light target unavailable.");
                    // Only the requested live light property is changed. Other authored/runtime fields are retained.
                    _pointLights[propertyTarget] = command.Kind switch
                    {
                        GraphGameCommandKind.SetLightRadius => propertyLight with { Radius = Math.Clamp(command.Value, 16, 2000) },
                        GraphGameCommandKind.SetLightColor => propertyLight with { Rgb = Math.Clamp(command.Value, 0, GraphNodeTypes.MaxSpriteTint) },
                        _ => propertyLight with { Tint = Math.Clamp(command.Value, 0, 100) }
                    };
                    break;
                case GraphGameCommandKind.SetVisible when command.EntityId is Guid entityId:
                    // Rendering only: ECS identity, camera target, physics and trigger state are unchanged.
                    if (command.Visible && !_brokenIds.Contains(entityId)) _hiddenVisuals.Remove(entityId);
                    else _hiddenVisuals.Add(entityId);
                    break;
            }
        }
        // A session-only graph event may open a conditioned HUD group without a visibility command.
        if (_hudHasConditionalModal) RefreshHudFocus();
        if (result.Trace.Length != 0)
        {
            RecordLogicHistory();
            RecordGraphTimeline(result);
            ObserveLogicBreakpoint(result.Trace);
        }
    }

    private readonly HashSet<Guid> _graphTransformTargets = new();

    /// <summary>Replace only the selected pose fields of an eligible live object, preserving untouched fields and solver ownership.</summary>
    private void ApplyGraphTransform(GraphGameCommand command)
    {
        bool position = command.Kind is GraphGameCommandKind.SetPosition2D or GraphGameCommandKind.Translate2D;
        bool relative = command.Kind is GraphGameCommandKind.Translate2D or GraphGameCommandKind.Rotate2D;
        bool valid = command.Kind switch
        {
            GraphGameCommandKind.SetPosition2D => GraphNodeTypes.ValidPosition2D(command.Value, command.SecondaryValue),
            GraphGameCommandKind.SetRotation2D => GraphNodeTypes.ValidRotation2D(command.Value),
            GraphGameCommandKind.Translate2D => GraphNodeTypes.ValidTranslation2D(command.Value, command.SecondaryValue),
            GraphGameCommandKind.Rotate2D => GraphNodeTypes.ValidRotationDelta2D(command.Value),
            GraphGameCommandKind.SetScale2D => GraphNodeTypes.ValidScale2D(command.Value, command.SecondaryValue),
            _ => false
        };
        if (command.EntityId is Guid id && _graphTransformTargets.Contains(id) && id != _controlledId &&
            !_boxes.ContainsKey(id) && TryFindGraphBody(id, out ulong handle) &&
            valid)
        {
            var native = new ForgeAbiTransform2D { StructSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiTransform2D>() };
            if (ForgeNative.GetEntityTransform2D(_engine, _world, handle, ref native) == 0)
            {
                if (position)
                {
                    native.PositionX = relative ? Math.Clamp(native.PositionX + command.Value / 10.0, -10000, 10000) : command.Value;
                    native.PositionY = relative ? Math.Clamp(native.PositionY + command.SecondaryValue / 10.0, -10000, 10000) : command.SecondaryValue;
                }
                else if (command.Kind == GraphGameCommandKind.SetScale2D)
                {
                    native.ScaleX = command.Value / 100.0;
                    native.ScaleY = command.SecondaryValue / 100.0;
                }
                else native.RotationDegrees = relative ? (native.RotationDegrees % 360 + command.Value / 10.0) % 360 : command.Value;
                if (ForgeNative.SetEntityTransform2D(_engine, _world, handle, ref native) == 0) return;
            }
        }
        throw new GraphDiagnosticException("GRAPH_TRANSFORM", _logic?.GraphId ?? Guid.Empty, null, "Object transform unavailable or owned by another subsystem.");
    }

    /// <summary>Write only selected native pose fields of a free, enabled spatial object, preserving independent fields and presentation.</summary>
    private void ApplyGraphFreeTransform3D(GraphGameCommand command)
    {
        bool relative=command.Kind is GraphGameCommandKind.Translate3D or GraphGameCommandKind.Rotate3D;
        bool rotation=command.Kind is GraphGameCommandKind.SetRotation3D or GraphGameCommandKind.Rotate3D;
        bool scale=command.Kind==GraphGameCommandKind.SetScale3D;
        bool valid=scale?GraphNodeTypes.ValidScale3DConstants(command.Value,command.SecondaryValue,command.TertiaryValue):
            rotation?GraphNodeTypes.ValidRotation3DConstants(relative,command.Value,command.SecondaryValue,command.TertiaryValue):
            relative?GraphNodeTypes.ValidTranslation3D(command.Value,command.SecondaryValue,command.TertiaryValue):GraphNodeTypes.ValidPosition3D(command.Value,command.SecondaryValue,command.TertiaryValue);
        if(!_disposed&&_world3D!=0&&command.EntityId is Guid id&&valid&&
            _scene3DHandles.TryGetValue(id,out ulong handle)&&
            _scene3DSnapshot.Any(p=>p.Id==id&&ProjectService.IsGraphPosition3DTarget(p)))
        {
            var native=new ForgeAbiTransform3D{StructSize=(uint)System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiTransform3D>()};
            if(ForgeNative.GetEntityTransform3D(_engine,_world3D,handle,ref native)==0&&
                native.StructSize==System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiTransform3D>()&&native.Reserved==0)
            {
                // Each command samples the live pose left by the preceding command, including fractional coordinates.
                if(scale)
                {
                    native.ScaleX=command.Value/100.0;native.ScaleY=command.SecondaryValue/100.0;native.ScaleZ=command.TertiaryValue/100.0;
                }
                else if(rotation)
                {
                    // Relative Euler deltas compose with the current native angles and the independent authored angular rate.
                    native.RotationX=relative?(native.RotationX+command.Value/10.0)%360:command.Value/10.0;
                    native.RotationY=relative?(native.RotationY+command.SecondaryValue/10.0)%360:command.SecondaryValue/10.0;
                    native.RotationZ=relative?(native.RotationZ+command.TertiaryValue/10.0)%360:command.TertiaryValue/10.0;
                }
                else
                {
                    native.X=relative?Math.Clamp(native.X+command.Value/10.0,-100,100):command.Value/10.0;
                    native.Y=relative?Math.Clamp(native.Y+command.SecondaryValue/10.0,-100,100):command.SecondaryValue/10.0;
                    native.Z=relative?Math.Clamp(native.Z+command.TertiaryValue/10.0,-100,100):command.TertiaryValue/10.0;
                }
                if(ForgeNative.SetEntityTransform3D(_engine,_world3D,handle,ref native)==0)return;
            }
        }
        throw new GraphDiagnosticException("GRAPH_TRANSFORM",_logic?.GraphId??Guid.Empty,null,"3D transform target unavailable or owned by another subsystem.");
    }

    /// <summary>Dispatch bounded SI vectors only to live Jolt bodies using the SDK host bridge.</summary>
    private void ApplyGraphMotion3D(GraphGameCommand command)
    {
        var (type, kind) = command.Kind switch
        {
            GraphGameCommandKind.SetVelocity3D => (GraphNodeTypes.SetVelocity3D, ScenePhysics3DCommandKind.Velocity),
            GraphGameCommandKind.SetAngularVelocity3D => (GraphNodeTypes.SetAngularVelocity3D, ScenePhysics3DCommandKind.AngularVelocity),
            GraphGameCommandKind.ApplyImpulse3D => (GraphNodeTypes.ApplyImpulse3D, ScenePhysics3DCommandKind.Impulse),
            GraphGameCommandKind.ApplyAngularImpulse3D => (GraphNodeTypes.ApplyAngularImpulse3D, ScenePhysics3DCommandKind.AngularImpulse),
            _ => throw new ArgumentOutOfRangeException(nameof(command))
        };
        if (command.EntityId is not Guid target ||
            !GraphNodeTypes.ValidMotion3D(type, command.Value, command.SecondaryValue, command.TertiaryValue) ||
            !TryWriteScene3DBody(new Scene3DObjectId(target), kind,
                new Vector3(command.Value / 10f, command.SecondaryValue / 10f, command.TertiaryValue / 10f)))
            throw new GraphDiagnosticException("GRAPH_PHYSICS", _logic?.GraphId ?? Guid.Empty, null, "3D motion command unavailable.");
    }

    /// <summary>Applies an accepted graph motion command at an event boundary; solver remains pose authority.</summary>
    private void ApplyGraphMotion(GraphGameCommand command)
    {
        bool velocity = command.Kind == GraphGameCommandKind.SetVelocity2D;
        if (!_physicsEnabled || command.EntityId is not Guid id || !_boxes.TryGetValue(id, out var box) ||
            !box.Shape.Dynamic || box.Shape.IsTrigger || box.Shape.Moving ||
            !(velocity ? GraphNodeTypes.ValidVelocity(command.Value, command.SecondaryValue) : GraphNodeTypes.ValidImpulse(command.Value, command.SecondaryValue)) ||
            !TryFindGraphBody(id, out ulong handle) ||
            (velocity ? ForgeNative.SetPhysicsVelocity2D(_engine, _world, handle, command.Value / 10f, command.SecondaryValue / 10f) :
                ForgeNative.ApplyPhysicsImpulse2D(_engine, _world, handle, command.Value / 10f, command.SecondaryValue / 10f)) != 0)
            throw new GraphDiagnosticException("GRAPH_PHYSICS", _logic?.GraphId ?? Guid.Empty, null, velocity ? "Dynamic 2D body velocity unavailable." : "Dynamic 2D body impulse unavailable.");
    }

    /// <summary>Apply a bounded angular command to the live solver; old ABI reports an isolated graph fault.</summary>
    private void ApplyGraphAngularMotion(GraphGameCommand command)
    {
        bool rate=command.Kind==GraphGameCommandKind.SetAngularVelocity2D;
        uint result=1;
        if(_physicsEnabled && command.EntityId is Guid id && _boxes.TryGetValue(id,out var box) &&
            box.Shape.Dynamic && !box.Shape.IsTrigger && !box.Shape.Moving && !box.Shape.FixedRotation &&
            GraphNodeTypes.ValidAngularValue(rate?GraphNodeTypes.SetAngularVelocity2D:GraphNodeTypes.ApplyAngularImpulse2D,command.Value) &&
            TryFindGraphBody(id,out ulong handle))
        {
            try { result=rate ? ForgeNative.SetPhysicsAngularVelocity2D(_engine,_world,handle,command.Value/10f) :
                ForgeNative.ApplyPhysicsAngularImpulse2D(_engine,_world,handle,command.Value/100f); }
            catch(EntryPointNotFoundException) { }
        }
        if(result!=0) throw new GraphDiagnosticException("GRAPH_PHYSICS",_logic?.GraphId ?? Guid.Empty,null,"Dynamic 2D angular command unavailable.");
    }

    /// <summary>Resolve a scene-local entity to its current opaque solver handle.</summary>
    private bool TryFindGraphBody(Guid id, out ulong handle) => _entityIndex.TryGetHandle(id, out handle);

    /// <summary>Terminates only the faulty graph instance, never the existing native game world.</summary>
    private void StopFaultedLogic(GraphDiagnosticException error)
    {
        _logicFault = EditorLocalization.Format("LogicFault", error.Code, error.NodeId?.ToString("D") ?? "-");
        _logicStoppedSnapshot = InspectLogic();
        _logic = null;
        ClearGraphInput();
        LogicRevision++;
        RecordLogicHistory();
        RecordGraphTimelineFault(error);
        Console.Error.WriteLine(error);
    }
}
