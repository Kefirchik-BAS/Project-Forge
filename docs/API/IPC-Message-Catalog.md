# IPC Message Catalog

**Версия:** Draft 0.1.0  
**Статус:** Schema-stage validation complete (AUD-064); semantic validator, platform authentication proof and protocol freeze remain pending  
**Связанные документы:** IPC Protocol Specification, IPC envelope/error/payload/command schemas, Architecture Specification, Module Registry, Native ABI Function Catalog, Security Specification.

## 1. Purpose

This catalog defines the common message taxonomy shared by Editor, Engine Host, Build Worker, Asset Worker, AI Worker and Plugin Host. It does not replace module-specific contracts. Every command uses the versioned IPC envelope; common payloads are validated against `schemas/ipc-message-payloads.schema.json` using the `$defs` entry selected by `message_type`; command-specific `arguments` use the owning module's command schema.

## 2. Envelope invariants

The envelope fields are defined by `ipc-envelope.schema.json`:
- `protocol_version`: negotiated major.minor;
- `message_id`: unique UUID within the sender session;
- `correlation_id`: originating request UUID or null;
- `sender_id`: canonical `<process_role>:<process_instance_uuid>` principal, bound to the authenticated OS peer/session; roles are the registered process roles and UUID is generated once per process instance;
- `message_type`: canonical lowercase dot-separated message identifier;
- `payload`: object validated by the message-specific schema;
- `sequence`: decimal string representing uint64, monotonic per sender/channel.

Optional `deadline_utc`, `cancellation_id` and `trace_id` are metadata, not capabilities. Authentication and permissions come from the established IPC session and host-side policy, never from payload claims. The receiver verifies that `sender_id` matches the process role and instance UUID authorized by the parent supervisor/launch descriptor; a peer cannot gain a role by self-asserting it in JSON. Plugin ID and plugin permissions are separate session metadata.

## 3. Common message types

| Message type | Direction | Required payload fields | Purpose |
|---|---|---|---|
| `session.hello` | client → server | client_id (process_role), client_instance_id (UUID), client_version, supported_protocols[], capabilities[] | Negotiate protocol and client capabilities after OS/session authentication |
| `session.hello_ack` | server → client | server_id (process_role), server_instance_id (UUID), server_version, selected_protocol, session_id, capabilities[], limits | Confirm protocol, session identity and negotiated limits |
| `request` | either direction | command, arguments | Invoke one authorized command |
| `response` | reply to request | status, result or error | Return accepted/succeeded/failed result |
| `event` | either direction | event, event_version, data | Publish versioned state/diagnostic events |
| `operation.started` | operation owner → requester | operation_id, phase, cancellable | Confirm accepted long-running work |
| `operation.progress` | operation owner → requester | operation_id, phase, completed, total?, progress?, cancellable | Report bounded progress |
| `operation.completed` | operation owner → requester | operation_id, state, result?, error? | Publish terminal state |
| `operation.cancel` | requester → owner | operation_id, reason? | Request cooperative cancellation |
| `operation.cancel_ack` | owner → requester | operation_id, accepted, state | Report cancellation request acceptance |
| `session.ping` | either direction | nonce, sent_at_utc | Liveness probe |
| `session.pong` | reply | nonce, received_at_utc | Liveness response |
| `session.shutdown` | supervisor → child | reason, deadline_utc, graceful | Request bounded shutdown |
| `session.shutdown_ack` | child → supervisor | accepted, final_state | Confirm shutdown handling |

The hello `client_id`/`client_instance_id` pair must exactly match the envelope `sender_id`; hello_ack `server_id`/`server_instance_id` must match the server's envelope principal. The receiver also verifies that principal against the trusted launch descriptor and OS peer identity.

Payload field definitions above are logical requirements. Exact JSON Schemas, length limits and enum values are frozen before the first IPC protocol release. Unknown command/event payload fields are rejected unless the message schema explicitly permits extension data.

## 4. Request/response semantics

A request payload contains:
- `command`: canonical command identifier, e.g. `engine.open_project`;
- `arguments`: object validated by that command's schema.

A response payload contains:
- `status`: `accepted`, `succeeded` or `failed`;
- `result`: for `accepted`, optional bounded operation metadata validated by `#/$defs/accepted_operation_metadata`; for `succeeded`, the final command-specific result selected from `ipc-command-results.schema.json`;
- `error`: present only for failed requests and conforms to `ipc-error.schema.json`.

An accepted response is not a final command result. The accepted metadata schema requires `phase` and `cancellable`; optional queue position and acceptance timestamp are bounded. The operation registry retains the originating command ID until the terminal result is emitted.

A long-running command returns `accepted` with `operation_id`; completion is delivered through operation messages. A timeout does not imply rollback. A caller queries operation state before retrying a non-idempotent request.

Idempotency policy is declared per command:
- ReadOnly — safe to repeat;
- IdempotentMutation — same command key produces the same final state;
- NonIdempotent — duplicate message ID returns original result or conflict and is never applied twice.

## 5. Operation payloads

`operation_id` is an opaque UUID scoped to the current session. It is not a project asset ID and cannot be reused after session restart.

- `operation.started`: operation_id, phase, cancellable.
- `operation.progress`: operation_id, phase, completed (non-negative integer), optional total, optional progress in [0,1], cancellable.
- `operation.completed`: operation_id, state (`succeeded`, `failed`, `cancelled`, `rollback_required`), optional result, optional error.
- `operation.cancel`: operation_id and optional user-visible reason.
- `operation.cancel_ack`: operation_id, accepted and current state.

Progress may be coalesced; started and terminal events may not be dropped. Terminal state is queryable until session retention expiry.

## 6. Large transfer broker messages

Large binary data is not embedded in JSON. Transfer control uses the session-scoped broker:
- `transfer.stage`: content_kind, byte_size, sha256, purpose;
- `transfer.ready`: transfer_id, byte_size, sha256, expires_at_utc;
- `transfer.fetch`: transfer_id, expected_sha256;
- `transfer.ack`: transfer_id, accepted;
- `transfer.cancel`: transfer_id, reason.

The broker verifies quota, session ownership, one-time use, size and SHA-256. A peer-supplied path is never accepted. Transfer IDs expire and are deleted after acknowledgement or TTL. The broker returns bytes through its authorized transfer channel; it does not expose a filesystem path.

## 7. Command namespace baseline

The following command names define the initial routing taxonomy. They are identifiers, not permission grants; host-side registration declares schema, permission tier, idempotency, timeout and owner.

### Editor ↔ Engine Host
- `engine.open_project`
- `engine.close_project`
- `engine.start_preview`
- `engine.pause`
- `engine.resume`
- `engine.stop`
- `scene.load`
- `scene.save`
- `viewport.resize`
- `diagnostics.query`

### Editor ↔ Build Worker
- `build.configure`
- `build.compile`
- `build.test`
- `build.package`
- `build.cancel`
- `build.query`

### Build Worker / Engine Host ↔ Asset Worker
- `asset.import`
- `asset.reimport`
- `asset.cook`
- `asset.query`

### Editor ↔ AI Worker
- `ai.task.start`
- `ai.task.cancel`
- `ai.task.query`

### AI Worker → Editor Project Intelligence / Tool Broker
- `project.inspect`
- `project.validate`
- `tool.propose`
- `tool.apply`

### Editor / Engine Host ↔ Plugin Host
- `plugin.start`
- `plugin.stop`
- `plugin.invoke`
- `plugin.query`

## 8. Initial command registration policy matrix

Timeouts below are initial hard limits for one request/operation phase; a command may expose progress and a longer overall job deadline. Cancellation has its own short acknowledgement deadline. The host enforces these values independently of caller-provided metadata.

| Command | Owner | Policy tier / capability | Idempotency | Default timeout | Confirmation |
|---|---|---|---|---:|---|
| `engine.open_project` | Engine Host | SessionControl | IdempotentMutation | 30 s | User-initiated; validate project before switching |
| `engine.close_project` | Engine Host | SessionControl | IdempotentMutation | 15 s | User-initiated; resolve unsaved changes first |
| `engine.start_preview` | Engine Host | Execute | IdempotentMutation | 60 s | Confirm run profile unless pre-authorized |
| `engine.pause` | Engine Host | SessionControl | IdempotentMutation | 5 s | No extra confirmation during active user session |
| `engine.resume` | Engine Host | SessionControl | IdempotentMutation | 5 s | No extra confirmation during active user session |
| `engine.stop` | Engine Host | SessionControl | IdempotentMutation | 10 s | No extra confirmation; report unsaved runtime state |
| `scene.load` | Scene / Engine Host | Apply | IdempotentMutation | 60 s | User-initiated; preserve current scene until load validates |
| `scene.save` | Scene / Engine Host | Apply | IdempotentMutation | 60 s | Confirm overwrite if target differs or is newer |
| `viewport.resize` | Engine Host | SessionControl | IdempotentMutation | 2 s | No |
| `diagnostics.query` | Engine Host | Read | ReadOnly | 5 s | No |
| `build.configure` | Build Worker | Apply | IdempotentMutation | 60 s | Preview configuration diff; confirm project-file changes |
| `build.compile` | Build Worker | Execute | NonIdempotent | 30 min | Confirm each run or use narrow build-profile pre-authorization |
| `build.test` | Build Worker | Execute | NonIdempotent | 30 min | Confirm each run; test code is untrusted |
| `build.package` | Build Worker | Execute | NonIdempotent | 30 min | Confirm target/output profile |
| `build.cancel` | Build Worker | SessionControl | IdempotentMutation | 5 s | No |
| `build.query` | Build Worker | Read | ReadOnly | 5 s | No |
| `asset.import` | Asset Worker | Apply | IdempotentMutation (source hash + importer settings) | 30 min | Preview import plan; commit through transaction |
| `asset.reimport` | Asset Worker | Apply | IdempotentMutation (source hash + importer settings) | 30 min | Preview changed outputs; confirm destructive replacement |
| `asset.cook` | Asset Worker | Apply | IdempotentMutation (cook profile + source hash) | 30 min | Build pipeline policy; no arbitrary destination path |
| `asset.query` | Asset Worker / Resource Manager | Read | ReadOnly | 5 s | No |
| `ai.task.start` | AI Worker | Draft | NonIdempotent (provider invocation/cost) | 10 min | Cloud data-sharing consent is separate; no project Apply implied |
| `ai.task.cancel` | AI Worker | SessionControl | IdempotentMutation | 5 s | No |
| `ai.task.query` | AI Worker | Read | ReadOnly | 5 s | No |
| `project.inspect` | Project Intelligence | Read | ReadOnly | 5 min | No |
| `project.validate` | Project Intelligence | Read | ReadOnly | 10 min | No |
| `tool.propose` | Editor Tool Broker | Draft | IdempotentMutation (request/message ID) | 5 min | No project mutation; proposal remains uncommitted |
| `tool.apply` | Editor Tool Broker | Apply | NonIdempotent (transaction ID) | 5 min | Preview and explicit confirmation by default |
| `plugin.start` | Plugin Host | Destructive/System | IdempotentMutation | 30 s | Explicit confirmation for each start; first launch also reviews declared capabilities |
| `plugin.stop` | Plugin Host | SessionControl | IdempotentMutation | 10 s | No |
| `plugin.invoke` | Plugin Host | PluginCapability: method-declared | Depends on plugin method declaration | 30 s | Host checks granted capability and method idempotency |
| `plugin.query` | Plugin Host | Read | ReadOnly | 5 s | No |

Policy tiers are not inferred from message names. The receiving host resolves a command registration and applies the declared tier, capabilities, schema, idempotency and timeout. `SessionControl` is an interactive process/session control class, not an AI permission tier. Plugin capabilities are granted per plugin and never inherited from the caller.

For `NonIdempotent` commands, a duplicate message ID returns the original accepted/final result or a conflict; it never starts a second operation. `IdempotentMutation` commands require a stable operation key and compare the normalized command arguments. Plugin methods must declare their own idempotency and timeout ceiling; the host applies the stricter of plugin declaration and host policy.

## 9. Command argument schema mapping

The command argument schema is `schemas/ipc-command-arguments.schema.json`. For a command identifier, replace dots with underscores to select the matching `$defs` entry. The request payload's `arguments` object is validated against that definition before command dispatch.

| Command | Schema reference |
|---|---|
| `engine.open_project` | `#/$defs/engine_open_project` |
| `engine.close_project` | `#/$defs/engine_close_project` |
| `engine.start_preview` | `#/$defs/engine_start_preview` |
| `engine.pause` | `#/$defs/engine_pause` |
| `engine.resume` | `#/$defs/engine_resume` |
| `engine.stop` | `#/$defs/engine_stop` |
| `scene.load` | `#/$defs/scene_load` |
| `scene.save` | `#/$defs/scene_save` |
| `viewport.resize` | `#/$defs/viewport_resize` |
| `diagnostics.query` | `#/$defs/diagnostics_query` |
| `build.configure` | `#/$defs/build_configure` |
| `build.compile` | `#/$defs/build_compile` |
| `build.test` | `#/$defs/build_test` |
| `build.package` | `#/$defs/build_package` |
| `build.cancel` | `#/$defs/build_cancel` |
| `build.query` | `#/$defs/build_query` |
| `asset.import` | `#/$defs/asset_import` |
| `asset.reimport` | `#/$defs/asset_reimport` |
| `asset.cook` | `#/$defs/asset_cook` |
| `asset.query` | `#/$defs/asset_query` |
| `ai.task.start` | `#/$defs/ai_task_start` |
| `ai.task.cancel` | `#/$defs/ai_task_cancel` |
| `ai.task.query` | `#/$defs/ai_task_query` |
| `project.inspect` | `#/$defs/project_inspect` |
| `project.validate` | `#/$defs/project_validate` |
| `tool.propose` | `#/$defs/tool_propose` |
| `tool.apply` | `#/$defs/tool_apply` |
| `plugin.start` | `#/$defs/plugin_start` |
| `plugin.stop` | `#/$defs/plugin_stop` |
| `plugin.invoke` | `#/$defs/plugin_invoke` |
| `plugin.query` | `#/$defs/plugin_query` |

The schema deliberately accepts opaque UUID grants/session IDs rather than raw filesystem paths or executable paths. Tool/plugin-specific argument objects are validated again by the registered tool or plugin method schema; transport-level object validation does not grant authority.

## 10. Command result schema mapping

Successful final results are validated against `schemas/ipc-command-results.schema.json`. The selector is the request command identifier with dots replaced by underscores. The mapping below is exhaustive for the 31-command baseline; an unknown command has no result schema and must be rejected rather than accepted as an untyped object.

| Command | Result schema reference |
|---|---|
| `engine.open_project` | `#/$defs/engine_open_project` |
| `engine.close_project` | `#/$defs/engine_close_project` |
| `engine.start_preview` | `#/$defs/engine_start_preview` |
| `engine.pause` | `#/$defs/engine_pause` |
| `engine.resume` | `#/$defs/engine_resume` |
| `engine.stop` | `#/$defs/engine_stop` |
| `scene.load` | `#/$defs/scene_load` |
| `scene.save` | `#/$defs/scene_save` |
| `viewport.resize` | `#/$defs/viewport_resize` |
| `diagnostics.query` | `#/$defs/diagnostics_query` |
| `build.configure` | `#/$defs/build_configure` |
| `build.compile` | `#/$defs/build_compile` |
| `build.test` | `#/$defs/build_test` |
| `build.package` | `#/$defs/build_package` |
| `build.cancel` | `#/$defs/build_cancel` |
| `build.query` | `#/$defs/build_query` |
| `asset.import` | `#/$defs/asset_import` |
| `asset.reimport` | `#/$defs/asset_reimport` |
| `asset.cook` | `#/$defs/asset_cook` |
| `asset.query` | `#/$defs/asset_query` |
| `ai.task.start` | `#/$defs/ai_task_start` |
| `ai.task.cancel` | `#/$defs/ai_task_cancel` |
| `ai.task.query` | `#/$defs/ai_task_query` |
| `project.inspect` | `#/$defs/project_inspect` |
| `project.validate` | `#/$defs/project_validate` |
| `tool.propose` | `#/$defs/tool_propose` |
| `tool.apply` | `#/$defs/tool_apply` |
| `plugin.start` | `#/$defs/plugin_start` |
| `plugin.stop` | `#/$defs/plugin_stop` |
| `plugin.invoke` | `#/$defs/plugin_invoke` |
| `plugin.query` | `#/$defs/plugin_query` |

The command result schema applies to the final result object in a successful synchronous response or terminal `operation.completed` event. An `accepted` response is not a final result: its top-level `operation_id` identifies the operation, and its optional result is limited to accepted-operation metadata. The operation registry MUST retain the originating command identifier so the terminal result is validated against the correct definition. Failed responses use `ipc-error.schema.json` and contain no result.

The result definitions are Draft contracts for the first IPC baseline. They intentionally reject unknown fields; additive output fields require a schema/protocol-compatible change. Each command's implementation must populate only the fields defined by its selected result schema.

## 11. Security and validation

- Sender identity is bound to the authenticated session; `sender_id` cannot override OS peer identity.
- Receiver resolves command registration before parsing privileged arguments.
- Payload schema validation happens before command execution.
- Permission tier and capabilities are derived from host-side registration, not AI/plugin-supplied fields.
- Every mutation is routed through command/transaction services.
- Build/test process execution requires a scoped ProcessGrantId from Editor-side Build Supervisor.
- Plugin and AI messages are untrusted proposals until host-side validation/authorization.
- Payload size, nesting depth, string length, array length, concurrent operations and event rate are bounded.
- Errors return stable codes and diagnostic IDs; secrets and raw project contents are redacted.

## 12. Versioning and compatibility

- Message type identifiers are stable and lowercase dot-separated.
- Each message payload has an explicit schema version or is versioned by the negotiated protocol major/minor.
- Additive optional fields are minor-compatible only when the schema explicitly allows them.
- Removing required fields, changing meaning, or weakening validation is a breaking protocol change.
- Unknown message types are rejected with `unsupported_message`; unknown command identifiers are rejected with `not_found`.
- Old protocol versions are supported only when explicitly declared in the server's compatibility range.

## 13. Required contract tests

- handshake and protocol negotiation success/failure;
- envelope and payload schema validation;
- unknown command and unknown message rejection;
- duplicate destructive request behavior;
- operation progress coalescing and terminal event delivery;
- timeout/cancellation/disconnect state reconciliation;
- session-scoped transfer ID isolation and replay rejection;
- transfer size/hash mismatch and TTL cleanup;
- permission tier cannot be elevated by payload fields;
- per-command idempotency and authorization tests.

## 14. Open items before IPC freeze

- Define negotiated limits and default per-message quotas for production profiles.
- Confirm per-platform OS peer authentication and transfer broker isolation guarantees.
- Implement and run the maintained semantic-validation suite for all five semantic-negative fixtures, including registry path/process-role invariants and IPC uint64 range checks; the temporary AUD-065 smoke-check is not a substitute.\n- Complete per-platform OS peer-authentication and transfer-broker isolation proof before protocol release.
