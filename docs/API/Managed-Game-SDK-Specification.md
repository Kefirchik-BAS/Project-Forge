# Managed Game SDK Specification

**Версия:** Draft 0.1  
**Статус:** Proposed API shape — owner review required before API freeze.  
**Связанные документы:** Managed Runtime Specification, Module API Contract Matrix, Native ABI Specification, ECS Specification.

## 1. Цель и UX-рекомендация

Game SDK — единственный основной пользовательский язык разработки игр: C#. Внутренний Native Core остаётся C++, но его типы и backend details не раскрываются игровым скриптам.

**Рекомендация:** использовать удобный Entity/Behaviour facade поверх внутренней ECS. Новичок работает с сущностями, компонентами и событиями; опытный разработчик может использовать расширенные typed queries и системные API. Archetype/chunk storage остаётся скрытой деталью реализации.

Это не означает, что ECS заменяется объектной архитектурой: facade отображает стабильные entity handles на внутренний ECS и не владеет native component memory.

## 2. Основные контракты

Предлагаемые logical interfaces:

- IEngine — версия, текущий world, сцены, ресурсы, время, события и сервисы.
- IWorld — создание/поиск/удаление entities и typed queries.
- EntityId — стабильный UUID сущности, используемый в сохранённых данных и ссылках.
- Entity — лёгкий value-type runtime handle с world identity, EntityId и generation; он не является persistent identity.
- IComponent — marker contract для сериализуемых component value types.
- GameBehaviour — базовый класс пользовательского поведения, привязанного к Entity.
- ISceneService, IAssetService, IInput, IPhysicsWorld2D, IPhysicsWorld3D, IAnimationService/IAnimationController, IAudioService — typed runtime services.

Все имена и сигнатуры ниже — Draft 0.1 proposal. До первого SDK release они проходят API review, contract tests and generated XML documentation checks.

## 3. Entity and component access

~~~csharp
public readonly record struct EntityId(Guid Value);

public interface IComponent
{
}

public readonly struct Entity
{
    public bool IsValid { get; }
    public EntityId Id { get; }

    /// <summary>Returns a required component or reports a stable missing-component diagnostic.</summary>
    public T Get<T>() where T : struct, IComponent;

    /// <summary>Attempts to read a component without throwing when it is absent.</summary>
    public bool TryGet<T>(out T component) where T : struct, IComponent;

    /// <summary>Adds a component; fails if the entity already owns that component type.</summary>
    public void Add<T>(in T component) where T : struct, IComponent;

    /// <summary>Replaces an existing component value; it does not implicitly add a missing component.</summary>
    public void Set<T>(in T component) where T : struct, IComponent;

    /// <summary>Removes a component and returns false when the component is absent.</summary>
    public bool Remove<T>() where T : struct, IComponent;

    /// <summary>Schedules entity destruction at a safe structural-change boundary.</summary>
    public void Destroy();
}

public interface IWorld
{
    /// <summary>Creates an entity in this world and returns its generation-checked handle.</summary>
    Entity CreateEntity(string name = "Entity");

    /// <summary>Resolves a stable serialized EntityId to a live runtime handle.</summary>
    bool TryGetEntity(EntityId id, out Entity entity);

    /// <summary>Creates a disposable snapshot query for entities containing T1.</summary>
    EntityQuery<T1> Query<T1>() where T1 : struct, IComponent;

    /// <summary>Creates a disposable snapshot query for entities containing both component types.</summary>
    EntityQuery<T1, T2> Query<T1, T2>()
        where T1 : struct, IComponent
        where T2 : struct, IComponent;
}

public interface IEngine
{
    EngineVersion Version { get; }
    IWorld World { get; }
    ISceneService Scenes { get; }
    IAssetService Assets { get; }
    IInput Input { get; }
    IPhysicsWorld2D Physics2D { get; }
    IPhysicsWorld3D Physics3D { get; }
    IAudioService Audio { get; }
    IAnimationService Animations { get; }
    ITimeService Time { get; }
    IEventService Events { get; }
}
~~~

Rules:
- Entity is a runtime handle, not a pointer; stale generations fail safely. EntityId is the stable serialized identity.
- Component structs are data-only by default. Behavior belongs in GameBehaviour or systems.
- Component access is validated against world ownership and thread affinity.
- EntityQuery<T...> is an opaque disposable query scope with a typed enumerator; the concrete enumerator is stack-bound and cannot be retained across frames or awaits.
- Query enumerators are typed disposable snapshots with explicit lifetime and cannot escape their world snapshot.
- Get<T> fails with a stable missing-component diagnostic when absent; TryGet<T> is the non-throwing probe. Add<T> fails if the component already exists; Set<T> requires an existing component; Remove<T> returns false if absent.
- Structural changes during iteration are deferred through a command buffer or rejected with a diagnostic; they never invalidate an active native iterator silently.

## 4. Behaviour lifecycle

~~~csharp
public abstract class GameBehaviour
{
    public Entity Entity { get; }
    protected IEngine Engine { get; }
    protected IWorld World { get; }

    /// <summary>Runs once after the script instance is bound to a valid Entity.</summary>
    protected virtual void OnCreate() { }

    /// <summary>Runs whenever the behaviour becomes enabled.</summary>
    protected virtual void OnEnable() { }

    /// <summary>Runs once before the first enabled update.</summary>
    protected virtual void OnStart() { }

    /// <summary>Runs once per variable simulation frame with elapsed simulation seconds.</summary>
    protected virtual void OnUpdate(float deltaSeconds) { }

    /// <summary>Runs once per fixed simulation step with the configured fixed timestep.</summary>
    protected virtual void OnFixedUpdate(float fixedDeltaSeconds) { }

    /// <summary>Runs whenever the behaviour becomes disabled.</summary>
    protected virtual void OnDisable() { }

    /// <summary>Runs once before the script instance is disposed.</summary>
    protected virtual void OnDestroy() { }
}
~~~

- Callbacks execute on the simulation thread unless a specific API states otherwise.
- OnCreate occurs once after the instance and Entity binding are valid.
- OnStart occurs once before the first enabled update.
- OnEnable/OnDisable may repeat; OnDestroy occurs once.
- Exceptions are caught at the managed/native boundary, correlated with entity UUID and script type, and cannot unwind into Native Core.
- Script instances do not own Entity or component storage.
- GameBehaviour is a managed script instance associated with an Entity; it is not itself a data component and is disposed when its binding is destroyed.

## 5. Runtime services

| Service | Proposed operations | Constraints |
|---|---|---|
| ISceneService | LoadAsync, SaveAsync, Create, InstantiatePrefab | Async operations have progress, cancellation and structured diagnostics |
| IAssetService | GetHandle, LoadAsync, Release, GetMetadata | Typed handles; asset identity is UUID, not path |
| IInput | IsPressed, WasPressed, GetValue, GetVector2 | Reads immutable per-frame input snapshot |
| IPhysicsWorld2D | Raycast, Overlap, GetBody, ApplyImpulse | Queries are snapshot-safe; mutations are queued at physics-safe boundaries |
| IPhysicsWorld3D | Raycast, Overlap, GetBody, ApplyImpulse | Separate 3D world and coordinate/scale contract |
| IAnimationService | GetController(Entity) | Returns a handle to the animator bound to the entity; it does not expose backend state |
| IAnimationController | Play, Stop, SetFloat, SetBool, SetTrigger, IsPlaying | Controller state belongs to Animation module |
| IAudioService | PlayOneShot, CreateEmitter, Stop, SetBusVolume | Audio handles are opaque and explicitly released |
| ITimeService | DeltaTime, FixedDeltaTime, FrameIndex, TimeScale | Monotonic simulation time; wall clock is separate |
| IEventService | Subscribe, Unsubscribe, Publish | Typed, versioned events; subscription lifetime is explicit |

Direct low-level Renderer/Physics backend objects are not exposed to ordinary game scripts. Rendering is primarily driven by ECS components/material assets; advanced rendering extensions use a separate opt-in contract.

## 6. Threading, async and memory

- Synchronous Entity/component operations are simulation-thread-only unless explicitly marked thread-safe.
- Background jobs receive immutable snapshots or explicit command buffers; they never retain raw native pointers.
- Async APIs accept CancellationToken and return structured result types.
- No implicit blocking waits on Editor UI or simulation thread.
- Handles are generation-checked and become invalid after world/entity/resource disposal.
- Managed objects never cross C ABI; only opaque handles, fixed-width values and serialized buffers cross the boundary.
- API analyzer warns when a handle is used after disposal or an async operation is abandoned.

## 7. Error model

Expected failures return typed result/status values or documented exceptions at the C# boundary. Native exceptions never cross C ABI. Diagnostics include stable code, severity, operation ID, world/entity/asset IDs where applicable and correlation ID.

## 8. Compatibility and testing

- Public API uses SemVer and XML documentation.
- Breaking changes require SDK MAJOR version and migration notes.
- Contract tests cover stale Entity handles, cross-world misuse, structural mutation during queries, callback order, exception isolation, cancellation and deterministic fixed-step behavior.
- Editor Preview and standalone GamePlayer must execute the same script lifecycle contract.
- API analyzer and sample projects compile against the published SDK package.

## 9. Owner review

Two product-facing API styles are possible:

1. **Entity/Behaviour facade (recommended):** simple component access and lifecycle for beginners, with advanced ECS queries available separately.
2. **Direct ECS-first API:** expose World/Entity/Component/System concepts directly; more explicit and powerful, but requires users to understand ECS earlier.

The engine internals remain ECS in either option. The owner decision concerns the primary C# user experience, naming and how much complexity is visible by default.
