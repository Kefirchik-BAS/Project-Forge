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

- No third-party library has been downloaded, executed or accepted by this change.
- No dependency lock or archive hash is fabricated. Dependency provenance review remains required before importing external source.
- The smoke probes are infrastructure checks, not Forge Core, Engine Host or Editor implementations.
- CI currently targets Windows Server 2022 runners with the Visual Studio 2022 toolchain. This validates the first Windows x64 build path, not Windows 11 desktop UX or runtime behavior.
- Schema/semantic validation, license inventory automation, packaging and artifact signing remain follow-up M1 tasks.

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

Verification is recorded only after the GitHub Actions run executes against this branch. A successful file commit or a created workflow is not evidence that the toolchain built successfully.

## 5. Next M1 tasks

1. Execute CI and correct any actual runner failures.
2. Add maintained schema and semantic validation commands with pinned, provenance-reviewed tooling.
3. Add dependency manifest validation and license/provenance report generation.
4. Extend manifest verification and provenance checks for actual engine packages.
5. Add native/managed test project conventions and coverage reporting.
6. Confirm a clean local Windows 11 build before marking M1 complete.
