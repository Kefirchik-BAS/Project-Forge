# ECS Specification

**Статус:** Draft 1.0  
**Основа:** TDD 1.2, ADR-0011.

## 1. Цель и решение

На первом этапе используется собственная ECS. Причина — необходимость согласовать идентичность сущностей, сериализацию, инспекторы, undo/redo и Native/Managed boundary. Сторонняя ECS может быть рассмотрена только после сравнительного benchmark и ADR.

## 2. Модель данных

- World: изолированный контейнер сущностей, компонентных storage и систем.
- Entity: индекс + generation + world ID.
- Component: типизированные данные без скрытого владения ресурсами.
- System: логика обработки query.
- Query: выборка по required/optional/excluded component sets.
- Command Buffer: структурные изменения, применяемые в безопасной точке.
- Archetype/Storage: внутренний механизм хранения; публичный API от него не зависит.

## 3. Entity identity

Entity ID не является указателем. Destroy увеличивает generation. Повторное использование индекса не делает старый ID валидным. Entity UUID используется для сериализации и cross-scene references; runtime handle — для быстрого доступа.

## 4. Component rules

- Компонент имеет стабильный type ID.
- Компонентная схема версионируется.
- Сериализуемые поля имеют явные правила.
- Ссылки на ресурсы хранят UUID, а не адрес в памяти.
- Компоненты не должны напрямую владеть backend objects.
- Ресурсы представлены handles/references через Resource Manager.

Реализован ABI 1.16 Transform3D: самостоятельный компонент с ID `0x4652470000000003`, schema v1. XYZ позиции, Эйлер X/Y/Z (градусы), масштаб XYZ; значения как у авторской 3D-сцены. Независим от Transform2D и backend-объектов. Снимок записывает ровно девять little-endian double, а restore отклоняет невалидный/неполный payload атомарно. UUID и generation checked handles сохраняют прежние контракты. Дальше: загружать авторские 3D-объекты в этот компонент, затем SDK и игровой runtime.

Начальные компоненты: Transform, Camera, SpriteRenderer, MeshRenderer, Rigidbody2D, Collider2D, Rigidbody3D, Collider3D, Animator, AudioSource, AudioListener, Light, Script, UIElement, NavigationAgent.

## 5. Storage

Базовый storage — archetype/chunk-oriented ECS с таблицей entity-location для быстрого поиска. Компоненты одного archetype хранятся последовательно в чанках фиксированной ёмкости. При изменении состава компонентов entity мигрирует в другой archetype через structural command barrier.

Публичный API не раскрывает layout чанков. Component views имеют ограниченный lifetime и не могут сохраняться как постоянные указатели между structural changes. Entity UUID и generation handles остаются стабильными независимо от миграции.

Решение выбрано как базовый компромисс для итерации по большим наборам сущностей и предсказуемого доступа к компонентам. Оптимизации и размер chunk уточняются измерениями; изменение самой storage family требует ADR и не блокирует публичный контракт.

## 6. System scheduling

- Systems объявляют read/write access к component types.
- Первая реализация исполняет системы последовательно в порядке регистрации внутри каждой фазы и проверяет объявленный доступ во время callback.
- Параллельное исполнение, dependency graph и автоматическое планирование конфликтов остаются будущим этапом; текущий scheduler не запускает системы одновременно.
- Системы имеют phase: PreUpdate, FixedUpdate, Update, PostUpdate, Animation, PhysicsSync, RenderPrep.
- Renderer/physics backend вызываются в своих фазах.

### 6.1 System callback and phase contract

The baseline scheduler phases are ordered as follows within a simulation frame:
1. `PreUpdate` — prepare simulation inputs and state;
2. `FixedUpdate` — zero or more fixed-timestep system passes;
3. `PhysicsSync` — publish post-step physics state and contact results into the ECS-visible snapshot;
4. `Update` — variable-step gameplay systems;
5. `Animation` — evaluate animation state and pose;
6. `PostUpdate` — finalize gameplay state after simulation/animation;
7. `RenderPrep` — prepare immutable render-facing snapshots.

Between `FixedUpdate` and `PhysicsSync`, the Physics module performs its internal pre-step ECS-to-backend synchronization, executes the fixed physics step, and copies authoritative post-step state/contact results into the ECS-visible snapshot. `PhysicsSync` systems then consume those completed results; the phase is not a second physics simulation. Systems declare read/write component access before registration. A system callback receives a non-copyable, callback-scoped `SystemContext` containing WorldId, current phase, frame/fixed-step metadata, DeltaSeconds and a cooperative `CancellationToken`. Structural operations are exposed through checked context methods and forwarded to the World-owned command buffer; the callback does not own or receive the buffer itself. Typed EntityQuery snapshots return generation-checked Entity handles rather than native component pointers. The context, query snapshots and component views are callback-scoped and must not be retained across callbacks, frames or awaits.

The first release is strictly sequential and does not support concurrent invocation of one system instance or user-defined partitioned execution. Declared read/write sets are validated at runtime, but they are not yet used to construct a parallel schedule. Structural mutations are submitted through a World-owned command buffer and committed atomically at the end-of-phase barrier before the next phase starts. Mutations are not visible to other systems in the same phase. Cooperative cancellation is checked before and after each callback; a cancelled callback rolls back only its own commands and is not quarantined. Hosts can inspect bounded scheduler counters and phase timing.

## 7. Structural changes

Entity/component create/destroy во время query iteration выполняется через command buffer. Deferred entity creation reserves a UUID-backed slot, but the handle remains non-alive and invisible to queries until the atomic phase commit succeeds. Clearing commands, stopping the World or rolling back a callback cancels the reservation and advances its generation. Commands are applied at a barrier point. A failed batch must not leave partially modified storage or entity identity.

## 8. Thread safety

Каждый component storage имеет access policy. Data race недопустим. В debug build scheduler проверяет конфликтные access declarations. Синхронизация не должна маскировать неправильные зависимости.

## 9. Serialization

Первая реализация сериализации предоставляет pointer-free `WorldSnapshot` и бинарный codec `PFECS001` (format version 1):
- entity UUID;
- component type ID и schema version;
- opaque component payload, сформированный явным callback-serializer;
- resource UUID references, если они включены в пользовательский payload.

Каждый ComponentDescriptor может зарегистрировать парные serializer/deserializer callbacks. Raw object memory, padding и native pointers никогда не копируются в snapshot. Бинарные integer-поля codec записываются little-endian. Snapshot ограничен по числу entities/components и размеру payload. Snapshot разрешён только на structural safe point без pending commands. Restore выполняется только в пустой Running World и коммитится атомарно. Неизвестный component type и несовпадающая schema version отклоняются; автоматические schema migrations и сохранение unknown component types пока не поддерживаются.

Не сериализуются:
- указатели;
- временные handles;
- allocator internals;
- GPU/physics backend objects.

## 10. Editor integration

Editor получает snapshot/commands через Engine Host. Inspector не держит native pointer. Изменение значения — команда с old/new values, чтобы поддерживать undo. Runtime state и saved scene state различаются явно.

## 11. Acceptance tests

- stale entity ID rejected;
- UUID сохраняется при save/load;
- unknown component types and schema versions are rejected by explicit policy;
- add/remove component во время system iteration безопасно;
- system scheduler выявляет read/write conflicts;
- PhysicsSync observes post-step transforms/contact results from the same fixed-step cycle;
- parallel read-only query проходит race tests (future work; current scheduler is sequential);
- editor undo восстанавливает component value;
- serialization не содержит native pointers.


## 12. World and system lifecycle

World states: Created → Configured → Running → Paused → Stopping → Disposed. Structural changes are applied at defined synchronization points. System registration is frozen for an update phase; changes are staged and applied at a safe point. A system is configured once before registration; read/write declarations remain immutable while active. System callback context and query/component views expire when the callback/scope ends and cannot cross an await. Destroying a world invalidates all entity/component views and handles.

## 13. Performance constraints

- Archetype/chunk storage is the baseline; chunk size and archetype granularity remain benchmark-driven.
- Queries are cached where safe and invalidated by structural changes.
- Hot iteration should use contiguous component ranges and avoid per-entity heap allocation.
- Structural changes are batched.
- Parallel systems declare read/write component access; conflicting schedules are rejected or serialized.
- Track entity count, archetype count, chunk occupancy, query time, structural-change cost and scheduler wait time.

Acceptance extension: benchmark spawn/despawn bursts, query iteration, component mutation and parallel read/write scheduling. The benchmark suite and optimization of componentless queries' bounded slot scan remain pending.
## 14. Scope

In scope: entity identity, component registration/storage, archetype/chunk transitions, queries, system scheduling, structural command buffers, world snapshots and ECS serialization hooks.

Out of scope: scene document ownership, asset import/loading, renderer/physics backend implementation, audio/input device access, Editor UI and direct filesystem/network access.

## 15. Security boundary

- Entity handles are type/generation/world checked; stale or cross-world handles fail safely.
- Component type registration, serializer callback pairs, snapshot bounds and deserialized component payloads are validated before storage mutation.
- Snapshot restore rejects unknown component types and schema mismatches without leaving partial entity reservations.
- Query and command-buffer limits prevent unbounded allocations or unbounded structural work.
- ECS does not execute component data as code and does not expose raw native pointers through Managed SDK.
- User scripts interact through validated SDK operations; direct memory access is prohibited.


## 16. Error and recovery model

Stable ECS diagnostic categories include invalid/stale/cross-world entity handle, component type unregistered, component missing, duplicate component add, invalid component payload, structural command rejected, command batch failed, scheduler access conflict, world disposed and resource exhausted. Expected API failures return typed results or documented managed exceptions; diagnostics include world/entity/system IDs and correlation IDs. Structural command batches are atomic: a failed batch leaves the previous valid world structure intact. A system exception quarantines/disables the failing system according to policy and does not silently stop unrelated systems. If world invariants cannot be verified after an internal failure, the world transitions to Failed and is not exposed as healthy.

## Runtime component value updates

The World::set_component(entity, value) API replaces an existing component value without changing the entity's archetype signature. It uses copy-first construction and a noexcept move into the existing storage row. When a World is Running or Paused, the operation is accepted only at a safe point: no scheduler callback may be active and no structural commands may be pending.

The native ABI runtime registers stable forge.transform2d and forge.sprite2d component IDs. Transform2D stores position, rotation and positive scale as five little-endian IEEE-754 values. Sprite2D stores a bounded UTF-8 project-relative path restricted to PNG/JPEG files beneath Assets/Sprites. Both components have schema-versioned serializers for World snapshots.


ECS-Perf (managed preview): each capture still reads the current native Transform2D and Sprite2D ABI. The world-local cache compares exact UTF-8 bytes before reusing a validated path, and reuses an immutable entity record only while transform, visibility, presentation and sprite region/path remain equal. A changed capture owns a new immutable frame; an unchanged capture returns the same read-only frame. Old records and frame contents remain unchanged, and disposal clears all caches. The cache is bounded by the fixed active entity catalog and does not change the native snapshot serialization contract.
