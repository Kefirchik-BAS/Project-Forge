# Serialization and Migration Specification

**Версия:** Draft 1.0  
**Статус:** Data contract draft

## 1. Назначение и границы

Serialization отвечает за преобразование versioned Forge data contracts между in-memory models и persistent representations. Domain modules владеют смыслом данных и схемами; Serialization обеспечивает общие правила encoding, validation, migration, atomic persistence and recovery.

## 2. Format policy

- Human-editable project, scene, prefab and graph formats use UTF-8 JSON with documented canonical conventions.
- Large runtime resources may use versioned binary formats with explicit headers.
- Local asset index and metadata database may use SQLite; it is a cache/index, not the sole source of truth for project assets.
- Every persisted document has format identifier and schema_version.
- UUID is identity; path/name are mutable presentation/location fields.
- Text format field names use snake_case.
- Unknown fields should be preserved where feasible to support forward-compatible editing tools; preservation is not a license to accept malformed required data.

## 3. Validation

Validation stages:
1. byte-size and encoding checks;
2. format/header identification;
3. JSON/binary syntax parsing;
4. schema validation with a Draft 2020-12 implementation and format assertion enabled for supported formats (including UUID/date-time);
5. semantic validation (references, ranges, invariants);
6. dependency resolution;
7. compatibility check;
8. migration planning if schema is older.

Syntax-valid JSON is not necessarily schema-valid or semantically valid. The UI must distinguish these error classes.

## 4. Migration

- Each migration declares source schema version, target schema version and stable migration ID.
- Migrations run in order; missing link blocks upgrade.
- Migration operates on a copy or transactional staging file.
- Original remains recoverable until migrated output passes syntax, schema, semantic and reference validation.
- Migrations are deterministic and idempotent where possible.
- Failed migration leaves the original unchanged and produces a diagnostic report.
- Destructive field removal requires an explicit migration rule and preservation/backup policy.
- Downgrade is not assumed; unsupported downgrade is reported clearly.

## 5. Atomic save and recovery

- Save writes a staging file in the same volume where atomic replace is supported.
- Flush/close is completed before replace.
- Journal/backup policy is defined per data class.
- A crash during save must leave either the previous valid document or the new valid document, never a silently truncated file.
- Multi-file changes use transaction journal and rollback.
- Save conflict detection prevents overwriting externally modified content without notice.

## 6. Schema registry

Each schema registration includes:
- format_id;
- schema_version;
- schema URI/identifier;
- owning module;
- compatibility range;
- migration chain;
- validator implementation version;
- positive and negative fixtures.

JSON Schema Draft 2020-12 is used for supported JSON structures. The validator must enable format assertion for declared UUID/date-time formats. `$ref` resolution uses only the checked-in local schema registry; network retrieval of arbitrary schema URIs is disabled. Unknown or unresolved references fail closed. Semantic rules not expressible in JSON Schema remain explicit validators with dedicated tests. Module registry semantic validation additionally enforces unique module IDs, dependency existence, process-boundary mode correctness and an acyclic dependency graph. IPC sequence strings receive a numeric uint64 range check after structural validation.

## 7. Errors

Stable categories: invalid_encoding, malformed_document, unsupported_format, schema_violation, semantic_violation, missing_migration, migration_failed, reference_unresolved, write_conflict, atomic_replace_failed, recovery_required.

Errors include file/asset identity and JSON pointer/path when safe, expected and actual version, and diagnostic ID. Sensitive file content is not copied into logs.

## 8. Performance

- Stream large files where possible.
- Apply configurable size/depth limits before parsing.
- Avoid loading all assets into memory for project scans.
- Migrations run off the UI thread and report progress/cancellation.
- Schema compilation/cache is reused safely.
- Validation must not execute arbitrary code from project files.

## 9. Testing and acceptance

- valid/invalid UTF-8 and malformed JSON;
- schema positive/negative fixtures;
- semantic validation failures;
- unknown field preservation;
- migration chain success/failure;
- migration idempotence;
- crash during staging/replace;
- concurrent external modification conflict;
- oversized/deeply nested document rejection;
- reference integrity and missing dependency tests;
- unresolved/remote `$ref` rejection and offline schema resolution;
- UUID/date-time format assertion;
- IPC sequence uint64 overflow rejection;
- duplicate module ID and dependency-cycle rejection.

Acceptance: failed validation or migration never overwrites the last valid source document, and every format is traceable to a versioned schema and owner module.


## 10. Serializer registry lifecycle

Schema providers are discovered and validated before project loading. The registry becomes immutable for the duration of a load/save transaction. New schema providers or migration handlers are registered only at a controlled reload boundary. A missing or ambiguous migration handler blocks migration rather than guessing.

## 11. Performance and acceptance extension

Measure parse/validate/migrate/serialize phases independently on small, typical and stress fixtures. Validation must enforce document size and nesting limits before expensive allocation. Repeated serialization of unchanged canonical data should be stable. Acceptance also includes concurrent read/write conflict tests and recovery after process termination during a multi-file transaction.


## 12. Security boundary

- Serialized documents, manifests and migration payloads are untrusted data; they are never evaluated as code or instructions.
- Schema and semantic validation occur before data mutates authoritative project/runtime state.
- Local/relative schema references are resolved from a pinned local schema registry; remote references are rejected to prevent network retrieval and schema substitution.
- Path and resource references are canonicalized and checked against the granted project scope; symlink/reparse-point checks occur at the filesystem open boundary.
- Migration runs on a copy/transaction with a verified backup; failed validation or migration preserves the last valid source document.
- Parsers enforce document size, nesting, collection and string limits before expensive allocation.