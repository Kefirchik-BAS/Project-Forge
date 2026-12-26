# Third-Party Dependency Inventory

**Статус:** Initial inventory — not a dependency lockfile.  
**Правило:** ни одна зависимость не считается одобренной для релизной поставки только потому, что указана в этой таблице.

## 1. Candidate inventory

| Dependency | Role | Candidate line | Source | License status | Integration status |
|---|---|---|---|---|---|
| .NET SDK/Runtime | Managed runtime and C# SDK | .NET 10 LTS; patch updated within supported line | https://dotnet.microsoft.com/en-us/platform/support/policy | MIT; exact runtime-pack license and notices in distribution index | Self-contained Windows package |
| Avalonia | Editor UI | 12.2.2 | https://github.com/AvaloniaUI/Avalonia | MIT; native/transitive notices included separately | Windows editor and runtime |
| bgfx | Renderer backend | pinned upstream commit required | https://github.com/bkaradzic/bgfx | BSD-2-Clause upstream; verify bundled tools separately | Not built in Forge |
| Box2D | 2D physics | 3.2.0 candidate, exact archive locked | https://github.com/erincatto/box2d | MIT, see third_party/licenses/box2d.txt | Experimental opt-in native adapter; tested in separate CI packages, not final release-approved |
| Jolt Physics | 3D physics | 5.7.0 candidate, exact archive locked | https://github.com/jrouwe/JoltPhysics | MIT, see third_party/licenses/jolt.txt | Experimental opt-in native adapter; combined Windows CI package candidate, not final release-approved |
| miniaudio | Audio backend | 0.11.26, pinned commit | https://github.com/mackron/miniaudio | MIT-0 selected; third_party/licenses/miniaudio.txt | Optional audio backend in combined Windows package |
| SQLite | Local asset index | stable supported release | https://www.sqlite.org/ | Public domain; verify bundled extensions separately | Not built in Forge |
| CMake | Native build orchestration | supported stable release | https://cmake.org/ | Verify installer/tool distribution notices | Not built in Forge |
| MSVC Build Tools | Windows C++ compiler | supported Visual Studio 2022+ toolset | https://visualstudio.microsoft.com/downloads/ | Microsoft license terms apply | Not built in Forge |

## 2. Version selection policy

- Prefer maintained stable releases.
- Pin exact package versions or immutable source commit hashes.
- Avoid floating branches and unverified binary bundles.
- Pin shader compiler/tools to the exact bgfx revision they support.
- Record all transitive dependencies and their licenses.
- Update dependencies in isolated changes with changelog, build, tests and rollback.
- Keep source origin, retrieval date, commit/tag, SHA-256, license path and local patch list.

## 3. Required lock record

Every locked dependency must record:
- package_id;
- version_or_commit;
- source_url;
- retrieval_date_utc;
- archive_sha256;
- license_expression;
- license_file_path;
- transitive_dependencies;
- local_patches;
- supported_platforms;
- build_options;
- validation_status;
- approver/review reference.

## 4. Supply-chain validation

Before accepting a dependency:
1. Confirm canonical upstream repository/domain.
2. Confirm release/tag/commit provenance.
3. Review repository activity and security advisories.
4. Inspect source archive contents and build scripts.
5. Verify hashes/signatures when upstream provides them.
6. Review license and notices, including transitive components.
7. Build from source or verified official binaries.
8. Run relevant unit, integration and security tests.
9. Record the evidence in the dependency lock/review.

No dependency is described as malware-free or safe solely because it is popular or hosted on GitHub.

## 5. Current status

This inventory distinguishes the built runtime packages, optional components and remaining candidates. Actual package reviews and locked source versions are recorded in the native manifest and the Windows package notice index. Neither the inventory nor the index declares legal approval of Forge or unrelated user assets.

## 6. Machine-readable admission manifest

The repository has a machine-readable native dependency inventory at `third_party/manifest.json`, governed by `third_party/manifest.schema.json` and the SEM-DEP-001 semantic rule. The validator checks canonical unique package IDs, exact dependency resolution, acyclicity, HTTPS origin, existing repository-contained license/patch paths and required hash/provenance metadata. The manifest contains the pinned Box2D, Jolt and miniaudio candidates; the managed NuGet closure is separately derived from the published deps.json.

CI-only Python packages used by the validator are a separate toolchain, locked by hashes in `requirements-ci.txt` and reviewed in `Validation-Toolchain-Provenance.md`; they are not Forge runtime dependencies.

## 7. Editor shell UI candidate — Avalonia 12.2.2

- The first desktop editor shell pins `Avalonia`, `Avalonia.Desktop` and `Avalonia.Themes.Fluent` to 12.2.2; no floating package versions are used.
- Canonical source: https://github.com/AvaloniaUI/Avalonia; the 12.2.2 release is published at https://github.com/AvaloniaUI/Avalonia/releases and its release commit is shown as signed by the upstream maintainer.
- NuGet package pages identify the official Avalonia packages and MIT license: https://www.nuget.org/packages/Avalonia/12.2.2 and https://www.nuget.org/packages/Avalonia.Desktop/12.2.2.
- Avalonia's upstream repository states that the framework is MIT-licensed. The editor also ships platform/native and transitive libraries such as ANGLE, HarfBuzzSharp, SkiaSharp, MicroCom.Runtime and Tmds.DBus.Protocol. Their exact restored versions are checked during packaging.
- **Distribution notice packaging:** see [Windows runtime notices](Windows-Runtime-Notices.md). The package index captures exact published dependency versions and actual notice hashes. This is not a package-signature, malware-free or project-wide rights claim.
