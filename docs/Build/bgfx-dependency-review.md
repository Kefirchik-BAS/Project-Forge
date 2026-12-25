# bgfx dependency review

**Review date:** 2026-12-23  
**Decision:** Provisional opt-in prototype only. Not approved for normal builds or shipped runtime use until the unsigned CMake helper is independently reviewed.

## Pinned upstream source

| Project | Immutable revision | License |
|---|---|---|
| bgfx.cmake | `bde764cb5c705241fb9cb1bab22cc9e7327e61cb` (release `v1.178.9699-627`) | CC0-1.0 |
| bgfx | `991098b5e9bd56d09c09c8d97ed144b098557d86` | BSD-2-Clause |
| bx | `48c6256c69b6e365357ff5d7c05dbafe91ad7b9a` | BSD-2-Clause |
| bimg | `8ac8ecf85671fb4923bf8e4ca53c1af38563298a` | BSD-2-Clause |

The three transitive source revisions are pinned by the reviewed `bgfx.cmake` CMakeLists.txt itself. They are full commit IDs, not floating branches or tags. GitHub reports the selected `bgfx.cmake` helper commit as **unsigned**; GitHub reports valid signatures for the selected `bgfx`, `bx` and `bimg` commits. This means the helper's source provenance is pinned but not cryptographically authenticated by a verified commit signature.

## Scope controls

The opt-in integration disables:
- bgfx tools, examples, tests and install targets;
- bgfx video decoding and WebGPU;
- bimg image decoding and image-format parsers;
- WIC and stb_image integrations.

Image decoding remains owned by Project Forge's asset pipeline. The renderer should receive validated, decoded pixel buffers rather than parse arbitrary user image files.

## Build verification

The pinned source dependency, Project Forge `forge_renderer` module and `forge_abi_shared` with the bgfx-enabled ABI path were configured and built successfully by GitHub Actions on both **Windows Server 2022** and **Ubuntu 24.04** at Project Forge commit `7bdddfb455b43c61ea831b44b6ec52c3c41eec1d` (renderer workflow run #51348350831). The native-window runtime smoke passed on both platforms: D3D11 on Windows 2022 and OpenGL 4.3 on Ubuntu 24.04 under Xvfb/Mesa. It exercises device/swap-chain create, diagnostic frame, resize, RGBA8 texture upload/release, invalid upload bounds, active-frame rejection, stale-handle rejection, device recreation and teardown. It does not read pixels back or benchmark a physical GPU. This verifies source configuration, compilation and the listed native runtime lifecycle on those CI images. It does not verify pixel readback, sprite rendering correctness, physical-GPU performance or binary safety.

## Development use

The default editor build leaves bgfx disabled. To opt into the pinned development renderer on Windows:

```powershell
.\scripts\run-editor.ps1 -EnableNativeRenderer
```

This configures and builds the optional bgfx-enabled shared ABI before launching the editor. Runtime Preview then exposes a **GPU diagnostics** toggle backed by a Win32 child HWND. The mode currently clears the backbuffer and displays backend/ECS diagnostics only; it is not a game sprite renderer. The wrapper revision remains unsigned and the full supply-chain audit is incomplete, so this is a development-only opt-in, not a release approval.

## Build behavior

- Normal builds remain unchanged and do not fetch bgfx.
- Renderer dependency configuration is activated only with `-DFORGE_ENABLE_BGFX_RENDERER=ON`.
- FetchContent uses SHA256-checked GitHub source archives of the same four immutable commits instead of downloading complete Git histories. The wrapper's own declarations of bx, bimg and bgfx are overridden only for the retrieval method; the pinned source revisions do not change. The optional local source overrides remain supported.
- Archive SHA256 (retrieved 2026-12-25):
  - bgfx.cmake: `8413ae2c14d713ccbeb88fe5ef7af95f2f64600f9bfa34707439d0c10e5055f4`
  - bx: `c405d024c9dc11c5bbe8227c073b33f2d927ffc57927a6489283905172231e58`
  - bimg: `9b294fc76ca5adef5cadb72bc3a8a1b58d333735a2dfd79ef8ff3ec29978e8d6`
  - bgfx: `f4151c2b454d8aa18ddf878be7348ca713bab38ecf87bf400e1807749a1ac9e0`
- Without a Git worktree the wrapper reads its bundled `bgfx/src/version.h` for display/version metadata; that generated header may refer to an earlier revision. The pinned archive URL and SHA256 above, not the display version, identify the exact source provenance. The Forge integration does not install the wrapper package.
- No prebuilt third-party binaries are downloaded or copied into editor release packages by this change.

### Archive retrieval verification (2026-12-25)

A clean Linux CMake 3.31.6 configure with X11/OpenGL, all four downloaded archives checked by CMake, finished in about 27 seconds in the development environment. A full cold Release source build compiled shaderc, the four Forge shaders, bgfx, forge_renderer, forge_abi_shared and the forge_renderer_smoke executable; its shared-library dependencies resolved. A second configure with all four local source overrides and FETCHCONTENT_FULLY_DISCONNECTED=ON succeeded, and a default renderer-OFF configure did not enter FetchContent. Native window execution on the local sandbox was blocked by the X server's socket restriction; Windows/Linux runtime smoke remains a mandatory CI gate. The source pin and shader cache invalidation remain unchanged in principle (the changed CMake file changes the existing hash-based cache key).

## Security and release status

This is a limited source provenance and configuration review, not a malware scan or a complete audit of every transitive file. The upstream source repositories and license files were inspected at the pinned revisions. GitHub commit-signature status was checked: the bgfx.cmake wrapper commit is unsigned; the bgfx, bx and bimg commits have valid GitHub signature verification. No prebuilt third-party archive or executable was downloaded or executed during the source review; CI builds the pinned sources and runs the resulting Project Forge-owned smoke executable.

Before enabling this dependency in release builds:
1. retain the successful Windows and Linux source-build checks and repeat them when pinned revisions change;
2. inspect the resolved source tree and all bundled third-party notices;
3. run dependency/license inventory and static analysis on the exact fetched source;
4. verify the final editor/runtime package contains only required renderer binaries and license notices;
5. add a native-window backend initialization/shutdown smoke test before enabling renderer initialization in release builds.

## Architecture boundary

bgfx remains a private backend implementation. Project Forge public renderer APIs must expose opaque typed resource handles and must not expose bgfx handles, headers or types to gameplay/editor-facing APIs.
