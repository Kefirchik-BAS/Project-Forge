# M3 ECS Implementation Plan

**Status:** ECS-01 complete; ECS-02 archetype/chunk storage and failure-atomic migration complete; ECS-03 bounded queries, atomic structural commands and sequential access-checked system scheduler implemented; ECS-04 World lifecycle baseline implemented. Deferred entity creation, frame runner, cancellation/diagnostics and serialization remain.  
**Base:** implementation/m2-core-platform  
**Architecture source:** docs/Modules/ECS-Specification.md and ADR-0011

## Goal

Implement the first independent World/ECS runtime layer on top of the verified M2 Core, Platform and EngineHost foundation. ECS must remain independent of renderer, physics, Editor and platform backends.

## Delivery slices

### ECS-01 — Identity and component registration

- [x] Add UUID-backed World identity and generation-checked Entity handles.
- [x] Keep stable Entity UUIDs separate from runtime handles.
- [x] Add stable ComponentTypeId and schema-version registration.
- [x] Reject duplicate type IDs, conflicting registrations, stale handles and cross-world handles.

### ECS-02 — Archetype/chunk storage

- [x] Add type-erased copy, noexcept move and destroy operations to registered component descriptors.
- [x] Require copy-constructible, noexcept-movable and noexcept-destructible component types so structural migration can preserve the source until destination construction succeeds.
- [x] Add aligned fixed-capacity component columns, bounded dense rows, copy-safe append and noexcept swap-remove compaction.
- [x] Implement canonical sorted archetype signatures and automatically growing fixed-capacity chunk collections.
- [x] Report row compaction relocations so an owning storage layer can keep entity locations synchronized.
- [x] Keep component columns type-erased internally with explicit construct/copy/move/destroy operations.
- [x] Keep component descriptor storage alive longer than all archetypes and their chunks.
- [x] Make World own its ComponentRegistry and ArchetypeStorage; remove component rows on entity destruction and World disposal.
- [x] Keep public API independent of archetype and chunk layout.
- [x] Make structural migration failure-atomic.

### ECS-03 — Queries, command buffers and system scheduling

- [x] Add required/optional/excluded component query descriptions with unique, registered term validation.
- [x] Return bounded snapshots of generation-checked Entity handles; no component pointers are retained by a query.
- [x] Use archetype/chunk traversal for queries with required component terms.
- [x] Include live componentless entities in queries without required terms through a bounded World-slot scan.
- [x] Enforce query term/result limits and reject truncation instead of returning partial snapshots.
- [x] Add a World-owned structural command buffer with owned copies of newly supplied component values.
- [x] Commit component changes, entity creation and entity destruction at an explicit safe point.
- [x] Keep reserved entity handles non-alive and non-query-visible until the create command commits.
- [x] Cancel and generation-invalidate reservations when commands are cleared or a system callback rolls back; preserve reservations after a failed atomic commit for retry.
- [x] Stage batches in a deep storage snapshot; a failed command leaves live storage and entity identity unchanged.
- [x] Bound command count (4,096), per-command component types (256), query scans (10,000,000 slots), query results (1,000,000) and atomic component snapshots (250,000 stored entities).
- [x] Add a sequential scheduler with seven explicit phases, declared read/write access and one structural commit barrier per phase.
- [x] Validate read access for typed component reads and all query terms.
- [x] Require write declarations when adding/removing component types or destroying an entity that owns them.
- [x] Quarantine failed systems, roll back only their callback-local commands and allow healthy systems in the same phase to finish.
- [x] Add deferred entity creation with atomic identity reservation and commit/rollback.
- [ ] Benchmark query traversal and optimize the bounded slot scan required by queries without required terms.

### ECS-04 — Lifecycle, frame execution and serialization

- [x] Add Created/Configured/Running/Paused/Stopping/Disposed/Failed World lifecycle states.
- [x] Gate setup-only registration, entity creation and immediate structural changes.
- [x] Restrict runtime structural changes to command buffers and commit barriers.
- [x] Add system phase and declared read/write access metadata; scheduler remains sequential.
- [x] Add a frame-level runner that sequences PreUpdate, bounded FixedUpdate/PhysicsSync steps, Update, Animation, PostUpdate and RenderPrep.
- [x] Add pause/resume and single-step integration between World lifecycle and fixed-step timing.
- [x] Add cooperative cancellation tokens with pre-callback and post-callback checks; cancelled callbacks roll back their commands without quarantine.
- [x] Add bounded scheduler counters for phases, callbacks, failures, cancellations, quarantines and committed commands, plus phase timing snapshots.
- [x] Add cancellation metadata and scheduler diagnostics/metrics.
- [ ] Add serialization descriptors for stable UUID/type/schema data without pointers or backend objects.

## Invariants

- Entity identity is never a pointer.
- Destroy increments generation before index reuse.
- Component registration validates stable IDs and schema versions.
- Component views never outlive their structural epoch.
- Systems may only read declared component types and may only mutate/remove/destroy component data declared writable.
- Structural changes are invisible to other systems in the same phase and commit atomically at the barrier.
- Failed structural batches leave the previous valid World state intact.
- Unknown serialized component types are preserved or rejected by explicit policy, never silently reinterpreted.
- No third-party ECS dependency without a benchmark and separate ADR.

## Verification

- C++20 unit tests cover stale/cross-world handles, UUID stability, component lifetime operations, archetype transitions, canonical signatures, chunk growth, relocation, structural failure atomicity, query filters, scheduler access declarations, phase barriers, quarantine and World lifecycle transitions.
- Windows 2022 and Ubuntu 24.04 CI run **#890** passed; both platforms built the native modules and passed **19/19 CTest tests**, including cancellation/diagnostics coverage in `ecs.system_scheduler` and cancellation reporting in `ecs.frame_runner`. Managed ABI smoke and build-manifest/hash verification also passed.
- Verified commit: `16d48d30cfee649ddec50f8cc0ad9b94844a6f94`.
- No ECS feature is considered complete from compile success alone; behavior and invariant tests are required.

## Out of scope for this first M3 slice

Renderer/physics backends, scene document ownership, asset/resource manager, scripting runtime, Editor UI, audio/input device access and gameplay systems.
