# Migration Test Matrix

**Version:** Draft 0.1  
**Status:** Test contract; no migration implementation is claimed.  
**Owner:** Serialization module, with each domain module owning its format semantics.

## 1. Purpose

This document defines the required test coverage for versioned project, scene, prefab and visual-graph data migrations. It complements `Serialization-and-Migration-Specification.md` and the machine-readable schemas under `docs/DataFormats/schemas/`.

The matrix defines test classes and evidence requirements. It does not invent historical schema versions or pretend that migration handlers already exist. A concrete migration fixture may be added only when a real schema change establishes its source and target versions.

## 2. Current baseline

| Format | Canonical extension | Schema |
|---|---|---|
| Project | `.forgeproj` | `schemas/forgeproj.schema.json` |
| Scene | `.forgeScene` | `schemas/forgeScene.schema.json` |
| Prefab | `.forgePrefab` | `schemas/forgePrefab.schema.json` |
| Visual graph | `.forgeGraph` | `schemas/forgeGraph.schema.json` |

The current documentation snapshot contains schemas and schema-stage fixtures, but does not establish a released legacy migration chain or executable migration handler. The first implementation must treat the current schema version as the supported baseline and must not fabricate a prior version to make a migration test appear meaningful.

## 3. Required migration descriptor

Every concrete migration registration must declare:

- stable `migration_id`;
- `format_id` and owning module;
- exact `from_schema_version` and `to_schema_version`;
- required predecessor/successor relationship in the migration chain;
- deterministic transformation contract;
- fields added, renamed, transformed or removed;
- unknown-field preservation policy;
- compatibility and downgrade policy;
- fixture IDs for valid input, expected output and failure cases.

The registry must reject duplicate migration IDs, ambiguous source/target edges, unsupported version formats and cycles in a migration chain. Missing links fail closed; the system must never guess a migration.

## 4. Test matrix

| ID | Scenario | Expected result / invariant |
|---|---|---|
| MIG-001 | Load and save a document already at the current schema version | No migration is selected; canonical data remains semantically unchanged. |
| MIG-002 | One-step migration from a real prior version | Expected output validates against the target schema and semantic rules. |
| MIG-003 | Multi-step migration across a real version chain | Every edge is applied in order; final output validates against the target version. |
| MIG-004 | Missing migration link | Upgrade is blocked; source remains byte-for-byte unchanged. |
| MIG-005 | Wrong source version for a registered handler | Handler is not invoked; a stable diagnostic identifies the mismatch. |
| MIG-006 | Unsupported downgrade | Operation is rejected explicitly; no destructive reverse migration is guessed. |
| MIG-007 | Determinism | Identical source bytes and migration registry produce identical canonical output. |
| MIG-008 | Idempotence | Reapplying a completed migration is rejected as already-current or produces the same canonical result without repeated side effects. |
| MIG-009 | Unknown extension/user fields | Fields outside explicitly destructive migration rules are preserved where the format policy permits. |
| MIG-010 | Destructive field removal or replacement | Requires an explicit rule, backup/preservation policy and expected-output fixture. |
| MIG-011 | Entity/resource/reference migration | UUID identity and all required references remain valid; unresolved references block commit. |
| MIG-012 | Validation failure after transformation | Staged output is discarded; original remains recoverable and unchanged. |
| MIG-013 | Process termination during staging/replace | Recovery selects either the previous valid document or the fully validated new document; no truncated intermediate becomes authoritative. |
| MIG-014 | Concurrent external modification | Save/migration detects the conflict and does not overwrite external changes silently. |
| MIG-015 | Cancellation or timeout | Cancellation is observed at safe boundaries; original remains valid and staging artifacts are cleaned or recoverable. |
| MIG-016 | Remote or unresolved schema reference | Validation fails closed; no network schema retrieval occurs. |
| MIG-017 | Malformed encoding, oversized or deeply nested input | Rejected before unbounded allocation; no migration handler receives invalid input. |

MIG-002, MIG-003, MIG-007 and MIG-008 become executable only when a real migration edge exists. For a format with no prior released version, those cases remain not applicable rather than being satisfied by invented versions.

## 5. Fixture package contract

Each concrete migration fixture set must include:

1. source document bytes and source schema version;
2. format ID and migration registry snapshot;
3. expected target document or an explicit expected failure;
4. expected target schema version;
5. expected semantic invariants and reference checks;
6. expected source-file hash after success/failure;
7. backup/journal expectations for transactional scenarios;
8. deterministic fixture ID and provenance note.

Fixtures must be synthetic and minimal unless a larger sample is required to exercise a documented invariant. No personal project data or unlicensed third-party assets belong in the test corpus.

## 6. Execution and acceptance

- Run in an isolated temporary project with network schema resolution disabled.
- Validate source encoding and schema before migration.
- Execute migration on a copy or transactional staging area.
- Validate target syntax, schema, semantic rules, references and compatibility before commit.
- Verify source preservation, backup/journal state and cleanup on every failure path.
- Record migration ID, source/target versions, fixture ID, diagnostic ID and result in test output.
- Include all applicable cases in automated CI before the corresponding stable format/migrator release.

**Release acceptance:** no migration may replace the last valid source until the transformed output passes all required validation stages. A failed, cancelled, ambiguous or interrupted migration must leave a recoverable valid source.

## 7. Relationship to other contracts

- `Serialization-and-Migration-Specification.md` defines runtime behavior and safety invariants.
- `Scene-and-Project-Formats.md` defines serialized domain structures.
- JSON Schema files define structural validation.
- `Testing-Specification.md` defines the global test gates.
- This matrix defines migration-specific scenarios and fixture evidence.

Schema-stage validation recorded in AUD-064 does not execute these migration scenarios. The temporary semantic smoke-check recorded in AUD-065 is not a migration test.
