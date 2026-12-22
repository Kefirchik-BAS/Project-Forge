# M1 — Build Infrastructure Implementation Log

**Status:** In progress  
**Authorization:** Explicit owner authorization received 21 December 2026.  
**Scope:** Establish the first reproducible Windows x64 native/managed build and CI path. This milestone does not claim engine functionality.

## 1. Baseline delivered in the first implementation slice

- Root CMake project with C++20 and warnings-as-errors.
- Visual Studio 2022 x64 CMake configure/build/test presets.
- .NET 10 SDK selection through `global.json`.
- Dependency-free native and managed build probes used only to prove toolchain execution.
- PowerShell prerequisite diagnostics and a safe build script that cleans only its own generated outputs.
- Windows GitHub Actions workflow for native configure/build/test and managed build/smoke test.
- Repository ignore rules and `.editorconfig` for generated build products, local IDE state and consistent source formatting.
- Shared `Directory.Build.props` for nullable analysis, warnings-as-errors and deterministic managed builds.
- Build manifest generation with source commit, toolchain versions, configuration, target, artifact sizes and SHA-256 hashes; PowerShell and Python verification both validate the manifest and artifact bytes before CI upload.
- Machine-readable build manifest schema and positive/negative fixtures.
- Empty third-party dependency manifest and strict JSON Schema, with SEM-DEP-001 checks for canonical unique IDs, resolved dependencies, cycles, HTTPS origin and safe license/patch paths.
- Hardened cleanup refuses repository escapes, symlinks and junctions; JSON loading rejects duplicate keys and non-standard numeric constants.
- Added `tests/README.md` with the test pyramid, directory layout, deterministic test rules, dependency policy and CI acceptance gates. Production module unit/integration tests and coverage tooling are added as their modules arrive.

## 2. Deliberate scope limits

- No third-party engine/runtime library has been downloaded, executed or accepted by this change. CI-only validation packages are separately pinned, hash-verified and provenance-reviewed in Validation-Toolchain-Provenance.md.
- No dependency lock or archive hash is fabricated. Dependency provenance review remains required before importing external source.
- The smoke probes are infrastructure checks, not Forge Core, Engine Host or Editor implementations.
- CI currently targets Windows Server 2022 runners with the Visual Studio 2022 toolchain. This validates the first Windows x64 build path, not Windows 11 desktop UX or runtime behavior.
- The maintained offline schema/semantic/dependency validator and its hash-locked CI toolchain are implemented and enforced. Build manifest schema, expected source commit, artifact paths, sizes and SHA-256 are verified in both local PowerShell and CI. Actual engine dependency admission and release signing remain future tasks; no runtime library is silently accepted.

## 3. Local commands

From a Windows PowerShell session at the repository root:

```powershell
.\scripts\doctor.ps1
.\scripts\build.ps1
.\scripts\build.ps1 -Configuration Release
.\scripts\build.ps1 -Clean
```

The build script passes executable arguments as arrays, checks each exit code and limits cleanup to the generated paths listed in the script.

## 4. Verification record

**GitHub Actions — PASS (run #165, 21 December 2026)**

- Workflow run ID: `50874237909`; source commit: `d16305b1d94bb61fff3e61f5958af251ee07dc23`.
- Runner: `windows-2022`, Visual Studio 2022 x64; Python 3.13.17.
- Tool versions: CMake 3.31.6; .NET SDK 10.0.405.
- Schema/semantic/dependency validation: 12 Draft 2020-12 schemas; 102 offline `$ref` references; 163 fixtures (97 schema-pass, 54 schema-fail, 12 semantic-negative); 22 authoritative modules; 0 third-party engine packages — all passed.
- Semantic/dependency validator unit tests: 10/10 passed, including deep graph traversal, duplicate JSON key rejection, non-standard JSON constants, unsafe paths and dependency-cycle cases.
- Native CMake configure/build and CTest smoke test: passed (1/1).
- Managed .NET build: passed with 0 warnings and 0 errors; managed self-test passed.
- PowerShell build-manifest verification: passed; both expected artifacts matched declared sizes and SHA-256 hashes.
- Python build-manifest verification: schema valid, source commit matched the CI checkout, and both artifact hashes matched.
- Build manifest and both smoke artifacts uploaded successfully.
- Artifact: [project-forge-m1-build-165.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50874237909/artifacts/17469991140); artifact ID `17469991140`; ZIP SHA-256: `3574f38d74c1c74fb61797521264bae6a441f3dff0ed81512bcec310bfd1e7f9`.

**Not verified:** a clean local Windows 11 build on the owner's machine, engine runtime behavior, integration of third-party engine libraries, migration execution, installer/release packaging or code signing.

## 5. Post-run hardening after CI run #165

The following changes were committed after run #165 and are verified by Windows CI run #269:

- Repository-relative path validation rejects symbolic links and Windows junction/reparse points at every path component, including links that resolve back inside the repository.
- Module registry specification references are restricted to existing Markdown files under docs/.
- Unit tests cover valid paths, traversal rejection and symbolic-link rejection.
- Windows CI run #269 passed all 11 semantic validator unit tests; the symlink test executed successfully on the Windows runner (not skipped).
- The complete native/managed build and artifact verification pipeline also passed.

Run #269 verifies commit a6a35f2b65586f73b7f766635c27fdc6d18d415f. A clean local Windows 11 owner-machine build remains pending.


**Latest PR verification — Windows CI run #274**

- The M1 draft PR records run #274 as passed on 22 December 2026 at commit `8db440422b8ff957e72ec3fdd42b0cbf3d30f24d`.
- 12 Draft 2020-12 schemas and 102 offline references validated; all 163 fixture outcomes matched (97 schema-pass, 54 schema-fail, 12 semantic-negative).
- All 11 validator unit tests passed, including Windows symbolic-link rejection.
- Native CMake configure/build/CTest, managed .NET build/self-test and build-manifest/artifact SHA-256 verification passed.
- Artifact ZIP SHA-256: `20bd317886a7af0388eaef93000ee07e1a4cbbbd77b3565bfbbb496c9be87c57`.
- The local Windows 11 owner-machine build remains unverified and is not inferred from CI.

## 6. Next M1 tasks

1. Confirm a clean local Windows 11 build using the documented doctor/build commands; this requires the owner's Windows machine.
2. Admit actual engine packages only after source, license, archive contents, hash and clean integration build review.
3. Add installer/release packaging and signing only when there is a real distributable runtime; signing requires an owner-controlled certificate.
4. Expand native/managed unit and integration test projects as the first engine modules are implemented; add coverage tools only after dependency provenance review.
