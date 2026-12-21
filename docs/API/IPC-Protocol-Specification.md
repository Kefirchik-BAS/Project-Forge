# IPC Protocol Specification

**Статус:** Draft 1.0  
**Используется:** Editor ↔ Engine Host; Editor/Engine Host ↔ Plugin Host; Editor ↔ Build Worker; Build Worker ↔ Asset Worker (asset cook jobs); Engine Host ↔ Asset Worker; Editor ↔ AI Worker; Asset Worker ↔ Engine Host Resource Manager; AI Worker ↔ Editor Project Intelligence/Tool Broker.

## 1. Protocol principles

- local IPC only in first desktop release;
- versioned protocol and capability negotiation;
- bounded messages and queues;
- request/response plus asynchronous events;
- cancellation and deadlines;
- explicit authentication of local peer;
- no arbitrary file paths or OS commands as implicit capabilities.

## 2. Transport and framing

Windows: Named Pipes.  
Linux/macOS: Unix Domain Sockets.

Each control message:
1. 4-byte unsigned length prefix, network byte order;
2. UTF-8 JSON envelope.

Maximum inline control message: 8 MiB. Receiver rejects oversized frames before allocating payload memory. Queue and concurrent request limits are configurable but bounded.

## 3. Envelope schema

Required fields:
- protocol_version: string;
- message_id: UUID;
- correlation_id: UUID or null;
- sender_id: canonical `<process_role>:<process_instance_uuid>` principal, bound to the authenticated OS peer and IPC session;
- message_type: string;
- payload: object;
- sequence: decimal string representing an unsigned 64-bit integer (0 through 18446744073709551615); this avoids JSON number precision loss.

Optional:
- deadline_utc: ISO 8601 UTC timestamp;
- cancellation_id: UUID;
- trace_id: UUID.

Serialized field names are snake_case. Unknown envelope fields may be ignored only when the protocol minor version allows it; required fields and payload schemas are strict.

## 4. Handshake

1. Client connects to endpoint created by trusted parent process.
2. Server validates OS peer identity/ACL, one-time session secret and the expected process role/instance principal from the trusted launch descriptor; a role asserted only in JSON is not trusted.
3. Client sends `session.hello` with process role, process-instance UUID, client version, supported protocol range and capabilities.
4. Server responds with `session.hello_ack`, selected protocol version, server process role/instance UUID, session ID, capabilities and negotiated limits.
5. Client must complete handshake before sending commands.

Endpoint names are unpredictable per session. Session secret is passed through a protected inherited channel/handle, not command-line text or project files.

## 5. Message categories

- `session.hello` / `session.hello_ack`;
- `request` / `response`;
- `event`;
- `operation.started` / `operation.progress` / `operation.completed`;
- `operation.cancel` / `operation.cancel_ack`;
- `session.ping` / `session.pong`;
- `session.shutdown` / `session.shutdown_ack`.

The complete message taxonomy and initial command namespace are defined in [IPC Message Catalog](IPC-Message-Catalog.md).

Each request response includes message_id/correlation_id and stable status.

## 6. Error model

Categories:
- invalid_message;
- unsupported_protocol;
- unsupported_message;
- unauthorized;
- not_found;
- conflict;
- validation_failed;
- timeout;
- cancelled;
- resource_exhausted;
- backend_failure;
- internal_error;
- connection_lost.

Error payload:
- code;
- message;
- retryable;
- optional diagnostic_id;
- optional field_errors.

Localized message text is for UI only. Logic branches on code.

## 7. Idempotency and sequencing

- message_id uniquely identifies a request in a session.
- duplicate destructive request IDs return the original result or conflict; they are never applied twice.
- sequence is monotonic per sender/channel.
- ordering is guaranteed only within a single channel.
- events may be coalesced only when message type explicitly permits it.
- request timeout does not imply operation rollback; caller must query operation state.

## 8. Long-running operations

A `request` may return `accepted` with `operation_id`, followed by `operation.started`, zero or more coalescible `operation.progress` messages and exactly one terminal `operation.completed`. Cancellation uses `operation.cancel` / `operation.cancel_ack` and is cooperative. Terminal state is `succeeded`, `failed`, `cancelled` or `rollback_required` and remains queryable for the session retention period.

## 9. Large payload transfer

Binary assets and large snapshots are not embedded in JSON.

First-release transfer flow:
1. sender asks transfer broker to stage bytes;
2. broker enforces size quota and writes into session-scoped temporary storage;
3. broker returns opaque transfer_id, byte_size and SHA-256;
4. sender passes transfer metadata in IPC message;
5. receiver requests transfer through authorized broker API;
6. receiver verifies size/hash and consumes bytes;
7. transfer is deleted after acknowledgement or TTL expiry.

Paths are never accepted from the remote peer. Transfer IDs are single-session, scoped, unguessable and one-time by default. Shared memory is deferred.

## 10. Backpressure and limits

- bounded outbound and inbound queues;
- max concurrent requests per peer;
- max event rate with coalescing for approved telemetry;
- per-operation timeout;
- cancellation on peer disconnect where safe;
- resource_exhausted returned when capacity is reached;
- no unbounded buffering when receiver is slow.

Initial default message size: 8 MiB. Transfer size limits are configured per operation and checked before staging.

## 11. Process failure

- disconnect marks pending requests as connection_lost;
- non-idempotent operations are queried by operation_id before retry;
- host crash is recorded by parent supervisor;
- restart uses a new session ID and endpoint;
- no IPC failure may corrupt project source files.

## 12. Machine-readable schemas

- `schemas/ipc-envelope.schema.json`
- `schemas/ipc-error.schema.json`
- `schemas/ipc-message-payloads.schema.json` (20 `$defs` total: 19 common message payload definitions plus the shared `accepted_operation_metadata` helper);
- `schemas/ipc-command-arguments.schema.json` (31 command-specific argument `$defs` plus 9 shared primitive definitions; 40 `$defs` total);
- `schemas/ipc-command-results.schema.json` (31 command-specific successful final-result `$defs` plus shared primitive definitions);
- [IPC Message Catalog](IPC-Message-Catalog.md) maps the 20 common message types and all 31 command identifiers to their payload, argument and final-result contracts.

The envelope, error, common message payload, command argument and command result files are JSON Schema Draft 2020-12 contracts. All ten repository schemas have passed authoritative schema-stage validation (AUD-064), including all 101 local/relative references and all 152 fixture schema-stage expectations. The generic response payload validates response envelope/status and accepted-operation metadata. The request command selects the final-result schema from `ipc-command-results.schema.json`; the operation registry retains that command identity until terminal completion. This selector rule is documented in the IPC Message Catalog. These contracts remain Draft until protocol review/freeze, semantic-layer validation, per-platform peer-authentication proof and runtime contract tests are completed.

## 13. Acceptance tests

- handshake succeeds with matching protocol;
- incompatible major protocol is rejected;
- unauthorized local client is rejected;
- malformed/oversized frames are rejected before large allocation;
- duplicate destructive message is not applied twice;
- cancellation and timeout are observable;
- peer crash resolves pending requests;
- transfer ID cannot be reused by another session;
- transfer hash mismatch is rejected;
- transfer staging is cleaned after TTL.
