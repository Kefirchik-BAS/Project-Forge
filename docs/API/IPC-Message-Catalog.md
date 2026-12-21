# IPC Message Catalog

**Версия:** Draft 0.1.0  
**Статус:** Common payload schemas published; command-specific schemas and per-command contracts pending  
**Связанные документы:** IPC Protocol Specification, IPC envelope/error JSON Schemas, Architecture Specification, Module Registry, Native ABI Function Catalog, Security Specification.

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
- `result`: present for successful synchronous completion or accepted operation metadata;
- `error`: present only for failed requests and conforms to `ipc-error.schema.json`.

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

## 8. Security and validation

- Sender identity is bound to the authenticated session; `sender_id` cannot override OS peer identity.
- Receiver resolves command registration before parsing privileged arguments.
- Payload schema validation happens before command execution.
- Permission tier and capabilities are derived from host-side registration, not AI/plugin-supplied fields.
- Every mutation is routed through command/transaction services.
- Build/test process execution requires a scoped ProcessGrantId from Editor-side Build Supervisor.
- Plugin and AI messages are untrusted proposals until host-side validation/authorization.
- Payload size, nesting depth, string length, array length, concurrent operations and event rate are bounded.
- Errors return stable codes and diagnostic IDs; secrets and raw project contents are redacted.

## 9. Versioning and compatibility

- Message type identifiers are stable and lowercase dot-separated.
- Each message payload has an explicit schema version or is versioned by the negotiated protocol major/minor.
- Additive optional fields are minor-compatible only when the schema explicitly allows them.
- Removing required fields, changing meaning, or weakening validation is a breaking protocol change.
- Unknown message types are rejected with `unsupported_message`; unknown command identifiers are rejected with `not_found`.
- Old protocol versions are supported only when explicitly declared in the server's compatibility range.

## 10. Required contract tests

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

## 11. Open items before IPC freeze

- Assign exact command owner, permission tier, idempotency class, timeout and command-specific `arguments` schema for every command in section 7.
- Define negotiated limits and default per-message quotas for production profiles.
- Generate fixtures for every command-specific argument/result schema and run them with the authoritative Draft 2020-12 validator.
- Confirm per-platform OS peer authentication and transfer broker isolation guarantees.
- Execute the current 51-case schema suite with the authoritative Draft 2020-12 validator; the lightweight subset smoke-check is not a substitute.
