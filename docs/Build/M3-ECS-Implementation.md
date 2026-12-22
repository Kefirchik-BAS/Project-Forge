# M3 ECS Implementation Plan

**Status:** ECS-01 implemented; ECS-02 component operations, fixed-capacity chunks, canonical archetypes and chunk growth implemented; entity-indexed storage, atomic migration and World integration implemented; ECS-03 bounded queries and atomic component/destroy command batches implemented; archetype-indexed queries and entity creation commands next  
**Base:** implementation/m2-core-platform  
**Architecture source:** docs/Modules/ECS-Specification.md and ADR-0011

## Goal

Implement the first independent World/ECS runtime layer on top of the verified M2 Core, Platform and EngineHost foundation. ECS must remain independent of renderer, physics, Editor and platform backends.

## Delivery slices

### ECS-01 — Identity and component registration

- Add WorldId and generation-checked Entity handles.
- Keep stable Entity UUIDs separate from runtime handles.
- Add stable ComponentTypeId and schema-version registration.
- Reject duplicate type IDs, conflicting registrations, stale handles and cross-world handles.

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

### ECS-03 — Queries and structural barriers

- [x] Add required/optional/excluded component query descriptions with unique, registered term validation.
- [x] Return bounded snapshots of generation-checked Entity handles; no component pointers are retained by a query.
- [x] Enforce query term/result limits and reject truncation instead of returning partial snapshots.
- [x] Add a World-owned structural command buffer with owned copies of newly supplied component values.
- [x] Commit component changes and entity destruction at an explicit safe point.
- [x] Stage batches in a deep storage snapshot; a failed command leaves live storage and entity identity unchanged.
- [x] Bound command count (4,096), per-command component types (256), query scans (10,000,000 slots), query results (1,000,000) and atomic component snapshots (250,000 stored entities).
- [ ] Add entity creation to the command buffer.
- [ ] Replace the initial World-slot query scan with archetype-indexed query traversal and benchmark it.

### ECS-04 — Lifecycle, serialization hooks and scheduler baseline

- Add Created/Configured/Running/Paused/Stopping/Disposed/Failed world lifecycle.
- Add serialization descriptors for stable UUID/type/schema data without pointers or backend objects.
- Add system phase and declared read/write access metadata.
- Detect conflicting schedules; parallel execution remains disabled until safe access proof exists.

## Invariants

- Entity identity is never a pointer.
- Destroy increments generation before index reuse.
- Component registration validates stable IDs and schema versions.
- Component views never outlive their structural epoch.
- Failed structural batches leave the previous valid world state intact.
- Unknown serialized component types are preserved or rejected by explicit policy, never silently reinterpreted.
- No third-party ECS dependency without a benchmark and separate ADR.

## Verification

- C++20 unit tests for stale/cross-world handles, duplicate/missing components, UUID stability, archetype transitions, canonical signatures, chunk growth, relocation reporting, structural failure atomicity and query filters.
- Windows 2022 and Ubuntu 24.04 CI remain required.
- No ECS feature is considered complete from compile success alone; behavior and invariant tests are required.

## Out of scope for this first M3 slice

Renderer/physics backends, scene document ownership, asset/resource manager, scripting runtime, Editor UI, audio/input device access and gameplay systems.
