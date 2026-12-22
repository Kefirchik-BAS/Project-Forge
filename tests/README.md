# Project Forge Test Strategy and Conventions

**Status:** test conventions baseline; engine-module test projects are added with the modules they verify.

## 1. Test layers

| Layer | Purpose | Current implementation |
|---|---|---|
| Schema fixtures | Validate serialized document structure and expected acceptance/rejection | 163 fixtures in `Contract/SchemaFixtures/fixtures.json` |
| Semantic validator unit tests | Exercise deterministic semantic invariants independently of schema validation | Python tests in `Contract/SchemaValidation` |
| Native build smoke | Prove the selected C++ toolchain configures, compiles and executes a CTest target | `BuildSmoke/native` |
| Native module unit tests | Verify production Core/Platform behavior through CTest without an external framework | `Unit/Core`, `Unit/Platform` |
| Managed build smoke | Prove the selected .NET SDK compiles and executes managed code | `tools/BuildProbe` |
| Contract tests | Verify Native ABI, IPC and SDK contracts across module boundaries | Planned with the first runtime modules |
| Integration tests | Verify multiple real modules/processes working together | Planned with M2+ |
| End-to-end tests | Open a project, run a game, edit/save assets and build a distributable | Planned after Editor and Engine Host exist |
| Performance tests | Measure frame time, memory, load/streaming and scalability | Planned when representative workloads exist |
| Security tests | Verify permissions, sandboxing, path handling, IPC authentication and recovery | Static validator tests exist; OS/runtime enforcement tests remain planned |

A smoke test is not a unit test for engine behavior. A passing schema fixture does not prove that the runtime correctly loads or executes that data.

## 2. Directory conventions

- `BuildSmoke/`: compiler/toolchain probes only; never treated as engine features.
- `Contract/`: schemas, fixture manifests, semantic checks and public contract tests.
- `Unit/<Module>/`: isolated unit tests for one production module.
- `Integration/`: tests spanning multiple modules or processes.
- `E2E/`: user-visible editor/runtime workflows.
- `Performance/`: repeatable benchmarks with named hardware/configuration profiles.
- `Security/`: permission, path, process-isolation, malformed-input and recovery tests.

Native C++ tests are registered with CTest and use stable names such as `native.<module>.<behavior>`; the initial Core/Platform suites are `core.unit` and `platform.unit`. Managed tests are registered with the .NET test runner and use stable names such as `managed.<module>.<behavior>`. Cross-process contract tests name both endpoints.

## 3. Test authoring rules

1. Test one observable behavior or invariant; keep setup and teardown explicit.
2. Every test has a stable name, purpose comment, deterministic inputs and a clear failure message.
3. No network access by default. External services require an explicit integration-test category and a controlled test environment.
4. Use temporary directories and test-owned data. Never modify a user's real project or files outside the test root.
5. Tests must not depend on execution order, wall-clock timing, random global state or machine-specific absolute paths.
6. Bound input sizes, execution time, process count and memory. Include cancellation/timeout behavior for long-running tests.
7. Test both successful and rejected inputs, including boundary values and malformed data.
8. Keep unit tests independent of GPU, editor UI, cloud AI and optional plugins unless the test is explicitly categorized for those systems.
9. Record platform, configuration and relevant toolchain versions for platform-specific failures.
10. A test failure must return a non-zero process/CI result; skipped or cancelled tests are never reported as passed.

## 4. Dependency policy for test frameworks

The initial native and managed smoke probes deliberately avoid external test-framework dependencies. A production test framework may be introduced only after its upstream source, exact version, license, transitive dependencies, archive hash and platform support are reviewed and recorded in the third-party admission manifest. Do not silently add test packages to make a test project compile.

## 5. Coverage and reporting

Coverage is not currently claimed. Coverage tooling will be selected after source and license review. The eventual CI report must distinguish:
- line and branch coverage where supported;
- production code from test/build tooling;
- per-module results from aggregate results;
- uncovered critical paths and exclusions;
- platform/configuration for each report.

A percentage alone is not an acceptance criterion. Critical lifecycle, ownership, error, serialization, security and rollback paths require explicit tests even when aggregate coverage is high.

## 6. CI acceptance gates

A change is eligible for merge only when:
- formatting/static checks pass for changed files;
- affected schema/semantic/contract tests pass;
- affected native and managed targets compile with configured warnings-as-errors;
- integration/E2E tests relevant to the change pass;
- no required test is silently skipped or cancelled;
- generated artifacts have a valid build manifest and verified hashes;
- known limitations and any justified test exclusions are recorded.

Milestone acceptance additionally requires manual QA for user-visible workflows and a truthful list of unimplemented features and known defects.


## 7. Current implementation evidence

The first M2 native Core/Platform unit suites are present in `Unit/Core` and `Unit/Platform`. Windows CI run #314 passed all three CTest targets (native build smoke, Core unit suite and Platform clock unit test). The Core suite covers Result/Error, UUID, lifecycle rollback, bounded logging, EventBus reentrancy/concurrent FIFO drains, HeapAllocator alignment/tag accounting, and JobSystem priority/dependencies/cancellation/shutdown/history. M1 validation also passed 12 schemas, 102 offline references, 163 fixtures and 11 validator unit tests. This is an initial vertical slice, not full coverage of the Core or Platform specifications.
