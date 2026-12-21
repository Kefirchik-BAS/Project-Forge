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


## 11. Schema fixture suite

The initial machine-readable fixture set is stored at `tests/Contract/SchemaFixtures/fixtures.json`.

It contains 19 cases:
- 7 positive structural fixtures (project, scene, prefab, graph, IPC envelope, IPC error, module registry);
- 7 structural-negative fixtures;
- 5 semantic-negative fixtures for uint64 overflow, dangling graph entry node, duplicate module ID, missing dependency and dependency cycle.

The harness must load the matching local Draft 2020-12 schema. For `layer: schema`, it asserts the expected schema result. For `layer: semantic`, it first asserts schema validity and then asserts rejection by the named semantic rule. Format assertion must be enabled. The prefab schema's relative reference to the scene schema must resolve from the local schema registry with network access disabled.

Fixture creation is complete; execution against a specialized JSON Schema validator is not yet performed.
