using System.Numerics;
using ProjectForge.GameSdk;

namespace ProjectForge.ManagedRuntime;

/// <summary>Host-owned adapter to the real world's entity lifetime; never owns a second ECS.</summary>
public interface IEntityLifetime
{
    /// <summary>Stable identity for the live world instance.</summary>
    Guid WorldId { get; }

    /// <summary>Checks world ownership and generation without returning native memory.</summary>
    bool IsAlive(EntityId entity, uint generation);
}

/// <summary>Optional host adapter for resolving a UUID to its actual current generation.</summary>
public interface IEntityResolver
{
    /// <summary>Returns the current live generation, never a guessed generation or a native pointer.</summary>
    bool TryResolve(EntityId id, out uint generation);
}

/// <summary>Optional host-owned stable catalogue of current entities, never an ECS storage view.</summary>
public interface IEntityCatalog
{
    /// <summary>Returns a bounded, scene-ordered snapshot of entity identities.</summary>
    IReadOnlyList<EntityId> SnapshotIds();
}

/// <summary>Accepts committed callback events from the exact authored binding.</summary>
public interface IWorldGraphIntEventHost
{
    /// <summary>Publish only after a callback succeeded; this adapter queues and never calls back into runtime.</summary>
    void QueueGraphIntEvent(Guid binding,EntityId source,string name,int value);
}

/// <summary>Optional host adapter to the same committed play-session integers used by visual logic.</summary>
public interface IWorldSessionIntHost
{
    /// <summary>Read an existing or initially zero key; validate the session's literal key contract.</summary>
    bool TryReadSessionInt(string key, out int value);
    /// <summary>Commit a single value without exceeding the owning session's capacity.</summary>
    bool TryWriteSessionInt(string key, int value);
}

/// <summary>Optional host interface for a read-only world-local movement snapshot.</summary>
public interface IWorldMovementReader
{
    /// <summary>Provides configured held movement actions, not raw keys or global input.</summary>
    bool TryReadMovement(out MovementInput input);
}

/// <summary>Optional read-only adapter for the current scene's authored tile solidity, not native colliders.</summary>
public interface IWorldTileNavigationReader
{
    /// <summary>Read the current map and return a copied complete route or completed miss.</summary>
    bool TryReadTilePath2D(in TileNavigationQuery2D query, out TileNavigationCell[] cells, out TileNavigationInfo info);
}

/// <summary>Optional conservative static-object navigation, separate from the authored TileMap-only API.</summary>
public interface IWorldStaticNavigationReader
{
    /// <summary>Read a complete bounded route using solid tiles and static object collider bounds.</summary>
    bool TryReadStaticPath2D(in TileNavigationQuery2D query,out TileNavigationCell[] cells,out TileNavigationInfo info);
}

/// <summary>Host-only ray intersection sample; a successful miss is default.</summary>
public readonly record struct WorldRaycastSample(bool HasHit, EntityId Entity, double X, double Y,
    float NormalX, float NormalY, float Fraction);

/// <summary>Optional host adapter for a finite segment query against live native physics geometry.</summary>
public interface IWorldRaycastReader
{
    /// <summary>Returns a copy of the nearest hit, or default on a completed miss.</summary>
    bool TryReadRaycast(in Raycast2DQuery query, out WorldRaycastSample sample);
}

/// <summary>Optional host adapter to the current scene's separate native 3D physics world.</summary>
public interface ISceneRaycast3DReader
{
    /// <summary>Returns only immutable validated scene-object data; a completed miss is default.</summary>
    bool TryReadRaycast3D(in Raycast3DQuery query, out Raycast3DHit sample);
}

/// <summary>Optional host adapter for the current collider's actual downward support sweep.</summary>
public interface ISceneGroundProbe3DReader
{
    /// <summary>Return an immutable support result; a completed miss is default.</summary>
    bool TryReadGroundProbe3D(in GroundProbe3DQuery query,out GroundProbe3DHit hit);
}

/// <summary>Optional host adapter to a bounded complete live 3D geometric overlap snapshot.</summary>
public interface ISceneSphereOverlap3DReader
{
    /// <summary>Return unique scene-local 3D UUIDs; a completed miss is an empty array.</summary>
    bool TryReadSphereOverlap3D(in SphereOverlap3DQuery query, out Scene3DObjectId[] objects);
}

/// <summary>Optional host adapter for the last completed solver contact cache of one live 3D body.</summary>
public interface ISceneLastStepContacts3DReader
{
    /// <summary>Returns unique live scene-local counterpart UUIDs or an empty completed snapshot.</summary>
    bool TryReadLastStepContacts3D(Scene3DObjectId objectId,out Scene3DObjectId[] objects);
}

/// <summary>Optional host adapter for persistent solver pairs and their fixed-tick transitions.</summary>
public interface ISceneContacts3DReader
{
    /// <summary>Returns unique live scene-local counterpart UUIDs or an empty completed snapshot.</summary>
    bool TryReadContacts3D(Scene3DObjectId objectId,Physics3DContactSet set,out Scene3DObjectId[] objects);
}

/// <summary>Optional host adapter for distinct non-solid 3D trigger pairs.</summary>
public interface ISceneSensorContacts3DReader
{
    /// <summary>Return unique live sensor counterpart UUIDs or an empty completed snapshot.</summary>
    bool TryReadSensorContacts3D(Scene3DObjectId objectId,Physics3DContactSet set,out Scene3DObjectId[] objects);
}

/// <summary>Optional host adapter for distinct temporary 3D constraint tokens; no native handles.</summary>
public interface ISceneDistanceJoint3DHost
{
    /// <summary>Create one live 3D constraint and return a nonzero runtime token.</summary>
    bool TryCreateDistanceJoint3D(in DistanceJoint3DDescription description,out Guid token);
    /// <summary>Read the current complete solver sample for this token without stepping.</summary>
    bool TryReadDistanceJoint3D(Guid token,out DistanceJoint3DState state);
    /// <summary>Release the exact live constraint represented by the token.</summary>
    bool TryDestroyDistanceJoint3D(Guid token);
}

/// <summary>Optional host adapter for immutable live native 3D physics body samples.</summary>
public interface IScenePhysics3DReader
{
    /// <summary>Read only the body belonging to this scene's authored 3D UUID.</summary>
    bool TryReadPhysicsBody3D(Scene3DObjectId objectId, out PhysicsBody3DState state);
}

/// <summary>Host command kinds; each value maps to a separately bounded native entry point.</summary>
public enum ScenePhysics3DCommandKind
{
    /// <summary>Replace world linear velocity.</summary>
    Velocity,
    /// <summary>Apply a center-of-mass linear impulse.</summary>
    Impulse,
    /// <summary>Replace world angular velocity.</summary>
    AngularVelocity,
    /// <summary>Apply a world angular impulse.</summary>
    AngularImpulse
}

/// <summary>Optional host adapter for validated commands on a live dynamic 3D body.</summary>
public interface IScenePhysics3DWriter
{
    /// <summary>Mutate only solver-owned state, never an authored scene or a 2D entity.</summary>
    bool TryWritePhysicsBody3D(Scene3DObjectId objectId, ScenePhysics3DCommandKind kind, Vector3 value);
}

/// <summary>Optional host adapter for live oriented rectangle overlap, not a sensor/contact snapshot.</summary>
public interface IWorldAreaReader
{
    /// <summary>Returns a complete ordered snapshot of identities from the owning native solver.</summary>
    bool TryReadArea(in OverlapArea2DQuery query, out EntityId[] entities);
}

/// <summary>Host-only snapshot of a live authored distance constraint, without native handles.</summary>
public readonly record struct WorldDistanceJointSample(EntityId Target, double RestLength, double CurrentLength,
    bool Spring, bool CollideConnected, Guid Token = default);

/// <summary>Optional host adapter for distance constraint solver state.</summary>
public interface IWorldDistanceJointReader
{
    /// <summary>Reads a live joint owned by this exact entity generation.</summary>
    bool TryReadDistanceJoint(EntityId entity, uint generation, out WorldDistanceJointSample sample);
    /// <summary>Resolves an opaque host identity to its current owner and live constraint.</summary>
    bool TryReadDistanceJoint(Guid token, out EntityId owner, out WorldDistanceJointSample sample)
    { owner = default; sample = default; return false; }

}

/// <summary>Optional host adapter for temporary, world-local joint mutation.</summary>
public interface IWorldDistanceJointWriter
{
    /// <summary>Creates a constraint using validated live endpoints, returning a unique opaque identity.</summary>
    bool TryCreateDistanceJoint(in DistanceJoint2DDescription description, out Guid token);
    /// <summary>Destroys precisely the constraint identified by this opaque identity.</summary>
    bool TryDestroyDistanceJoint(Guid token);
}

/// <summary>Optional host adapter for world-local dynamic body commands, with native SI units.</summary>
public interface IWorldPhysicsBodyWriter
{
    /// <summary>Attempts to set a validated dynamic body's linear velocity.</summary>
    bool TrySetPhysicsVelocity(EntityId entity, uint generation, float x, float y);
    /// <summary>Attempts to apply a center-of-mass impulse to a validated dynamic body.</summary>
    bool TryApplyPhysicsImpulse(EntityId entity, uint generation, float x, float y);
    /// <summary>Optional angular command; older host adapters remain source-compatible.</summary>
    bool TrySetPhysicsAngularVelocity(EntityId entity, uint generation, float value) => false;
    /// <summary>Optional angular impulse command.</summary>
    bool TryApplyPhysicsAngularImpulse(EntityId entity, uint generation, float value) => false;
}

/// <summary>Optional host adapter for the owning solver's bounded solid-contact snapshot.</summary>
public interface IEntitySolidContactReader
{
    /// <summary>Returns unique contact identities from the latest completed step, not a sensor or overlap query.</summary>
    bool TryReadSolidContacts(EntityId entity, uint generation, out EntityId[] contacts);
}

/// <summary>Optional adapter for a native sensor body's bounded last-step visitor snapshot.</summary>
public interface IEntitySensorOverlapReader
{
    /// <summary>Returns unique non-sensor visitor identities, or false if unavailable.</summary>
    bool TryReadSensorOverlaps(EntityId sensor, uint generation, out EntityId[] visitors);
}

/// <summary>Optional typed read adapter to the real ECS; returned components are copies.</summary>
public interface IEntityComponentReader
{
    /// <summary>Returns a supported component value for a validated live identity.</summary>
    bool TryRead<T>(EntityId entity, uint generation, out T value) where T : struct, IComponent;
}

/// <summary>Optional typed write adapter; implementations replace existing components only.</summary>
public interface IEntityComponentWriter
{
    /// <summary>Attempts to apply a value to a supported, validated live component.</summary>
    bool TryWrite<T>(EntityId entity, uint generation, in T value) where T : struct, IComponent;
}

/// <summary>Bounded diagnostic for a construction or callback exception, tied to the intended entity.</summary>
/// <param name="CorrelationId">Unique diagnostic identity.</param>
/// <param name="BindingId">Runtime binding token; empty when construction failed before attachment.</param>
/// <param name="Entity">Stable entity UUID.</param>
/// <param name="Assembly">Behaviour assembly name.</param>
/// <param name="Type">Behaviour type name.</param>
/// <param name="Callback">Failed lifecycle phase.</param>
/// <param name="Message">Bounded exception details.</param>
/// <param name="StackTrace">Bounded managed stack trace.</param>
public sealed record BehaviourDiagnostic(Guid CorrelationId, Guid BindingId, EntityId Entity,
    string Assembly, string Type, string Callback, string Message, string StackTrace);

/// <summary>Read-only copy of one binding for editor diagnostics; no entity handle escapes the dispatcher.</summary>
public sealed record BehaviourBindingSnapshot(Guid BindingId, EntityId Entity, string Type,
    bool Enabled, bool Started, bool Faulted)
{
    /// <summary>Present only for a trusted built-in tile route; existing lifecycle fields retain their contract.</summary>
    public TileRouteTravelSnapshot? Route {get;init;}
}

/// <summary>
/// Simulation-thread lifecycle dispatcher. Accepts already-created trusted behaviours only;
/// assembly discovery, compilation, loading, security policy and native adapter are separate stages.
/// </summary>
public sealed class BehaviourRuntime : IDisposable, IEntityLease
{
    private sealed class Entry(Guid id, GameBehaviour behaviour)
    {
        internal readonly Guid Id = id;
        internal readonly GameBehaviour Behaviour = behaviour;
        internal bool Enabled, Started, Faulted;
        internal readonly bool ObservesContacts = behaviour.HasSolidContactCallbacks;
        internal Entity[] PreviousContacts = [];
        internal readonly bool ObservesSensors = behaviour.HasSensorCallbacks;
        internal Entity[] PreviousVisitors = [];
    }

    /// <summary>Only the restricted SDK interface escapes; the mutable dispatcher remains host-owned.</summary>
    private sealed class WorldView(BehaviourRuntime owner) : IWorld
    {
        public Guid Id => owner.WorldId;

        /// <summary>Rejects absent, stale, wrong-thread, disposed and cross-world resolver results.</summary>
        public bool TryGetEntity(EntityId id, out Entity entity)
        {
            entity = default;
            if (owner._disposed || Environment.CurrentManagedThreadId != owner._ownerThread ||
                id.Value == Guid.Empty || owner._world.WorldId != Id ||
                owner._world is not IEntityResolver resolver || !resolver.TryResolve(id, out uint generation) ||
                !((IEntityLease)owner).IsAlive(id, generation)) return false;
            entity = new Entity(owner, id, generation);
            return true;
        }

        /// <summary>Finds live entities with the requested component in stable host order.</summary>
        public EntityQuery<T> Query<T>() where T : struct, IComponent =>
            new(SnapshotWhere(entity => entity.TryGet<T>(out _)));

        /// <summary>Requires both types without creating or changing any components.</summary>
        public EntityQuery<T1, T2> Query<T1, T2>() where T1 : struct, IComponent where T2 : struct, IComponent =>
            new(SnapshotWhere(entity => entity.TryGet<T1>(out _) && entity.TryGet<T2>(out _)));

        /// <summary>Creates a bounded array of verified handles; duplicate catalogue identities are ignored.</summary>
        private Entity[] SnapshotWhere(Func<Entity, bool> matches)
        {
            if (owner._disposed || Environment.CurrentManagedThreadId != owner._ownerThread ||
                owner._world.WorldId != Id || owner._world is not IEntityCatalog catalog) return [];
            var ids = catalog.SnapshotIds();
            if (ids.Count > MaxQueryEntities) throw new InvalidOperationException("Entity query limit.");
            var entities = new List<Entity>();
            var seen = new HashSet<EntityId>();
            for (int i = 0; i < ids.Count; i++)
            {
                var id = ids[i];
                if (seen.Add(id) && TryGetEntity(id, out var entity) && matches(entity)) entities.Add(entity);
            }
            return entities.ToArray();
        }

        /// <summary>Read committed graph/session state only on the owning simulation thread.</summary>
        public bool TryReadSessionInt(string key, out int value)
        {
            value = 0;
            if (owner._disposed || Environment.CurrentManagedThreadId != owner._ownerThread || owner._world.WorldId != Id ||
                owner._world is not IWorldSessionIntHost host || !host.TryReadSessionInt(key, out int read)) return false;
            value = read;
            return true;
        }

        /// <summary>Write a committed value between callbacks; stale/foreign/thread-invalid views cannot mutate the session.</summary>
        public bool TryWriteSessionInt(string key, int value) =>
            !owner._disposed && Environment.CurrentManagedThreadId == owner._ownerThread && owner._world.WorldId == Id &&
            owner._world is IWorldSessionIntHost host && host.TryWriteSessionInt(key, value);

        /// <summary>Returns the current owning-world sample only on its simulation thread.</summary>
        public bool TryGetMovementInput(out MovementInput input)
        {
            input = default;
            return !owner._disposed && Environment.CurrentManagedThreadId == owner._ownerThread &&
                owner._world.WorldId == Id && owner._world is IWorldMovementReader reader &&
                reader.TryReadMovement(out input);
        }
        /// <summary>Validate the complete bounded route before exposing any cells to a script.</summary>
        public bool TryFindTilePath2D(in TileNavigationQuery2D query, Span<TileNavigationCell> destination, out TileNavigationInfo info)=>
            TryFindPath2D(in query,destination,false,out info);
        public bool TryFindStaticPath2D(in TileNavigationQuery2D query,Span<TileNavigationCell> destination,out TileNavigationInfo info)=>
            TryFindPath2D(in query,destination,true,out info);

        private bool TryFindPath2D(in TileNavigationQuery2D query,Span<TileNavigationCell> destination,bool includeStatic,out TileNavigationInfo info)
        {
            info=default;
            if(owner._disposed||Environment.CurrentManagedThreadId!=owner._ownerThread||owner._world.WorldId!=Id||!query.IsValid)return false;
            TileNavigationCell[] cells;TileNavigationInfo sample;
            if(includeStatic)
            {
                if(owner._world is not IWorldStaticNavigationReader staticReader||
                   !staticReader.TryReadStaticPath2D(in query,out cells,out sample))return false;
            }
            else if(owner._world is not IWorldTileNavigationReader reader||
                    !reader.TryReadTilePath2D(in query,out cells,out sample))return false;
            if(cells is null||
                sample.CellSize is <8 or >256||sample.RequiredCount!=cells.Length||cells.Length>query.Width*query.Height||
                sample.Explored<0||sample.Explored>query.Width*query.Height||sample.Status is <TileNavigationStatus.Found or >TileNavigationStatus.Unreachable)
                return false;
            bool inside=query.Contains(query.Start)&&query.Contains(query.Goal);
            if(sample.Status==TileNavigationStatus.Found)
            {
                if(!inside||cells.Length==0||cells[0]!=query.Start||cells[^1]!=query.Goal)return false;
                var seen=new HashSet<TileNavigationCell>();
                for(int i=0;i<cells.Length;i++)
                {
                    if(!query.Contains(cells[i])||!seen.Add(cells[i]))return false;
                    if(i>0&&Math.Abs((long)cells[i].X-cells[i-1].X)+Math.Abs((long)cells[i].Y-cells[i-1].Y)!=1)return false;
                }
            }
            else if(cells.Length!=0||(sample.Status==TileNavigationStatus.OutsideBounds)==inside)return false;
            info=sample;
            if(cells.Length>destination.Length)return false;
            cells.AsSpan().CopyTo(destination);
            return true;
        }

        /// <summary>Checks world ownership, optional exclusion and the complete host sample before returning it.</summary>
        public bool TryRaycast2D(in Raycast2DQuery query, out Raycast2DHit hit)
        {
            hit = default;
            if (owner._disposed || Environment.CurrentManagedThreadId != owner._ownerThread ||
                owner._world.WorldId != Id || !query.IsValid ||
                owner._world is not IWorldRaycastReader reader) return false;
            if (query.Ignore.WorldId != Guid.Empty || query.Ignore.Id.Value != Guid.Empty)
            {
                if (query.Ignore.WorldId != Id || !query.Ignore.IsValid ||
                    !TryGetEntity(query.Ignore.Id, out var ignored) ||
                    ignored.Generation != query.Ignore.Generation) return false;
            }
            if (!reader.TryReadRaycast(in query, out var sample)) return false;
            if (!sample.HasHit) return sample == default;
            float normalSquared = sample.NormalX * sample.NormalX + sample.NormalY * sample.NormalY;
            if (sample.Entity.Value == Guid.Empty || sample.Entity == query.Ignore.Id ||
                !double.IsFinite(sample.X) || !double.IsFinite(sample.Y) ||
                !float.IsFinite(normalSquared) || normalSquared is < .98f or > 1.02f ||
                !float.IsFinite(sample.Fraction) || sample.Fraction is <= 0 or > 1 ||
                !TryGetEntity(sample.Entity, out var entity)) return false;
            hit = new(true, entity, sample.X, sample.Y, sample.NormalX, sample.NormalY, sample.Fraction);
            return true;
        }

        /// <summary>Validate the scene-local query, owner thread and immutable solver sample before publishing it.</summary>
        public bool TryRaycast3D(in Raycast3DQuery query, out Raycast3DHit hit)
        {
            hit = default;
            if (owner._disposed || Environment.CurrentManagedThreadId != owner._ownerThread ||
                owner._world.WorldId != Id || !query.IsValid ||
                owner._world is not ISceneRaycast3DReader reader ||
                !reader.TryReadRaycast3D(in query, out var sample)) return false;
            if (!sample.HasHit) return sample == default;
            if (sample.Object.Value == Guid.Empty || sample.Object == query.Ignore ||
                !float.IsFinite(sample.Fraction) || sample.Fraction is < 0 or > 1) return false;
            var expected = query.Start + (query.End - query.Start) * sample.Fraction;
            float error = Vector3.DistanceSquared(expected, sample.Point);
            float normalSquared = sample.Normal.LengthSquared();
            if (!float.IsFinite(error) || error > 1e-6f || !float.IsFinite(normalSquared) ||
                (sample.Fraction == 0 ? sample.Normal != Vector3.Zero : normalSquared is < .98f or > 1.02f))
                return false;
            hit = sample;
            return true;
        }

        /// <summary>Validate the owning world, thread and immutable ground result before publishing.</summary>
        public bool TryProbeGround3D(in GroundProbe3DQuery query,out GroundProbe3DHit hit)
        {
            hit=default;
            if(owner._disposed||Environment.CurrentManagedThreadId!=owner._ownerThread||owner._world.WorldId!=Id||
                !query.IsValid||owner._world is not ISceneGroundProbe3DReader reader||
                !reader.TryReadGroundProbe3D(in query,out var sample)||!sample.IsValidFor(in query))return false;
            hit=sample;return true;
        }

        /// <summary>Validate the owner, query and complete bounded 3D result before copying into the caller's span.</summary>
        public bool TryOverlapSphere3D(in SphereOverlap3DQuery query,Span<Scene3DObjectId> destination,out int requiredCount)
        {
            requiredCount=0;
            if(owner._disposed||Environment.CurrentManagedThreadId!=owner._ownerThread||owner._world.WorldId!=Id||
                !query.IsValid||owner._world is not ISceneSphereOverlap3DReader reader||
                !reader.TryReadSphereOverlap3D(in query,out var ids)||ids is null||ids.Length>256)return false;
            var seen=new HashSet<Scene3DObjectId>();
            foreach(var id in ids)
                if(id.Value==Guid.Empty||id==query.Ignore||!seen.Add(id))return false;
            requiredCount=ids.Length;
            if(destination.Length<requiredCount)return false;
            ids.AsSpan().CopyTo(destination);return true;
        }

        /// <summary>Validate lifetime and the full contact sample before atomically copying caller-owned output.</summary>
        public bool TryGetLastStepContacts3D(Scene3DObjectId objectId,Span<Scene3DObjectId> destination,out int requiredCount)
        {
            requiredCount=0;
            if(owner._disposed||Environment.CurrentManagedThreadId!=owner._ownerThread||owner._world.WorldId!=Id||
                objectId.Value==Guid.Empty||owner._world is not ISceneLastStepContacts3DReader reader||
                !reader.TryReadLastStepContacts3D(objectId,out var ids)||ids is null||ids.Length>255)return false;
            var seen=new HashSet<Scene3DObjectId>();
            foreach(var id in ids)if(id.Value==Guid.Empty||id==objectId||!seen.Add(id))return false;
            requiredCount=ids.Length;
            if(destination.Length<requiredCount)return false;
            ids.AsSpan().CopyTo(destination);return true;
        }

        /// <summary>Validate lifetime and the full contact sample before atomically copying caller-owned output.</summary>
        public bool TryGetContacts3D(Scene3DObjectId objectId,Physics3DContactSet set,Span<Scene3DObjectId> destination,out int requiredCount)
        {
            requiredCount=0;
            if(owner._disposed||Environment.CurrentManagedThreadId!=owner._ownerThread||owner._world.WorldId!=Id||
                objectId.Value==Guid.Empty||set is not (Physics3DContactSet.Active or Physics3DContactSet.Began or Physics3DContactSet.Ended)||owner._world is not ISceneContacts3DReader reader||
                !reader.TryReadContacts3D(objectId,set,out var ids)||ids is null||ids.Length>255)return false;
            var seen=new HashSet<Scene3DObjectId>();
            foreach(var id in ids)if(id.Value==Guid.Empty||id==objectId||!seen.Add(id))return false;
            requiredCount=ids.Length;
            if(destination.Length<requiredCount)return false;
            ids.AsSpan().CopyTo(destination);return true;
        }

        /// <summary>Validate world lifetime and the full sensor snapshot before any caller-owned write.</summary>
        public bool TryGetSensorContacts3D(Scene3DObjectId objectId,Physics3DContactSet set,Span<Scene3DObjectId> destination,out int requiredCount)
        {
            requiredCount=0;
            if(owner._disposed||Environment.CurrentManagedThreadId!=owner._ownerThread||owner._world.WorldId!=Id||
                objectId.Value==Guid.Empty||set is not (Physics3DContactSet.Active or Physics3DContactSet.Began or Physics3DContactSet.Ended)||owner._world is not ISceneSensorContacts3DReader reader||
                !reader.TryReadSensorContacts3D(objectId,set,out var ids)||ids is null||ids.Length>255)return false;
            var seen=new HashSet<Scene3DObjectId>();
            foreach(var id in ids)if(id.Value==Guid.Empty||id==objectId||!seen.Add(id))return false;
            requiredCount=ids.Length;
            if(destination.Length<requiredCount)return false;
            ids.AsSpan().CopyTo(destination);return true;
        }

        /// <summary>Create a validated joint in the current scene; both endpoints must be live and distinct.</summary>
        public bool TryCreateDistanceJoint3D(in DistanceJoint3DDescription description,out DistanceJoint3DHandle joint)
        {
            joint=default;
            if(!description.IsValid||!TryGetPhysicsBody3D(description.First,out var first)||
                !TryGetPhysicsBody3D(description.Second,out var second)||
                (first.Motion!=PhysicsBody3DMotion.Dynamic&&second.Motion!=PhysicsBody3DMotion.Dynamic)||
                owner._world is not ISceneDistanceJoint3DHost host||!host.TryCreateDistanceJoint3D(in description,out var token)||token==Guid.Empty)return false;
            joint=new(this,token);return true;
        }

        /// <summary>World-view identity and current simulation-thread guard precede all solver access.</summary>
        public bool TryReadDistanceJoint3D(DistanceJoint3DHandle joint,out DistanceJoint3DState state)
        {
            state=default;
            if(owner._disposed||Environment.CurrentManagedThreadId!=owner._ownerThread||owner._world.WorldId!=Id||
                !joint.BelongsTo(this)||owner._world is not ISceneDistanceJoint3DHost host||
                !host.TryReadDistanceJoint3D(joint.Token,out var sample)||!sample.IsValid)return false;
            state=sample;return true;
        }

        /// <summary>Release precisely the constraint created by this world view, not a body.</summary>
        public bool TryDestroyDistanceJoint3D(DistanceJoint3DHandle joint)=>
            !owner._disposed&&Environment.CurrentManagedThreadId==owner._ownerThread&&owner._world.WorldId==Id&&
            joint.BelongsTo(this)&&owner._world is ISceneDistanceJoint3DHost host&&host.TryDestroyDistanceJoint3D(joint.Token);

        /// <summary>Validate the world, exact 3D UUID, owner thread and immutable body state.</summary>
        public bool TryGetPhysicsBody3D(Scene3DObjectId objectId, out PhysicsBody3DState state)
        {
            state=default;
            if(owner._disposed||Environment.CurrentManagedThreadId!=owner._ownerThread||
                owner._world.WorldId!=Id||objectId.Value==Guid.Empty||
                owner._world is not IScenePhysics3DReader reader||
                !reader.TryReadPhysicsBody3D(objectId,out var sample)||sample.Object!=objectId||!sample.IsValid)return false;
            state=sample;return true;
        }

        /// <summary>Reject invalid commands before delegation; use only the live verified dynamic body.</summary>
        private bool TryPhysics3DCommand(Scene3DObjectId objectId,ScenePhysics3DCommandKind kind,Vector3 value,float limit)
        {
            if(!(Math.Abs(value.X)<=limit&&Math.Abs(value.Y)<=limit&&Math.Abs(value.Z)<=limit)||
                !TryGetPhysicsBody3D(objectId,out var state)||state.Motion!=PhysicsBody3DMotion.Dynamic||
                owner._world is not IScenePhysics3DWriter writer)return false;
            return writer.TryWritePhysicsBody3D(objectId,kind,value);
        }

        /// <summary>Set world linear velocity in metres/second.</summary>
        public bool TrySetPhysicsVelocity3D(Scene3DObjectId objectId,Vector3 velocity)=>
            TryPhysics3DCommand(objectId,ScenePhysics3DCommandKind.Velocity,velocity,100);
        /// <summary>Apply center-of-mass impulse in newton-seconds.</summary>
        public bool TryApplyPhysicsImpulse3D(Scene3DObjectId objectId,Vector3 impulse)=>
            TryPhysics3DCommand(objectId,ScenePhysics3DCommandKind.Impulse,impulse,10000);
        /// <summary>Set world angular velocity in radians/second.</summary>
        public bool TrySetPhysicsAngularVelocity3D(Scene3DObjectId objectId,Vector3 velocity)=>
            TryPhysics3DCommand(objectId,ScenePhysics3DCommandKind.AngularVelocity,velocity,25);
        /// <summary>Apply world angular impulse in kg·m²/s.</summary>
        public bool TryApplyPhysicsAngularImpulse3D(Scene3DObjectId objectId,Vector3 impulse)=>
            TryPhysics3DCommand(objectId,ScenePhysics3DCommandKind.AngularImpulse,impulse,10000);

        /// <summary>Only publish a complete bounded, generation-validated area snapshot.</summary>
        public bool TryOverlapArea2D(in OverlapArea2DQuery query, Span<Entity> destination, out int requiredCount)
        {
            requiredCount = 0;
            if (owner._disposed || Environment.CurrentManagedThreadId != owner._ownerThread ||
                owner._world.WorldId != Id || !query.IsValid ||
                owner._world is not IWorldAreaReader reader) return false;
            if (query.Ignore.WorldId != Guid.Empty || query.Ignore.Id.Value != Guid.Empty)
            {
                if (query.Ignore.WorldId != Id || !query.Ignore.IsValid ||
                    !TryGetEntity(query.Ignore.Id, out var ignored) ||
                    ignored.Generation != query.Ignore.Generation) return false;
            }
            if (!reader.TryReadArea(in query, out var ids) || ids is null || ids.Length > MaxQueryEntities)
                return false;
            if (ids.Length == 0) return true;
            var entities = new Entity[ids.Length];
            var seen = new HashSet<EntityId>();
            for (int i = 0; i < ids.Length; i++)
                if (ids[i] == query.Ignore.Id || !seen.Add(ids[i]) || !TryGetEntity(ids[i], out entities[i]))
                    return false;
            requiredCount = entities.Length;
            if (destination.Length < requiredCount) return false;
            entities.AsSpan().CopyTo(destination);
            return true;
        }
        /// <summary>Rejects wrong-thread, stale or foreign entity leases.</summary>
        private bool TryGetLiveEntity(Entity entity, out Entity current)
        {
            current = default;
            return !owner._disposed && Environment.CurrentManagedThreadId == owner._ownerThread &&
                owner._world.WorldId == Id && entity.WorldId == Id && entity.IsValid &&
                TryGetEntity(entity.Id, out current) && current.Generation == entity.Generation;
        }

        /// <summary>Validates the host sample, resolving both generations before exposing it.</summary>
        private bool PublishJoint(Entity current, in WorldDistanceJointSample sample, out DistanceJoint2DState state)
        {
            state = default;
            if (sample.Target == current.Id || !TryGetEntity(sample.Target, out var target) ||
                !double.IsFinite(sample.RestLength) || sample.RestLength <= 0 ||
                !double.IsFinite(sample.CurrentLength) || sample.CurrentLength < 0) return false;
            state = new(current, target, sample.RestLength, sample.CurrentLength, sample.Spring, sample.CollideConnected)
            { Handle = sample.Token == Guid.Empty ? default : new DistanceJoint2DHandle(this, sample.Token) };
            return true;
        }

        /// <summary>Checks owning world, thread and live endpoints before publishing solver state.</summary>
        public bool TryGetDistanceJoint2D(Entity entity, out DistanceJoint2DState state)
        {
            state = default;
            return TryGetLiveEntity(entity, out var current) &&
                owner._world is IWorldDistanceJointReader reader &&
                reader.TryReadDistanceJoint(entity.Id, entity.Generation, out var sample) &&
                PublishJoint(current, in sample, out state);
        }

        /// <summary>Creates a temporary joint only for current distinct endpoints on this simulation thread.</summary>
        public bool TryCreateDistanceJoint2D(in DistanceJoint2DDescription description, out DistanceJoint2DHandle joint)
        {
            joint = default;
            if (!description.IsValid || description.Owner.Id == description.Target.Id ||
                !TryGetLiveEntity(description.Owner, out _) || !TryGetLiveEntity(description.Target, out _) ||
                owner._world is not IWorldDistanceJointWriter writer || owner._world is not IWorldDistanceJointReader ||
                !writer.TryCreateDistanceJoint(in description, out Guid token) || token == Guid.Empty) return false;
            joint = new(this, token);
            return true;
        }

        /// <summary>Reads exactly the constraint represented by the opaque identity.</summary>
        public bool TryReadDistanceJoint2D(DistanceJoint2DHandle joint, out DistanceJoint2DState state)
        {
            state = default;
            return !owner._disposed && Environment.CurrentManagedThreadId == owner._ownerThread &&
                owner._world.WorldId == Id && joint.BelongsTo(this) && owner._world is IWorldDistanceJointReader reader &&
                reader.TryReadDistanceJoint(joint.Token, out var id, out var sample) && sample.Token == joint.Token &&
                TryGetEntity(id, out var current) && PublishJoint(current, in sample, out state);
        }

        /// <summary>Rejects non-finite/out-of-domain commands before reaching the host.</summary>
        private static bool ValidPhysicsVector(float x, float y) =>
            float.IsFinite(x) && float.IsFinite(y) && Math.Abs(x) <= 10000 && Math.Abs(y) <= 10000;

        /// <summary>Sets solver velocity only through an optional host writer and a live local identity.</summary>
        public bool TrySetPhysicsVelocity2D(Entity entity, float x, float y) =>
            ValidPhysicsVector(x,y) && TryGetLiveEntity(entity,out _) &&
            owner._world is IWorldPhysicsBodyWriter writer &&
            writer.TrySetPhysicsVelocity(entity.Id,entity.Generation,x,y);

        /// <summary>Applies a physical impulse without writing the ECS pose.</summary>
        public bool TryApplyPhysicsImpulse2D(Entity entity, float x, float y) =>
            ValidPhysicsVector(x,y) && TryGetLiveEntity(entity,out _) &&
            owner._world is IWorldPhysicsBodyWriter writer &&
            writer.TryApplyPhysicsImpulse(entity.Id,entity.Generation,x,y);

        /// <summary>Sets free-body angular speed only on the current simulation thread and world.</summary>
        public bool TrySetPhysicsAngularVelocity2D(Entity entity, float radiansPerSecond) =>
            ValidPhysicsVector(radiansPerSecond,0) && TryGetLiveEntity(entity,out _) &&
            owner._world is IWorldPhysicsBodyWriter writer &&
            writer.TrySetPhysicsAngularVelocity(entity.Id,entity.Generation,radiansPerSecond);

        /// <summary>Applies angular impulse using validated current identity and SI units.</summary>
        public bool TryApplyPhysicsAngularImpulse2D(Entity entity, float impulse) =>
            ValidPhysicsVector(impulse,0) && TryGetLiveEntity(entity,out _) &&
            owner._world is IWorldPhysicsBodyWriter writer &&
            writer.TryApplyPhysicsAngularImpulse(entity.Id,entity.Generation,impulse);

        /// <summary>Checks identity before destroying; no stale handle can break a replacement.</summary>
        public bool TryDestroyDistanceJoint2D(DistanceJoint2DHandle joint) =>
            TryReadDistanceJoint2D(joint, out _) && owner._world is IWorldDistanceJointWriter writer &&
            writer.TryDestroyDistanceJoint(joint.Token);

    }

    private readonly IWorld _worldView;
    private readonly IEntityLifetime _world;
    private readonly int _ownerThread = Environment.CurrentManagedThreadId;
    private readonly List<Entry> _entries = [];
    private Entry? _emittingEntry;
    private List<(string Name,int Value)>? _callbackEvents;
    private readonly Queue<BehaviourDiagnostic> _diagnostics = new();
    private bool _dispatching, _disposed;
    private long _revision;

    /// <summary>Upper bound on a world's active script instances.</summary>
    public const int MaxBindings = 4096;

    /// <summary>Maximum identities examined by a single snapshot query; matches the current scene limit.</summary>
    public const int MaxQueryEntities = 4096;

    /// <summary>Most recent diagnostics retained per world until drained.</summary>
    public const int MaxDiagnostics = 256;

    /// <summary>Creates a dispatcher for an existing world on its simulation thread.</summary>
    public BehaviourRuntime(IEntityLifetime world)
    {
        _world = world ?? throw new ArgumentNullException(nameof(world));
        WorldId = world.WorldId;
        _worldView = new WorldView(this);
        if (WorldId == Guid.Empty) throw new ArgumentException("World identity is empty.", nameof(world));
    }

    /// <summary>Owning world identity, retained after teardown for diagnostics.</summary>
    public Guid WorldId { get; }

    /// <summary>Number of registered bindings, including disabled or quarantined instances.</summary>
    public int BindingCount { get { VerifyAccess(); return _entries.Count; } }

    /// <summary>Changes on binding creation, removal, enable, start or exception; not on every callback.</summary>
    public long Revision { get { VerifyAccess(); return _revision; } }

    /// <summary>Returns a fresh immutable-state snapshot for the editor on the simulation thread.</summary>
    public BehaviourBindingSnapshot[] InspectBindings()
    {
        VerifyAccess();
        return _entries.Select(entry => new BehaviourBindingSnapshot(entry.Id, entry.Behaviour.Entity.Id,
            entry.Behaviour.GetType().Name, entry.Enabled, entry.Started, entry.Faulted)
            {Route=(entry.Behaviour as TileRouteDecoration)?.InspectTravel()}).ToArray();
    }

    IWorld IEntityLease.World => _worldView;

    bool IEntityLease.IsAlive(EntityId id, uint generation) => !_disposed &&
        Environment.CurrentManagedThreadId == _ownerThread && id.Value != Guid.Empty && generation != 0 &&
        _world.WorldId == WorldId && _world.IsAlive(id, generation);

    bool IEntityLease.TryRead<T>(EntityId id, uint generation, out T value)
    {
        value = default;
        return ((IEntityLease)this).IsAlive(id, generation) &&
            _world is IEntityComponentReader reader && reader.TryRead(id, generation, out value);
    }

    bool IEntityLease.TryWrite<T>(EntityId id, uint generation, in T value) =>
        ((IEntityLease)this).IsAlive(id, generation) &&
        _world is IEntityComponentWriter writer && writer.TryWrite(id, generation, in value);

    /// <summary>Validates the snapshot and every generation before publishing any destination elements.</summary>
    /// <summary>Permit only the exact active callback on the simulation thread; buffer until its success.</summary>
    bool IEntityLease.TryEmitGraphIntEvent(GameBehaviour behaviour,string name,int value)
    {
        if(Environment.CurrentManagedThreadId!=_ownerThread||_disposed||_emittingEntry is not { } entry||
            !ReferenceEquals(entry.Behaviour,behaviour)||!entry.Enabled||entry.Faulted||!behaviour.Entity.IsValid||
            _world is not IWorldGraphIntEventHost||name is not {Length:>0 and <=48}||
            name.Any(c=>!char.IsLetterOrDigit(c)&&c is not ('_' or '-' or '.')))return false;
        if((_callbackEvents?.Count??0)>=16)return false;
        (_callbackEvents??=new(16)).Add((name,value));return true;
    }

    bool IEntityLease.TryReadSolidContacts(EntityId id, uint generation, Span<Entity> destination, out int requiredCount) =>
        TryCopyNeighborSnapshot(id, generation, false, destination, out requiredCount);

    bool IEntityLease.TryReadSensorOverlaps(EntityId id, uint generation, Span<Entity> destination, out int requiredCount) =>
        TryCopyNeighborSnapshot(id, generation, true, destination, out requiredCount);

    /// <summary>Maintains identical caller-buffer semantics for contact and sensor snapshots.</summary>
    private bool TryCopyNeighborSnapshot(EntityId id, uint generation, bool sensor, Span<Entity> destination, out int requiredCount)
    {
        requiredCount = 0;
        if (!TryResolveNeighborSnapshot(id, generation, sensor, out var resolved)) return false;
        requiredCount = resolved.Length;
        if (destination.Length < requiredCount) return false;
        resolved.AsSpan().CopyTo(destination);
        return true;
    }

    /// <summary>Produces a complete validated snapshot; failures are not equivalent to no contacts.</summary>
    private bool TryResolveNeighborSnapshot(EntityId id, uint generation, bool sensor, out Entity[] resolved)
    {
        resolved = [];
        if (!((IEntityLease)this).IsAlive(id, generation)) return false;
        EntityId[]? contacts = null;
        bool read = sensor
            ? _world is IEntitySensorOverlapReader overlapReader && overlapReader.TryReadSensorOverlaps(id, generation, out contacts)
            : _world is IEntitySolidContactReader reader && reader.TryReadSolidContacts(id, generation, out contacts);
        if (!read || contacts is null || contacts.Length > MaxQueryEntities) return false;
        if (contacts.Length == 0) return true;
        var entities = new Entity[contacts.Length];
        var seen = new HashSet<EntityId>();
        for (int i = 0; i < contacts.Length; i++)
            if (contacts[i] == id || !seen.Add(contacts[i]) || !_worldView.TryGetEntity(contacts[i], out entities[i]))
                return false;
        resolved = entities;
        return true;
    }

    /// <summary>Attaches a fresh behaviour instance and executes create/optional enable on the owner thread.</summary>
    public Guid Attach(EntityId entity, uint generation, GameBehaviour behaviour, bool enabled = true) =>
        Attach(entity, generation, behaviour, enabled, null);

    /// <summary>Attach with a defensive immutable snapshot of the authored object inputs.</summary>
    public Guid Attach(EntityId entity, uint generation, GameBehaviour behaviour, bool enabled,
        IReadOnlyDictionary<string, int>? authoringParameters, Action<Guid>? registerBinding = null)
    {
        VerifyAccess();
        ArgumentNullException.ThrowIfNull(behaviour);
        if (_entries.Count >= MaxBindings) throw new InvalidOperationException("Behaviour binding limit.");
        behaviour.Bind(new Entity(this, entity, generation), authoringParameters);
        var entry = new Entry(Guid.NewGuid(), behaviour);
        registerBinding?.Invoke(entry.Id); // Host registers the exact authored endpoint identity before OnCreate.
        _entries.Add(entry);
        _revision++;
        if (Invoke(entry, "OnCreate", behaviour.Create) && enabled) EnableEntry(entry);
        return entry.Id;
    }

    /// <summary>Report an approved behaviour constructor failure without creating a fictitious binding or invoking callbacks.</summary>
    public void RecordConstructionFailure(EntityId entity, Type type, Exception error)
    {
        VerifyAccess();
        _revision++;
        EnqueueDiagnostic(Guid.Empty, entity, type, "Constructor", error);
    }

    /// <summary>Record a bounded host configuration warning for a live binding without faulting or disabling it.</summary>
    public void RecordConfigurationWarning(Guid binding,string message)
    {
        VerifyAccess();
        if(Find(binding) is not {} entry)return;
        _revision++;
        EnqueueDiagnostic(entry.Id,entry.Behaviour.Entity.Id,entry.Behaviour.GetType(),"Configuration",new InvalidOperationException(message));
    }

    /// <summary>Changes enable state; faulted instances stay quarantined until destroyed.</summary>
    public bool SetEnabled(Guid binding, bool enabled)
    {
        VerifyAccess();
        if (Find(binding) is not { } entry) return false;
        if (!entry.Behaviour.Entity.IsValid) { DestroyEntry(entry); return false; }
        if (entry.Faulted) return false;
        if (enabled && !entry.Enabled) EnableEntry(entry);
        else if (!enabled && entry.Enabled) DisableEntry(entry);
        return !entry.Faulted;
    }

    /// <summary>Send one integer to an exact live, enabled, opted-in trusted binding on the owning thread.
    /// The caller validates the authored signal catalogue. Exceptions quarantine only this binding.</summary>
    public bool TrySendGraphIntSignal(Guid binding,string signal,int value)
    {
        VerifyAccess();
        if (signal is not {Length:>0 and <=48}||signal.Any(c=>!char.IsLetterOrDigit(c)&&c is not ('_' or '-' or '.'))||
            Find(binding) is not { } entry||!entry.Enabled||entry.Faulted||
            entry.Behaviour is not IGraphIntSignalReceiver receiver) return false;
        if(!entry.Behaviour.Entity.IsValid){DestroyEntry(entry);return false;}
        bool accepted=false;
        if(!Invoke(entry,"OnGraphIntSignal",()=>accepted=receiver.ReceiveGraphIntSignal(signal,value)))
        {
            DisableEntry(entry);return false;
        }
        return accepted;
    }

    /// <summary>Destroys the binding once, without destroying its entity.</summary>
    public bool Destroy(Guid binding)
    {
        VerifyAccess();
        if (Find(binding) is not { } entry) return false;
        DestroyEntry(entry);
        return true;
    }

    /// <summary>Dispatches a variable update to enabled live behaviours in attachment order.</summary>
    public void Update(float deltaSeconds) => Tick(deltaSeconds, false);

    /// <summary>Dispatches one fixed simulation step; OnStart precedes the first enabled phase.</summary>
    public void FixedUpdate(float fixedDeltaSeconds) => Tick(fixedDeltaSeconds, true);

    /// <summary>Returns and clears diagnostics. May be called on the owner thread after disposal.</summary>
    public BehaviourDiagnostic[] DrainDiagnostics()
    {
        VerifyThread();
        var result = _diagnostics.ToArray();
        _diagnostics.Clear();
        return result;
    }

    /// <summary>Destroys all bindings once and invalidates their runtime handles.</summary>
    public void Dispose()
    {
        VerifyThread();
        if (_disposed) return;
        VerifyAccess();
        while (_entries.Count > 0) DestroyEntry(_entries[0]);
        _disposed = true;
    }

    /// <summary>Locates a binding in the bounded attachment registry.</summary>
    private Entry? Find(Guid binding) => _entries.Find(entry => entry.Id == binding);

    /// <summary>Enforces thread affinity and rejects reentrant dispatch/registry mutation.</summary>
    private void VerifyThread()
    {
        if (Environment.CurrentManagedThreadId != _ownerThread)
            throw new InvalidOperationException("Behaviour runtime is simulation-thread-only.");
        if (_dispatching) throw new InvalidOperationException("Structural mutation from a lifecycle callback is not allowed.");
    }

    /// <summary>Rejects calls to a disposed or busy runtime.</summary>
    private void VerifyAccess()
    {
        VerifyThread();
        ObjectDisposedException.ThrowIf(_disposed, this);
    }

    /// <summary>Enters enabled state before dispatch; a failure immediately disables the instance.</summary>
    private void EnableEntry(Entry entry)
    {
        entry.Enabled = true;
        _revision++;
        if (!Invoke(entry, "OnEnable", entry.Behaviour.Enable)) DisableEntry(entry);
    }

    /// <summary>Leaves enabled state once before invoking cleanup.</summary>
    private void DisableEntry(Entry entry)
    {
        if (!entry.Enabled) return;
        entry.Enabled = false;
        entry.PreviousContacts = [];
        entry.PreviousVisitors = [];
        _revision++;
        Invoke(entry, "OnDisable", entry.Behaviour.Disable);
    }

    /// <summary>Disables, destroys and removes the binding in deterministic order.</summary>
    private void DestroyEntry(Entry entry)
    {
        DisableEntry(entry);
        Invoke(entry, "OnDestroy", entry.Behaviour.Destroy);
        _entries.Remove(entry);
        _revision++;
    }

    /// <summary>Visits the registry in attachment order, pruning stale entities before dispatch.</summary>
    private void Tick(float seconds, bool fixedPhase)
    {
        VerifyAccess();
        if (!float.IsFinite(seconds) || seconds < 0 || (fixedPhase && seconds == 0))
            throw new ArgumentOutOfRangeException(nameof(seconds));

        // Take at most one snapshot per observed entity per fixed tick, shared by all its bindings.
        Dictionary<(EntityId, uint, bool), Entity[]?>? neighborSamples = null;
        // No callback can mutate the registry. Remove stale entries without allocating a frame snapshot.
        for (int index = 0; index < _entries.Count;)
        {
            var entry = _entries[index];
            if (!entry.Behaviour.Entity.IsValid) { DestroyEntry(entry); continue; }
            index++;
            if (!entry.Enabled || entry.Faulted) continue;
            if (!entry.Started)
            {
                entry.Started = true;
                _revision++;
                if (!Invoke(entry, "OnStart", entry.Behaviour.Start))
                {
                    DisableEntry(entry);
                    continue;
                }
            }
            if (fixedPhase && (entry.ObservesContacts || entry.ObservesSensors))
            {
                neighborSamples ??= new();
                // Each family preserves exit-before-enter ordering; solid callbacks run first.
                if (entry.ObservesContacts && !ObserveNeighborEdges(entry, false, neighborSamples) ||
                    entry.ObservesSensors && !ObserveNeighborEdges(entry, true, neighborSamples))
                {
                    DisableEntry(entry);
                    continue;
                }
            }
            if (!Invoke(entry, fixedPhase ? "OnFixedUpdate" : "OnUpdate", () =>
                {
                    if (fixedPhase) entry.Behaviour.FixedUpdate(seconds);
                    else entry.Behaviour.Update(seconds);
                }))
                DisableEntry(entry);
        }
    }

    /// <summary>Shares a single sorted snapshot per owner and family, ignoring unavailable observations.</summary>
    private bool ObserveNeighborEdges(Entry entry, bool sensor, Dictionary<(EntityId, uint, bool), Entity[]?> samples)
    {
        var owner = entry.Behaviour.Entity;
        var key = (owner.Id, owner.Generation, sensor);
        if (!samples.TryGetValue(key, out var current))
        {
            current = TryResolveNeighborSnapshot(owner.Id, owner.Generation, sensor, out var read) ? read : null;
            if (current is not null)
                Array.Sort(current, (left, right) => left.Id.Value.CompareTo(right.Id.Value));
            samples.Add(key, current);
        }
        if (current is null) return true;
        var previous = sensor ? entry.PreviousVisitors : entry.PreviousContacts;
        if (sensor) entry.PreviousVisitors = current;
        else entry.PreviousContacts = current;
        return DispatchMissingNeighborEdges(entry, previous, current, sensor, begin: false) &&
            DispatchMissingNeighborEdges(entry, current, previous, sensor, begin: true);
    }

    /// <summary>Linear merge of UUID-sorted snapshots: no per-binding sets or allocations for unchanged pairs.</summary>
    private bool DispatchMissingNeighborEdges(Entry entry, Entity[] source, Entity[] other, bool sensor, bool begin)
    {
        int index = 0;
        foreach (var partner in source)
        {
            while (index < other.Length && other[index].Id.Value.CompareTo(partner.Id.Value) < 0) index++;
            if (index < other.Length && other[index].Id == partner.Id && other[index].Generation == partner.Generation)
                continue;
            bool ok = sensor
                ? (begin ? Invoke(entry, "OnSensorEnter", () => entry.Behaviour.SensorEnter(partner))
                         : Invoke(entry, "OnSensorExit", () => entry.Behaviour.SensorExit(partner)))
                : (begin ? Invoke(entry, "OnSolidContactBegin", () => entry.Behaviour.SolidContactBegin(partner))
                         : Invoke(entry, "OnSolidContactEnd", () => entry.Behaviour.SolidContactEnd(partner)));
            if (!ok) return false;
        }
        return true;
    }

    /// <summary>Contains callback exceptions and emits a bounded diagnostic for the failing instance.</summary>
    private bool Invoke(Entry entry, string callback, Action action)
    {
        _dispatching = true;
        _emittingEntry=callback is "OnStart" or "OnUpdate" or "OnFixedUpdate" or "OnGraphIntSignal"?entry:null;
        try
        {
            action();
            if(_callbackEvents is { Count:>0 } events&&_world is IWorldGraphIntEventHost host)
                foreach(var e in events)host.QueueGraphIntEvent(entry.Id,entry.Behaviour.Entity.Id,e.Name,e.Value);
            return true;
        }
        catch (Exception error)
        {
            entry.Faulted = true;
            _revision++;
            EnqueueDiagnostic(entry.Id, entry.Behaviour.Entity.Id, entry.Behaviour.GetType(), callback, error);
            return false;
        }
        finally { _callbackEvents?.Clear();_emittingEntry=null;_dispatching = false; }
    }

    /// <summary>Share the bounded, non-throwing diagnostic path for construction and ordinary lifecycle faults.</summary>
    private void EnqueueDiagnostic(Guid binding, EntityId entity, Type type, string callback, Exception error)
    {
        if (_diagnostics.Count == MaxDiagnostics) _diagnostics.Dequeue();
        // Exception implementations can override Message/StackTrace; reporting must not propagate a second fault.
        string message = error.GetType().FullName ?? "Exception", stack = "";
        try { message += ": " + error.Message; stack = error.StackTrace ?? ""; }
        catch (Exception) { }
        _diagnostics.Enqueue(new(Guid.NewGuid(), binding, entity,
            type.Assembly.GetName().Name ?? "", type.FullName ?? type.Name, callback,
            Bound(message, 2048), Bound(stack, 8192)));
    }

    /// <summary>Caps diagnostic text without retaining arbitrarily large exception strings.</summary>
    private static string Bound(string value, int limit) => value.Length > limit ? value[..limit] : value;
}
