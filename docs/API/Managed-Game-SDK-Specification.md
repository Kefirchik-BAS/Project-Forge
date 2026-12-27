# Managed Game SDK Specification

**Версия:** Draft 0.2  
**Статус:** Product direction approved; technical contract remains draft pending cross-document review and implementation tests.  
**Связанные документы:** Managed Runtime Specification, Module API Contract Matrix, Native ABI Specification, ECS Specification.

## 1. Цель и UX-рекомендация

Game SDK — единственный основной пользовательский язык разработки игр: C#. Внутренний Native Core остаётся C++, но его типы и backend details не раскрываются игровым скриптам.

**Утверждённое продуктовое решение:** Entity/Behaviour facade — основной пользовательский C# API. Расширенный ECS API доступен как отдельный профессиональный уровень. Оба уровня работают поверх одной ECS; отдельной объектной runtime-системы не создаётся. Новичок работает с сущностями, компонентами и событиями; опытный разработчик получает typed queries, системы и управление фазами. Archetype/chunk storage остаётся скрытой деталью реализации.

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

Все имена и сигнатуры ниже — Draft proposal, а не замороженный публичный API. До первого SDK release они проходят API review, contract tests, compatibility review и generated XML documentation checks.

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

public ref struct EntityQuery<T1> where T1 : struct, IComponent
{
    /// <summary>Returns a stack-bound enumerator over the query's entity snapshot.</summary>
    public EntityQueryEnumerator GetEnumerator();

    /// <summary>Releases the query snapshot and invalidates its enumerator.</summary>
    public void Dispose();
}

public ref struct EntityQuery<T1, T2>
    where T1 : struct, IComponent
    where T2 : struct, IComponent
{
    /// <summary>Returns a stack-bound enumerator over the query's entity snapshot.</summary>
    public EntityQueryEnumerator GetEnumerator();

    /// <summary>Releases the query snapshot and invalidates its enumerator.</summary>
    public void Dispose();
}

public ref struct EntityQueryEnumerator
{
    /// <summary>Advances to the next entity in the bounded query snapshot.</summary>
    public bool MoveNext();

    /// <summary>Gets the current generation-checked entity handle.</summary>
    public Entity Current { get; }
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

    protected virtual void OnSolidContactBegin(Entity other) { }
    protected virtual void OnSolidContactEnd(Entity other) { }
    protected virtual void OnSensorEnter(Entity visitor) { }
    protected virtual void OnSensorExit(Entity visitor) { }

    /// <summary>Runs whenever the behaviour becomes disabled.</summary>
    protected virtual void OnDisable() { }

    /// <summary>Runs once before the script instance is disposed.</summary>
    protected virtual void OnDestroy() { }
}
~~~

- Callbacks execute on the simulation thread unless a specific API states otherwise.
- OnCreate occurs once after the instance and Entity binding are valid.
- OnStart occurs once immediately before the first enabled simulation callback (`OnUpdate` or `OnFixedUpdate`, whichever is first); it is not repeated after disable/enable.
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

## 9. Advanced ECS API

The professional API exposes system registration and typed query access without exposing archetype/chunk storage or native pointers. A system declares its read/write component access so the scheduler can detect conflicts and parallelize only safe work.

~~~csharp
public interface ISystem
{
    /// <summary>Declares component access and scheduling constraints before the system is activated.</summary>
    void Configure(ISystemBuilder builder);

    /// <summary>Runs the system for the current world phase using the supplied bounded context.</summary>
    void Update(in SystemContext context);
}

public interface ISystemBuilder
{
    /// <summary>Declares read-only access to a component type for scheduler conflict analysis.</summary>
    void Read<T>() where T : struct, IComponent;

    /// <summary>Declares write access to a component type for scheduler conflict analysis.</summary>
    void Write<T>() where T : struct, IComponent;
}
public enum SystemPhase
{
    PreUpdate,
    FixedUpdate,
    PhysicsSync,
    Update,
    Animation,
    PostUpdate,
    RenderPrep
}

/// <summary>Stack-only context valid only during one system callback.</summary>
public readonly ref struct SystemContext
{
    public Guid WorldId { get; }
    public SystemPhase Phase { get; }
    public ulong FrameIndex { get; }
    public uint FixedStepIndex { get; }
    public float DeltaSeconds { get; }
    public CancellationToken CancellationToken { get; }
    public EntityCommandBuffer Commands { get; }
}

/// <summary>Stack-only command sink owned by the active World callback.</summary>
public readonly ref struct EntityCommandBuffer
{
    /// <summary>Queues entity creation for the next structural barrier and returns its reserved handle.</summary>
    public Entity CreateEntity(string name = "Entity");

    /// <summary>Queues entity destruction for the next structural barrier.</summary>
    public void Destroy(Entity entity);

    /// <summary>Queues adding a component; duplicate component types produce a diagnostic.</summary>
    public void Add<T>(Entity entity, in T component) where T : struct, IComponent;

    /// <summary>Queues replacing an existing component value; missing components produce a diagnostic.</summary>
    public void Set<T>(Entity entity, in T component) where T : struct, IComponent;

    /// <summary>Queues component removal; removing an absent component is a no-op with a diagnostic result.</summary>
    public void Remove<T>(Entity entity) where T : struct, IComponent;
}
~~~

The exact system registration signatures remain subject to the ECS/SDK contract matrix. System code may only mutate structural state through a command buffer or a documented safe-point API. The scheduler rejects undeclared access in diagnostic builds.

System contract rules:
- A system instance is registered with one World and has an explicit lifecycle: Created → Configured → Registered → Active/Paused → Disposed.
- Configure runs once before registration becomes visible to the scheduler. Read/Write declarations are immutable while the system is active; changing them requires a safe-point reconfiguration.
- SystemContext and EntityCommandBuffer are stack-only callback-scoped values. SystemContext exposes WorldId, phase, monotonic FrameIndex, zero-based FixedStepIndex for fixed phases, phase-appropriate DeltaSeconds and CancellationToken. The command buffer queues structural changes for the end-of-phase barrier; queued changes are not visible to other systems in the same phase. A reserved entity handle returned by CreateEntity becomes live only after successful commit; failed batches invalidate reserved handles and emit diagnostics. SystemContext and the command buffer cannot be retained after Update returns.
- Update executes in the phase selected by the scheduler. In the first SDK baseline, one system instance is never invoked concurrently with itself. Partitioned execution is deferred until a separate API and deterministic-access contract is approved.
- Parallel execution is allowed only when declared read/write sets do not conflict and all accessed services support that execution mode.
- Structural changes use a world-owned command buffer. The buffer is applied at the end-of-phase barrier before the next phase; queued changes are not visible within the same phase. Failure is atomic per command batch, invalidates reserved handles and produces stable diagnostics.
- Exceptions are caught at the managed system boundary. The failing system is disabled or quarantined according to policy; unrelated systems and the Engine Host continue where safe.
- A system must not retain EntityQuery enumerators, component views or SystemContext across callbacks, frames or awaits.

## 10. API contract clarifications

- Entity is a readonly, generation-checked runtime value. Its default value is invalid; IsValid checks world identity, generation and entity liveness.
- EntityId is persistent identity. It is not accepted where a live runtime handle is required; resolving it always goes through the owning world.
- Get<T> reports a documented component-not-found result/exception at the C# boundary. TryGet<T> is the expected probe when absence is normal.
- Add<T> and Set<T> have distinct semantics and never silently replace or create the other operation's target.
- Query objects are stack-only disposable snapshots. Enumerators cannot outlive the query scope, cross an await, or survive a structural-change barrier. Queries return Entity handles, not native component pointers; component values are copied through Get/TryGet.
- Entity destruction and component structural changes are queued when called during iteration and become visible at the next documented structural barrier. The SDK must expose completion/diagnostics for deferred commands where callers need confirmation.
- GameBehaviour is managed behavior attached to an entity through a serialized script binding. It is not a data component and does not own entity lifetime.
- Lifecycle callback ordering is shared by Editor Preview and standalone runtime. Disable/enable does not repeat OnCreate or OnStart; destruction calls OnDisable first if currently enabled, then OnDestroy exactly once.
- Synchronous world/entity/component access is simulation-thread-only by default. Async service methods are cancellable and must not synchronously block the simulation or editor UI thread.
- Runtime services are capability-scoped. A game script cannot obtain arbitrary filesystem, process, network or editor authority through IEngine.

## 11. Owner decision

**Approved:** Entity/Behaviour is the primary C# experience; advanced ECS is a professional-level API. This decision fixes the product direction, not every public signature. Exact signatures, exception/result conventions, query lifetime, system scheduling and generated documentation remain subject to technical review and contract tests.


## Implementation slice SDK-01

Two separate .NET assemblies now implement the preliminary entity identity and behaviour-lifecycle
contract: `ProjectForge.GameSdk` offers `EntityId`, generation-checked `Entity` identity and
`GameBehaviour` callbacks; `ProjectForge.ManagedRuntime` dispatches already-created trusted
behaviours using a host-owned `IEntityLifetime` adapter. It does not own entity storage or create
a second ECS. Handles are simulation-thread-only; a default/stale/disposed/wrong-thread handle is
invalid. A behaviour instance is bound once. Create/enable/start/update/fixed/disable/destroy
execute in deterministic attachment order; a failing instance is quarantined without stopping
others, and the most recent 256 diagnostics are bounded and drainable.

This is a portable lifecycle contract, not the public SDK freeze. No user C# assembly loading,
native ECS adapter, component operations, services, sandbox, compiler or editor integration is
implemented here. The runtime rejects reentrant structural modifications; a future command
buffer can add safe deferred operations. Tests use a test-only lifetime provider.


A behaviour using only this slice can be compiled as an ordinary class:

~~~csharp
using ProjectForge.GameSdk;

public sealed class LifetimeCounter : GameBehaviour
{
    private float elapsed;

    protected override void OnStart() => elapsed = 0;
    protected override void OnFixedUpdate(float seconds) => elapsed += seconds;
}
~~~

This class does not yet run from authored game scenes. A native adapter and explicit
script activation workflow are needed before games can attach it in the editor.


## Implementation slice SDK-02

The common preview/game `EngineRuntimeService` now supports host-only attachment of already
created trusted behaviours, validating the existing native opaque entity handle/UUID through
`Forge_GetEntityUuid`. It reads `Transform2D` snapshots through `Forge_GetEntityTransform2D`
via `Entity.TryGet<T>/Get<T>`, without a duplicate ECS. Other component types are unsupported;
mutation APIs remain next steps. In this fixed scene mirror generation 1 is scoped to a unique
world; runtime entity recycling will require a new generation mapping. Fixed callbacks
follow executed native steps (world updates are sliced when behaviours are active), variable
callbacks run once per unpaused frame, and explicit paused Step runs only fixed callbacks.
Lifecycle teardown precedes native World destruction. No user assembly loading or editor
attachment is enabled; test code uses a host-only binding.


## SDK-03: запись Transform2D

`Entity.TrySet<T>(in T)` заменяет только поддерживаемый существующий компонент;
`Set<T>` сообщает об отказе исключением. Не добавляет компоненты неявно. Native bridge
разрешает запись Transform2D только объектам без коллайдера, не назначенным игроком:
поза физического тела и кеши контактов принадлежат физике. Позиции ограничены ±10000,
масштаб (0; 10], все поля конечны. Native Core повторно проверяет значения.
Запись происходит в текущем ECS, не в файле сцены; snapshot отображает новые данные.
Устаревший handle, другой поток, отсутствующий адаптер записи или неподдерживаемый тип
возвращают false. Загрузка внешних сборок и изменение иных компонентов пока не включены.


### Реализация SDK-07 (предварительная)

В текущем доверенном Managed Runtime доступны Entity.Get/TryGet<Transform2D>, ограниченные Set/TrySet<Transform2D>, read-only Entity.Get/TryGet<Sprite2D> и protected GameBehaviour.World.TryGetEntity(EntityId, out Entity). IWorld.Id идентифицирует конкретную сессию мира, а EntityId — сериализуемый UUID. Lookup выдаёт проверенный handle текущего поколения; старые handles остаются невалидными. Sprite2D.AssetPath — снимок активного кадра, не владеет данным ресурсом. PhysicsBody2D — read-only снимок физического тела native Box2D: Motion (Static/Kinematic/Dynamic), VelocityX/Y (м/с, Y вниз), AngularVelocity (рад/с), Mass (кг), Speed (м/с). TryGet возвращает false для триггеров, отсутствующего тела или solver, устаревшего handle и неверного потока; TrySet запрещён. World.Query<T>() и Query<T1,T2>() реализованы как ограниченный снимок идентичностей до 4096 сущностей в стабильном порядке сцены; типы проверяются через существующий компонентный read adapter, без копии ECS. Перечисление пропускает устаревшие handles; новые сущности не включаются в существующий снимок, Dispose инвалидирует все копии перечислителей, query/enumerator stack-bound. Отсутствующий компонент или unsupported тип даёт пустой результат. Запрос не изменяет структуру ECS. Например, в callback поведения:
```csharp
using var sprites = World.Query<Transform2D, Sprite2D>();
foreach (var entity in sprites)
{
    var pose = entity.Get<Transform2D>();
    // Работа с копией компонента; изменять Transform2D можно только через разрешённый Set.
}
```

### SDK-13: снимок контактов физики 2D

`Entity.TryGetSolidContacts(Span<Entity> destination, out int requiredCount)` читает уникальные тела, с которыми есть solver contact в последнем завершённом физическом шаге, включая F6. Это не геометрический overlap: speculative pairs могут быть разделены; сенсоры исключены. Снимок ограничен 4096 raw pairs. Возвращает true при успешном чтении (включая пустой результат); false с положительным requiredCount при недостаточном месте, false с нулём при недоступном backend/теле, устаревшем поколении или неверном потоке. На false буфер не изменяется. Результаты принадлежат текущему миру, сохраняют проверку lifetime; массив принадлежит вызывающему. Повторный запрос после следующего шага может отличаться.

Остальные части интерфейса выше остаются proposal.


### SDK-14: события контактов C#

Переопределите `OnSolidContactBegin(Entity other)` и/или `OnSolidContactEnd(Entity other)` в доверенном GameBehaviour. События наблюдают тот же снимок уникальных твёрдых контактов после каждого реально завершённого fixed step (в том числе F6 и catch-up), не сенсоры. После OnStart и перед OnFixedUpdate выполняются сначала выходы, затем входы в стабильном порядке UUID. Замена поколения партнёра создаёт выход старой и вход новой сущности; в выходе старый handle может стать недействительным, но сохраняет ID. Недоступный снимок не заменяет последний успешный и не создаёт ложных выходов. При отключении история сбрасывается без синтетических событий; при повторном включении текущие контакты наблюдаются заново. Ошибка обработчика изолирует только его экземпляр. Без переопределённых обработчиков опрос отсутствует, несколько наблюдателей одного тела делят один снимок на шаг.


### SDK-15: снимки сенсоров физики 2D

`sensor.TryGetSensorOverlaps(Span<Entity> destination, out int requiredCount)` возвращает уникальных активных посетителей нативного сенсора, разрешённых в текущем мире и поколении ECS. Работает в opt-in Box2D-сценах F5/Game.exe; форма сенсора не создаёт физической коллизии. Запрос после fixed step/F6 читает solver snapshot, а не legacy AABB-зону. До первого шага результат пуст. Правило буфера, поколения, потока и недоступности совпадает с SDK-13, включая отсутствие частичного заполнения. Слишком узкие/крупные legacy-зоны, обычные твёрдые тела и сцены без solver возвращают false с requiredCount=0. Существующие игровые события триггеров не изменены; SDK-16 предоставляет события наблюдения этого снимка, не очередь native событий.


### SDK-16: события сенсоров C#

Переопределите `OnSensorEnter(Entity visitor)` / `OnSensorExit(Entity visitor)` на GameBehaviour, привязанном к сенсору. Наблюдается уникальный снимок нативных посетителей после каждого реально завершённого fixed step (в том числе F6 и catch-up), независимо от legacy-триггеров. Сначала OnStart, затем контакты (если переопределены), затем события сенсора (сначала выходы, затем входы в стабильном порядке UUID), затем OnFixedUpdate. Гостевой Entity сохраняет проверку мира/поколения, при выходе может быть устаревшим. Недоступный снимок не создаёт ложных выходов. Disable сбрасывает историю без синтетических событий; исключение изолирует экземпляр. Несколько наблюдателей делят снимок сенсора на шаг; обычные поведения не опрашивают физику. События отражают наблюдаемый снимок, не гарантируют доставку всех промежуточных native событий.

### SDK-17: запрос конечного отрезка Physics 2D

`World.TryRaycast2D(in Raycast2DQuery query, out Raycast2DHit hit)` читает актуальную геометрию реального Box2D в world units, также до первого шага и на паузе. Слой 1–8 как в редакторе, Mask 0–255 (биты 0–7), взаимное соответствие фильтров; IncludeSensors=false по умолчанию. Ignore — необязательный живой Entity того же мира и поколения. Возвращает true при завершённом запросе: hit.HasHit=false и default означает промах, иначе live Entity, X/Y, наружная нормаль и Fraction (0,1]. Начальные перекрытия исключены. Координаты конечны, отрезок ненулевой; native solver проверяет SI bounds и бюджет 4096 shape candidates. False и default при недействительном запросе, недоступном backend/ABI, чужом/устаревшем Ignore, неправильном потоке или удалённом мире. Никаких указателей, изменения ECS, шагов, legacy AABB fallback или частичного результата.

```csharp
var query = new Raycast2DQuery(0, 0, 100, 0, Layer: 1, Mask: 255, Ignore: Entity);
if (World.TryRaycast2D(query, out var hit) && hit.HasHit)
{
    // hit.Entity, hit.X / hit.Y и нормаль поверхности доступны как копия.
}
```

Старый внешний IWorld может не реализовывать этот необязательный метод; тогда возвращается false. VL-26 использует тот же native query в визуальном условии пересечения отрезка между двумя сущностями. Overlap произвольной формы и редактирование физики остаются отдельными этапами.


### SDK-18: перекрытие ориентированной области Physics 2D

`World.TryOverlapArea2D(in OverlapArea2DQuery query, Span<Entity> destination, out int requiredCount)` читает актуальное геометрическое перекрытие реального Box2D, не AABB и не снимок контактов/сенсора. Центр и положительные полуразмеры в world units, угол в радианах, слой 1–8, mask 0–255, сенсоры по флагу, Ignore — необязательная живая сущность этого мира. Включает начальное перекрытие и касание в пределах допуска backend, работает до первого шага и на паузе. Уникальные Entity возвращаются в порядке native handles; до 4096 reported shapes, дедупликация по сущности. Проверяется каждый UUID, мир, поколение и поток. False с положительным requiredCount означает маленький буфер, с нулём — недоступность/ошибку; true с нулём — успешная пустая область. Частичных записей нет. OFF, legacy world и старый native ABI возвращают false.

```csharp
var query = new OverlapArea2DQuery(0, 0, 100, 50, Math.PI / 4, Ignore: Entity);
var entities = new Entity[16];
if (World.TryOverlapArea2D(query, entities, out int count))
    for (int i = 0; i < count; ++i)
        if (entities[i].IsValid) { /* inspect live entity */ }
// false with count > entities.Length: allocate bounded capacity and retry
```

API доступен в доверенных C# GameBehaviour в F5/Game.exe; визуальный граф VL-27 использует тот же native запрос.

### SDK-19: чтение соединения расстояния Physics 2D

`World.TryGetDistanceJoint2D(Entity owner, out DistanceJoint2DState state)` возвращает снимок действующего авторского соединения из Box2D (ABI 1.10), включая паузу: владелец, второе живое тело, заданная и фактическая длины в единицах сцены, режим пружины и столкновения пары. Проверяются мир, поток, поколения и числовые поля. Если связь отсутствует, конец отключён, мир уничтожен или Box2D недоступен, возвращается `false` и `default`. Нативные handles не выдаются, создание/удаление из C# — отдельный этап.

```csharp
if (World.TryGetDistanceJoint2D(Entity, out var joint))
{
    double stretch = joint.CurrentLength - joint.RestLength;
    // Use stretch in behaviour; both joint endpoints belong to this world.
}
```

### SDK-20: создание и разрыв соединений в рантайме

`World.TryCreateDistanceJoint2D(in DistanceJoint2DDescription description, out DistanceJoint2DHandle joint)` создаёт временное жёсткое или пружинное соединение между разными живыми телами текущего мира. Якоря локальны (с поворотом тела, без масштаба), длина в единицах сцены, `Hertz` и `Damping` задают пружину. Допускается одно действующее соединение на владельца; существующее не заменяется автоматически. Минимум одно тело динамическое, сенсоры не подходят. Ограничение 4096 связей на мир. Изменения работают на потоке симуляции, в том числе в паузе, не меняют файл сцены и видны в F8.

`DistanceJoint2DHandle` — непрозрачный идентификатор экземпляра, не native handle; `IsValid` обращается к текущему solver. Снимок по владельцу (SDK-19) содержит `Handle` для авторского или временного соединения. `World.TryReadDistanceJoint2D(joint, out state)` и `World.TryDestroyDistanceJoint2D(joint)` обращаются к этой точной связи. После разрыва, замены или уничтожения мира старый handle недействителен. Разрыв авторского соединения действует только до перезапуска сцены. OFF/старые ABI возвращают false.

```csharp
if (World.TryGetDistanceJoint2D(Entity, out var existing))
    World.TryDestroyDistanceJoint2D(existing.Handle);
var description = new DistanceJoint2DDescription(Entity, support, 120,
    Spring: true, Hertz: 4, Damping: .5);
if (World.TryCreateDistanceJoint2D(in description, out var spring) &&
    World.TryReadDistanceJoint2D(spring, out var state))
{
    double stretch = state.CurrentLength - state.RestLength;
}
```

### SDK-21: динамическое движение из C#

`World.TrySetPhysicsVelocity2D(entity, x, y)` задаёт линейную скорость в м/с; `World.TryApplyPhysicsImpulse2D(entity, x, y)` прикладывает импульс в Н·с в центр массы. Y вниз, конечные компоненты ±10000. Команды выполняются синхронно на потоке владельца между шагами solver, в том числе при паузе; не записывают Transform2D и не меняют авторскую сцену. Только свободные живые динамические тела: статические, кинематические, сенсоры и управляемый игрок возвращают false, как и чужие/устаревшие Entity либо мир без физики.


### SDK-22: вращение динамического тела из C#

`World.TrySetPhysicsAngularVelocity2D(entity, radiansPerSecond)` задаёт угловую скорость (rad/s, положительное направление по часовой стрелке в сцене), ноль останавливает вращение. `World.TryApplyPhysicsAngularImpulse2D(entity, impulse)` прикладывает угловой импульс (kg·m²/s) с учётом инерции. Только живое неуправляемое dynamic-тело с незаблокированным вращением; мир и поток проверяются, конечные значения ±10000, результирующую скорость импульса проверяет native. Текущий `PhysicsBody2D.AngularVelocity` обновляется сразу, поворот — на следующем fixed tick/F6. Без ABI 1.11/Box2D — false. Линейное движение и исходная сцена не меняются.

### SDK-23: чтение пространственного пересечения 3D

`World.TryRaycast3D(in Raycast3DQuery query, out Raycast3DHit hit)` читает актуальную геометрию Jolt отдельного 3D-мира текущей сцены (ABI 1.19+). Метод доступен доверенному C# GameBehaviour в смешанной сцене; привязка сценариев непосредственно к 3D-объектам ещё не реализована.

```csharp
var query = new Raycast3DQuery(new Vector3(0, 5, 0), new Vector3(0, -2, 0),
    Raycast3DMask.Static);
if (World.TryRaycast3D(query, out var hit) && hit.HasHit)
{
    // hit.Object.Value — авторский UUID 3D-коллайдера текущей сцены.
    // hit.Point и hit.Normal — координаты и нормаль поверхности в мировых осях.
}
```

Конечный отрезок ограничен ±1000 м по каждой оси, минимальная длина 0,0001 м. Маска Static, Dynamic или All; необязательный Ignore — UUID включённого физического 3D-объекта текущей сцены. Scene3DObjectId — отдельный тип неизменяемой авторской идентичности, не 2D Entity и не нативный handle; повторное использование UUID после смены сцены разрешается только в пределах нового текущего мира. Доля пути от 0 до 1; при старте внутри тела доля равна 0, нормаль нулевая. Успешный промах возвращает true/default; неверный запрос, чужой/отключённый коллайдер, отсутствующий 3D-мир, старый ABI, выключенный Jolt, чужой поток и завершённый runtime возвращают false/default.

Запрос не продвигает симуляцию, не меняет ни один мир или исходную сцену, работает и во время паузы. Мост проверяет согласованность точки, доли и нормали. Не предоставляет структурных операций, 3D-компонентов или команд движения из SDK.

### SDK-25 — сферическая область 3D

`World.TryOverlapSphere3D(in SphereOverlap3DQuery query, Span<Scene3DObjectId> destination, out int requiredCount)` читает актуальные твёрдые тела Jolt в отдельном 3D-мире сцены, включая спящие тела (ABI 1.20+). Центр XYZ ±1000 м, радиус 0,025–100 м, существующая маска `Raycast3DMask` (Static, Dynamic, All) и опциональный UUID физического 3D-объекта для исключения. Первый успешный запрос фиксирует завершённый снимок; true/count=0 означает промах. Если буфер мал, false/count содержит необходимую длину (до 256), без частичной записи; другие ошибки дают false/count=0, буфер не меняется. Нативный порядок handle, уникальные scene-local UUID, проверка карты 3D и типа фильтра; не 2D-сущности и не native handles. Проверяются owning thread/world/lifetime, неверный ввод, повторы/пустые результаты host, старый ABI/OFF. Запрос не меняет authored сцену и не продвигает симуляцию. Внешняя загрузка сторонних C#-скриптов остаётся отдельной задачей.

### SDK-26 — solver contacts 3D

`IWorld.TryGetLastStepContacts3D(Scene3DObjectId objectId, Span<Scene3DObjectId> destination, out int requiredCount)` — необязательный read-only API ABI 1.21+. Возвращает уникальные живые UUID контрагентов указанного физического тела в последнем завершённом Jolt solve (до 255, без самого тела). Успешный пустой результат может быть до первого шага или после сна; это не устойчивое состояние геометрического перекрытия и не событие входа/выхода. Нативный порядок handle сохраняется при преобразовании в UUID. Недостаточная ёмкость даёт false/необходимую длину, прочие ошибки false/count=0; без любой частичной записи. Проверяются owning thread/world/lifetime, UUID, отсутствие дубликатов, включённое физическое тело, независимая карта 3D-сцены, старый ABI/OFF. Запрос не будит тело, не продвигает симуляцию и не меняет сцену.

### SDK-27 — physical 3D ground support

`IWorld.TryProbeGround3D(in GroundProbe3DQuery query,out GroundProbe3DHit hit)` (ABI 1.25+) читает ближайшую реальную опору под текущим коллайдером заданного UUID сцены. Дистанция по −Y .005–2 м; минимальный Y единичной нормали .05–1; маска Static/Dynamic/All. Исключает исходное тело, учитывает всю форму, а не только луч из центра. Успешный промах возвращает default, false означает недоступность или ошибку. UUID, маска, конечная точка, нормаль, доля пути и lifetime/поток проверяются; старый ABI/OFF не подменяется приближением. Не шаг, не команда перемещения, не постоянное событие контакта.

### SDK-28 — постоянные контакты 3D

`IWorld.TryGetContacts3D(Scene3DObjectId objectId, Physics3DContactSet set, Span<Scene3DObjectId> destination, out int requiredCount)` (ABI 1.26+) читает Active, Began или Ended. Сохранённая подтверждённая пара не исчезает при сне обоих участников; разделение определяется дальнейшим успешным решением Jolt. События представляют снимки последнего завершённого fixed tick (не очередь и не callbacks); повторное чтение не потребляет данные. Уничтожение/замена мира удаляет старые связи. Данные не являются точной геометрической областью. UUID только живой 3D-сцены; проверки режима, потока, lifetime, границ и уникальности до записи. При малом Span false и нужный размер, при прочих ошибках false/0, без записи. Старый ABI и OFF недоступны; метод ABI 1.21 не меняется.

### SDK-29 — статические 3D-триггеры

`IWorld.TryGetSensorContacts3D(Scene3DObjectId objectId, Physics3DContactSet set, Span<Scene3DObjectId> destination, out int requiredCount)` (ABI 1.28+) читает отдельные пары триггера и dynamic-участника. Можно передать UUID любого участника. Active/Began/Ended непотребляемы, сон не создаёт выход, уничтожение очищает связь. Успешный пустой снимок отличим от недоступного backend. Поток, lifetime, режим, UUID и полная выборка проверяются до записи. Малый Span: false и нужный размер; иная ошибка false/0; буфер не меняется. Старые `TryGetContacts3D` и `TryGetLastStepContacts3D` возвращают только solid-контакты.

### SDK-30 — временные шарниры расстояния/пружины 3D

`IWorld.TryCreateDistanceJoint3D(in DistanceJoint3DDescription, out DistanceJoint3DHandle)` создаёт временное constraint в текущем Jolt ABI 1.29 world, не меняет исходную сцену. Два `Scene3DObjectId`, локальные COM anchors в метрах ±100, длина .025–200 m, rigid 0 Hz/damping 0 или spring .1–30 Hz/damping 0–1. Только разные solid тела, минимум одно dynamic. `TryReadDistanceJoint3D` возвращает мировой снимок обоих якорей, текущей/заданной длины и Hz/damping, `TryDestroyDistanceJoint3D` снимает только данный constraint. Handle содержит world-local opaque token, не native ID; чужой world view, не runtime thread, замена 3D сцены, disposal, повторное снятие, устаревший ABI и OFF дают false, состояние default. `IsValid` проверяет живой constraint. Авторинг сцены и графовые nodes отдельно.


### SDK-31 — маршрут по сетке TileMap 2D

`IWorld.TryFindTilePath2D(in TileNavigationQuery2D query, Span<TileNavigationCell> destination, out TileNavigationInfo info)` читает текущую неизменяемую карту сцены. Явный подписанный прямоугольник до 128×128 клеток, независимый от камеры и страницы редактора. Центр клетки в мире равен (X × CellSize, Y × CellSize). Все твёрдые клетки всех слоёв блокируют путь независимо от маски физики; пустые клетки свободны. Кратчайший путь по четырём соседям детерминирован; обе конечные клетки включены. Found с недостаточной ёмкостью возвращает false и RequiredCount без записи; завершённый OutsideBounds, BlockedStart, BlockedGoal или Unreachable возвращает true с нулевой длиной. Ошибка/недоступность возвращает false/default; проверяются параметры, полный маршрут, поток и lifetime.

```csharp
var query = new TileNavigationQuery2D(new(-8, -8), 16, 16, new(-2, 0), new(3, 0));
Span<TileNavigationCell> path = stackalloc TileNavigationCell[256];
if (World.TryFindTilePath2D(query, path, out var info) &&
    info.Status == TileNavigationStatus.Found)
{
    var route = path[..info.RequiredCount];
    // Использовать координаты клеток для собственной логики движения.
}
```

Запрос не продвигает симуляцию, не меняет сущности или карту, не зависит от native ABI; не учитывает динамические объекты, радиус агента, диагонали или высоту. Для движения с коллизиями нужен отдельный контроллер.


### SDK-32 — курсор клеточного маршрута

`TileRouteCursor2D.TryCreate(path, info, out cursor)` копирует полный успешный маршрут, проверяет размер клетки, число, допустимые мировые центры, отсутствие повторов и переходы по четырём соседям. `NextWaypoint` возвращает следующую клетку и её мировой центр; `ReachedCount` — число центров, подтверждённых наблюдаемой позицией; `Reset()` начинает тот же маршрут заново.

`TryPlanStep(in Transform2D observed, double maxDistance, out Transform2D proposed, out bool complete)` рассчитывает шаг не длиннее положительной конечной дистанции, сохраняет угол и масштаб, не перепрыгивает через следующий центр даже при большом бюджете. Прогресс подтверждается только когда наблюдаемая позиция достигла центра; если прошлый предложенный шаг не применён, повторное чтение не пропускает клетку. Позиция вне текущей/предыдущей клетки отклоняется без прогресса. Последнюю клетку подтверждает следующее наблюдение фактической позиции. Успешный расчёт **не** изменяет ECS и не проверяет физику; пользовательский C# контроллер применяет позицию (только свободная сущность) либо использует центр для физического перемещения. Это не замена проверке коллизий, габаритов агента и динамических препятствий.

### SDK-PARAM-01 — авторские входные параметры экземпляра GameBehaviour

`protected bool TryReadIntParameter(string name, out int value)` читает из immutable snapshot конкретной привязки, не из общей сессии. Имена регистрозависимы: ASCII `[A-Za-z_][A-Za-z0-9_]{0,47}`; максимум 16 значений Int32. Host копирует словарь перед OnCreate; отсутствующие параметры, stale entity/другой поток возвращают false, после Destroy входы освобождены. Параметры не являются автоматически отражёнными полями, не перезаписываются игровым кодом и не предоставляют разрешений на запуск C#.

### SDK-GRAPH-USER-01

Для явно включённого авторского C# graph bridge реализуйте `IGraphIntSignalReceiver.ReceiveGraphIntSignal` и принимайте только `GraphIntEndpointCatalog.UserCommand`. Событие `TryEmitGraphIntEvent(GraphIntEndpointCatalog.UserEvent, value)` публикует Int32 из успешного callback на ближайшей границе fixed tick. Каждая команда и подписка имеют точный UUID объекта; состояние экземпляров независимо. Компилятор графа и проверка метаданных DLL подтверждают тип совместимости до отдельного согласия на исполнение. Другие имена, отражение произвольных методов и автоматический запуск исходника не поддерживаются.
