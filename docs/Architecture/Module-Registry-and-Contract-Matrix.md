# Module Registry and Contract Matrix

**Версия:** Draft 1.0  
**Статус:** Registry baseline — module API review pending  
**Связанные документы:** Module System Specification, Architecture Specification, Module API Contract Matrix, TDD 1.2.

## 1. Правила реестра

- Stable module IDs не меняются при переименовании каталога или сборочной единицы.
- Module IDs уникальны во всём registry and use canonical lowercase dot-separated IDs; semantic validator проверяет уникальность, наличие зависимостей, process roles and modes, safe/existing specification paths and cycle-free graph.
- Every module declares `process_role`: `null` for reusable libraries or one of `engine_host`, `editor`, `build_worker`, `asset_worker`, `ai_worker`, `plugin_host` for process-hosted modules. `execution_boundary: worker_process` alone does not distinguish worker identities.
- Каждая строка описывает архитектурную ответственность, а не обещание реализованной функции.
- Physical assembly boundaries (CMake targets, .NET assemblies, processes) фиксируются отдельно после build graph review.
- Все модули обязаны иметь паспорт по Module System Specification.
- Модуль не может ссылаться на внутренние типы другого модуля; только на опубликованный contract.
- Зависимость добавляется в реестр до изменения build graph.

## 2. Module registry

| Stable ID | Module | Responsibility | Contract specification | Baseline dependencies |
|---|---|---|---|---|
| forge.core | Core | Lifecycle, diagnostics, memory services, jobs, events, commands and transactions | Native Core Specification | Platform.Contracts |
| forge.engine.host | Engine Host | Process lifecycle, module composition, IPC sessions, runtime modes and recovery | Engine Host Specification | Core, Platform.Host, Serialization, ECS, runtime services (in-process), Asset Worker and Plugin Host (IPC) |
| forge.platform.contracts | Platform Contracts | OS-independent contracts for filesystem, clock, windows, surfaces and capabilities | Platform Specification | None |
| forge.platform.host | Platform Host | OS-specific implementations of Platform contracts | Platform Specification | Platform.Contracts, Core, OS APIs |
| forge.ecs | ECS | Entity identity, component storage, queries, systems and scheduling | ECS Specification | Core, Serialization |
| forge.resources | Resource System | Asset identity, resource handles, cache, versioning and dependency graph | Resource Management Specification | Core, Platform.Contracts, Serialization |
| forge.scene | Scene | Scene graph, entity persistence, prefab instances and references | Scene Module Specification + Scene Data Formats | Core, ECS, Resources, Serialization |
| forge.renderer | Renderer | Forge render API, render graph, 2D/2.5D/3D backend abstraction | Renderer Specification | Core, Platform.Contracts, Resources |
| forge.physics | Physics | 2D and 3D worlds, queries, collision events and backend adapters | Physics Specification | Core, ECS, Platform.Contracts |
| forge.animation | Animation | Sprite/skeletal clips, state machines, blending, layers and events | Animation Specification | Core, ECS, Resources |
| forge.audio | Audio | Mixer, sources, listeners, streaming and device recovery | Audio Specification | Core, Platform.Contracts, Resources |
| forge.input | Input | Action maps, device abstraction, contexts, focus and remapping | Input Specification | Core, Platform.Contracts |
| forge.ui.runtime | In-Game UI | Runtime UI tree, layout, text, navigation and accessibility | In-Game UI Specification | Core, Renderer, Input, Resources |
| forge.scripting | Scripting Runtime | C# assembly loading, script lifecycle and managed/native bridge | Managed Runtime Specification | Core, ECS, Scene, Native ABI |
| forge.asset.pipeline | Asset Pipeline | Importers, processors, metadata, validation and reimport | Asset Pipeline Specification | Core, Resources, Platform.Host, Serialization |
| forge.visual.logic | Visual Logic | Graph model, type checking, IR execution and debugger | Visual Logic Specification | Core, ECS, Scripting, Serialization |
| forge.editor | Editor | Workspaces, inspectors, scene/asset tools and editor interaction | Editor Module Specification + UX Specification | Project Intelligence (in-process), Engine Host, AI Worker, Build Worker, Plugin Host (IPC) |
| forge.project.intelligence | Project Intelligence | Code/graph/project analysis, diagnostics and transactional fixes | Project Intelligence Specification | Core (Commands/Transactions), Roslyn, SDK |
| forge.ai | AI Studio | Providers, routing, agents, context and permission-controlled tools | AI Agent Protocol | Project Intelligence, Tools, IPC, SDK |
| forge.plugin.host | Plugin Host | Isolated plugin lifecycle, permissions, package validation and IPC | Plugin SDK Specification | IPC, Security, SDK |
| forge.build | Build System | Build graph, profiles, packaging, reproducibility and artifacts | Build Specification | Core, Platform.Host, Engine Host, Asset Pipeline (IPC), Resources (IPC), Scripting (IPC), Serialization |
| forge.serialization | Serialization | Versioned encodings, schema validation, migration, atomic persistence and recovery | Serialization and Migration Specification | Core, Platform.Contracts |

## 3. Dependency direction

Allowed baseline direction:

- Platform → OS APIs only.
- Core → Platform contracts; Core must not depend on domain modules.
- ECS / Resources → Core.
- Scene → ECS + Resources + Core.
- Renderer / Physics / Audio / Input → Core and their declared data/service contracts.
- Runtime/Scripting → Engine services through public contracts.
- In-Game UI → Renderer + Input + Resources through contracts.
- Editor → editor-facing SDK and IPC; it must not link to private Engine Host implementation.
- Project Intelligence / AI → command/tool/SDK surfaces; no direct mutation of engine internals.
- Plugin Host → IPC + security contracts; plugin code remains out-of-process.
- Build → explicit build and asset contracts.

Any dependency that points upward against these rules requires an ADR and architecture review. Cycles are prohibited.

## 3.1 In-process and IPC dependency modes

The machine-readable registry distinguishes dependency mode explicitly:
- in_process — provider is a reusable library (`process_role: null`) or consumer and provider share the same non-null `process_role`;
- ipc — consumer and provider have different non-null `process_role` values and interact only through the versioned IPC contract. A process boundary must never be represented as a direct library link.

A module hosted in a reusable library may be loaded by multiple approved processes; it does not itself own a process role. A process-hosted module has exactly one logical role. Build Worker and Asset Worker are distinct roles even though both use the broad `worker_process` execution boundary.

Baseline cross-process dependencies:
- Editor ↔ Engine Host: IPC.
- Editor/Engine Host ↔ Plugin Host: IPC; runtime plugins are controlled by Engine Host, editor plugins by Editor.
- Editor ↔ Build Worker: IPC.
- Build Worker ↔ Asset Pipeline Worker: IPC for asset-cook jobs.
- Engine Host/Resource Manager ↔ Asset Pipeline Worker: IPC for import registration and resource publication.
- Build Worker ↔ Resource Manager and Scripting Build API: IPC.
- Editor ↔ AI Worker: IPC for agent/provider task lifecycle.
- AI Worker ↔ Editor Project Intelligence/Tool Broker: IPC for typed tool proposals and approved results.
- Build Worker → Platform.Host process/filesystem services: in-process, with a restricted host capability and host-issued ProcessGrantId; only verified toolchain binaries or hash-bound artifacts from the current job may be launched.

Platform.Host is a reusable platform-provider library that may be loaded by Engine Host or an approved worker process; Platform.Contracts remains dependency-free.

## 4. Contract completion checklist

A module row is not Ready for implementation until its module spec explicitly records:
- public API surface and version, linked to the Module API Contract Matrix;
- ownership of mutable state and resources;
- lifecycle and rollback behavior;
- thread affinity and concurrency model;
- dependency and capability contract;
- stable error codes and diagnostics;
- serialization schema and migration, if applicable;
- security and permission boundary;
- performance budgets and test workloads;
- contract/integration tests and acceptance criteria.

## 5. Registry maintenance

Every module addition, split, merge, rename, or dependency change updates:
1. this registry;
2. Architecture Specification dependency map;
3. module specification;
4. build graph documentation;
5. ADR if a boundary or architectural invariant changes;
6. Project Status and Work Log.

A module split is justified only when it creates a real independent responsibility, lifecycle, owner, test boundary or release boundary. Avoid splitting purely to increase file or project count.

## 6. Open validation items

- Physical assembly boundary for Serialization remains undecided; the logical module contract is documented separately.
- Resource Management and Asset Pipeline have distinct responsibilities: runtime lifetime/loading versus import/processing.
- Editor sub-tools may remain assemblies within one Editor process; they are not automatically plugins.
- AI provider workers and plugin hosts are process boundaries, not ordinary in-process modules.
- Final dependency edges and assembly boundaries require review against the complete API matrix before implementation approval.
- Process-role consistency is checked separately from broad execution-boundary labels; the registry must reject cross-role `in_process` edges and same-role IPC edges unless a future explicitly documented exception is introduced.
