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
- Build manifest generation with source commit, toolchain versions, configuration, target, artifact sizes and SHA-256 hashes; CI uploads the manifest and smoke artifacts.

## 2. Deliberate scope limits

- No third-party engine/runtime library has been downloaded, executed or accepted by this change. CI-only validation packages are separately pinned, hash-verified and provenance-reviewed in Validation-Toolchain-Provenance.md.
- No dependency lock or archive hash is fabricated. Dependency provenance review remains required before importing external source.
- The smoke probes are infrastructure checks, not Forge Core, Engine Host or Editor implementations.
- CI currently targets Windows Server 2022 runners with the Visual Studio 2022 toolchain. This validates the first Windows x64 build path, not Windows 11 desktop UX or runtime behavior.
- The maintained offline schema/semantic validator and its hash-locked CI toolchain are now implemented and enforced; license inventory automation, packaging and artifact signing remain follow-up M1 tasks.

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

**GitHub Actions — PASS (latest: run #47)**

- Workflow: Windows CI, run #47, completed successfully on 21 December 2026.
- Tested source commit: `a09801c55695b6163cb95ae0d6ca7f14f69ed495`.
- Runner: `windows-2022`, Visual Studio 2022 x64 toolchain; Python 3.13.17.
- Tool versions: CMake 3.31.6; .NET SDK 10.0.405; jsonschema 4.26.0 and the hash-locked transitive validation packages.
- Schema/semantic validator: 10 schemas; 101 offline `$refs`; 156 fixtures (95 schema-pass, 52 schema-fail, 9 semantic-negative); 22 authoritative modules — all passed.
- Semantic validator unit tests: 4/4 passed.
- Native configure/build and CTest smoke test: passed (1/1).
- Managed .NET build and self-test: passed.
- Build manifest and both smoke artifacts uploaded successfully.
- Artifact ZIP SHA-256: `c943dfd93a0fe416bcdea6e9b55b2eb8f6b7c5b76b278bef14a4fb1f21953a71`.
- Manifest artifact hashes independently rechecked after download: native EXE `310a0b2a8447e63af9f463ce772e98fa738a60ed8a432083b8de337a1e387ae7`; managed DLL `0b980eeec6de1949534a7567aecfe30390955e5dce7b52cfa9a81aa15abd36b3`.
- Separate Linux smoke check: CMake 3.31.6 + GCC 14.2.0 + Ninja; configure/build/CTest passed. This is supplementary and does not replace the Windows run.

**Not verified:** a clean local Windows 11 build on the owner's machine, engine runtime behavior, integration of third-party engine libraries, migration execution or release packaging.

## 5. Next M1 tasks

1. Add dependency manifest validation and license/provenance report generation for third-party engine/runtime libraries.
2. Extend manifest verification to actual engine packages and add packaging/signing conventions.
3. Add native/managed test project conventions and coverage reporting.
4. Confirm a clean local Windows 11 build before marking M1 complete.
