# M2 — Native Core foundation

**Status:** In progress; first lifecycle slice committed, CI verification pending.  
**Base:** TDD 1.2, Native Core Specification, Module System Specification.  
**Scope:** Begin the first real native module without admitting third-party runtime dependencies or freezing the Native ABI prematurely.

## 1. Implemented in this slice

- Added the first `forge_core` C++20 static library target to the root CMake build.
- Added a provisional internal lifecycle controller with explicit states: Uninitialized, Initializing, Initialized, ShuttingDown, Shutdown and Failed.
- Initialization runs in declared order; successful steps retain cleanup callbacks and shutdown executes them in reverse order.
- Initialization failure triggers reverse rollback. Cleanup exceptions do not prevent later cleanup callbacks from running and are surfaced as a stable shutdown failure result.
- Shutdown is idempotent. A controller cannot be initialized a second time.
- Added dependency-free contract tests for successful startup/shutdown, rollback after failed initialization, repeated shutdown, reinitialization rejection and cleanup exception handling.
- All authored functions and test helpers have API/contract comments.

## 2. Deliberate boundaries

- This is the first internal lifecycle slice, not the complete Native Core.
- No C ABI is exported yet; exact ABI declarations remain governed by the separate Native ABI Function Catalog and require layout/interop tests before publication.
- No allocator, job system, event bus, diagnostics transport, renderer, physics or Engine Host functionality is claimed.
- No third-party runtime dependency was downloaded or added. The native slice uses only the C++ standard library.
- The API is provisional and may be refined before the first stable Native Core contract.

## 3. Verification

- Source-level review completed for lifecycle transitions, reverse cleanup ordering, rollback and exception containment.
- GitHub Actions result for this M2 commit: pending.
- A clean local Windows 11 build remains an owner-machine check; the available Windows CI runner validates the Windows x64 toolchain path but is not a substitute for that check.

## 4. Next steps

1. Obtain green Windows CI for the new native target and lifecycle tests.
2. Review Native Core/ABI error categories and define the smallest stable `ForgeResult`/diagnostic boundary.
3. Add allocator ownership and generation-checked handle tests only after their contracts are explicit.
4. Implement the first C ABI smoke path after exact struct layouts and function signatures are reconciled.
5. Keep Engine Host, ECS, renderer and external libraries out of scope until the Core foundation is verified.
