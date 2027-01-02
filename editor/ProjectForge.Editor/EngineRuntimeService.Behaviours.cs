using ProjectForge.VisualLogic;
using ProjectForge.GameSdk;
using ProjectForge.ManagedRuntime;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private BehaviourRuntime? _behaviourRuntime;
    private readonly Dictionary<Guid,(Guid Binding,string Mode)> _authoredSignalBindings=new();
    private readonly List<GraphGameCommand> _earlyBehaviourSignals=new();
    private bool _behaviourSignalsReady;
    private readonly Queue<(Guid Entity,string Name,int Value)> _behaviourEvents=new();
    private bool _behaviourEventOverflow;

    /// <summary>Only exact enabled authored bindings can publish; never dispatch within a C# callback.</summary>
    private void QueueBehaviourEvent(Guid binding,Guid source,string name,int value)
    {
        if(_disposed||!_authoredSignalBindings.TryGetValue(source,out var expected)||(binding!=expected.Binding||!GraphIntEndpointCatalog.Supports(expected.Mode,name,GraphIntEndpointDirection.Event)))return;
        if(_logic?.HasBehaviourEvent(source,name)!=true)
        {
            RecordCSharpExchange(source,name,value,GraphIntEndpointDirection.Event,CSharpExchangePhase.Unsubscribed);
            return;
        }
        if(_behaviourEvents.Count>=64)
        {
            _behaviourEventOverflow=true;
            RecordCSharpExchange(source,name,value,GraphIntEndpointDirection.Event,CSharpExchangePhase.Overflow);
            return;
        }
        _behaviourEvents.Enqueue((source,name,value));
        RecordCSharpExchange(source,name,value,GraphIntEndpointDirection.Event,CSharpExchangePhase.Queued);
    }

    /// <summary>Drain only events already queued at this fixed-tick boundary, preserving FIFO and shared graph budget.</summary>
    private void AdvanceBehaviourEvents(uint steps)
    {
        if(steps==0||_logic is not { } graph||GameEnded||PendingScene is not null)return;
        try
        {
            if(_behaviourEventOverflow)throw new GraphDiagnosticException("GRAPH_CSHARP_EVENT_OVERFLOW",graph.GraphId,null,"C# event queue overflow.");
            for(int count=_behaviourEvents.Count;count>0&&!GameEnded&&PendingScene is null;count--)
            {
                var e=_behaviourEvents.Dequeue();
                try
                {
                    ApplyLogicResult(graph.BehaviourEvent(e.Entity,e.Name,e.Value,_logicBudget,CaptureGraphGameSnapshot()),"GraphBehaviourIntEvent",e.Entity,key:e.Name);
                    RecordCSharpExchange(e.Entity,e.Name,e.Value,GraphIntEndpointDirection.Event,CSharpExchangePhase.Delivered);
                }
                catch(GraphDiagnosticException)
                {
                    RecordCSharpExchange(e.Entity,e.Name,e.Value,GraphIntEndpointDirection.Event,CSharpExchangePhase.Faulted);
                    throw;
                }
            }
        }
        catch(GraphDiagnosticException error){_behaviourEvents.Clear();_behaviourEventOverflow=false;StopFaultedLogic(error);}
    }

    private bool _behaviourPaused;
    private const float ScriptFixedSeconds = 1f / 60;

    /// <summary>
    /// Adapter to the existing native World and immutable scene mirror, not a component store.
    /// This slice has no runtime entity creation/reuse; generation 1 belongs to this unique world only.
    /// Future structural operations must introduce generation changes before reusing UUIDs.
    /// </summary>
    private sealed class SceneEntityLifetime(EngineRuntimeService owner) : IEntityLifetime, IEntityResolver, IEntityCatalog, IEntityComponentReader, IEntityComponentWriter, IWorldMovementReader, IWorldTileNavigationReader, IWorldStaticNavigationReader, IEntitySolidContactReader, IEntitySensorOverlapReader, IWorldRaycastReader, ISceneRaycast3DReader, ISceneGroundProbe3DReader, ISceneSphereOverlap3DReader, ISceneLastStepContacts3DReader, ISceneContacts3DReader, ISceneSensorContacts3DReader, ISceneDistanceJoint3DHost, IScenePhysics3DReader, IScenePhysics3DWriter, IWorldAreaReader, IWorldDistanceJointReader, IWorldDistanceJointWriter, IWorldPhysicsBodyWriter, IWorldSessionIntHost, IWorldGraphIntEventHost
    {
        public Guid WorldId { get; } = Guid.NewGuid();

        // The shared world index resolves identities; the script catalogue retains authored order.
        private readonly EntityId[] _catalog = owner._entityHandles.Select(item => new EntityId(item.Key)).ToArray();

        /// <summary>The live structural set is fixed in this slice; preserves authored painter order.</summary>
        public IReadOnlyList<EntityId> SnapshotIds() => _catalog;

        /// <summary>Looks up a scene-local native handle by identity and generation without scanning every sprite.</summary>
        private ulong Find(EntityId id, uint generation) => generation == 1 && !owner._disposed && owner._world != 0
            ? owner._entityIndex.HandleOrDefault(id.Value) : 0;

        /// <summary>Resolve a solver result inside this same world; never expose or accept another world's handles.</summary>
        private bool TryFindEntity(ulong handle, out EntityId id)
        {
            if (owner._entityIndex.TryGetId(handle, out Guid uuid))
            {
                id = new EntityId(uuid);
                return true;
            }
            id = default;
            return false;
        }

        /// <summary>Resolves only existing entities; lifetime validation independently checks the native UUID.</summary>
        public bool TryResolve(EntityId id, out uint generation)
        {
            generation = Find(id, 1) != 0 ? 1u : 0u;
            return generation != 0;
        }

        /// <summary>Validate the actual opaque native handle and its UUID; no pointer escapes this adapter.</summary>
        public unsafe bool IsAlive(EntityId entity, uint generation)
        {
            ulong handle = Find(entity, generation);
            if (handle == 0) return false;
            Span<byte> bytes = stackalloc byte[16];
            fixed (byte* pointer = bytes)
                return ForgeNative.GetEntityUuid(owner._engine, owner._world, handle, (IntPtr)pointer) == 0 &&
                    new Guid(bytes, bigEndian: true) == entity.Value;
        }

        /// <summary>Read the current play session's graph-visible integer without exposing its storage.</summary>
        public void QueueGraphIntEvent(Guid binding,EntityId source,string name,int value)=>owner.QueueBehaviourEvent(binding,source.Value,name,value);

        public bool TryReadSessionInt(string key, out int value)
        {
            value=0;
            return !owner._disposed&&owner._world!=0&&owner.SessionState.TryRead(key,out value);
        }

        /// <summary>Publish a trusted C# callback's value to the same serial session used by graphs, HUD and checkpoints.</summary>
        public bool TryWriteSessionInt(string key,int value)=>
            !owner._disposed&&owner._world!=0&&!SceneBreakable2D.IsLatchKey(key)&&owner.SessionState.TryWrite(key,value);

        /// <summary>Reads the same four native action flags used by player movement; focus loss yields neutral input.</summary>
        public bool TryReadMovement(out MovementInput input)
        {
            input = default;
            if (owner._disposed || owner._world == 0 || owner._controlledEntity == 0) return false;
            if (!owner._hasFocus || owner._resetFocus) return true;
            if (ForgeNative.ReadAction(owner._engine, owner._world, 1, out uint up) != 0 ||
                ForgeNative.ReadAction(owner._engine, owner._world, 2, out uint left) != 0 ||
                ForgeNative.ReadAction(owner._engine, owner._world, 3, out uint down) != 0 ||
                ForgeNative.ReadAction(owner._engine, owner._world, 4, out uint right) != 0) return false;
            input = new((up & 1) != 0, (left & 1) != 0, (down & 1) != 0, (right & 1) != 0);
            return true;
        }

        /// <summary>Use the exact scene-local immutable TileMap, even when native physics is disabled or paused.</summary>
        public bool TryReadTilePath2D(in TileNavigationQuery2D query,out TileNavigationCell[] cells,out TileNavigationInfo info)
        {
            cells=[];info=default;
            return !owner._disposed&&owner._world!=0&&SceneTileNavigation.TryFind(owner.TileMap,in query,out cells,out info);
        }

        /// <summary>Static authored collider parts only. A destroyed obstacle disappears with its live _boxes entry;
        /// controller, moving/dynamic/platform and trigger shapes are not treated as stationary walls.</summary>
        public bool TryReadStaticPath2D(in TileNavigationQuery2D query,out TileNavigationCell[] cells,out TileNavigationInfo info)
        {
            cells=[];info=default;
            return !owner._disposed&&owner._world!=0&&SceneTileNavigation.TryFind(owner.TileMap,in query,out cells,out info,
                owner._boxes.Where(p=>p.Key!=owner._controlledId&&p.Value.Shape is {IsTrigger:false,Dynamic:false,Moving:false,OneWay:false})
                    .SelectMany(p=>p.Value.Parts));
        }

        /// <summary>Reads the current native solver contact snapshot, resolving only handles in this scene.</summary>
        public bool TryReadSolidContacts(EntityId entity, uint generation, out EntityId[] contacts)
        {
            contacts = [];
            ulong handle = Find(entity, generation);
            if (handle == 0 || !owner._boxes.TryGetValue(entity.Value, out var box) || box.Shape.IsTrigger ||
                !owner.TryReadPhysicsContactHandles(handle, out var native)) return false;
            var ids = new EntityId[native.Length];
            for (int i = 0; i < native.Length; i++)
                if (!TryFindEntity(native[i], out ids[i])) return false;
            contacts = ids;
            return true;
        }

        /// <summary>Reads only actual native sensor visitors, preserving legacy trigger gameplay behaviour.</summary>
        public bool TryReadSensorOverlaps(EntityId sensor, uint generation, out EntityId[] contacts)
        {
            contacts = [];
            ulong handle = Find(sensor, generation);
            if (handle == 0 || !owner._boxes.TryGetValue(sensor.Value, out var box) || !box.Shape.IsTrigger ||
                !owner.TryReadPhysicsSensorHandles(handle, out var native)) return false;
            var ids = new EntityId[native.Length];
            for (int i = 0; i < native.Length; i++)
                if (!TryFindEntity(native[i], out ids[i])) return false;
            contacts = ids;
            return true;
        }

        /// <summary>Resolve the optional excluded entity and the nearest native hit in this world only.</summary>
        public bool TryReadRaycast(in Raycast2DQuery query, out WorldRaycastSample sample)
        {
            sample = default;
            ulong ignored = 0;
            if (query.Ignore.WorldId != Guid.Empty || query.Ignore.Id.Value != Guid.Empty)
            {
                if (query.Ignore.WorldId != WorldId || !query.Ignore.IsValid) return false;
                ignored = Find(query.Ignore.Id, 1);
                if (ignored == 0) return false;
            }
            if (owner._disposed || !owner.TryReadPhysicsRay(in query, ignored, out var hit)) return false;
            if (hit.Hit == 0) return true;
            if (!TryFindEntity(hit.Entity, out var id) || !IsAlive(id, 1)) return false;
            sample = new(true, id, hit.X, hit.Y, hit.NormalX, hit.NormalY, hit.Fraction);
            return true;
        }

        /// <summary>Query the current scene's separate native 3D solver; never expose or alias its handles.</summary>
        public bool TryReadRaycast3D(in Raycast3DQuery query, out Raycast3DHit sample)
        {
            sample = default;
            if (owner._disposed || owner._world == 0 || !query.IsValid ||
                !owner.TryQueryScene3DSegment(query.Start, query.End, (uint)query.Mask, query.Ignore?.Value, out var hit))
                return false;
            if (hit.Entity is Guid id)
                sample = new(true, new Scene3DObjectId(id), hit.Fraction, hit.Point, hit.Normal);
            return true;
        }

        /// <summary>Query only the separate live 3D solver owned by this runtime.</summary>
        public bool TryReadGroundProbe3D(in GroundProbe3DQuery query,out GroundProbe3DHit hit)
        {
            hit=default;
            return !owner._disposed&&owner._world!=0&&owner.TryQueryScene3DGround(in query,out hit);
        }

        /// <summary>Read the spherical overlap from the separate 3D native world, never the 2D entity map.</summary>
        public bool TryReadSphereOverlap3D(in SphereOverlap3DQuery query,out Scene3DObjectId[] objects)
        {
            objects=[];
            return !owner._disposed&&owner._world!=0&&owner.TryQueryScene3DSphere(in query,out objects);
        }

        /// <summary>Read the owning runtime's completed 3D contact snapshot; 2D handles are never involved.</summary>
        public bool TryReadLastStepContacts3D(Scene3DObjectId objectId,out Scene3DObjectId[] objects)
        {
            objects=[];
            return !owner._disposed&&owner._world!=0&&owner.TryQueryScene3DLastStepContacts(objectId,out objects);
        }

        /// <summary>Read one persistent contact set in the independent 3D world.</summary>
        public bool TryReadContacts3D(Scene3DObjectId objectId,Physics3DContactSet set,out Scene3DObjectId[] objects)
        {
            objects=[];
            return !owner._disposed&&owner._world!=0&&owner.TryQueryScene3DContacts(objectId,set,out objects);
        }

        /// <summary>Read separate sensor pairs through the independent 3D World.</summary>
        public bool TryReadSensorContacts3D(Scene3DObjectId objectId,Physics3DContactSet set,out Scene3DObjectId[] objects)
        {
            objects=[];
            return !owner._disposed&&owner._world!=0&&owner.TryQueryScene3DSensorContacts(objectId,set,out objects);
        }

        /// <summary>Resolve temporary 3D joint tokens only through their owning runtime.</summary>
        public bool TryCreateDistanceJoint3D(in DistanceJoint3DDescription description,out Guid token)
        {
            token=default;
            return !owner._disposed&&owner._world!=0&&owner.TryCreateSceneJoint3D(in description,out token);
        }
        public bool TryReadDistanceJoint3D(Guid token,out DistanceJoint3DState state)
        {
            state=default;
            return !owner._disposed&&owner._world!=0&&owner.TryReadSceneJoint3D(token,out state);
        }
        public bool TryDestroyDistanceJoint3D(Guid token)=>
            !owner._disposed&&owner._world!=0&&owner.TryDestroySceneJoint3D(token);

        /// <summary>Read the body from the owning runtime's independent 3D namespace.</summary>
        public bool TryReadPhysicsBody3D(Scene3DObjectId objectId,out PhysicsBody3DState state)
        {
            state=default;
            return !owner._disposed&&owner._world!=0&&owner.TryReadScene3DBody(objectId,out state);
        }

        /// <summary>Dispatch a solver-owned 3D dynamic command, never a 2D handle.</summary>
        public bool TryWritePhysicsBody3D(Scene3DObjectId objectId,ScenePhysics3DCommandKind kind,System.Numerics.Vector3 value)=>
            !owner._disposed&&owner._world!=0&&owner.TryWriteScene3DBody(objectId,kind,value);

        /// <summary>Read the area's native handles and resolve the complete snapshot inside this world.</summary>
        public bool TryReadArea(in OverlapArea2DQuery query, out EntityId[] entities)
        {
            entities = [];
            ulong ignored = 0;
            if (query.Ignore.WorldId != Guid.Empty || query.Ignore.Id.Value != Guid.Empty)
            {
                if (query.Ignore.WorldId != WorldId || !query.Ignore.IsValid) return false;
                ignored = Find(query.Ignore.Id, 1);
                if (ignored == 0) return false;
            }
            if (owner._disposed || !owner.TryReadPhysicsArea(in query, ignored, out var handles)) return false;
            var ids = new EntityId[handles.Length];
            for (int i = 0; i < handles.Length; i++)
                if (!TryFindEntity(handles[i], out ids[i]) || !IsAlive(ids[i], 1)) return false;
            entities = ids;
            return true;
        }

        /// <summary>Reads solver-backed joint state and resolves both authored endpoints in the live world.</summary>
        public bool TryReadDistanceJoint(EntityId entity, uint generation, out WorldDistanceJointSample sample)
        {
            sample = default;
            if (Find(entity, generation) == 0 || !owner._distanceJoints.TryGetValue(entity.Value, out var entry) ||
                !IsAlive(new EntityId(entry.Description.Target), 1) ||
                !owner.TryReadDistanceJoint(entity.Value, out double rest, out double length)) return false;
            sample = new(new EntityId(entry.Description.Target), rest, length,
                entry.Description.Spring, entry.Description.CollideConnected, entry.Token);
            return true;
        }

        /// <summary>Resolves an opaque constraint token to its live owner and actual solver state.</summary>
        public bool TryReadDistanceJoint(Guid token, out EntityId entity, out WorldDistanceJointSample sample)
        {
            entity = default; sample = default;
            if (!owner._distanceJointOwners.TryGetValue(token, out var id) ||
                !TryReadDistanceJoint(new EntityId(id), 1, out sample) || sample.Token != token) return false;
            entity = new EntityId(id);
            return true;
        }

        /// <summary>Validate entity leases before entering the native joint creation path.</summary>
        public bool TryCreateDistanceJoint(in DistanceJoint2DDescription description, out Guid token)
        {
            token = default;
            if (description.Owner.WorldId != WorldId || description.Target.WorldId != WorldId ||
                !description.Owner.IsValid || !description.Target.IsValid ||
                Find(description.Owner.Id, 1) == 0 || Find(description.Target.Id, 1) == 0) return false;
            var joint = new SceneDistanceJoint2D(description.Target.Id.Value, description.AnchorX, description.AnchorY,
                description.TargetAnchorX, description.TargetAnchorY, description.Length, description.Spring,
                description.Hertz, description.Damping, description.CollideConnected);
            return owner.TryCreateRuntimeJoint(description.Owner.Id.Value, joint, out token);
        }

        /// <summary>Remove a runtime-only joint; the source scene remains untouched.</summary>
        public bool TryDestroyDistanceJoint(Guid token) => owner.TryDestroyRuntimeJoint(token);

        /// <summary>Only freely simulated dynamic bodies may receive script motion commands.</summary>
        private ulong FindWritableBody(EntityId id, uint generation)
        {
            if (!owner._physicsEnabled || owner._controlledId == id.Value ||
                !owner._boxes.TryGetValue(id.Value,out var box) || !box.Shape.Dynamic || box.Shape.IsTrigger ||
                !IsAlive(id,generation)) return 0;
            return Find(id,generation);
        }

        /// <summary>Sets SI velocity using the existing native solver command; no authored data changes.</summary>
        public bool TrySetPhysicsVelocity(EntityId entity, uint generation, float x, float y)
        {
            ulong handle = FindWritableBody(entity,generation);
            return handle != 0 && ForgeNative.SetPhysicsVelocity2D(owner._engine,owner._world,handle,x,y) == 0;
        }

        /// <summary>Applies an SI impulse to the body's center through the native solver.</summary>
        public bool TryApplyPhysicsImpulse(EntityId entity, uint generation, float x, float y)
        {
            ulong handle = FindWritableBody(entity,generation);
            return handle != 0 && ForgeNative.ApplyPhysicsImpulse2D(owner._engine,owner._world,handle,x,y) == 0;
        }

        /// <summary>Exclude rotation-locked bodies before reaching the optional ABI.</summary>
        private ulong FindWritableAngularBody(EntityId id, uint generation)
        {
            ulong handle = FindWritableBody(id,generation);
            return handle != 0 && owner._boxes.TryGetValue(id.Value,out var box) && !box.Shape.FixedRotation ? handle : 0;
        }

        /// <summary>Set live angular rate, returning false for older native libraries.</summary>
        public bool TrySetPhysicsAngularVelocity(EntityId entity, uint generation, float value)
        {
            ulong handle = FindWritableAngularBody(entity,generation);
            if (handle == 0) return false;
            try { return ForgeNative.SetPhysicsAngularVelocity2D(owner._engine,owner._world,handle,value) == 0; }
            catch (EntryPointNotFoundException) { return false; }
        }

        /// <summary>Apply live angular impulse; native validates inertia and resulting speed.</summary>
        public bool TryApplyPhysicsAngularImpulse(EntityId entity, uint generation, float value)
        {
            ulong handle = FindWritableAngularBody(entity,generation);
            if (handle == 0) return false;
            try { return ForgeNative.ApplyPhysicsAngularImpulse2D(owner._engine,owner._world,handle,value) == 0; }
            catch (EntryPointNotFoundException) { return false; }
        }

        /// <summary>Read a typed copy directly from Native Core. Unsupported component types return false.</summary>
        public bool TryRead<T>(EntityId entity, uint generation, out T value) where T : struct, IComponent
        {
            value = default;
            ulong handle = Find(entity, generation);
            if (handle == 0) return false;
            if (typeof(T) == typeof(Sprite2D))
            {
                try
                {
                    if (owner.ReadSpriteAssetPath(handle) is not { } path) return false;
                    value = (T)(object)new Sprite2D(path);
                    return true;
                }
                catch (Exception error) when (error is InvalidDataException or InvalidOperationException) { return false; }
            }
            if (typeof(T) == typeof(PhysicsBody2D))
            {
                if (!owner._physicsEnabled || !owner._boxes.TryGetValue(entity.Value, out var box) || box.Shape.IsTrigger)
                    return false;
                if (!owner.TryReadPhysicsState(handle,out var state)) return false;
                var motion = box.Shape.Moving ? PhysicsMotion2D.Kinematic : box.Shape.Dynamic ? PhysicsMotion2D.Dynamic : PhysicsMotion2D.Static;
                value = (T)(object)new PhysicsBody2D(motion, state.X, state.Y, state.Angular, state.Mass);
                return true;
            }
            if (typeof(T) != typeof(Transform2D)) return false;
            var native = new ForgeAbiTransform2D
            {
                StructSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiTransform2D>()
            };
            if (ForgeNative.GetEntityTransform2D(owner._engine, owner._world, handle, ref native) != 0)
                return false;
            value = (T)(object)new Transform2D(native.PositionX, native.PositionY, native.RotationDegrees, native.ScaleX, native.ScaleY);
            return true;
        }

        /// <summary>Replaces native transform only for non-collider, non-player objects; physics keeps pose authority.</summary>
        public bool TryWrite<T>(EntityId entity, uint generation, in T value) where T : struct, IComponent
        {
            ulong handle = Find(entity, generation);
            if (handle == 0 || value is not Transform2D transform || !transform.IsValid ||
                owner._boxes.ContainsKey(entity.Value) || owner._controlledId == entity.Value)
                return false;
            var native = new ForgeAbiTransform2D
            {
                StructSize = (uint)System.Runtime.InteropServices.Marshal.SizeOf<ForgeAbiTransform2D>(),
                PositionX = transform.X, PositionY = transform.Y, RotationDegrees = transform.RotationDegrees,
                ScaleX = transform.ScaleX, ScaleY = transform.ScaleY
            };
            // Native Core independently validates the value and denies writes to physics-owned handles.
            return ForgeNative.SetEntityTransform2D(owner._engine, owner._world, handle, ref native) == 0;
        }
    }

    /// <summary>Host-only attachment for a trusted, already-created behaviour. No assembly discovery or loading.</summary>
    internal Guid AttachTrustedBehaviour(Guid entity, GameBehaviour behaviour, bool enabled = true, IReadOnlyDictionary<string, int>? authoringParameters = null)
    {
        ThrowIfDisposed();
        _behaviourRuntime ??= new(new SceneEntityLifetime(this));
        return _behaviourRuntime.Attach(new EntityId(entity), 1, behaviour, enabled, authoringParameters);
    }

    /// <summary>Construct an already identity-checked, approved user type. A thrown user constructor must not stop other bindings or dispose the world.</summary>
    internal void ConstructBoundCSharpBehaviour(Guid entity, Type type, SceneCSharpBehaviour authored)
    {
        ThrowIfDisposed();
        GameBehaviour behaviour;
        try { behaviour = (GameBehaviour)Activator.CreateInstance(type)!; }
        catch (System.Reflection.TargetInvocationException error) when (error.InnerException is not null)
        {
            _behaviourRuntime ??= new(new SceneEntityLifetime(this));
            _behaviourRuntime.RecordConstructionFailure(new EntityId(entity), type, error.InnerException);
            return;
        }
        // Invalid metadata, loading or host attachment still fails closed, not as a user callback fault.
        AttachBoundCSharpBehaviour(entity, behaviour, authored);
    }

    /// <summary>Attach exact reviewed user behaviour; graph bridge exists only following explicit authoring and approval.</summary>
    internal Guid AttachBoundCSharpBehaviour(Guid entity, GameBehaviour behaviour, SceneCSharpBehaviour authored)
    {
        if (!authored.GraphBridge) return AttachTrustedBehaviour(entity, behaviour, authoringParameters: authored.Parameters);
        ThrowIfDisposed();
        if (behaviour is not IGraphIntSignalReceiver || _authoredSignalBindings.ContainsKey(entity))
            throw new InvalidDataException("Invalid user C# graph bridge.");
        _behaviourRuntime ??= new(new SceneEntityLifetime(this));
        return _behaviourRuntime.Attach(new EntityId(entity), 1, behaviour, true, authored.Parameters,
            binding => _authoredSignalBindings.Add(entity,(binding,GraphIntEndpointCatalog.UserBridge)));
    }

    /// <summary>Attaches only authored, eligible built-in decorations after player assignment.</summary>
    private void InitializeDecorBehaviours(IEnumerable<ForgeSceneEntity> entities, Guid? player, bool deferSignals = false, IReadOnlyList<string>? graphWriters = null)
    {
        // Complete the eligible writer census before attaching any instance: no arbitrary first owner wins.
        var candidates=entities.Where(entity=>entity.Enabled&&entity.Id!=player&&entity.Id!=_controlledId&&!_boxes.ContainsKey(entity.Id))
            .Select(entity=>(Entity:entity,Settings:SceneDecorBehaviour.Read(entity)))
            .Where(item=>item.Settings.HasValue&&!(item.Settings.Value.Mode=="encounter"&&_controlledId==Guid.Empty)).ToArray();
        var conflicts=EncounterCopyPolicy.ConflictingOutputs(candidates.Select(item=>item.Settings!.Value),graphWriters);
        foreach(var item in candidates)
        {
            var settings=item.Settings!.Value;
            string? suppressed=settings.Mode=="encounter"&&conflicts.Contains(settings.StateKey)?settings.StateKey:null;
            if(suppressed is not null)settings=settings with{StateKey=""};
            if(_npcHealth.ContainsKey(item.Entity.Id)&&_brokenIds.Contains(item.Entity.Id))
            {
                if(settings.StateKey.Length!=0)SessionState.TryWrite(settings.StateKey,3);
                continue;
            }
            if(settings.Create(_controlledId,TileMap.CellSize) is not {} behaviour)continue;
            if(behaviour is EncounterDecoration encounter&&_persistentEncounters.ContainsKey(item.Entity.Id))
            {
                var old=_entryWorldObjects.SingleOrDefault(x=>x.SceneId==_worldSceneId&&x.EntityId==item.Entity.Id);
                if(old?.Encounter is {} saved&&!encounter.TryPrepareResume(SceneWorldPersistence.Resume(saved)))
                    throw new InvalidDataException("Invalid saved patrol route state.");
                _persistentEncounterInstances.Add(item.Entity.Id,encounter);
            }
            var binding=AttachTrustedBehaviour(item.Entity.Id,behaviour);
            if(_npcHealth.ContainsKey(item.Entity.Id))_npcHealthBindings.Add(item.Entity.Id,(binding,settings.StateKey));
            if(behaviour is IGraphIntSignalReceiver&&GraphIntEndpointCatalog.HasEndpoints(settings.Mode))
                _authoredSignalBindings.Add(item.Entity.Id,(binding,settings.Mode));
            if(suppressed is not null)
                _behaviourRuntime!.RecordConfigurationWarning(binding,EditorLocalization.Format("EncounterOutputConflict",suppressed));
        }
        if (!deferSignals) CompleteBehaviourAttachment();
    }

    /// <summary>Flush only committed startup signals after all reviewed behaviours are attached, preserving graph order.</summary>
    internal void CompleteBehaviourAttachment()
    {
        if (_behaviourSignalsReady) return;
        _behaviourSignalsReady=true;
        foreach(var signal in _earlyBehaviourSignals)ApplyBehaviourSignal(signal);
        _earlyBehaviourSignals.Clear();
    }

    /// <summary>Route only explicit typed signals to the exact authored behaviour, never arbitrary attached scripts.</summary>
    private void ApplyBehaviourSignal(GraphGameCommand command)
    {
        if(command.EntityId is not Guid entity||command.BehaviourSignal is not { } signal||!GraphIntEndpointCatalog.IsKnown(signal,GraphIntEndpointDirection.Command))return;
        if(!_behaviourSignalsReady)
        {
            if(_earlyBehaviourSignals.Count>=GraphCompiler.MaxExecutionSteps)
                throw new InvalidOperationException("Initial graph signal budget exceeded.");
            _earlyBehaviourSignals.Add(command);return;
        }
        bool accepted=_authoredSignalBindings.TryGetValue(entity,out var binding)&&
            GraphIntEndpointCatalog.Supports(binding.Mode,signal,GraphIntEndpointDirection.Command)&&
            _behaviourRuntime?.TrySendGraphIntSignal(binding.Binding,signal,command.Value)==true;
        RecordCSharpExchange(entity,signal,command.Value,GraphIntEndpointDirection.Command,
            accepted?CSharpExchangePhase.Accepted:CSharpExchangePhase.Rejected);
    }

    /// <summary>Host-only revision and binding count, read without allocating a frame snapshot.</summary>
    internal long BehaviourRevision => _behaviourRuntime?.Revision ?? 0;
    internal int BehaviourCount => _behaviourRuntime?.BindingCount ?? 0;

    /// <summary>Returns read-only binding state, preserving dispatcher ownership and native handles.</summary>
    internal BehaviourBindingSnapshot[] InspectBehaviours() => _behaviourRuntime?.InspectBindings() ?? [];

    /// <summary>Returns callback diagnostics without exposing native handles.</summary>
    internal BehaviourDiagnostic[] DrainBehaviourDiagnostics() => _behaviourRuntime?.DrainDiagnostics() ?? [];

    /// <summary>Dispatch fixed callbacks for only the native steps actually executed.</summary>
    private void DispatchBehaviourSteps(uint steps)
    {
        if (_behaviourRuntime is null) return;
        for (uint step = 0; step < steps; step++) _behaviourRuntime.FixedUpdate(ScriptFixedSeconds);
    }
}
