# Semantic Validation Catalog

**Version:** Draft 0.1  
**Status:** Validation contract; no maintained validator implementation is claimed.  
**Primary owners:** Serialization, Module System, IPC and Visual Logic.

## 1. Purpose and execution order

JSON Schema Draft 2020-12 validates document structure. Semantic validation enforces relationships and invariants that JSON Schema alone cannot reliably establish. This catalog defines the minimum deterministic semantic checks for the current Project Forge data contracts.

Required order:

1. Bound input size, nesting, string and collection counts before expensive processing.
2. Parse using the declared format and schema version.
3. Validate against the checked-in schema registry with network resolution disabled and format assertion enabled.
4. Run the semantic rules applicable to that format.
5. Resolve declared dependencies/references and verify project/repository scope.
6. Return diagnostics; do not mutate authoritative state during validation.

Semantic validation must be deterministic, side-effect-free, cancellable at safe boundaries and independent of localized error text. Each diagnostic has a stable code, severity, document/asset identity where available, JSON Pointer or logical path, and relevant IDs/versions. Validation failure blocks commit, load activation or migration replacement.

## 2. Rule catalog

| Rule ID | Input / owner | Required invariant | Failure behavior |
|---|---|---|---|
| SEM-IPC-001 | IPC envelope / IPC | sequence is a decimal string representing an unsigned 64-bit integer in the inclusive range 0…18446744073709551615. Parse without floating-point conversion. | Reject envelope before dispatch; emit stable invalid-range diagnostic. |
| SEM-GRAPH-001 | Visual Logic graph / Visual Logic | Every GraphFunction.entry_node_id and GraphEvent.entry_node_id resolves to an existing node in the same graph. | Reject graph compilation/activation; identify function/event and missing node IDs. |
| SEM-GRAPH-002 | Visual Logic graph / Visual Logic | Every ExposedParameter.variable_id resolves to a variable declared in the same graph; all cross-references remain within the graph identity. | Reject graph validation; identify unresolved variable reference. |
| SEM-MOD-001 | Module registry / Module System | Every module_id is canonical and unique within the registry. | Reject registry load; report all duplicate/canonicalization conflicts without silently renaming IDs. |
| SEM-MOD-002 | Module registry / Module System | Every dependency target exists exactly once in the same registry. | Reject registry load; report consumer and missing/ambiguous provider. |
| SEM-MOD-003 | Module registry / Module System | Dependency mode matches process identity: in_process is valid only for a reusable library (process_role: null) or equal non-null roles; ipc is valid only between different non-null process roles. | Reject invalid edge; report consumer/provider roles and declared mode. |
| SEM-MOD-004 | Module registry / Module System | Specification path is repository-relative, canonical, contained under the repository root and resolves to an existing expected specification file. Absolute paths, traversal and missing files are rejected. | Reject registry load; do not open or follow a path outside the trusted repository root. |
| SEM-MOD-005 | Module registry / Module System | Dependency graph is acyclic. Report a concrete cycle path; do not silently drop an edge. | Reject registry activation/build graph creation. |
| SEM-MOD-006 | Module registry / Module System | Registry module IDs and dependency references remain stable identities; display names and file paths are not used as substitutes for IDs. | Reject invalid identity/reference mapping. |

Rule IDs are stable contract identifiers. Diagnostic codes may be more specific but must retain a machine-readable rule ID so tests and editor UI can group failures consistently.

## 3. Fixture mapping

The current tests/Contract/SchemaFixtures/fixtures.json contains five semantic-negative fixtures:

| Fixture ID | Required rule | Schema-stage expectation | Semantic-stage expectation |
|---|---|---|---|
| ipc-envelope.semantic.uint64-overflow | SEM-IPC-001 | Accept | Reject |
| graph.semantic.dangling-entry-node | SEM-GRAPH-001 | Accept | Reject |
| module-registry.semantic.duplicate-id | SEM-MOD-001 | Accept | Reject |
| module-registry.semantic.missing-dependency | SEM-MOD-002 | Accept | Reject |
| module-registry.semantic.cycle | SEM-MOD-005 | Accept | Reject |

The existing five fixtures do not yet cover every rule. Add explicit positive and negative semantic fixtures for SEM-GRAPH-002, SEM-MOD-003 and SEM-MOD-004 before claiming complete semantic-rule fixture coverage. SEM-MOD-006 should be tested as part of identity/reference consistency cases.

## 4. Registry validation algorithm contract

A maintained registry validator must:

1. Build an index keyed only by canonical module_id; detect duplicates before resolving dependencies.
2. Validate every dependency target against that index.
3. Validate process_role and dependency mode using the rules in Module System Specification.
4. Canonicalize specification paths relative to the repository root; reject absolute paths, traversal segments, root escape and missing targets. Filesystem boundary checks must account for symlinks/reparse points at the open boundary.
5. Build the directed dependency graph and detect cycles. Diagnostics include the ordered module ID path forming each cycle.
6. Return a complete deterministic report where safe; invalid registry state must never be partially activated.

The validator must not infer process identity from the broad execution_boundary field alone. process_role is authoritative for distinguishing Engine Host, Editor, Build Worker, Asset Worker, AI Worker and Plugin Host.

## 5. IPC and graph validation details

- IPC sequence is never converted through IEEE-754 floating point. Parse bounded ASCII decimal digits into an integer type capable of exact uint64 range checking; reject overflow, sign characters, whitespace and non-decimal forms.
- Graph references resolve against the current graph snapshot, not global names or another graph's node table.
- Validation must not execute graph nodes, scripts, plugin code or imported content.
- IPC sender identity and permissions are authenticated/authorized by the host session. Semantic payload validation does not make payload claims authoritative.

## 6. Failure, cancellation and transaction boundaries

- Semantic validation is read-only. It does not repair, rename, delete or rewrite the input.
- A cancelled or timed-out validation is not a pass. It returns an explicit incomplete/cancelled result and cannot authorize activation or commit.
- Registry load, graph compile, scene load and migration must preserve the last valid authoritative state if semantic validation fails.
- Diagnostics must avoid logging secret values or dumping untrusted document contents.
- Validation work is bounded by documented size/depth/collection limits and reports resource-limit failures distinctly from semantic violations.

## 7. Required test coverage before stable release

- Positive and negative fixtures for every rule ID.
- Duplicate, missing and malformed references at boundary sizes.
- Multiple simultaneous failures with deterministic ordering.
- Registry cycle tests including self-cycle, two-node cycle and longer cycle.
- Process-role matrix covering library, same-role and cross-role combinations for in_process and ipc.
- Path tests for relative valid files, absolute paths, traversal, drive/UNC paths, missing files and symlink/reparse escape.
- uint64 boundaries: 0, 1, 18446744073709551615, 18446744073709551616, negative, decimal fraction, whitespace and very long input.
- Graph references to valid same-graph nodes, missing nodes, nodes in another graph and missing exposed variables.
- Cancellation, timeout, malformed input, size limits and no-partial-activation behavior.
- Deterministic diagnostic codes and stable rule IDs.

**Current evidence boundary:** AUD-064 proves schema-stage behavior for all 152 fixtures. AUD-065 is a temporary smoke-check for the five existing semantic-negative fixtures and current module registry. Neither is a maintained semantic validator, CI gate, IPC runtime test or complete test of every rule in this catalog.
