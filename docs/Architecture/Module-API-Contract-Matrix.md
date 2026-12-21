# Module API Contract Matrix

**Версия:** Draft 1.0  
**Статус:** Logical API baseline — exact signatures and ABI/IPC schemas remain subject to contract freeze.  
**Связанные документы:** TDD 1.2, Module System Specification, Module Registry and Contract Matrix, Native ABI Specification, IPC Protocol Specification.

## 1. Purpose and interpretation

This matrix makes the public surface, operations and state ownership visible for every registered module. Names beginning with `I` are proposed logical interface identifiers, not yet frozen source-level declarations. They must not be interpreted as implemented APIs.

- Exact Native/Managed declarations are frozen in API specifications and generated headers before the first ABI release.
- Cross-process calls use versioned IPC request/response/event contracts; object references and raw pointers never cross process boundaries.
- The machine-readable registry is authoritative for `process_role`; the broad `Process boundary` column below must not be used alone to infer whether two worker modules share a process.
- In-process consumers use only published module contracts, not private implementation types.
- Every returned handle/reference must document ownership, lifetime, thread affinity and invalidation.
- Each module specification remains authoritative for detailed error codes, lifecycle, performance budgets and acceptance tests. The Editor module passport is `docs/Modules/Editor-Specification.md`; UX Specification remains the user-experience policy document.

## 2. Registered module surfaces

| Stable module ID | Process boundary | Contract version | Logical public surface | Primary operations | Owns / does not own |
|---|---|---:|---|---|---|
| `forge.platform.contracts` | library | 0.1.0 | IFileSystem; IPathService; IClock; IWindowService; IFileWatcher; ISystemInfo; IProcessService contract | normalized path resolution; scoped file operations; monotonic time; window/surface lifecycle; process launch by ProcessGrantId | No OS handles; declares contracts only |
| `forge.core` | library | 0.1.0 | IEngineLifecycle; IDiagnostics; IJobSystem; IEventBus; ICommandBus; ITransactionManager; IMemoryService | initialize/shutdown; schedule/cancel jobs; publish/subscribe events; execute commands and transactions; query diagnostics | Engine lifecycle, job queues, event subscriptions, command registry and transaction journal |
| `forge.engine.host` | engine_host | 0.1.0 | IEngineHostLifecycle; IEngineHostSession; IRuntimeModeService; IModuleActivationService; IHostDiagnostics; IHostIpcEndpoint | start/stop/restart; create/close runtime session; select runtime mode; validate/start/stop modules; negotiate IPC capabilities | Process/session lifecycle, module activation state, IPC endpoints and host health; domain state remains owned by runtime modules |
| `forge.platform.host` | library | 0.1.0 | PlatformContext; OS implementations of IFileSystem/IPathService/IClock/IWindowService/IFileWatcher/ISystemInfo/IProcessService | initialize platform capabilities; open scoped files; manage OS windows/surfaces; supervise granted processes | OS handles, file watcher sessions, process handles and capability enforcement |
| `forge.serialization` | library | 0.1.0 | ISchemaRegistry; ISerializer; IMigrationRegistry; SerializationContext; IRecoveryJournal | validate/serialize/deserialize; migrate versions; preserve unknown fields; atomic write; recover journals | Schema/migration registries, serialization contexts and recovery journal metadata |
| `forge.ecs` | library | 0.1.0 | IWorld; IEntityHandle; IComponentStore; ISystemScheduler; IQuery; IEntityCommandBuffer; SystemPhase; SystemContext | create/destroy entities; add/remove/get/set components; query archetypes; schedule systems by ordered phase and declared read/write access; commit structural command batches at phase barriers; snapshot/restore world state | World state, entity generations, component chunks and query caches |
| `forge.resources` | engine_host | 0.1.0 | IResourceManager; AssetId; ResourceHandle; AssetMetadata; AssetDependencyGraph | register/resolve assets; async load/release; invalidate/reload; inspect dependencies; stream resources | Runtime resource handles, cache entries, load state and dependency graph; not importer internals |
| `forge.scene` | engine_host | 0.1.0 | ISceneService; SceneDocument; SceneInstance; PrefabInstance; EntityReference | create/load/save scenes; manage hierarchy; instantiate prefabs; apply overrides; resolve references | Scene graph and prefab instance state; ECS owns live component storage |
| `forge.renderer` | engine_host | 0.1.0 | IRenderer; IGraphicsDevice; IRenderGraph; RenderResourceHandle; Camera; Material; Shader | create/destroy GPU resources; submit render work; execute render graph; resize/recover device; render 2D/2.5D/3D | GPU resource handles, render graph state and renderer backend objects |
| `forge.physics` | engine_host | 0.1.0 | IPhysicsService; IPhysicsWorld2D; IPhysicsWorld3D; PhysicsBody; Collider; PhysicsQuery | create/destroy bodies and shapes; step worlds; raycast/overlap; manage joints; publish collision events | Simulation worlds, body/shape state and backend adapters |
| `forge.animation` | engine_host | 0.1.0 | IAnimationService; IAnimator; AnimationClipRef; SkeletonRef; AnimationStateMachine | play/stop; set parameters; evaluate pose; blend layers; emit animation events; retarget | Playback clocks, controller state and evaluated pose buffers; source assets belong to Resources |
| `forge.audio` | engine_host | 0.1.0 | IAudioService; IAudioMixer; AudioSource; AudioListener; AudioBus | play/stop; set source parameters; spatialize; route buses; stream audio; recover device | Mixer graph, active voices, playback cursors and audio device state |
| `forge.input` | engine_host | 0.1.0 | IInputService; InputDevice; InputActionMap; InputContext; InputSnapshot | sample devices; evaluate actions; route contexts; remap bindings; handle focus/device lifecycle | Device state snapshots and runtime action-map state |
| `forge.ui.runtime` | engine_host | 0.1.0 | IUIRuntime; UIElement; LayoutNode; UIEvent; UIStyle | create/destroy UI trees; layout; render; route input; navigate focus; expose accessibility semantics | Runtime UI tree, layout caches, focus and event state |
| `forge.scripting` | engine_host | 0.1.0 | IManagedRuntime; ScriptAssembly; ScriptInstance; ScriptContext; NativeBridge; IEngine; IWorld; EntityId; Entity; IComponent; GameBehaviour; EntityQuery; ISystem; ISystemBuilder; SystemPhase; SystemContext; EntityCommandBuffer | load/unload approved assemblies; create/destroy instances; invoke lifecycle; resolve persistent IDs; access typed components and stack-only bounded query snapshots; register systems with declared read/write access; queue structural changes at phase barriers; marshal calls across C ABI | CLR hosting state, assembly load contexts, script instance bindings and managed query/system scopes |
| `forge.asset.pipeline` | worker_process | 0.1.0 | IAssetImporter; IAssetProcessor; ImportJob; ImportSettings; ImportResult; ImportDiagnostic | discover/validate/import/convert/optimize/reimport; cancel jobs; stage outputs; submit registration | Import job state, temporary staging outputs and importer execution state; Resource Manager owns registered runtime assets |
| `forge.visual.logic` | engine_host | 0.1.0 | IGraphValidator; IGraphCompiler; GraphDocument; GraphIR; IGraphRuntime; GraphDebugger | validate graph; compile to IR; instantiate/run; pause/step; inspect variables; migrate graph schema | Compiled IR cache and runtime execution state; editor owns authored graph documents |
| `forge.editor` | editor_process | 0.1.0 | IEditorExtensionRegistry; IWorkspaceService; IEditorCommandService; IInspectorContext; IBuildSupervisor | register panels/commands/inspectors; manage workspaces; dispatch commands; preview changes; issue scoped ProcessGrantId | Editor UI/workspace state, command presentation and trusted build grant issuance |
| `forge.project.intelligence` | editor_process | 0.1.0 | IProjectAnalyzer; Diagnostic; Suggestion; ChangePlan; IQuickFix | analyze project/code/graphs; validate; create preview plans; apply transactionally; rollback | Analysis snapshots, diagnostics, suggestion plans and analyzer state |
| `forge.ai` | worker_process | 0.1.0 | IAIProvider; IModelRouter; IAgentCoordinator; AgentRequest; ToolProposal | route model requests; build approved context; coordinate agents; propose typed tool calls; report provider status | Provider sessions, model routing state and agent context; no authoritative project writes or permission grants |
| `forge.plugin.host` | worker_process | 0.1.0 | IPluginHost; PluginManifest; PluginSession; PluginPermissionSet; PluginContext | validate/install/enable/disable/unload plugins; negotiate IPC; authorize capabilities; isolate crashes | Plugin process sessions, manifests, granted permissions and lifecycle state |
| `forge.build` | worker_process | 0.1.0 | IBuildWorker; BuildRequest; BuildProfile; BuildResult; BuildArtifact; ProcessGrantId | configure/build/test/package; request asset cook; report diagnostics; cancel jobs; publish artifacts | Build job state, output staging and artifact manifests; Editor-side Build Supervisor issues grants |

## 3. Cross-boundary API rules

1. **Native ↔ Managed:** C ABI only; fixed-width values, opaque handles and explicit buffer ownership. C++ ABI, STL types and exceptions are prohibited.
2. **Editor ↔ Engine Host:** versioned IPC; editor commands and scene/project requests are explicit messages; runtime world memory remains Engine Host-owned.
3. **Worker ↔ Host:** authenticated IPC and session-scoped transfer IDs; no peer-supplied filesystem path is authority.
4. **AI Worker → Editor Tool Broker:** AI sends typed proposals only. The host derives permission tier, validates schemas and authorizes Apply/Execute/Destructive actions.
5. **Build Worker → Platform.Host:** process launch requires host-issued ProcessGrantId; raw executable paths and shell strings are rejected.
6. **Build Worker → Asset Worker:** asset cooking is a versioned IPC job; Build Worker (`build_worker`) and Asset Worker (`asset_worker`) are separate processes even though both have the broad `worker_process` boundary; Build Worker does not link importer internals.
7. **Asset Worker → Resource Manager:** processed outputs are staged and registered through the documented IPC/broker flow.
8. **Plugin Host:** plugin permissions are checked host-side; plugin crashes and timeouts cannot corrupt Editor/Engine Host state.

## 4. Required contract details per module

Before a module is marked Ready for implementation, its specification or linked API reference must define:

- public operations, parameter/result types and contract version;
- ownership, lifetime, disposal and invalidation rules;
- lifecycle states and legal transitions;
- thread affinity, concurrency and reentrancy rules;
- error codes, diagnostics and retryability;
- cancellation, timeout and backpressure;
- permission/capability requirements;
- serialization schema and migration, where applicable;
- performance budgets and representative workloads;
- unit, contract, integration and failure-recovery tests;
- acceptance criteria and known limitations.

## 5. Contract versioning

- Module contract versions use SemVer.
- Additive compatible operations/fields increment MINOR.
- Bug fixes that do not alter observable contract increment PATCH.
- Breaking type, ownership, lifecycle or behavior changes increment MAJOR.
- IPC protocol versioning is independent from module contract versioning.
- A dependency range is validated before module activation; unsupported ranges fail closed.

## 6. Review status

This matrix is the reviewed logical API baseline for documentation approval. It does not claim that exact compiled signatures, generated headers or implementation assemblies already exist. Draft signatures and machine-readable IPC schemas are documented where available. Compiler/API analyzer validation, contract tests, generated headers and final signature freeze are implementation-stage gates after the documentation package is approved and implementation is separately authorized.
