# Engine Host Module Specification

**Версия:** Draft 0.1.0  
**Статус:** Process-host passport baseline reviewed; exact API freeze and platform prototype validation pending  
**Модуль:** `forge.engine.host`  
**Process role:** `engine_host`  
**Связанные документы:** TDD 1.2, Architecture Specification, Module System Specification, Module Registry, Module API Contract Matrix, Native ABI, IPC Protocol, Security, Build, Native Core, ECS, Renderer, Physics, Resources.

## 1. Назначение

Engine Host — доверенный runtime process composition root. Он запускает, связывает и контролирует engine modules в одном процессе, предоставляет версионированный IPC endpoint редактору и другим разрешённым процессам, а также поддерживает editor preview, development, release and headless build-service modes.

Engine Host is not a game module and does not replace Core, ECS, Scene, Renderer or other domain services. It owns process lifecycle and service composition; domain modules own their respective runtime state.

## 2. Responsibility and non-responsibility

Engine Host owns:
- process startup/shutdown and runtime mode;
- module discovery, dependency resolution, topological startup and reverse shutdown;
- IPC endpoint creation, peer authentication, handshake and session lifecycle;
- runtime capability publication and health state;
- project/runtime session orchestration;
- crash diagnostics, safe restart policy and process-level recovery;
- controlled activation/deactivation of runtime Plugin Host sessions.

Engine Host does not own:
- ECS world data (ECS owns it);
- scene graph/prefab state (Scene owns it);
- runtime resource handles/cache (Resource Manager owns them);
- GPU backend state (Renderer owns it);
- physics simulation state (Physics owns it);
- user project source files or Editor workspace state;
- Build Supervisor grants (Editor-side Build Supervisor is the only issuer).

## 3. Process role and module composition

Engine Host has `execution_boundary: engine_host` and `process_role: engine_host`. It composes these in-process modules:
- Core and Platform.Host reusable libraries;
- Serialization, ECS and Platform.Contracts reusable libraries;
- Resources, Scene, Renderer, Physics, Animation, Audio, Input, In-Game UI, Scripting and Visual Logic runtime modules.

Runtime Plugin Host is a separate process role and is reached through IPC. No plugin code is loaded into Engine Host.

## 4. Dependencies and contracts

Registry dependencies:
- `forge.core`, `forge.platform.host`, `forge.serialization`, `forge.ecs` — `in_process`;
- `forge.resources`, `forge.scene`, `forge.renderer`, `forge.physics`, `forge.animation`, `forge.audio`, `forge.input`, `forge.ui.runtime`, `forge.scripting`, `forge.visual.logic` — `in_process`;
- `forge.asset.pipeline` — `ipc` for import dispatch and asset publication coordination;
- `forge.plugin.host` — `ipc`.

External contracts:
- Native ABI for managed bootstrap and controlled native entry points;
- IPC Protocol for Editor, Build Worker, Asset Worker and Plugin Host sessions;
- Platform.Host process/window/filesystem capabilities;
- versioned project/runtime descriptors and module registry.

## 5. Public logical API surface

Proposed logical interfaces (not frozen declarations):
- `IEngineHostLifecycle`: start, stop, restart-after-failure and query host state;
- `IEngineHostSession`: create/close project runtime session and report session status;
- `IRuntimeModeService`: select EditorPreview, GameDevelopment, GameRelease or Headless mode;
- `IModuleActivationService`: validate dependencies, start/stop modules and publish capabilities;
- `IHostDiagnostics`: expose process health, module states and crash diagnostics;
- `IHostIpcEndpoint`: create authenticated endpoints and negotiate protocol/capabilities.

All external calls use versioned DTOs over IPC or the documented Native ABI. Raw pointers, native object references and OS handles never cross process boundaries.

## 6. Lifecycle

1. Created — process started by an authorized supervisor or standalone launcher.
2. Bootstrapping — validate configuration, executable/runtime versions and process capabilities.
3. EndpointReady — create local IPC endpoint with ACL and unpredictable session identity.
4. Handshaking — authenticate peer and negotiate protocol/capabilities.
5. ResolvingModules — validate registry, versions, dependencies and module process roles.
6. Initializing — initialize reusable libraries and prepare runtime modules in topological order.
7. Ready — publish runtime capabilities only after required modules are fully started.
8. Running / Paused / Headless — execute the selected runtime mode.
9. Quiescing — reject new work, cancel/finish operations and stop accepting new sessions.
10. ShuttingDown — stop modules in reverse dependency order, flush owned journals and release resources.
11. Stopped — close IPC endpoint and exit.

Any required module startup failure triggers reverse-order rollback; Engine Host must not report Ready with a partially initialized required runtime. Optional modules may be unavailable only when capability negotiation explicitly marks their features unavailable.

## 7. Module activation and dependency resolution

- Validate unique module IDs, contract versions, process roles and dependency modes before loading.
- Reject missing required dependencies, unsupported version ranges, cross-role in-process edges and cycles.
- Start dependencies before dependents using topological order.
- Stop dependents before providers.
- Resolve reusable libraries into the Engine Host process only; a library cannot depend on a process-hosted module.
- A runtime module failure transitions the host to Degraded or Failed according to its declared criticality and emits a stable diagnostic.
- Module activation is transactional: a failed startup rolls back all modules started by that activation attempt.

## 8. IPC and security

- Editor ↔ Engine Host and Build Worker ↔ Engine Host use authenticated, versioned IPC.
- A headless Engine Host started for a build/test job is launched only with a ProcessGrantId issued by the Editor-side Build Supervisor after verification of the installed runtime manifest; Build Worker cannot mint or broaden this grant.
- Asset Worker accesses Resource Manager only through the authorized broker/IPC publication contract.
- Plugin Host is separately authenticated and receives only the runtime plugin capabilities approved by Engine Host policy.
- Peer-supplied paths, arbitrary commands and native pointers are never accepted as authority.
- Session secrets travel only through protected inherited channels/handles, never command-line arguments or project files.
- IPC queues, payload sizes, concurrency and operation timeouts are bounded.
- Disconnect resolves pending operations as connection_lost; non-idempotent operations are queried by operation ID before retry.

## 9. Error and recovery model

Stable host diagnostic categories:
- `host.configuration_invalid`;
- `host.runtime_version_mismatch`;
- `host.protocol_mismatch`;
- `host.peer_unauthorized`;
- `host.module_missing`;
- `host.module_version_conflict`;
- `host.module_start_failed`;
- `host.module_stop_failed`;
- `host.dependency_cycle`;
- `host.endpoint_failed`;
- `host.session_failed`;
- `host.resource_exhausted`;
- `host.operation_timeout`;
- `host.shutdown_timeout`;
- `host.internal_error`.

Every failure includes a stable code, diagnostic ID, module/session context, retryability and recovery guidance. Startup failures roll back; a host crash is recorded by the parent supervisor; restart always uses a new session ID and endpoint. Project source data is not modified by host recovery.

## 10. State ownership

- Engine Host owns process/session/module state and IPC endpoint lifecycle.
- Individual modules own domain state and expose it through their contracts.
- Editor owns workspace and user-facing undo history.
- Resource Manager owns runtime resource handles; Asset Worker owns only temporary staged import outputs.
- Build Worker owns build jobs/artifact staging; it does not own Engine Host runtime state.
- All cross-module mutations use commands or transactions where multiple owners are involved.

## 11. Performance and observability

Track startup and shutdown duration, module activation time, IPC handshake latency, request latency, queue depth, active operations, process memory, thread count, runtime frame timing and crash/restart count. Module initialization is asynchronous where safe; UI processes never synchronously wait for long host startup or module activation.

## 12. Testing requirements

- clean startup and reverse-order shutdown;
- dependency/version/role validation and cycle rejection;
- rollback after failure at each startup stage;
- IPC authentication, handshake, timeout, cancellation and disconnect;
- headless startup without Editor/UI dependencies;
- runtime mode transitions and capability publication;
- Plugin Host crash isolation;
- Engine Host crash diagnostics and restart with a new session;
- large project/resource startup and memory-pressure tests;
- repeated start/stop and leak checks.

## 13. Acceptance criteria

Engine Host is ready only when:
1. required modules start in dependency order and stop in reverse order;
2. failed startup rolls back without publishing partial Ready state;
3. Editor and Build Worker communicate only through versioned IPC;
4. headless mode runs without Avalonia or Editor dependencies;
5. process roles and dependency modes are validated before activation;
6. runtime plugin failures do not corrupt Engine Host state;
7. diagnostics are actionable and project files remain intact after failure;
8. startup, shutdown and runtime performance meet reference workload budgets.

## 14. Open validation

- Native/Managed hostfxr lifecycle and ABI layout require a dedicated prototype.
- Renderer viewport embedding and GPU device recovery require platform validation.
- OS-level peer authentication and child-process containment require per-platform security tests.
- Exact IPC operation payload schemas are frozen in the API contract phase after TDD approval.

## 15. Initial native bootstrap implementation

The first native Engine Host slice is implemented as the `forge_engine_host` library. It is intentionally narrower than the complete process-host specification above and does not claim that IPC, process supervision, module discovery or runtime module activation are complete.

- `EngineHost::start` opens the root-scoped Platform.Host transaction journal and runs Core recovery before constructing the host's `TransactionManager`.
- The returned host owns the file-backed journal and transaction manager. The caller-owned `IFileSystem` capability and recovery registry must outlive the host.
- If the journal is malformed, requires manual inspection, or a required recovery factory is unavailable, startup returns a typed error and no ready host is exposed.
- A clean startup, startup recovery, missing-factory fail-closed behavior and post-recovery transaction execution are covered by the `engine_host.startup` CTest.
- Windows CI run #653 passed CTest 15/15, including the Engine Host bootstrap tests.

Still pending: process lifecycle and shutdown orchestration, runtime mode selection, module registry loading/activation, IPC endpoints and authentication, child-process supervision, and integration of the remaining runtime modules.

### EngineHost exception boundary and lifetime clarification — Windows CI #656

- Startup now converts unexpected exceptions during journal recovery into typed Core errors instead of allowing them to escape the EngineHost factory.
- The API documentation explicitly states that the caller-owned filesystem capability must outlive the returned EngineHost.
- Windows CI run #656 passed native C++20/MSVC build, CTest 15/15, schema/semantic validation, managed .NET 10 smoke, manifest verification and artifact upload.
- Artifact [project-forge-m1-build-656.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51113147734/artifacts/17570151727), artifact ID `17570151727`, ZIP SHA-256 `15e053f719f6942cbe60aebda8fead08769ce540ade05d77d1f0bab090db4822`.

### Module lifecycle and dependency manager — Windows CI #669

The native Engine Host now includes a static module lifecycle manager.

- Module instances are registered with stable IDs, semantic versions and explicit dependencies.
- In-process dependencies are validated before initialization. Exact and caret version ranges are supported; missing modules, invalid ranges, incompatible versions and dependency cycles fail before any module starts.
- IPC dependencies are not resolved as local modules and do not impose an in-process startup edge.
- Modules start in deterministic topological order. If initialization fails, the failing module is cleaned up and previously started modules shut down in reverse order.
- Normal shutdown also runs in reverse dependency order and continues after individual shutdown failures.
- `EngineHost::start` now performs journal recovery first, registers and starts the supplied module instances, and returns a ready host only after all module initialization succeeds. The host stops modules when its lifetime ends.
- The manager operates on statically supplied module instances. Loading module descriptors from the validated JSON registry, dynamic library discovery, IPC endpoint creation and process supervision remain future work.
- Windows CI run #669 passed CTest 16/16, including dependency ordering, version mismatch, missing dependency, cycle detection, startup rollback, IPC dependency handling and EngineHost recovery-before-module-startup.

