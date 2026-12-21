# Testing Specification

**Статус:** Draft 1.0

## 1. Цель

Проверять не только отдельные функции, но и полный путь пользователя: создать проект → редактировать → сохранить → запустить → собрать игру → повторно открыть проект.

## 2. Test layers

- Unit: отдельные функции/классы.
- Integration: взаимодействие модулей.
- Contract: ABI, IPC, plugin SDK, AI tools.
- Serialization/Migration: форматы и версии.
- Rendering: pixel/golden image tests.
- Physics: known scenarios and stress.
- Audio: device lifecycle, decoding, mixing.
- Asset Import: format correctness, malformed inputs.
- Security: permissions, archive extraction, plugin isolation.
- AI: tool schema, side effects, verified outcomes.
- Project Intelligence: diagnostics and rollback.
- E2E: UI and complete user workflows.
- Performance: benchmark and regression.

## 3. CI stages

1. Formatting/static analysis.
2. Native compile.
3. Managed compile.
4. Unit tests.
5. ABI/IPC contract tests.
6. Integration tests.
7. Security and dependency/license checks.
8. Sample project smoke tests.
9. Packaging validation.
10. Release candidate E2E.

## 4. Quality gates

Build failure, critical test failure, corrupted serialization, ABI mismatch, broken sample launch, high severity security issue or missing license metadata blocks release.

Warnings are tracked; accepted exceptions require owner, rationale and expiration/review date.

## 5. Reference projects

- Empty Project;
- 2D Platformer;
- 2D Top-Down Shooter;
- 2.5D Adventure;
- 3D Test Scene.

Each sample is versioned and has automated expected behavior.

## 6. Visual regression

- fixed camera and deterministic scene;
- reference images per backend;
- pixel diff and perceptual tolerance;
- artifacts retained for failed runs;
- GPU/driver details recorded;
- tests that cannot be deterministic are marked manual, not silently skipped.

## 7. Performance test protocol

Each result records CPU, GPU, RAM, OS, driver, build config, scene size, asset count, warm/cold cache, duration and percentile metrics. Compare p50/p95/p99 rather than single best frame.

## 8. E2E scenarios for first 2D release

1. Create project from template.
2. Open scene.
3. Create entity.
4. Import PNG.
5. Add sprite component.
6. Move/scale entity in viewport.
7. Save scene.
8. Close and reopen project.
9. Run preview.
10. Stop preview.
11. Build standalone game.
12. Launch standalone game.
13. Confirm no editor dependency in output package.

## 9. Recovery tests

- force Engine Host termination;
- interrupt save/transaction;
- corrupt cache;
- remove source asset;
- cancel build/import;
- simulate plugin crash;
- simulate provider timeout.

Project files must remain recoverable.

## 10. Acceptance

No milestone is complete until automated tests pass, manual checklist is signed off, known issues are documented and sample projects work on the declared platform matrix.


## 11. Semantic validation contract

The rule IDs, deterministic execution order, fixture mapping and required semantic test matrix are defined in [Semantic Validation Catalog](Semantic-Validation-Catalog.md). Schema-stage fixture success is not semantic acceptance. The maintained validator must reject every applicable semantic-negative case and validate registry process-role/path/DAG rules before activation. Temporary AUD-065 smoke checks do not satisfy this release gate.

## 12. Schema fixture suite

The machine-readable fixture set is stored at `tests/Contract/SchemaFixtures/fixtures.json`. It currently contains 161 unique cases:
- 95 positive structural fixtures covering project, scene, prefab, graph, IPC envelope/error, module registry, common IPC payloads, all 31 command arguments, all 31 command results and accepted-operation metadata;
- 52 structural-negative fixtures covering malformed values, missing fields, invalid process identity, message/operation/transfer payloads, command arguments/results, missing grants, unsafe paths, unsupported targets and invalid accepted-response metadata;
- 12 semantic-negative fixtures covering all ten catalogued rules: uint64 range, graph entry-node and exposed-variable references, canonical/unique module IDs, dependency existence, process-role/mode consistency, safe specification paths, dependency cycles, stable-ID references and dependency-manifest integrity (missing targets, duplicate IDs and cycles).

Ten local JSON Schema files use Draft 2020-12, declare ten unique `$id` values and contain 101 resolvable local/relative `$ref` references. The IPC payload schema exposes 19 common message payload definitions plus the shared `accepted_operation_metadata` helper (20 `$defs` total); command argument and result schemas each define all 31 baseline commands. Fixture entries may use `schema_ref` to target a specific definition. The official harness must resolve all local/relative `$ref` values from the local schema registry with network access disabled and enable format assertion.

For `layer: schema`, the official harness asserts the expected Draft 2020-12 result. For `layer: semantic`, it first asserts schema validity and then asserts rejection by the named semantic rule. Semantic rules include uint64 range, canonical/unique module IDs, safe/existing specification paths, dependency existence, process-role/mode consistency, DAG acyclicity and graph-reference integrity.

The maintained CI validator at `tools/validation/validate_schemas.py` runs Draft 2020-12 metaschema checks, resolves all references from a closed local registry, applies format assertions and checks all fixture expectations. Windows CI run #82 passed: 11 schemas, 102 offline references, 161 fixtures (96 schema-pass, 53 schema-fail, 12 semantic-negative), the authoritative 22-module registry and an empty third-party manifest. All twelve semantic-negative fixtures were rejected by their named rule; six dependency-free Python unit tests passed. Engine Host/runtime integration, migration compatibility/upgrade execution, recovery scenarios and platform security tests remain future release gates.
