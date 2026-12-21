# Build Specification

**Статус:** Draft 1.0

## 1. Цель

Единая build orchestration система собирает Native Core, Managed Runtime, Editor, Engine Host и standalone games, выполняет проверки и создаёт воспроизводимые release packages.

## 2. Toolchain

- CMake for Native C++;
- MSVC toolchain via Visual Studio 2022 or newer for Windows;
- .NET 10 SDK for managed projects;
- Ninja or Visual Studio generator;
- pinned dependency manifest/lock;
- PowerShell scripts for Windows automation initially.

Exact patch versions are recorded by build manifest. Toolchain upgrades are reviewed separately.

### 2.1 Controlled process execution

Editor-side Build Supervisor validates toolchain manifest entries and build/test artifact provenance, then issues opaque ProcessGrantId bound to the authenticated worker IPC session. Build Worker cannot mint or broaden grants. Build Worker launches CMake, MSBuild/dotnet, compiler/linker and approved packaging tools through Platform.Host `IProcessService`. Toolchain executables require a ProcessGrantId issued by the trusted Build Supervisor after toolchain manifest verification. Test runners and sample executables require a separate job-artifact grant bound to an artifact hash, the current job, a restricted run profile, an expiry and invocation quota. Grants are opaque, revocable and cannot be persisted in project files. Arguments are passed as an array; shell invocation and command-string concatenation are forbidden. Working directory, environment variables, output capture, process count and runtime are bounded. Cancellation terminates the owned process tree (including supervised descendants) and preserves the previous successful artifact. A worker must reject process-tree breakaway and report when the target OS cannot enforce a requested isolation guarantee. Plugin permissions do not grant access to this internal build capability.

### 2.2 Headless Engine Host session

When a build/test job requires runtime validation, Build Worker requests a headless Engine Host session through the authenticated supervisor flow. Editor-side Build Supervisor validates the installed Engine Host executable against the trusted runtime manifest and issues a job/session-scoped ProcessGrantId for that exact executable. Build Worker cannot substitute a path or broaden the grant. The host process receives only the project descriptor, job/session identity and scoped capabilities required for headless validation. Build Worker connects through the Engine Host IPC handshake and queries operation state after disconnect before retry. The grant is revoked when the job ends or the host session is closed.

## 3. Build profiles

- Debug;
- Development;
- Release;
- Editor;
- Runtime;
- Headless;
- CI.

Debug enables assertions/symbols. Release enables optimization and strips nonessential diagnostics but retains crash context.

## 4. Build graph

Build Worker requests asset cooking from Asset Worker over IPC before packaging. It does not link to importer implementations or access their internal state. Cooked outputs are registered with Resource Manager through the documented broker/IPC flow.

Dependency order:
1. third-party dependencies;
2. Native Core;
3. Native backend modules;
4. Managed bridge/runtime;
5. Engine Host in headless build-service mode;
6. Asset cook jobs through Asset Worker, registered with the running Resource Manager;
7. Editor;
8. tools and samples;
9. package assembly.

Parallelization is allowed only when dependency graph permits.

## 5. Commands

Single entrypoint should support:
- configure;
- build;
- test;
- package;
- clean;
- doctor/diagnostics.

CLI commands must be documented and return stable exit codes. Build logs are saved per run.

## 6. Dependency management

- exact versions/commit SHAs;
- license inventory;
- source origin and integrity hash;
- reproducible fetch where possible;
- no unverified prebuilt binaries;
- patches documented;
- offline cache support.

## 7. Game packaging

Standalone game package contains:
- runtime executable/libraries;
- required managed runtime or deployment metadata;
- optimized resources;
- game manifest;
- licenses/notices;
- optional crash diagnostics symbols stored separately.

Editor is not a dependency of the shipped game.

## 8. Installer and updates

Desktop installer supports install, repair, update and uninstall. User projects are never removed by engine uninstall. Update rollback is supported for the editor/runtime installation. Project migrations are separate, backed up and user-visible.

## 9. CI

- clean checkout;
- restore dependencies;
- build Native/Managed;
- run tests;
- validate licenses;
- run sample smoke;
- produce artifacts;
- attach build manifest and test report.

## 10. Reproducibility

Build manifest includes source commit, toolchain versions, dependency hashes, build profile, target architecture and relevant environment. Reproducibility target is bit-identical where feasible; otherwise outputs must be traceable to inputs.

## 11. Acceptance

- clean Windows build succeeds from documented steps;
- editor and runtime packages launch on target profile;
- standalone sample runs without Editor installed;
- failed build returns actionable diagnostics;
- package includes third-party notices;
- installer update/repair/uninstall preserves user projects;
- CI can build and test from clean checkout;
- undeclared executable, arbitrary artifact path and shell invocation are rejected;
- test.run launches only a verified artifact from the current job under the restricted test profile;
- process timeout/cancellation terminates child processes and bounds output capture.

## 12. Artifact ownership and performance

Build Worker owns temporary build directories and intermediate artifacts; the user project and source assets remain unchanged unless an explicit import/migration command is invoked. Final artifacts are written to a selected output directory through staging and atomic publish where supported. Failed builds preserve the previous successful artifact.

Build performance is measured by configure, compile, link, asset cook and package phases. Incremental build cache keys include toolchain, target, configuration, source and dependency fingerprints. Cache corruption causes a safe cache miss/rebuild, not reuse of unverified output. Track clean/incremental build time, peak RAM, artifact size and cache hit rate.

## 13. Build lifecycle

Build states: Created → Validating → ResolvingDependencies → CookingAssets → Compiling → Linking → Packaging → Verifying → Published. Failure/cancellation stops downstream stages, terminates owned worker tasks and preserves the previous published artifact. Intermediate directories are cleaned according to retention policy. A build can be resumed only from verified cache entries; partial outputs are never treated as release artifacts.

Acceptance extension: cancellation in every stage, compiler crash, disk-full condition, stale cache, reproducibility check and preservation of previous successful package.


## 14. Error model and recovery

Stable build diagnostic categories:
- `build.configuration_invalid`;
- `build.toolchain_missing`;
- `build.dependency_resolution_failed`;
- `build.grant_denied`;
- `build.process_launch_failed`;
- `build.compile_failed`;
- `build.link_failed`;
- `build.asset_cook_failed`;
- `build.package_failed`;
- `build.verification_failed`;
- `build.timeout`;
- `build.cancelled`;
- `build.resource_exhausted`;
- `build.worker_lost`;
- `build.cache_invalid`;
- `build.internal_error`.

Each diagnostic carries a stable code, build/job ID, phase, affected target/tool, diagnostic ID, retryability and relevant log/artifact references. A failed or cancelled stage prevents downstream stages from publishing output. Previous successful artifacts remain intact. Retry begins from a verified cache/stage boundary; a non-idempotent process launch is never blindly repeated after worker disconnect. Disk-full, compiler crash and grant revocation are surfaced as distinct actionable failures.


## 15. Security boundary

- Build Worker process execution is limited to host-issued, job-scoped ProcessGrantId capabilities; callers cannot supply arbitrary executable paths or shell command strings.
- Toolchain executable identity/hash, argv, working directory, environment, input/output roots, quotas and expiry are checked by Platform.Host for every launch.
- Build/test code is untrusted. Test execution uses a narrower worker profile and cannot inherit Editor/Engine Host credentials, handles or plugin capabilities.
- Network access is disabled by default; dependency retrieval is delegated to a trusted package service.
- Artifacts are published only after hash/manifest verification; temporary outputs remain isolated until successful verification.