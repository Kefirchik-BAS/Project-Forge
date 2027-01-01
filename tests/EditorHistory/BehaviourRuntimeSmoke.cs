using System.Numerics;
using ProjectForge.GameSdk;
using ProjectForge.ManagedRuntime;
using ProjectForge.VisualLogic;

/// <summary>Portable SDK lifecycle contract using a test-only identity provider; no external assemblies loaded.</summary>
internal static class BehaviourRuntimeSmoke
{
    private sealed class TestLifetime : IEntityLifetime, IEntityResolver, IEntityCatalog, IEntityComponentReader, IEntityComponentWriter, IWorldMovementReader, IEntitySolidContactReader, IEntitySensorOverlapReader, IWorldRaycastReader, ISceneRaycast3DReader, ISceneSphereOverlap3DReader, ISceneLastStepContacts3DReader, ISceneContacts3DReader, ISceneSensorContacts3DReader, IScenePhysics3DReader, IScenePhysics3DWriter, IWorldAreaReader, IWorldDistanceJointReader, IWorldDistanceJointWriter, IWorldTileNavigationReader, IWorldSessionIntHost, IWorldGraphIntEventHost
    {
        public Guid WorldId { get; } = Guid.NewGuid();
        internal readonly GraphSessionState Session = new();
        internal readonly List<(Guid Binding,EntityId Source,string Name,int Value)> Events=[];
        public void QueueGraphIntEvent(Guid binding,EntityId source,string name,int value)=>Events.Add((binding,source,name,value));
        public bool TryReadSessionInt(string key,out int value)=>Session.TryRead(key,out value);
        public bool TryWriteSessionInt(string key,int value)=>Session.TryWrite(key,value);
        internal readonly Dictionary<EntityId, uint> Generations = new();
        internal readonly HashSet<EntityId> SpriteIds = [];
        internal EntityId[]? CatalogOverride;
        public IReadOnlyList<EntityId> SnapshotIds() => CatalogOverride ?? Generations.Keys.ToArray();
        private readonly Dictionary<EntityId, Transform2D> _poses = new();
        internal MovementInput Input;
        internal bool HasInput;
        internal EntityId[]? Contacts;
        internal int ContactReads;
        internal EntityId[]? SensorVisitors;
        internal int SensorReads;
        internal WorldRaycastSample RaySample;
        internal Raycast2DQuery LastRay;
        internal bool RayAvailable;
        internal int RayReads;
        internal Raycast3DHit Ray3DSample;
        internal Raycast3DQuery LastRay3D;
        internal bool Ray3DAvailable;
        internal int Ray3DReads;
        public bool TryReadRaycast3D(in Raycast3DQuery query, out Raycast3DHit sample)
        {
            Ray3DReads++;
            LastRay3D = query;
            sample = Ray3DSample;
            return Ray3DAvailable;
        }
        internal Scene3DObjectId[]? LastContact3DIds;
        internal int LastContact3DReads;
        internal Scene3DObjectId LastContact3DSource;
        public bool TryReadLastStepContacts3D(Scene3DObjectId objectId,out Scene3DObjectId[] objects)
        {LastContact3DReads++;LastContact3DSource=objectId;objects=LastContact3DIds??[];return LastContact3DIds is not null;}
        internal Scene3DObjectId[]? PersistentContact3DIds;
        internal int PersistentContact3DReads;
        internal Scene3DObjectId PersistentContact3DSource;
        internal Physics3DContactSet LastContactSet;
        public bool TryReadContacts3D(Scene3DObjectId objectId,Physics3DContactSet set,out Scene3DObjectId[] objects)
        {PersistentContact3DReads++;PersistentContact3DSource=objectId;LastContactSet=set;objects=PersistentContact3DIds??[];return PersistentContact3DIds is not null;}
        internal Scene3DObjectId[]? SensorContact3DIds;
        internal int SensorContact3DReads;
        internal Scene3DObjectId SensorContact3DSource;
        internal Physics3DContactSet LastSensorContactSet;
        public bool TryReadSensorContacts3D(Scene3DObjectId objectId,Physics3DContactSet set,out Scene3DObjectId[] objects)
        {SensorContact3DReads++;SensorContact3DSource=objectId;LastSensorContactSet=set;objects=SensorContact3DIds??[];return SensorContact3DIds is not null;}
        internal Scene3DObjectId[]? Sphere3DIds;
        internal SphereOverlap3DQuery LastSphere3D;
        internal int Sphere3DReads;
        public bool TryReadSphereOverlap3D(in SphereOverlap3DQuery query,out Scene3DObjectId[] objects)
        {
            Sphere3DReads++;LastSphere3D=query;objects=Sphere3DIds??[];return Sphere3DIds is not null;
        }
        internal PhysicsBody3DState Body3DSample;
        internal bool Body3DAvailable, Body3DWritable;
        internal int Body3DReads, Body3DWrites;
        internal (Scene3DObjectId Object,ScenePhysics3DCommandKind Kind,Vector3 Value) LastBody3DWrite;
        public bool TryReadPhysicsBody3D(Scene3DObjectId objectId,out PhysicsBody3DState state)
        {Body3DReads++;state=Body3DSample;return Body3DAvailable;}
        public bool TryWritePhysicsBody3D(Scene3DObjectId objectId,ScenePhysics3DCommandKind kind,Vector3 value)
        {Body3DWrites++;LastBody3DWrite=(objectId,kind,value);return Body3DWritable;}
        internal TileNavigationCell[]? RouteCells;
        internal TileNavigationInfo RouteInfo;
        internal int RouteReads;
        public bool TryReadTilePath2D(in TileNavigationQuery2D query,out TileNavigationCell[] cells,out TileNavigationInfo info)
        {RouteReads++;cells=RouteCells??[];info=RouteInfo;return RouteCells is not null;}
        internal EntityId[]? AreaIds;
        internal OverlapArea2DQuery LastArea;
        internal int AreaReads;
        internal WorldDistanceJointSample JointSample;
        internal bool JointAvailable;
        internal int JointReads;
        public bool TryReadDistanceJoint(EntityId entity, uint generation, out WorldDistanceJointSample sample)
        {
            JointReads++;
            sample = JointSample;
            return JointAvailable && IsAlive(entity, generation);
        }
        internal EntityId JointOwner;
        internal int JointCreates, JointDestroys;
        public bool TryReadDistanceJoint(Guid token, out EntityId owner, out WorldDistanceJointSample sample)
        {
            JointReads++;
            owner = JointOwner; sample = JointSample;
            return JointAvailable && token == JointSample.Token && Generations.ContainsKey(JointOwner);
        }
        public bool TryCreateDistanceJoint(in DistanceJoint2DDescription description, out Guid token)
        {
            JointCreates++;
            token = default;
            if (JointAvailable) return false;
            JointOwner = description.Owner.Id;
            token = Guid.NewGuid();
            JointSample = new(description.Target.Id, description.Length, description.Length,
                description.Spring, description.CollideConnected, token);
            JointAvailable = true;
            return true;
        }
        public bool TryDestroyDistanceJoint(Guid token)
        {
            JointDestroys++;
            if (!JointAvailable || token != JointSample.Token) return false;
            JointAvailable = false;
            return true;
        }
        public bool TryReadArea(in OverlapArea2DQuery query, out EntityId[] entities)
        {
            AreaReads++;
            LastArea = query;
            entities = AreaIds ?? [];
            return AreaIds is not null;
        }

        public bool TryReadRaycast(in Raycast2DQuery query, out WorldRaycastSample sample)
        {
            RayReads++;
            LastRay = query;
            sample = RaySample;
            return RayAvailable;
        }

        public bool TryReadSensorOverlaps(EntityId entity, uint generation, out EntityId[] visitors)
        {
            SensorReads++;
            visitors = SensorVisitors ?? [];
            return SensorVisitors is not null && IsAlive(entity, generation);
        }
        public bool TryReadSolidContacts(EntityId entity, uint generation, out EntityId[] contacts)
        {
            ContactReads++;
            contacts = Contacts ?? [];
            return Contacts is not null && IsAlive(entity, generation);
        }
        public bool TryReadMovement(out MovementInput input)
        {
            input = HasInput ? Input : default;
            return HasInput;
        }
        public bool TryResolve(EntityId id, out uint generation) => Generations.TryGetValue(id, out generation);
        public bool IsAlive(EntityId entity, uint generation) => Generations.TryGetValue(entity, out uint value) && value == generation;
        public bool TryRead<T>(EntityId entity, uint generation, out T value) where T : struct, IComponent
        {
            value = default;
            if (!IsAlive(entity, generation)) return false;
            if (typeof(T) == typeof(Sprite2D) && SpriteIds.Contains(entity))
            {
                value = (T)(object)new Sprite2D("Assets/Sprites/test.png");
                return true;
            }
            if (typeof(T) != typeof(Transform2D)) return false;
            value = (T)(object)_poses.GetValueOrDefault(entity, new Transform2D(12, -3, 0, 1, 1));
            return true;
        }
        public bool TryWrite<T>(EntityId entity, uint generation, in T value) where T : struct, IComponent
        {
            if (!IsAlive(entity, generation) || value is not Transform2D pose || !pose.IsValid) return false;
            _poses[entity] = pose;
            return true;
        }
    }

    private readonly record struct Unsupported(int Value) : IComponent;

    private sealed class Probe(List<string> calls, string? fail = null, Action? update = null) : GameBehaviour
    {
        internal IWorld WorldAccess => World;
        private void Call(string phase)
        {
            calls.Add(phase);
            if (phase == fail) throw new InvalidOperationException("script failure");
        }

        protected override void OnCreate() { if (!Entity.IsValid) throw new Exception("Unbound create"); Call("create"); }
        protected override void OnEnable() => Call("enable");
        protected override void OnStart() => Call("start");
        protected override void OnUpdate(float deltaSeconds) { Call("update"); update?.Invoke(); }
        protected override void OnFixedUpdate(float fixedDeltaSeconds) => Call("fixed");
        protected override void OnDisable() => Call("disable");
        protected override void OnDestroy() => Call("destroy");
    }

    private class ContactProbe(bool fail = false) : GameBehaviour
    {
        internal readonly List<(string Phase, Entity Other, bool Valid)> Edges = [];
        protected override void OnSolidContactBegin(Entity other)
        {
            Edges.Add(("begin", other, other.IsValid));
            if (fail) throw new InvalidOperationException("contact failure");
        }
        protected override void OnSolidContactEnd(Entity other) => Edges.Add(("end", other, other.IsValid));
    }

    private sealed class InheritedContactProbe : ContactProbe { }

    /// <summary>Contact dispatch is fixed-only, generation-aware, shared per owner and isolated per binding.</summary>
    private static void VerifyContactCallbacks()
    {
        var world = new TestLifetime();
        EntityId actor = new(Guid.NewGuid()), partner = new(Guid.NewGuid());
        world.Generations[actor] = world.Generations[partner] = 1;
        using var runtime = new BehaviourRuntime(world);
        var first = new InheritedContactProbe();
        var second = new ContactProbe();
        var broken = new ContactProbe(true);
        var ordinary = new Probe([]);
        var firstId = runtime.Attach(actor, 1, first);
        runtime.Attach(actor, 1, second);
        var brokenId = runtime.Attach(actor, 1, broken);
        runtime.Attach(actor, 1, ordinary);
        world.Contacts = [partner];
        runtime.Update(.1f);
        if (world.ContactReads != 0 || first.Edges.Count != 0) throw new Exception("Variable update contacted solver");
        runtime.FixedUpdate(.02f);
        if (world.ContactReads != 1 || first.Edges.Count != 1 || second.Edges.Count != 1 ||
            first.Edges[0] is not ("begin", var entered, true) || entered.Id != partner ||
            !runtime.InspectBindings().Single(x => x.BindingId == brokenId).Faulted ||
            runtime.DrainDiagnostics().Single().Callback != "OnSolidContactBegin")
            throw new Exception("Contact begin, snapshot sharing or callback isolation");
        runtime.FixedUpdate(.02f);
        world.Contacts = null;
        runtime.FixedUpdate(.02f);
        world.Contacts = [partner, partner];
        runtime.FixedUpdate(.02f);
        if (first.Edges.Count != 1 || second.Edges.Count != 1) throw new Exception("Duplicate or unavailable snapshot created edges");
        world.Contacts = [partner];
        world.Generations[partner] = 2;
        runtime.FixedUpdate(.02f);
        if (first.Edges.Count != 3 || first.Edges[1] is not ("end", var old, false) || old.Id != partner ||
            first.Edges[2] is not ("begin", var replacement, true) || replacement.Id != partner)
            throw new Exception("Contact generation replacement ordering");
        runtime.SetEnabled(firstId, false);
        world.Contacts = [];
        runtime.FixedUpdate(.02f);
        if (first.Edges.Count != 3 || second.Edges.Count != 4 || second.Edges[3].Phase != "end")
            throw new Exception("Disabled behaviour received contact exit");
        world.Contacts = [partner];
        runtime.SetEnabled(firstId, true);
        runtime.FixedUpdate(.02f);
        if (first.Edges.Count != 4 || first.Edges[3].Phase != "begin" || second.Edges.Count != 5)
            throw new Exception("Re-enabled behaviour failed fresh observation");
        if (broken.Edges.Count != 1 || runtime.DrainDiagnostics().Length != 0)
            throw new Exception("Faulted contact callback repeated");
        // An unsorted host list and simultaneous exit/entry must still emit stable ordered edges.
        EntityId low = new(new Guid("00000000-0000-0000-0000-000000000001")),
            high = new(new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff"));
        world.Generations[low] = world.Generations[high] = 1;
        world.Contacts = [high, low, partner];
        runtime.FixedUpdate(.02f);
        if (!first.Edges.Skip(4).Select(edge => (edge.Phase, edge.Other.Id))
            .SequenceEqual([("begin", low), ("begin", high)]))
            throw new Exception("Contact ordering differs from stable UUID order");
        world.Contacts = [low];
        runtime.FixedUpdate(.02f);
        if (!first.Edges.Skip(6).Select(edge => (edge.Phase, edge.Other.Id))
            .SequenceEqual([("end", partner), ("end", high)]))
            throw new Exception("Multiple contact exits not ordered");

    }

    private class SensorProbe(bool fail = false) : GameBehaviour
    {
        internal readonly List<(string Phase, Entity Other, bool Valid)> Edges = [];
        protected override void OnSensorEnter(Entity visitor)
        {
            Edges.Add(("enter", visitor, visitor.IsValid));
            if (fail) throw new InvalidOperationException("sensor failure");
        }
        protected override void OnSensorExit(Entity visitor) => Edges.Add(("exit", visitor, visitor.IsValid));
    }

    private sealed class InheritedSensorProbe : SensorProbe { }

    private sealed class DualProbe : GameBehaviour
    {
        internal readonly List<string> Phases = [];
        protected override void OnSolidContactBegin(Entity other) => Phases.Add("solid begin");
        protected override void OnSolidContactEnd(Entity other) => Phases.Add("solid end");
        protected override void OnSensorEnter(Entity visitor) => Phases.Add("sensor enter");
        protected override void OnSensorExit(Entity visitor) => Phases.Add("sensor exit");
        protected override void OnFixedUpdate(float seconds) => Phases.Add("fixed");
    }

    /// <summary>Sensor callbacks use their own shared snapshots and preserve generation, order and isolation.</summary>
    private static void VerifySensorCallbacks()
    {
        var world = new TestLifetime();
        EntityId sensor = new(Guid.NewGuid()), actor = new(Guid.NewGuid());
        world.Generations[sensor] = world.Generations[actor] = 1;
        using var runtime = new BehaviourRuntime(world);
        var first = new InheritedSensorProbe();
        var second = new SensorProbe();
        var broken = new SensorProbe(true);
        var dual = new DualProbe();
        var firstId = runtime.Attach(sensor, 1, first);
        runtime.Attach(sensor, 1, second);
        var brokenId = runtime.Attach(sensor, 1, broken);
        runtime.Attach(sensor, 1, dual);
        runtime.Attach(sensor, 1, new Probe([]));
        world.SensorVisitors = [actor]; world.Contacts = [actor];
        runtime.Update(.1f);
        if (world.SensorReads != 0 || world.ContactReads != 0) throw new Exception("Variable update queried physics");
        runtime.FixedUpdate(.02f);
        if (world.SensorReads != 1 || world.ContactReads != 1 || first.Edges.Count != 1 || second.Edges.Count != 1 ||
            first.Edges[0] is not ("enter", var entered, true) || entered.Id != actor ||
            !runtime.InspectBindings().Single(x => x.BindingId == brokenId).Faulted ||
            runtime.DrainDiagnostics().Single().Callback != "OnSensorEnter" ||
            !dual.Phases.SequenceEqual(["solid begin", "sensor enter", "fixed"]))
            throw new Exception("Sensor snapshot sharing, callback ordering or isolation");
        runtime.FixedUpdate(.02f);
        world.SensorVisitors = null;
        runtime.FixedUpdate(.02f);
        world.SensorVisitors = [actor, actor];
        runtime.FixedUpdate(.02f);
        if (first.Edges.Count != 1 || second.Edges.Count != 1) throw new Exception("Unavailable/duplicate sensor snapshot emitted edges");
        world.SensorVisitors = [actor]; world.Generations[actor] = 2;
        runtime.FixedUpdate(.02f);
        if (first.Edges.Count != 3 || first.Edges[1] is not ("exit", var stale, false) || stale.Id != actor ||
            first.Edges[2] is not ("enter", var replacement, true) || replacement.Id != actor)
            throw new Exception("Sensor generation replacement");
        runtime.SetEnabled(firstId, false);
        world.SensorVisitors = [];
        runtime.FixedUpdate(.02f);
        if (first.Edges.Count != 3 || second.Edges.Count != 4 || second.Edges[3].Phase != "exit")
            throw new Exception("Disabled sensor observer received exit");
        runtime.SetEnabled(firstId, true);
        world.SensorVisitors = [actor];
        runtime.FixedUpdate(.02f);
        if (first.Edges.Count != 4 || first.Edges[3].Phase != "enter" || second.Edges.Count != 5 ||
            broken.Edges.Count != 1 || runtime.DrainDiagnostics().Length != 0)
            throw new Exception("Sensor re-enable or failed observer repeated");
        EntityId low = new(new Guid("00000000-0000-0000-0000-000000000001")),
            high = new(new Guid("ffffffff-ffff-ffff-ffff-ffffffffffff"));
        world.Generations[low] = world.Generations[high] = 1;
        world.SensorVisitors = [high, low, actor];
        runtime.FixedUpdate(.02f);
        if (!first.Edges.Skip(4).Select(edge => (edge.Phase, edge.Other.Id))
            .SequenceEqual([("enter", low), ("enter", high)]))
            throw new Exception("Sensor callback ordering");
        world.SensorVisitors = [low];
        runtime.FixedUpdate(.02f);
        if (!first.Edges.Skip(6).Select(edge => (edge.Phase, edge.Other.Id))
            .SequenceEqual([("exit", actor), ("exit", high)]))
            throw new Exception("Sensor exit ordering");
    }

    private static void Equal(List<string> actual, params string[] expected)
    {
        if (!actual.SequenceEqual(expected)) throw new Exception("Wrong callback sequence " + string.Join(",", actual));
    }

    /// <summary>Exercises bounded, duplicate-free snapshots and lifetime invalidation without a native test store.</summary>
    private static void VerifyQueries(IWorld view, TestLifetime world, EntityId id, EntityId other)
    {
        world.SpriteIds.Add(other);
        world.CatalogOverride = [id, other, other, new(Guid.NewGuid()), default];
        using (var both = view.Query<Transform2D, Sprite2D>())
        {
            var list = new List<EntityId>();
            foreach (var entity in both) list.Add(entity.Id);
            if (!list.SequenceEqual([other])) throw new Exception("Two-component query");
        }
        using (var absent = view.Query<Unsupported>())
            if (absent.GetEnumerator().MoveNext()) throw new Exception("Unsupported component query");
        var query = view.Query<Transform2D>();
        var copy = query;
        var cursor = query.GetEnumerator();
        try { _ = cursor.Current; throw new Exception("Unpositioned cursor accepted"); }
        catch (InvalidOperationException) { }
        if (!cursor.MoveNext() || cursor.Current.Id != id) throw new Exception("Stable query order");
        // New catalogue entries are excluded and reused generations never replace the snapshot's handles.
        var added = new EntityId(Guid.NewGuid());
        world.Generations[added] = 1;
        world.Generations[other] = 2;
        world.CatalogOverride = [id, other, added];
        if (cursor.MoveNext()) throw new Exception("Query enumerated stale or newly added entity");
        world.Generations[other] = 1;
        world.Generations.Remove(added);
        var another = copy.GetEnumerator();
        if (!another.MoveNext()) throw new Exception("Copied query lost snapshot");
        query.Dispose();
        if (another.MoveNext() || copy.GetEnumerator().MoveNext()) throw new Exception("Disposed query cursor remained valid");
        try { _ = another.Current; throw new Exception("Disposed cursor accepted"); }
        catch (InvalidOperationException) { }
        copy.Dispose();
        world.CatalogOverride = Enumerable.Repeat(id, BehaviourRuntime.MaxQueryEntities + 1).ToArray();
        try { using var tooMany = view.Query<Transform2D>(); throw new Exception("Oversized catalogue accepted"); }
        catch (InvalidOperationException) { }
        world.CatalogOverride = null;
        world.SpriteIds.Clear();
    }

    /// <summary>Ray results are copied and checked for world/generation ownership; no query on invalid input.</summary>
    private static void VerifyRaycast()
    {
        var world = new TestLifetime();
        var id = new EntityId(Guid.NewGuid());
        var other = new EntityId(Guid.NewGuid());
        world.Generations[id] = world.Generations[other] = 1;
        using var runtime = new BehaviourRuntime(world);
        var probe = new Probe([]);
        runtime.Attach(id, 1, probe);
        var view = probe.WorldAccess;
        var query = new Raycast2DQuery(0, 0, 100, 0);
        if (view.TryRaycast2D(query, out var hit) || hit != default) throw new Exception("Unavailable ray");
        world.RayAvailable = true;
        if (!view.TryRaycast2D(query, out hit) || hit != default) throw new Exception("Ray miss");
        world.RaySample = new(true, other, 30, 0, -1, 0, .3f);
        var filtered = query with { Layer = 3, Mask = 4, IncludeSensors = true, Ignore = probe.Entity };
        if (!view.TryRaycast2D(filtered, out hit) || !hit.HasHit || hit.Entity.Id != other ||
            !hit.Entity.IsValid || hit.X != 30 || hit.Fraction != .3f || world.LastRay != filtered)
            throw new Exception("Ray hit or forwarded filter");
        int reads = world.RayReads;
        foreach (var invalid in new[] { default, query with { Layer = 0 }, query with { Layer = 9 },
            query with { Mask = -1 }, query with { Mask = 256 }, query with { EndX = 0 },
            query with { StartY = double.NaN }, query with { EndY = double.PositiveInfinity } })
            if (view.TryRaycast2D(invalid, out hit) || hit != default) throw new Exception("Invalid ray");
        var foreign = new TestLifetime();
        foreign.Generations[id] = 1;
        using var foreignRuntime = new BehaviourRuntime(foreign);
        var foreignProbe = new Probe([]);
        foreignRuntime.Attach(id, 1, foreignProbe);
        if (view.TryRaycast2D(query with { Ignore = foreignProbe.Entity }, out hit) || hit != default)
            throw new Exception("Foreign ray exclusion");
        world.Generations[id] = 2;
        if (view.TryRaycast2D(filtered, out hit) || hit != default || world.RayReads != reads)
            throw new Exception("Stale ray exclusion or invalid query forwarded");
        world.Generations[id] = 1;
        var sample = world.RaySample;
        foreach (var invalid in new[] { sample with { Entity = id }, sample with { Entity = default },
            sample with { Entity = new EntityId(Guid.NewGuid()) }, sample with { NormalX = float.NaN },
            sample with { NormalX = 0 }, sample with { X = double.PositiveInfinity },
            sample with { Fraction = 0 }, sample with { Fraction = 1.1f }, sample with { HasHit = false } })
        {
            world.RaySample = invalid;
            if (view.TryRaycast2D(filtered, out hit) || hit != default) throw new Exception("Invalid host ray sample");
        }
        world.RaySample = sample;
        bool wrongThread = true;
        var thread = new Thread(() => wrongThread = view.TryRaycast2D(query, out _));
        thread.Start(); thread.Join();
        if (wrongThread) throw new Exception("Cross-thread ray");
        runtime.Dispose();
        if (view.TryRaycast2D(query, out hit) || hit != default) throw new Exception("Disposed ray");
    }

    /// <summary>3D query samples never alias 2D entity handles and reject malformed input/output and wrong threads.</summary>
    private static void VerifyRaycast3D()
    {
        var world = new TestLifetime();
        var id = new EntityId(Guid.NewGuid());
        var target = new Scene3DObjectId(Guid.NewGuid());
        world.Generations[id] = 1;
        using var runtime = new BehaviourRuntime(world);
        var probe = new Probe([]);
        runtime.Attach(id, 1, probe);
        var view = probe.WorldAccess;
        var query = new Raycast3DQuery(new Vector3(0, 0, 0), new Vector3(0, 10, 0));
        if (view.TryRaycast3D(query, out var hit) || hit != default) throw new Exception("Unavailable 3D ray");
        world.Ray3DAvailable = true;
        if (!view.TryRaycast3D(query, out hit) || hit != default) throw new Exception("Completed 3D miss");
        var filtered = query with {Mask = Raycast3DMask.Dynamic, Ignore = new Scene3DObjectId(Guid.NewGuid())};
        var expected = new Raycast3DHit(true, target, .3f, new Vector3(0, 3, 0), -Vector3.UnitY);
        world.Ray3DSample = expected;
        if (!view.TryRaycast3D(filtered, out hit) || hit != expected || world.LastRay3D != filtered ||
            view.TryGetEntity(new EntityId(target.Value), out _))
            throw new Exception("3D sample or separate namespace");
        int reads = world.Ray3DReads;
        foreach (var invalid in new[] {default, query with {End = query.Start}, query with {Mask = 0},
            query with {Mask = (Raycast3DMask)4}, query with {Start = new(float.NaN, 0, 0)},
            query with {End = new(0,1001,0)}, query with {Ignore = new Scene3DObjectId(Guid.Empty)}})
            if (view.TryRaycast3D(invalid, out hit) || hit != default) throw new Exception("Invalid 3D segment");
        if (world.Ray3DReads != reads) throw new Exception("Invalid 3D query delegated");
        foreach (var invalid in new[] {expected with {Object = default}, expected with {Object = filtered.Ignore!.Value},
            expected with {Fraction = float.NaN}, expected with {Fraction = 1.1f},
            expected with {Point = Vector3.One}, expected with {Normal = Vector3.Zero}, expected with {HasHit = false}})
        {
            world.Ray3DSample = invalid;
            if (view.TryRaycast3D(filtered, out hit) || hit != default) throw new Exception("Invalid 3D host sample");
        }
        world.Ray3DSample = expected with {Fraction = 0, Point = query.Start, Normal = Vector3.Zero};
        if (!view.TryRaycast3D(query, out hit) || hit != world.Ray3DSample) throw new Exception("Start inside 3D body");
        bool wrongThread = true;
        var thread = new Thread(() => wrongThread = view.TryRaycast3D(query, out _));
        thread.Start();thread.Join();
        if (wrongThread) throw new Exception("Cross-thread 3D query");
        runtime.Dispose();
        if (view.TryRaycast3D(query, out hit) || hit != default) throw new Exception("Disposed 3D query");
    }

    /// <summary>3D overlap is a bounded, atomic copy of scene-local UUIDs, never 2D entity leases.</summary>
    private static void VerifySphereOverlap3D()
    {
        var world=new TestLifetime();var anchor=new EntityId(Guid.NewGuid());world.Generations[anchor]=1;
        using var runtime=new BehaviourRuntime(world);var probe=new Probe([]);runtime.Attach(anchor,1,probe);
        var view=probe.WorldAccess;
        var a=new Scene3DObjectId(Guid.NewGuid());var b=new Scene3DObjectId(Guid.NewGuid());
        var sentinel=new Scene3DObjectId(Guid.NewGuid());var ignored=new Scene3DObjectId(Guid.NewGuid());
        var output=new Scene3DObjectId[]{sentinel,sentinel,sentinel};
        var query=new SphereOverlap3DQuery(Vector3.Zero,1,Raycast3DMask.Dynamic,ignored);
        if(view.TryOverlapSphere3D(query,output,out int count)||count!=0||output[0]!=sentinel)
            throw new Exception("Unavailable 3D overlap");
        world.Sphere3DIds=[];
        if(!view.TryOverlapSphere3D(query,output,out count)||count!=0||output[0]!=sentinel)
            throw new Exception("Completed 3D miss");
        world.Sphere3DIds=[a,b];
        if(view.TryOverlapSphere3D(query,output.AsSpan(0,1),out count)||count!=2||output[0]!=sentinel||
            !view.TryOverlapSphere3D(query,output,out count)||count!=2||output[0]!=a||output[1]!=b||
            output[2]!=sentinel||world.LastSphere3D!=query||view.TryGetEntity(new EntityId(a.Value),out _))
            throw new Exception("3D overlap atomic copy and identity");
        int reads=world.Sphere3DReads;
        foreach(var invalid in new[]{default,query with{Radius=0},query with{Radius=float.NaN},query with{Radius=101},
            query with{Center=new(1001,0,0)},query with{Center=new(float.NaN,0,0)},query with{Mask=(Raycast3DMask)4},
            query with{Mask=0},query with{Ignore=default(Scene3DObjectId)}})
            if(view.TryOverlapSphere3D(invalid,output,out count)||count!=0||output[0]!=a)
                throw new Exception("3D invalid overlap");
        if(world.Sphere3DReads!=reads)throw new Exception("Invalid sphere query delegated");
        foreach(var malformed in new Scene3DObjectId[][]{[a,a],[a,default],[a,ignored],
            Enumerable.Range(0,257).Select(_=>new Scene3DObjectId(Guid.NewGuid())).ToArray()})
        {
            world.Sphere3DIds=malformed;
            if(view.TryOverlapSphere3D(query,output,out count)||count!=0||output[0]!=a)
                throw new Exception("Malformed overlap sample published");
        }
        world.Sphere3DIds=[b];
        bool wrongThread=true;var thread=new Thread(()=>wrongThread=view.TryOverlapSphere3D(query,output,out _));
        thread.Start();thread.Join();if(wrongThread)throw new Exception("Cross-thread sphere query");
        runtime.Dispose();
        if(view.TryOverlapSphere3D(query,output,out count)||count!=0||output[0]!=a)
            throw new Exception("Disposed sphere query");
    }

    /// <summary>Verify bounded complete 3D contacts, caller-buffer atomicity, identity and lifetime isolation.</summary>
    private static void VerifyLastStepContacts3D()
    {
        var world=new TestLifetime();var anchor=new EntityId(Guid.NewGuid());world.Generations[anchor]=1;
        using var runtime=new BehaviourRuntime(world);var probe=new Probe([]);runtime.Attach(anchor,1,probe);
        var view=probe.WorldAccess;
        var source=new Scene3DObjectId(Guid.NewGuid());var a=new Scene3DObjectId(Guid.NewGuid());var b=new Scene3DObjectId(Guid.NewGuid());
        var sentinel=new Scene3DObjectId(Guid.NewGuid());var output=new Scene3DObjectId[]{sentinel,sentinel,sentinel};
        if(view.TryGetLastStepContacts3D(source,output,out int count)||count!=0||output[0]!=sentinel)
            throw new Exception("Unavailable 3D contact snapshot");
        world.LastContact3DIds=[];
        if(!view.TryGetLastStepContacts3D(source,output,out count)||count!=0||output[0]!=sentinel)
            throw new Exception("Empty 3D contact snapshot");
        world.LastContact3DIds=[a,b];
        if(view.TryGetLastStepContacts3D(source,output.AsSpan(0,1),out count)||count!=2||output[0]!=sentinel||
            !view.TryGetLastStepContacts3D(source,output,out count)||count!=2||output[0]!=a||output[1]!=b||
            output[2]!=sentinel||world.LastContact3DSource!=source||view.TryGetEntity(new EntityId(a.Value),out _))
            throw new Exception("3D contact complete atomic copy/identity");
        int reads=world.LastContact3DReads;
        if(view.TryGetLastStepContacts3D(default,output,out count)||count!=0||world.LastContact3DReads!=reads)
            throw new Exception("Empty contact source delegated");
        foreach(var malformed in new Scene3DObjectId[][]{[a,a],[a,default],[a,source],
            Enumerable.Range(0,256).Select(_=>new Scene3DObjectId(Guid.NewGuid())).ToArray()})
        {
            world.LastContact3DIds=malformed;
            if(view.TryGetLastStepContacts3D(source,output,out count)||count!=0||output[0]!=a)
                throw new Exception("Malformed 3D contacts published");
        }
        world.LastContact3DIds=[b];
        bool wrongThread=true;var thread=new Thread(()=>wrongThread=view.TryGetLastStepContacts3D(source,output,out _));
        thread.Start();thread.Join();if(wrongThread)throw new Exception("Cross-thread 3D contacts");
        runtime.Dispose();
        if(view.TryGetLastStepContacts3D(source,output,out count)||count!=0||output[0]!=a)
            throw new Exception("Disposed 3D contact view");
    }

    /// <summary>Verify bounded complete 3D contacts, caller-buffer atomicity, identity and lifetime isolation.</summary>
    private static void VerifyPersistentContacts3D()
    {
        var world=new TestLifetime();var anchor=new EntityId(Guid.NewGuid());world.Generations[anchor]=1;
        using var runtime=new BehaviourRuntime(world);var probe=new Probe([]);runtime.Attach(anchor,1,probe);
        var view=probe.WorldAccess;
        var source=new Scene3DObjectId(Guid.NewGuid());var a=new Scene3DObjectId(Guid.NewGuid());var b=new Scene3DObjectId(Guid.NewGuid());
        var sentinel=new Scene3DObjectId(Guid.NewGuid());var output=new Scene3DObjectId[]{sentinel,sentinel,sentinel};
        if(view.TryGetContacts3D(source,Physics3DContactSet.Began,output,out int count)||count!=0||output[0]!=sentinel)
            throw new Exception("Unavailable 3D contact snapshot");
        world.PersistentContact3DIds=[];
        if(!view.TryGetContacts3D(source,Physics3DContactSet.Began,output,out count)||count!=0||output[0]!=sentinel)
            throw new Exception("Empty 3D contact snapshot");
        world.PersistentContact3DIds=[a,b];
        if(view.TryGetContacts3D(source,Physics3DContactSet.Began,output.AsSpan(0,1),out count)||count!=2||output[0]!=sentinel||
            !view.TryGetContacts3D(source,Physics3DContactSet.Began,output,out count)||count!=2||output[0]!=a||output[1]!=b||
            output[2]!=sentinel||world.PersistentContact3DSource!=source||view.TryGetEntity(new EntityId(a.Value),out _))
            throw new Exception("3D contact complete atomic copy/identity");
        if(world.LastContactSet!=Physics3DContactSet.Began||
            !view.TryGetContacts3D(source,Physics3DContactSet.Ended,output,out count)||world.LastContactSet!=Physics3DContactSet.Ended||
            !view.TryGetContacts3D(source,Physics3DContactSet.Active,output,out count)||world.LastContactSet!=Physics3DContactSet.Active)
            throw new Exception("3D contact set selection");
        int reads=world.PersistentContact3DReads;
        if(view.TryGetContacts3D(default,Physics3DContactSet.Active,output,out count)||count!=0||world.PersistentContact3DReads!=reads)
            throw new Exception("Empty contact source delegated");
        if(view.TryGetContacts3D(source,(Physics3DContactSet)3,output,out count)||count!=0||world.PersistentContact3DReads!=reads)
            throw new Exception("Invalid contact set delegated");
        foreach(var malformed in new Scene3DObjectId[][]{[a,a],[a,default],[a,source],
            Enumerable.Range(0,256).Select(_=>new Scene3DObjectId(Guid.NewGuid())).ToArray()})
        {
            world.PersistentContact3DIds=malformed;
            if(view.TryGetContacts3D(source,Physics3DContactSet.Began,output,out count)||count!=0||output[0]!=a)
                throw new Exception("Malformed 3D contacts published");
        }
        world.PersistentContact3DIds=[b];
        bool wrongThread=true;var thread=new Thread(()=>wrongThread=view.TryGetContacts3D(source,Physics3DContactSet.Began,output,out _));
        thread.Start();thread.Join();if(wrongThread)throw new Exception("Cross-thread 3D contacts");
        runtime.Dispose();
        if(view.TryGetContacts3D(source,Physics3DContactSet.Began,output,out count)||count!=0||output[0]!=a)
            throw new Exception("Disposed 3D contact view");
    }

    /// <summary>Verify bounded complete 3D sensor contacts, caller-buffer atomicity, identity and lifetime isolation.</summary>
    private static void VerifySensorContacts3D()
    {
        var world=new TestLifetime();var anchor=new EntityId(Guid.NewGuid());world.Generations[anchor]=1;
        using var runtime=new BehaviourRuntime(world);var probe=new Probe([]);runtime.Attach(anchor,1,probe);
        var view=probe.WorldAccess;
        var source=new Scene3DObjectId(Guid.NewGuid());var a=new Scene3DObjectId(Guid.NewGuid());var b=new Scene3DObjectId(Guid.NewGuid());
        var sentinel=new Scene3DObjectId(Guid.NewGuid());var output=new Scene3DObjectId[]{sentinel,sentinel,sentinel};
        if(view.TryGetSensorContacts3D(source,Physics3DContactSet.Began,output,out int count)||count!=0||output[0]!=sentinel)
            throw new Exception("Unavailable 3D sensor contact snapshot");
        world.SensorContact3DIds=[];
        if(!view.TryGetSensorContacts3D(source,Physics3DContactSet.Began,output,out count)||count!=0||output[0]!=sentinel)
            throw new Exception("Empty 3D sensor contact snapshot");
        world.SensorContact3DIds=[a,b];
        if(view.TryGetSensorContacts3D(source,Physics3DContactSet.Began,output.AsSpan(0,1),out count)||count!=2||output[0]!=sentinel||
            !view.TryGetSensorContacts3D(source,Physics3DContactSet.Began,output,out count)||count!=2||output[0]!=a||output[1]!=b||
            output[2]!=sentinel||world.SensorContact3DSource!=source||view.TryGetEntity(new EntityId(a.Value),out _))
            throw new Exception("3D sensor contact complete atomic copy/identity");
        if(world.LastSensorContactSet!=Physics3DContactSet.Began||
            !view.TryGetSensorContacts3D(source,Physics3DContactSet.Ended,output,out count)||world.LastSensorContactSet!=Physics3DContactSet.Ended||
            !view.TryGetSensorContacts3D(source,Physics3DContactSet.Active,output,out count)||world.LastSensorContactSet!=Physics3DContactSet.Active)
            throw new Exception("3D sensor contact set selection");
        int reads=world.SensorContact3DReads;
        if(view.TryGetSensorContacts3D(default,Physics3DContactSet.Active,output,out count)||count!=0||world.SensorContact3DReads!=reads)
            throw new Exception("Empty contact source delegated");
        if(view.TryGetSensorContacts3D(source,(Physics3DContactSet)3,output,out count)||count!=0||world.SensorContact3DReads!=reads)
            throw new Exception("Invalid contact set delegated");
        foreach(var malformed in new Scene3DObjectId[][]{[a,a],[a,default],[a,source],
            Enumerable.Range(0,256).Select(_=>new Scene3DObjectId(Guid.NewGuid())).ToArray()})
        {
            world.SensorContact3DIds=malformed;
            if(view.TryGetSensorContacts3D(source,Physics3DContactSet.Began,output,out count)||count!=0||output[0]!=a)
                throw new Exception("Malformed 3D sensor contacts published");
        }
        world.SensorContact3DIds=[b];
        bool wrongThread=true;var thread=new Thread(()=>wrongThread=view.TryGetSensorContacts3D(source,Physics3DContactSet.Began,output,out _));
        thread.Start();thread.Join();if(wrongThread)throw new Exception("Cross-thread 3D sensor contacts");
        runtime.Dispose();
        if(view.TryGetSensorContacts3D(source,Physics3DContactSet.Began,output,out count)||count!=0||output[0]!=a)
            throw new Exception("Disposed 3D sensor contact view");
    }

    /// <summary>Validate exact body samples, bounds, static/foreign targets, thread and disposal before dispatch.</summary>
    private static void VerifyPhysicsBody3D()
    {
        var world=new TestLifetime();var anchor=new EntityId(Guid.NewGuid());world.Generations[anchor]=1;
        var target=new Scene3DObjectId(Guid.NewGuid());
        using var runtime=new BehaviourRuntime(world);var probe=new Probe([]);runtime.Attach(anchor,1,probe);
        var view=probe.WorldAccess;
        var expected=new PhysicsBody3DState(target,PhysicsBody3DMotion.Dynamic,new(1,2,3),Quaternion.Identity,new(4,5,6),new(1,0,0));
        if(view.TryGetPhysicsBody3D(target,out var absent)||absent!=default||
           view.TrySetPhysicsVelocity3D(target,Vector3.One))throw new Exception("Unavailable 3D body");
        world.Body3DAvailable=world.Body3DWritable=true;world.Body3DSample=expected;
        if(!view.TryGetPhysicsBody3D(target,out var state)||state!=expected||
           view.TryGetEntity(new EntityId(target.Value),out _))throw new Exception("3D body sample identity");
        foreach(var invalid in new[]{expected with{Object=default},expected with{Object=new(anchor.Value)},
            expected with{Motion=(PhysicsBody3DMotion)2},expected with{Position=new(float.NaN,0,0)},
            expected with{Orientation=default},expected with{Velocity=new(float.PositiveInfinity,0,0)},
            expected with{AngularVelocity=new(0,float.NaN,0)},expected with{Motion=PhysicsBody3DMotion.Static}})
        {
            world.Body3DSample=invalid;
            if(view.TryGetPhysicsBody3D(target,out state)||state!=default||view.TryApplyPhysicsImpulse3D(target,Vector3.One))
                throw new Exception("Malformed 3D body sample");
        }
        world.Body3DSample=expected;
        int reads=world.Body3DReads;
        if(view.TryGetPhysicsBody3D(default,out state)||state!=default||view.TrySetPhysicsVelocity3D(target,new(100.01f,0,0))||
           view.TryApplyPhysicsImpulse3D(target,new(0,-10001,0))||view.TrySetPhysicsAngularVelocity3D(target,new(0,0,26))||
           view.TryApplyPhysicsAngularImpulse3D(target,new(float.NaN,0,0))||world.Body3DReads!=reads||world.Body3DWrites!=0)
            throw new Exception("Invalid physics 3D command delegated");
        var vector=new Vector3(3,-2,1);
        if(!view.TrySetPhysicsVelocity3D(target,vector)||world.LastBody3DWrite!=(target,ScenePhysics3DCommandKind.Velocity,vector)||
            !view.TryApplyPhysicsImpulse3D(target,vector)||world.LastBody3DWrite!=(target,ScenePhysics3DCommandKind.Impulse,vector)||
            !view.TrySetPhysicsAngularVelocity3D(target,vector)||world.LastBody3DWrite!=(target,ScenePhysics3DCommandKind.AngularVelocity,vector)||
            !view.TryApplyPhysicsAngularImpulse3D(target,vector)||world.LastBody3DWrite!=(target,ScenePhysics3DCommandKind.AngularImpulse,vector)||
            world.Body3DWrites!=4)throw new Exception("3D command kind/units delegation");
        world.Body3DSample=expected with{Motion=PhysicsBody3DMotion.Static,Velocity=Vector3.Zero,AngularVelocity=Vector3.Zero};
        if(!view.TryGetPhysicsBody3D(target,out state)||state.Motion!=PhysicsBody3DMotion.Static||
            view.TrySetPhysicsVelocity3D(target,vector)||world.Body3DWrites!=4)throw new Exception("Static 3D command");
        world.Body3DSample=expected;world.Body3DWritable=false;
        if(view.TryApplyPhysicsImpulse3D(target,vector)||world.Body3DWrites!=5)throw new Exception("3D backend refusal");
        bool otherThread=true;var thread=new Thread(()=>otherThread=view.TryGetPhysicsBody3D(target,out _)||
            view.TrySetPhysicsVelocity3D(target,vector));thread.Start();thread.Join();
        runtime.Dispose();
        if(otherThread||view.TryGetPhysicsBody3D(target,out state)||state!=default||
            view.TryApplyPhysicsAngularImpulse3D(target,vector)||world.Body3DWrites!=5)
            throw new Exception("3D body lifetime or owner thread");
    }

    /// <summary>Area queries validate every identity before copying any part of the caller buffer.</summary>
    private static void VerifyArea()
    {
        var world = new TestLifetime();
        var id = new EntityId(Guid.NewGuid());
        var other = new EntityId(Guid.NewGuid());
        var third = new EntityId(Guid.NewGuid());
        world.Generations[id] = world.Generations[other] = world.Generations[third] = 1;
        using var runtime = new BehaviourRuntime(world);
        var probe = new Probe([]);
        runtime.Attach(id, 1, probe);
        var view = probe.WorldAccess;
        var query = new OverlapArea2DQuery(30, 40, 100, 50, Math.PI / 4, Layer: 3, Mask: 4, IncludeSensors: true, Ignore: probe.Entity);
        Entity[] output = [probe.Entity, probe.Entity, probe.Entity];
        if (view.TryOverlapArea2D(query, output, out int count) || count != 0 || !output[0].Equals(probe.Entity))
            throw new Exception("Unavailable area");
        world.AreaIds = [];
        if (!view.TryOverlapArea2D(query, output, out count) || count != 0 || !output[0].Equals(probe.Entity))
            throw new Exception("Empty area");
        world.AreaIds = [other, third];
        if (view.TryOverlapArea2D(query, output.AsSpan(0, 1), out count) || count != 2 || !output[0].Equals(probe.Entity) ||
            !view.TryOverlapArea2D(query, output, out count) || count != 2 || output[0].Id != other ||
            output[1].Id != third || !output[2].Equals(probe.Entity) || !output[0].IsValid || world.LastArea != query)
            throw new Exception("Area capacity, order or forwarded filters");
        int reads = world.AreaReads;
        foreach (var invalid in new[] { default, query with { Layer = 9 }, query with { Mask = 256 },
            query with { HalfExtentY = 0 }, query with { CenterX = double.NaN },
            query with { HalfExtentX = double.PositiveInfinity }, query with { AngleRadians = 101 } })
            if (view.TryOverlapArea2D(invalid, output, out count) || count != 0 || output[0].Id != other)
                throw new Exception("Invalid area geometry");
        var foreign = new TestLifetime();
        foreign.Generations[id] = 1;
        using var foreignRuntime = new BehaviourRuntime(foreign);
        var foreignProbe = new Probe([]);
        foreignRuntime.Attach(id, 1, foreignProbe);
        if (view.TryOverlapArea2D(query with { Ignore = foreignProbe.Entity }, output, out count) || count != 0)
            throw new Exception("Foreign area exclusion");
        world.Generations[id] = 2;
        if (view.TryOverlapArea2D(query, output, out count) || count != 0 || world.AreaReads != reads)
            throw new Exception("Stale area exclusion");
        world.Generations[id] = 1;
        foreach (var invalid in new EntityId[][] { [other,id], [other,other], [other,default],
            [other,new(Guid.NewGuid())], Enumerable.Repeat(other, BehaviourRuntime.MaxQueryEntities + 1).ToArray() })
        {
            world.AreaIds = invalid;
            if (view.TryOverlapArea2D(query, output, out count) || count != 0 || output[0].Id != other ||
                output[1].Id != third || !output[2].Equals(probe.Entity))
                throw new Exception("Invalid host area snapshot");
        }
        world.AreaIds = [other];
        world.Generations[other] = 2;
        if (!view.TryOverlapArea2D(query, output, out count) || count != 1 || !output[0].IsValid ||
            output[0].Id != other) throw new Exception("Current area generation");
        bool wrongThread = true;
        var thread = new Thread(() => wrongThread = view.TryOverlapArea2D(query, output, out _));
        thread.Start(); thread.Join();
        if (wrongThread) throw new Exception("Cross-thread area");
        runtime.Dispose();
        if (view.TryOverlapArea2D(query, output, out count) || count != 0 || output[0].Id != other)
            throw new Exception("Disposed area world");
    }

    /// <summary>Rejects stale, foreign, disposed and malformed joint samples before exposing endpoints.</summary>
    private static void VerifyDistanceJoint()
    {
        var world = new TestLifetime();
        var id = new EntityId(Guid.NewGuid());
        var target = new EntityId(Guid.NewGuid());
        world.Generations[id] = world.Generations[target] = 1;
        using var runtime = new BehaviourRuntime(world);
        var probe = new Probe([]);
        runtime.Attach(id, 1, probe);
        var view = probe.WorldAccess;
        if (view.TryGetDistanceJoint2D(probe.Entity, out var state) || state != default)
            throw new Exception("Unavailable joint");
        world.JointAvailable = true;
        var valid = new WorldDistanceJointSample(target, 100, 120, true, false);
        world.JointSample = valid;
        if (!view.TryGetDistanceJoint2D(probe.Entity, out state) || state.Owner.Id != id ||
            state.Target.Id != target || !state.Target.IsValid || !state.Spring || state.CollideConnected ||
            state.CurrentLength != 120 || state.RestLength != 100)
            throw new Exception("Joint snapshot");
        var oldTarget = state.Target;
        world.Generations[target] = 2;
        if (!view.TryGetDistanceJoint2D(probe.Entity, out state) || oldTarget.IsValid || !state.Target.IsValid)
            throw new Exception("Joint target generation");
        foreach (var invalid in new[] { valid with { Target = id }, valid with { Target = default },
            valid with { RestLength = 0 }, valid with { RestLength = double.NaN },
            valid with { CurrentLength = -1 }, valid with { CurrentLength = double.PositiveInfinity } })
        {
            world.JointSample = invalid;
            if (view.TryGetDistanceJoint2D(probe.Entity, out state) || state != default)
                throw new Exception("Malformed joint sample");
        }
        world.JointSample = valid;
        int reads = world.JointReads;
        var foreign = new TestLifetime();
        foreign.Generations[id] = 1;
        using var foreignRuntime = new BehaviourRuntime(foreign);
        var foreignProbe = new Probe([]);
        foreignRuntime.Attach(id, 1, foreignProbe);
        bool crossThread = true;
        var thread = new Thread(() => crossThread = view.TryGetDistanceJoint2D(probe.Entity, out _));
        thread.Start(); thread.Join();
        world.Generations[id] = 2;
        if (crossThread || view.TryGetDistanceJoint2D(foreignProbe.Entity, out state) || state != default ||
            view.TryGetDistanceJoint2D(probe.Entity, out state) || state != default || world.JointReads != reads)
            throw new Exception("Invalid joint lease");
        runtime.Dispose();
        if (view.TryGetDistanceJoint2D(probe.Entity, out state) || state != default)
            throw new Exception("Disposed joint world");
    }

    /// <summary>Exercises temporary constraint lifetime and rejects old, wrong-world and wrong-thread handles.</summary>
    private static void VerifyDistanceJointMutation()
    {
        var world = new TestLifetime();
        var id = new EntityId(Guid.NewGuid());
        var target = new EntityId(Guid.NewGuid());
        world.Generations[id] = world.Generations[target] = 1;
        using var runtime = new BehaviourRuntime(world);
        var probe = new Probe([]);
        runtime.Attach(id, 1, probe);
        var view = probe.WorldAccess;
        if (!view.TryGetEntity(target, out var other)) throw new Exception("Joint mutation target");
        var description = new DistanceJoint2DDescription(probe.Entity, other, 100, AnchorX: 2, Spring: true, CollideConnected: true);
        foreach (var invalid in new[] { default, description with { Length = 0 }, description with { Length = double.NaN },
            description with { Target = probe.Entity }, description with { Hertz = 0 },
            description with { TargetAnchorY = double.PositiveInfinity }, description with { Damping = 1.1 } })
            if (view.TryCreateDistanceJoint2D(in invalid, out var rejected) || rejected.IsValid)
                throw new Exception("Invalid joint creation");
        if (world.JointCreates != 0 || !view.TryCreateDistanceJoint2D(in description, out var joint) ||
            !joint.IsValid || joint.WorldId != view.Id || !view.TryReadDistanceJoint2D(joint, out var state) ||
            !state.Handle.Equals(joint) || state.Owner.Id != id || state.Target.Id != target ||
            !state.Spring || !state.CollideConnected || state.RestLength != 100 ||
            !view.TryGetDistanceJoint2D(probe.Entity, out var byOwner) || !byOwner.Handle.Equals(joint) ||
            view.TryCreateDistanceJoint2D(in description, out _))
            throw new Exception("Valid joint or duplicate creation");
        var foreign = new TestLifetime();
        foreign.Generations[id] = 1;
        using var foreignRuntime = new BehaviourRuntime(foreign);
        var foreignProbe = new Probe([]);
        foreignRuntime.Attach(id, 1, foreignProbe);
        var bad = description with { Owner = foreignProbe.Entity };
        int reads = world.JointReads, creates = world.JointCreates, destroys = world.JointDestroys;
        bool crossThread = true;
        var thread = new Thread(() => crossThread = joint.IsValid || view.TryDestroyDistanceJoint2D(joint) ||
            view.TryCreateDistanceJoint2D(in description, out _));
        thread.Start(); thread.Join();
        if (crossThread || foreignProbe.WorldAccess.TryReadDistanceJoint2D(joint, out _) ||
            foreignProbe.WorldAccess.TryDestroyDistanceJoint2D(joint) || view.TryCreateDistanceJoint2D(in bad, out _) ||
            view.TryDestroyDistanceJoint2D(default) || world.JointReads != reads || world.JointCreates != creates || world.JointDestroys != destroys)
            throw new Exception("Wrong-world or wrong-thread joint accepted");
        if (!view.TryDestroyDistanceJoint2D(joint) || joint.IsValid || view.TryDestroyDistanceJoint2D(joint) ||
            view.TryGetDistanceJoint2D(probe.Entity, out _) ||
            !view.TryCreateDistanceJoint2D(in description, out var replacement) || !replacement.IsValid ||
            joint.Equals(replacement) || view.TryDestroyDistanceJoint2D(joint) || !replacement.IsValid)
            throw new Exception("Joint replacement lifetime");
        runtime.Dispose();
        if (replacement.IsValid || view.TryDestroyDistanceJoint2D(replacement))
            throw new Exception("Disposed joint handle");
    }

    /// <summary>Validate bounded route results atomically and reject stale or off-thread queries.</summary>
    private static void VerifyTileNavigation()
    {
        var world=new TestLifetime();
        var id=new EntityId(Guid.NewGuid());world.Generations[id]=1;
        using var runtime=new BehaviourRuntime(world);
        var probe=new Probe([]);runtime.Attach(id,1,probe);
        var view=probe.WorldAccess;
        var query=new TileNavigationQuery2D(new(-2,-2),5,5,new(-1,0),new(1,0));
        var sentinel=new TileNavigationCell(999,999);
        var buffer=Enumerable.Repeat(sentinel,6).ToArray();
        if(view.TryFindTilePath2D(query,buffer,out var info)||info!=default||buffer.Any(c=>c!=sentinel))
            throw new Exception("Unavailable tile navigation");
        TileNavigationCell[] expected=[new(-1,0),new(-1,-1),new(0,-1),new(1,-1),new(1,0)];
        world.RouteCells=expected;world.RouteInfo=new(TileNavigationStatus.Found,32,5,8);
        if(view.TryFindTilePath2D(query,buffer.AsSpan(0,4),out info)||info.RequiredCount!=5||buffer.Any(c=>c!=sentinel))
            throw new Exception("Insufficient tile path buffer wrote partial data");
        if(!view.TryFindTilePath2D(query,buffer,out info)||info.Status!=TileNavigationStatus.Found||
            !buffer.AsSpan(0,5).SequenceEqual(expected)||buffer[5]!=sentinel)
            throw new Exception("Valid tile route not copied");
        Array.Fill(buffer,sentinel);
        int reads=world.RouteReads;
        if(view.TryFindTilePath2D(query with{Width=129},buffer,out info)||info!=default)
            throw new Exception("Oversized tile query accepted");
        bool crossThread=true;var thread=new Thread(()=>crossThread=view.TryFindTilePath2D(query,buffer,out _));thread.Start();thread.Join();
        if(crossThread||world.RouteReads!=reads)throw new Exception("Invalid tile query reached host");
        foreach(var malformed in new TileNavigationCell[][]{
            [new(-1,0),new(0,1),new(1,0)], [new(-1,0),new(0,0),new(-1,0),new(0,0),new(1,0)],
            [new(-2,0),new(-1,0),new(0,0),new(1,0)], [new(-1,0),new(0,0),new(0,1)]})
        {
            world.RouteCells=malformed;world.RouteInfo=new(TileNavigationStatus.Found,32,malformed.Length,8);
            if(view.TryFindTilePath2D(query,buffer,out info)||info!=default||buffer.Any(c=>c!=sentinel))
                throw new Exception("Malformed tile path copied");
        }
        world.RouteCells=[];world.RouteInfo=new((TileNavigationStatus)999,32,0,0);
        if(view.TryFindTilePath2D(query,buffer,out info)||info!=default)throw new Exception("Unknown tile status accepted");
        world.RouteInfo=new(TileNavigationStatus.Unreachable,32,0,8);
        if(!view.TryFindTilePath2D(query,buffer,out info)||info.Status!=TileNavigationStatus.Unreachable||buffer.Any(c=>c!=sentinel))
            throw new Exception("Completed tile miss");
        world.RouteInfo=new(TileNavigationStatus.OutsideBounds,32,0,0);
        if(!view.TryFindTilePath2D(query with{Goal=new(3,0)},buffer,out info)||info.Status!=TileNavigationStatus.OutsideBounds||
            view.TryFindTilePath2D(query,buffer,out info)||info!=default)throw new Exception("Tile outside bounds");
        runtime.Dispose();
        if(view.TryFindTilePath2D(query,buffer,out info)||info!=default||buffer.Any(c=>c!=sentinel))throw new Exception("Disposed tile query");
    }

    /// <summary>Shared values respect session capacity, callback thread, disposal and independent worlds.</summary>
    private static void VerifySessionIntegers()
    {
        var first=new TestLifetime();var second=new TestLifetime();var id=new EntityId(Guid.NewGuid());
        first.Generations[id]=1;second.Generations[id]=1;
        using var runtime=new BehaviourRuntime(first);using var otherRuntime=new BehaviourRuntime(second);
        var probe=new Probe([]);var other=new Probe([]);runtime.Attach(id,1,probe);otherRuntime.Attach(id,1,other);
        var view=probe.WorldAccess;var otherView=other.WorldAccess;
        if(!view.TryReadSessionInt("Кристалл",out var initial)||initial!=0||!view.TryWriteSessionInt("Кристалл",42)||
            first.Session.Read("Кристалл")!=42||!view.TryReadSessionInt("Кристалл",out var read)||read!=42||
            !otherView.TryReadSessionInt("Кристалл",out var isolated)||isolated!=0||
            view.TryWriteSessionInt("not a key",1)||view.TryReadSessionInt("not a key",out var invalid)||invalid!=0)
            throw new Exception("Session SDK key/read/write/isolation");
        first.Session.TryWrite("КРИСТАЛЛ",7);
        if(!view.TryReadSessionInt("КРИСТАЛЛ",out var otherCase)||otherCase!=7)throw new Exception("Session key case sensitivity");
        for(int i=0;i<GraphSessionState.MaxKeys-2;i++)if(!view.TryWriteSessionInt("key_"+i,i))throw new Exception("Session capacity too small");
        if(view.TryWriteSessionInt("overflow",1)||!view.TryWriteSessionInt("Кристалл",99)||first.Session.Count!=GraphSessionState.MaxKeys)
            throw new Exception("Session quota or existing update");
        // The portable test itself can run on a pool thread; a synchronously waited Task may execute inline.
        // A dedicated Thread proves the SDK is called from a genuinely foreign simulation thread.
        bool foreignWrite=false,foreignRead=false;int foreignValue=-1;
        var foreign=new Thread(()=>{foreignWrite=view.TryWriteSessionInt("Кристалл",1);foreignRead=view.TryReadSessionInt("Кристалл",out foreignValue);});
        foreign.Start();foreign.Join();
        if(foreignWrite||foreignRead||foreignValue!=0||first.Session.Read("Кристалл")!=99)
            throw new Exception("Cross-thread shared state access");
        runtime.Dispose();
        if(view.TryWriteSessionInt("Кристалл",1)||view.TryReadSessionInt("Кристалл",out var stale)||stale!=0||!otherView.TryWriteSessionInt("Кристалл",11))
            throw new Exception("Disposed or separate world session routing");
    }

    /// <summary>Opt-in receiver that proves callback failures are quarantined independently.</summary>
    private sealed class FaultSignalProbe : GameBehaviour, IGraphIntSignalReceiver
    {
        public bool ReceiveGraphIntSignal(string signal,int value)
        {
            TryEmitGraphIntEvent("rotation.angle_set",12345);
            throw new InvalidOperationException("test signal");
        }
    }

    /// <summary>Trusted session-driven rotation handles commands, feedback, saturation, and disabled entities.</summary>
    private static void VerifySessionRotation()
    {
        var world=new TestLifetime();var id=new EntityId(Guid.NewGuid());world.Generations[id]=1;
        using var runtime=new BehaviourRuntime(world);
        var rotor=new SessionRotateDecoration("Speed","Angle");Guid binding=runtime.Attach(id,1,rotor);
        if(!world.Session.TryRead("Angle",out int start)||start!=0||world.Session.Count!=1)
            throw new Exception("Session rotation initial angle");
        var pose=rotor.Entity.Get<Transform2D>();
        if(!runtime.TrySendGraphIntSignal(binding,"rotation.set_angle",725)||world.Session.Read("Angle")!=5||
            rotor.Entity.Get<Transform2D>()!=(pose with {RotationDegrees=5})||runtime.InspectBindings().Single().Started||
            runtime.TrySendGraphIntSignal(binding,"rotation.unknown",1)||runtime.TrySendGraphIntSignal(binding,"invalid key",1)||
            !runtime.TrySendGraphIntSignal(binding,"rotation.set_angle",0)||rotor.Entity.Get<Transform2D>()!=pose)
            throw new Exception("C# signal before first tick or unsupported signal");
        world.Session.TryWrite("Speed",90);
        runtime.FixedUpdate(.25f);
        if(Math.Abs(rotor.Entity.Get<Transform2D>().RotationDegrees-22.5)>1e-6||world.Session.Read("Angle")!=23)
            throw new Exception("Session rotation positive command");
        world.Session.TryWrite("Speed",-90);runtime.FixedUpdate(.25f);
        if(rotor.Entity.Get<Transform2D>()!=pose||world.Session.Read("Angle")!=0)
            throw new Exception("Session rotation negative command");
        world.Session.TryWrite("Speed",int.MaxValue);runtime.FixedUpdate(.125f);
        if(rotor.Entity.Get<Transform2D>().RotationDegrees!=90||world.Session.Read("Angle")!=90)
            throw new Exception("Session rotation clamp");
        world.Session.TryWrite("Speed",0);var paused=rotor.Entity.Get<Transform2D>();runtime.FixedUpdate(.25f);
        if(rotor.Entity.Get<Transform2D>()!=paused||world.Session.Read("Angle")!=90)
            throw new Exception("Session rotation stop");
        runtime.SetEnabled(binding,false);
        if(runtime.TrySendGraphIntSignal(binding,"rotation.set_angle",0))throw new Exception("Disabled receiver handled signal");
        if(!world.Events.Where(e=>e.Name==GraphIntEndpointCatalog.RotationAngleSet).SequenceEqual(new[]{(binding,id,"rotation.angle_set",5),(binding,id,"rotation.angle_set",0)})||
            !world.Events.Where(e=>e.Name==GraphIntEndpointCatalog.RotationSpeedChanged).Select(e=>e.Value).SequenceEqual([90,-90,720,0]))
            throw new Exception("Exact callback event payload or disabled emission");
        world.Session.TryWrite("Speed",90);runtime.FixedUpdate(.25f);
        if(rotor.Entity.Get<Transform2D>()!=paused||world.Session.Read("Angle")!=90||runtime.DrainDiagnostics().Length!=0)
            throw new Exception("Disabled rotation changed state");
        var faultEntity=new EntityId(Guid.NewGuid());world.Generations[faultEntity]=1;
        var faultId=runtime.Attach(faultEntity,1,new FaultSignalProbe());
        if(runtime.TrySendGraphIntSignal(faultId,"rotation.set_angle",0)||
            runtime.DrainDiagnostics().Single().Callback!="OnGraphIntSignal"||
            runtime.SetEnabled(faultId,true)||runtime.TrySendGraphIntSignal(Guid.NewGuid(),"rotation.set_angle",0)||
            !runtime.SetEnabled(binding,true)||!runtime.TrySendGraphIntSignal(binding,"rotation.set_angle",90))
            throw new Exception("Signal exception isolation or missing binding");
        if(world.Events.Where(e=>e.Name==GraphIntEndpointCatalog.RotationAngleSet).Count()!=3||
            world.Events[^1]!=(binding,id,"rotation.angle_set",90))throw new Exception("Faulted callback leaked event");
        int before=world.Events.Count;
        if(!runtime.TrySendGraphIntSignal(binding,GraphIntEndpointCatalog.RotationSetSpeed,int.MinValue)||
            world.Session.Read("Speed")!=-720||world.Events.Count!=before)
            throw new Exception("Direct speed clamp or synchronous speed event");
        runtime.FixedUpdate(.125f);
        if(world.Events.Count!=before+1||world.Events[^1]!=(binding,id,GraphIntEndpointCatalog.RotationSpeedChanged,-720))
            throw new Exception("C# fixed update did not emit effective speed");
        runtime.FixedUpdate(.125f);
        if(world.Events.Count!=before+1)throw new Exception("Unchanged speed repeated event");
        world.Generations[id]=2;
        if(runtime.TrySendGraphIntSignal(binding,"rotation.set_angle",0)||world.Events.Count!=before+1)
            throw new Exception("Stale receiver handled signal or leaked event");
        foreach(var keys in new[]{("bad/key","Angle"),("Same","Same"),("Speed",""),(new string('x',49),"Angle")})
        {
            try{_ = new SessionRotateDecoration(keys.Item1,keys.Item2);throw new Exception("Invalid rotation keys accepted");}
            catch(ArgumentException){}
        }
    }

    /// <summary>Actual fixed-tick patrol/approach/return with optional shared activation and exact state feedback.</summary>
    internal static void VerifyEncounter()
    {
        var world=new TestLifetime();
        var npcId=new EntityId(Guid.NewGuid());var targetId=new EntityId(Guid.NewGuid());
        world.Generations[npcId]=world.Generations[targetId]=1;
        var origin=new Transform2D(0,0,15,2,1);
        world.TryWrite(npcId,1,origin);world.TryWrite(targetId,1,new Transform2D(400,0,0,1,1));
        world.Session.TryWrite("Npc.Active",1);
        using var runtime=new BehaviourRuntime(world);
        var npc=new EncounterDecoration(targetId,40,100,80,100,20,"Npc.Active","Npc.State");
        runtime.Attach(npcId,1,npc);runtime.FixedUpdate(.25f);
        if(npc.Entity.Get<Transform2D>()!=(origin with{X=10})||world.Session.Read("Npc.State")!=0)
            throw new Exception("Encounter patrol did not advance");
        world.TryWrite(targetId,1,new Transform2D(70,0,0,1,1));
        runtime.FixedUpdate(.25f);runtime.FixedUpdate(.25f);runtime.FixedUpdate(.25f);
        if(npc.Entity.Get<Transform2D>()!=(origin with{X=50})||world.Session.Read("Npc.State")!=1)
            throw new Exception("Encounter did not hold exact stop distance");
        world.Session.TryWrite("Npc.Active",0);runtime.FixedUpdate(.25f);
        if(npc.Entity.Get<Transform2D>()!=(origin with{X=50})||world.Session.Read("Npc.State")!=3)
            throw new Exception("Encounter pause moved NPC");
        world.Session.TryWrite("Npc.Active",1);world.TryWrite(targetId,1,new Transform2D(500,0,0,1,1));
        runtime.FixedUpdate(.25f);
        if(npc.Entity.Get<Transform2D>()!=(origin with{X=30})||world.Session.Read("Npc.State")!=2)
            throw new Exception("Encounter did not return after target left range");
        world.TryWrite(targetId,1,new Transform2D(50,0,0,1,1));runtime.FixedUpdate(.25f);
        if(npc.Entity.Get<Transform2D>()!=(origin with{X=10})||world.Session.Read("Npc.State")!=2)
            throw new Exception("Returning encounter re-acquired prematurely");
        runtime.FixedUpdate(.25f);
        if(npc.Entity.Get<Transform2D>()!=origin||world.Session.Read("Npc.State")!=0)
            throw new Exception("Encounter did not return exactly to origin");
        world.Generations.Remove(targetId);runtime.FixedUpdate(.25f);
        if(npc.Entity.Get<Transform2D>()!=(origin with{X=10})||world.Session.Read("Npc.State")!=0||runtime.DrainDiagnostics().Length!=0)
            throw new Exception("Encounter did not resume patrol without target");
        foreach(var args in new[]{(100d,"Same","Same"),(20d,"bad/key","Npc.State"),(20d,"ForgePickup.test","Npc.State")})
        {
            try{_ = new EncounterDecoration(targetId,40,100,80,100,args.Item1,args.Item2,args.Item3);throw new Exception("Invalid encounter parameters accepted");}
            catch(ArgumentOutOfRangeException){}
        }
    }

    /// <summary>Fixed-step authored two-dimensional routes, exact turns, safe clipping and return-to-origin.</summary>
    internal static void VerifyEncounterRoute()
    {
        var route=new[]{new EncounterPatrolPoint(10,0),new EncounterPatrolPoint(10,10)};
        foreach(bool ping in new[]{false,true})
        {
            var world=new TestLifetime();var npcId=new EntityId(Guid.NewGuid());var targetId=new EntityId(Guid.NewGuid());
            world.Generations[npcId]=world.Generations[targetId]=1;
            var origin=new Transform2D(-10,-20,15,2,1);
            world.TryWrite(npcId,1,origin);world.TryWrite(targetId,1,new Transform2D(500,500,0,1,1));
            using var runtime=new BehaviourRuntime(world);
            var mutable=route.ToArray();
            var npc=new EncounterDecoration(targetId,40,100,80,100,0,stateKey:"Npc.State",route:mutable,routePingPong:ping);
            mutable[0]=new(-100,0); // Constructor retained a value copy.
            runtime.Attach(npcId,1,npc);runtime.FixedUpdate(.25f);
            if(npc.Entity.Get<Transform2D>()!=(origin with{X=0}))throw new Exception("Encounter route first point or immutable input.");
            runtime.FixedUpdate(.25f);
            if(npc.Entity.Get<Transform2D>()!=(origin with{X=0,Y=-10}))throw new Exception("Encounter route second point.");
            runtime.FixedUpdate(.25f);
            var third=npc.Entity.Get<Transform2D>();
            if(ping?third!=(origin with{X=0}):Math.Abs(third.X-(-10+10-10/Math.Sqrt(2)))>1e-6||
                Math.Abs(third.Y-(-20+10-10/Math.Sqrt(2)))>1e-6)
                throw new Exception("Encounter loop and ping-pong paths are not distinct.");
            world.TryWrite(targetId,1,new Transform2D(0,-10,0,1,1));runtime.FixedUpdate(.25f);
            if(world.Session.Read("Npc.State")!=1)throw new Exception("Encounter route did not approach live target.");
            world.Generations.Remove(targetId);runtime.FixedUpdate(.25f);
            if(npc.Entity.Get<Transform2D>()!=origin||world.Session.Read("Npc.State")!=0)
                throw new Exception("Encounter route did not return exactly to authored origin.");
            runtime.FixedUpdate(.25f);
            if(npc.Entity.Get<Transform2D>()!=(origin with{X=0}))throw new Exception("Encounter route did not restart from its first point.");
        }
        // Clipping at the world boundary collapses all three waypoints to a single origin. No unbounded loop or NaN.
        var edgeWorld=new TestLifetime();var edgeId=new EntityId(Guid.NewGuid());var missing=new EntityId(Guid.NewGuid());
        edgeWorld.Generations[edgeId]=1;var edge=new Transform2D(10000,10000,0,1,1);edgeWorld.TryWrite(edgeId,1,edge);
        using(var runtime=new BehaviourRuntime(edgeWorld))
        {
            var npc=new EncounterDecoration(missing,1000,100,100,100,0,route:[new(1,0),new(2,0),new(2,1)],routePingPong:true);
            runtime.Attach(edgeId,1,npc);runtime.FixedUpdate(.25f);
            if(npc.Entity.Get<Transform2D>()!=edge||runtime.DrainDiagnostics().Length!=0)throw new Exception("Collapsed edge route failed.");
        }
        foreach(var invalid in new[]{new[]{new EncounterPatrolPoint(0,0)},new[]{new EncounterPatrolPoint(500,1)},
            new[]{new EncounterPatrolPoint(1,0),new EncounterPatrolPoint(1,0)},Enumerable.Repeat(new EncounterPatrolPoint(1,0),9).ToArray()})
        {
            try{_ = new EncounterDecoration(missing,40,100,80,100,0,route:invalid);throw new Exception("Invalid encounter route accepted.");}
            catch(ArgumentOutOfRangeException){}
        }
    }

    internal static void Run()
    {
        VerifyEncounter();
        VerifyEncounterRoute();
        VerifySessionIntegers();
        VerifySessionRotation();
        VerifyContactCallbacks();
        VerifySensorCallbacks();
        VerifyRaycast();
        VerifyTileNavigation();
        VerifyRaycast3D();
        VerifySphereOverlap3D();
        VerifyLastStepContacts3D();
        VerifyPersistentContacts3D();
        VerifySensorContacts3D();
        VerifyPhysicsBody3D();
        VerifyArea();
        VerifyDistanceJoint();
        VerifyDistanceJointMutation();
        var world = new TestLifetime();
        var id = new EntityId(Guid.NewGuid());
        var other = new EntityId(Guid.NewGuid());
        world.Generations[id] = 1;
        world.Generations[other] = 1;
        using var runtime = new BehaviourRuntime(world);
        if (default(Entity).TryGet<Transform2D>(out _)) throw new Exception("Default entity component read");
        var calls = new List<string>();
        var probe = new Probe(calls);
        if (probe.Entity.IsValid || default(Entity).IsValid) throw new Exception("Default entity valid");
        try { _ = probe.WorldAccess; throw new Exception("Unbound world"); }
        catch (InvalidOperationException) { }
        Guid token = runtime.Attach(id, 1, probe, enabled: false);
        Equal(calls, "create");
        var view = probe.WorldAccess;
        if (view.Id != world.WorldId || !view.TryGetEntity(other, out var otherHandle) ||
            otherHandle.Id != other || !otherHandle.IsValid || otherHandle.WorldId != view.Id ||
            view.TryGetMovementInput(out _) || view.TryGetEntity(default, out _) || view.TryGetEntity(new EntityId(Guid.NewGuid()), out _))
            throw new Exception("World identity or lookup");
        VerifyQueries(view, world, id, other);
        var waiting = runtime.InspectBindings().Single();
        if (runtime.BindingCount != 1 || waiting.BindingId != token || waiting.Enabled || waiting.Started || waiting.Faulted)
            throw new Exception("Initial binding inspection");
        long initialRevision = runtime.Revision;
        runtime.Update(.1f);
        if (runtime.Revision != initialRevision) throw new Exception("Idle revision changed");
        Equal(calls, "create");
        if (!runtime.SetEnabled(token, true)) throw new Exception("Enable failed");
        runtime.FixedUpdate(.02f);
        runtime.Update(.1f);
        runtime.SetEnabled(token, false);
        runtime.Update(.1f);
        runtime.SetEnabled(token, true);
        runtime.Update(.1f);
        Equal(calls, "create", "enable", "start", "fixed", "update", "disable", "enable", "update");
        if (!probe.Entity.IsValid || probe.Entity.Id != id || probe.Entity.WorldId != world.WorldId)
            throw new Exception("Entity identity");
        if (!probe.Entity.TryGet<Transform2D>(out var snapshot) || snapshot.X != 12 || probe.Entity.Get<Transform2D>().Y != -3)
            throw new Exception("Typed component copy");
        var next = snapshot with { X = 10000, RotationDegrees = 450, ScaleY = 10 };
        probe.Entity.Set(next);
        if (probe.Entity.Get<Transform2D>() != next || snapshot.X != 12 ||
            probe.Entity.TrySet(next with { ScaleX = 0 }) || probe.Entity.TrySet(next with { X = 10001 }) ||
            probe.Entity.TrySet(next with { Y = double.NaN }) || probe.Entity.TrySet(new Unsupported(1)) ||
            default(Entity).TrySet(next) || probe.Entity.Get<Transform2D>() != next)
            throw new Exception("Typed write validation or copy semantics");
        world.HasInput = true; world.Input = new(false, false, false, true);
        if (!view.TryGetMovementInput(out var input) || input.X != 1 || input.Y != 0) throw new Exception("Movement sample unavailable");
        // Unavailable/short/invalid snapshots never modify caller memory.
        var contactBuffer = new Entity[] { probe.Entity, probe.Entity };
        if (probe.Entity.TryGetSolidContacts(contactBuffer, out int required) || required != 0 ||
            default(Entity).TryGetSolidContacts(contactBuffer, out required) || required != 0)
            throw new Exception("Unavailable contact reader");
        world.Contacts = [other];
        if (probe.Entity.TryGetSolidContacts(Span<Entity>.Empty, out required) || required != 1 ||
            !probe.Entity.TryGetSolidContacts(contactBuffer, out required) || required != 1 ||
            contactBuffer[0].Id != other || contactBuffer[0].WorldId != view.Id || !contactBuffer[0].IsValid ||
            contactBuffer[1].Id != id)
            throw new Exception("Contact snapshot size or ownership");
        world.Contacts = [other, new(Guid.NewGuid())];
        if (probe.Entity.TryGetSolidContacts(contactBuffer, out required) || required != 0 || contactBuffer[1].Id != id)
            throw new Exception("Invalid contact snapshot published");
        world.Contacts = [other, other];
        if (probe.Entity.TryGetSolidContacts(contactBuffer, out required) || required != 0)
            throw new Exception("Duplicate contact snapshot");
        world.Contacts = [];
        if (!probe.Entity.TryGetSolidContacts(contactBuffer, out required) || required != 0)
            throw new Exception("Empty contact snapshot");
        world.Contacts = [other];
        var sensorBuffer = new Entity[] { probe.Entity, probe.Entity };
        if (probe.Entity.TryGetSensorOverlaps(sensorBuffer, out required) || required != 0 ||
            default(Entity).TryGetSensorOverlaps(sensorBuffer, out required) || required != 0)
            throw new Exception("Unavailable sensor reader");
        world.SensorVisitors = [other];
        if (probe.Entity.TryGetSensorOverlaps(Span<Entity>.Empty, out required) || required != 1 ||
            !probe.Entity.TryGetSensorOverlaps(sensorBuffer, out required) || required != 1 ||
            sensorBuffer[0].Id != other || sensorBuffer[0].WorldId != view.Id || !sensorBuffer[0].IsValid ||
            sensorBuffer[1].Id != id)
            throw new Exception("Sensor snapshot size or ownership");
        world.SensorVisitors = [other, new(Guid.NewGuid())];
        if (probe.Entity.TryGetSensorOverlaps(sensorBuffer, out required) || required != 0 || sensorBuffer[1].Id != id)
            throw new Exception("Invalid sensor snapshot published");
        world.SensorVisitors = [other, other];
        if (probe.Entity.TryGetSensorOverlaps(sensorBuffer, out required) || required != 0)
            throw new Exception("Duplicate sensor snapshot");
        world.SensorVisitors = [];
        if (!probe.Entity.TryGetSensorOverlaps(sensorBuffer, out required) || required != 0)
            throw new Exception("Empty sensor snapshot");
        world.SensorVisitors = [other];
        bool crossThreadValid = true, crossThreadRejected = false;
        // A dedicated OS thread avoids thread-pool task inlining while the caller waits.
        var worker = new Thread(() =>
        {
            crossThreadValid = probe.Entity.IsValid || probe.Entity.TrySet(next) || view.TryGetEntity(other, out _) || view.TryGetMovementInput(out _);
            crossThreadValid |= probe.Entity.TryGetSolidContacts(contactBuffer, out _) || probe.Entity.TryGetSensorOverlaps(sensorBuffer, out _);
            using var wrongThreadQuery = view.Query<Transform2D>();
            crossThreadValid |= wrongThreadQuery.GetEnumerator().MoveNext();
            try { runtime.Update(.1f); }
            catch (InvalidOperationException) { crossThreadRejected = true; }
        });
        worker.Start();
        worker.Join();
        if (crossThreadValid || !crossThreadRejected) throw new Exception("Wrong-thread access accepted");
        try { runtime.Attach(other, 1, probe); throw new Exception("Behaviour reused"); }
        catch (InvalidOperationException) { }

        // A UUID in a different world resolves locally, never to the first world or its generation.
        var secondWorld = new TestLifetime();
        secondWorld.Generations[id] = 9;
        using (var secondRuntime = new BehaviourRuntime(secondWorld))
        {
            var secondProbe = new Probe([]);
            secondRuntime.Attach(id, 9, secondProbe);
            if (!secondProbe.WorldAccess.TryGetEntity(id, out var secondHandle) || secondHandle.WorldId == view.Id ||
                secondProbe.WorldAccess.TryGetEntity(other, out _) || secondProbe.WorldAccess.TryGetMovementInput(out _) || !view.TryGetEntity(id, out var firstHandle) ||
                firstHandle.WorldId == secondHandle.WorldId || !firstHandle.IsValid || !secondHandle.IsValid)
                throw new Exception("World lookup leaked across worlds");
        }

        // Generation change invalidates this entity but never affects another one.
        world.Generations[id] = 2;
        runtime.Update(.1f);
        Equal(calls, "create", "enable", "start", "fixed", "update", "disable", "enable", "update", "disable", "destroy");
        if (probe.Entity.IsValid || probe.Entity.TryGet<Transform2D>(out _) || probe.Entity.TrySet(next) || probe.Entity.TryGetSolidContacts(contactBuffer, out _) || probe.Entity.TryGetSensorOverlaps(sensorBuffer, out _) || runtime.Destroy(token)) throw new Exception("Stale binding retained");
        if (!view.TryGetEntity(id, out var replacement) || !replacement.IsValid || replacement.Id != id || !otherHandle.IsValid)
            throw new Exception("World did not resolve actual replacement generation");
        try { runtime.Attach(id, 1, new Probe([])); throw new Exception("Stale generation accepted"); }
        catch (ArgumentException) { }

        var faulted = new List<string>();
        var healthy = new List<string>();
        Guid faultToken = runtime.Attach(id, 2, new Probe(faulted, "update"));
        Guid healthyToken = runtime.Attach(other, 1, new Probe(healthy));
        runtime.Update(.1f);
        runtime.FixedUpdate(.02f);
        Equal(faulted, "create", "enable", "start", "update", "disable");
        Equal(healthy, "create", "enable", "start", "update", "fixed");
        var states = runtime.InspectBindings();
        if (states.Length != 2 || runtime.BindingCount != 2 ||
            !states.Any(state => state.BindingId == faultToken && state.Faulted && !state.Enabled && state.Started) ||
            !states.Any(state => state.BindingId == healthyToken && !state.Faulted && state.Enabled && state.Started) ||
            waiting.Enabled || waiting.Started || waiting.Faulted || runtime.Revision <= initialRevision)
            throw new Exception("Fault/healthy binding inspection or immutable snapshot");
        long healthyRevision = runtime.Revision;
        runtime.FixedUpdate(.02f);
        if (runtime.Revision != healthyRevision) throw new Exception("Steady state revision changed");
        if (runtime.SetEnabled(faultToken, true)) throw new Exception("Quarantined script re-enabled");
        var report = runtime.DrainDiagnostics().Single();
        if (report.BindingId != faultToken || report.Entity != id || report.Callback != "OnUpdate" ||
            report.CorrelationId == Guid.Empty || !report.Type.Contains(nameof(Probe)) ||
            !report.Message.Contains("script failure") || report.StackTrace.Length == 0)
            throw new Exception("Diagnostic missing context");
        runtime.Destroy(faultToken);
        Equal(faulted, "create", "enable", "start", "update", "disable", "destroy");

        var reentrant = new List<string>();
        var nested = new Probe(reentrant, update: () => runtime.Destroy(healthyToken));
        runtime.Attach(id, 2, nested);
        runtime.Update(.1f);
        Equal(reentrant, "create", "enable", "start", "update", "disable");
        if (runtime.DrainDiagnostics().Single().Callback != "OnUpdate")
            throw new Exception("Reentrant structural change was not isolated");
        Equal(healthy, "create", "enable", "start", "update", "fixed", "fixed", "update");

        var failedCreate = new List<string>();
        Guid bad = runtime.Attach(id, 2, new Probe(failedCreate, "create"));
        runtime.FixedUpdate(.02f);
        Equal(failedCreate, "create");
        if (runtime.DrainDiagnostics().Single().Callback != "OnCreate" || runtime.SetEnabled(bad, true))
            throw new Exception("Create failure not isolated");
        runtime.Destroy(bad);
        Equal(failedCreate, "create", "destroy");

        try { runtime.FixedUpdate(float.NaN); throw new Exception("Invalid timestep accepted"); }
        catch (ArgumentOutOfRangeException) { }

        runtime.Dispose();
        runtime.Dispose();
        if (view.TryGetEntity(id, out _) || view.TryGetMovementInput(out _) || replacement.IsValid || otherHandle.IsValid || replacement.TryGetSolidContacts(contactBuffer, out _))
            throw new Exception("Disposed world lookup remained live");
        Equal(reentrant, "create", "enable", "start", "update", "disable", "destroy");
        Equal(healthy, "create", "enable", "start", "update", "fixed", "fixed", "update", "fixed", "disable", "destroy");
        if (nested.Entity.IsValid) throw new Exception("Disposed world handle valid");
        using (var closedQuery = view.Query<Transform2D>())
            if (closedQuery.GetEnumerator().MoveNext()) throw new Exception("Disposed world query returned an entity");
        try { runtime.Update(.1f); throw new Exception("Disposed runtime updated"); }
        catch (ObjectDisposedException) { }

        // A trusted orbit follows the live center, not a stored transform or cross-world handle.
        using (var orbitWorld = new BehaviourRuntime(world))
        {
            var centerProbe = new Probe([]);
            var orbiting = new OrbitDecoration(other, 90, 50);
            orbitWorld.Attach(other, 1, centerProbe);
            orbitWorld.Attach(id, 2, orbiting);
            centerProbe.Entity.Set(new Transform2D(0, 0, 0, 1, 1));
            orbiting.Entity.Set(new Transform2D(50, 0, 12, 1, 1));
            orbitWorld.FixedUpdate(1);
            var position = orbiting.Entity.Get<Transform2D>();
            if (Math.Abs(position.X) > .0001 || Math.Abs(position.Y - 50) > .0001 ||
                position.RotationDegrees != 12 || orbitWorld.DrainDiagnostics().Length != 0)
                throw new Exception("Orbit phase or decoration rotation");
            centerProbe.Entity.Set(new Transform2D(20, 10, 0, 1, 1));
            orbitWorld.FixedUpdate(1);
            position = orbiting.Entity.Get<Transform2D>();
            if (Math.Abs(position.X + 30) > .0001 || Math.Abs(position.Y - 10) > .0001)
                throw new Exception("Orbit did not follow live center");
            world.Generations.Remove(other);
            orbitWorld.FixedUpdate(1);
            if (orbiting.Entity.Get<Transform2D>() != position || orbitWorld.DrainDiagnostics().Length != 0)
                throw new Exception("Missing center changed orbit or faulted");
            world.Generations[other] = 1;
        }

        // A normalized input-driven decoration moves at the same speed on a diagonal and stops on opposing input.
        using (var movementWorld = new BehaviourRuntime(world))
        {
            var moving = new MoveDecoration(120);
            movementWorld.Attach(id, 2, moving);
            moving.Entity.Set(new Transform2D(0, 0, 15, 2, 1));
            world.Input = new(true, false, false, true);
            movementWorld.FixedUpdate(.25f);
            var moved = moving.Entity.Get<Transform2D>();
            if (Math.Abs(moved.X - 30 / Math.Sqrt(2)) > .001 || Math.Abs(moved.Y + 30 / Math.Sqrt(2)) > .001 ||
                moved.RotationDegrees != 15 || moved.ScaleX != 2)
                throw new Exception("Normalized movement or unrelated transform fields");
            world.Input = new(true, true, true, true);
            movementWorld.FixedUpdate(.25f);
            world.HasInput = false;
            movementWorld.FixedUpdate(.25f);
            if (moving.Entity.Get<Transform2D>() != moved || movementWorld.DrainDiagnostics().Length != 0)
                throw new Exception("Opposing or unavailable input moved the decoration");
        }

        using var phases = new BehaviourRuntime(world);
        foreach (var phase in new[] { "enable", "start", "fixed", "disable", "destroy" })
        {
            var sequence = new List<string>();
            Guid phaseToken = phases.Attach(id, 2, new Probe(sequence, phase));
            phases.FixedUpdate(.02f);
            phases.Destroy(phaseToken);
            string expectedCallback = phase switch
            {
                "enable" => "OnEnable", "start" => "OnStart", "fixed" => "OnFixedUpdate",
                "disable" => "OnDisable", _ => "OnDestroy"
            };
            if (phases.DrainDiagnostics().Single().Callback != expectedCallback ||
                sequence.Count(x => x == "destroy") != 1 || sequence.Count(x => x == "disable") != 1)
                throw new Exception("Lifecycle failure cleanup " + phase);
        }
        var separateWorld = new TestLifetime();
        separateWorld.Generations[id] = 2;
        using (var independent = new BehaviourRuntime(separateWorld))
        {
            var independentProbe = new Probe([]);
            independent.Attach(id, 2, independentProbe);
            if (!independentProbe.Entity.IsValid || independentProbe.Entity.WorldId == world.WorldId)
                throw new Exception("World identity not isolated");
        }

        using (var builtins = new BehaviourRuntime(world))
        {
            var rotating = new RotateDecoration(-90);
            builtins.Attach(id, 2, rotating);
            var baseline = rotating.Entity.Get<Transform2D>();
            builtins.FixedUpdate(.25f);
            if (Math.Abs(rotating.Entity.Get<Transform2D>().RotationDegrees -
                Math.IEEERemainder(baseline.RotationDegrees - 22.5, 360)) > .001)
                throw new Exception("Trusted rotation");
            var bobbing = new BobDecoration(1, 24);
            builtins.Attach(other, 1, bobbing);
            double origin = bobbing.Entity.Get<Transform2D>().Y;
            builtins.FixedUpdate(.25f);
            if (Math.Abs(bobbing.Entity.Get<Transform2D>().Y - (origin + 24)) > .001)
                throw new Exception("Trusted bob");
        }

        using var bounded = new BehaviourRuntime(world);
        for (int i = 0; i < BehaviourRuntime.MaxDiagnostics + 3; i++)
            bounded.Attach(id, 2, new Probe([], "create"));
        if (bounded.DrainDiagnostics().Length != BehaviourRuntime.MaxDiagnostics || bounded.DrainDiagnostics().Length != 0)
            throw new Exception("Unbounded diagnostics");
    }
}
