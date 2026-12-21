# M2 — Native Core and Platform Foundation

**Status:** In progress  
**Authorization:** Covered by owner authorization OD-010 (21 December 2026).  
**Base:** M1 build/validation infrastructure, Windows CI run #165.  
**Scope:** Implement the first real native engine services without importing third-party runtime dependencies.

## 1. Vertical slice

The first M2 slice implements and tests:

- Platform.Contracts: an OS-independent monotonic clock interface.
- Platform.Host: a system monotonic clock implementation.
- Core: typed errors/results, UUID parsing/formatting, bounded structured logging and lifecycle orchestration with reverse-order rollback.
- Native unit tests registered through CTest, without an external test framework.

## 2. Explicit exclusions from this slice

- No renderer, physics, audio, ECS, scene runtime, gameplay or Editor functionality.
- No job system, event bus, allocator suite, transaction journal or C ABI implementation yet; these remain subsequent M2 increments.
- No external library is admitted by this slice.
- The system clock is the only Platform.Host service implemented initially; filesystem/window/process execution remain future slices with their own security contracts.

## 3. Architecture constraints

- Core depends on Platform.Contracts only; it must never depend on Platform.Host.
- Platform.Host may depend on Core and implements Platform.Contracts.
- No OS handle or implementation type appears in public Core headers.
- C++20, warnings-as-errors and dependency-free native build remain mandatory.
- All public functions and nontrivial implementation functions receive purpose/contract comments.
- Failures are returned as typed results; exceptions are caught at lifecycle callback boundaries.

## 4. Acceptance gates

1. Windows x64 CI configures and builds Core, Contracts and Host.
2. CTest runs native smoke and Core/Platform unit tests.
3. UUID tests cover canonical, malformed and nil values.
4. Lifecycle tests cover successful order, failed initialization rollback, reverse shutdown and idempotent shutdown.
5. Logger tests cover bounded capacity, dropped-record accounting and monotonic timestamps.
6. Platform clock tests prove non-decreasing readings.
7. Registry/contract dependency direction remains acyclic.
8. Build manifest and artifact hashes continue to pass.

## 5. Next increments

- Add bounded Job System with cancellation, task dependencies and orderly shutdown.
- Add typed Event Bus with subscription lifetime and bounded asynchronous delivery.
- Add memory allocator interfaces/tags and diagnostics.
- Add command/transaction primitives with journal/recovery tests.
- Add Platform filesystem/path services with root scoping and symlink/reparse-point policy.
- Add Native C ABI wrappers only after the internal Core contracts are tested.

## 6. Verification record

**Windows CI — PASS (run #210, 21 December 2026)**

- Source commit: `37621a309e4936e049e8135c6e780d9d88bf7f0c`.
- Native configure/build: passed with MSVC 2022 x64 and C++20 warnings-as-errors.
- CTest: 3/3 passed — existing native build smoke, Core unit suite, Platform clock unit test.
- Core tests cover Result success/failure, UUID canonical parse/format and malformed input, lifecycle startup/shutdown ordering, rollback after failed initialization, bounded logger retention and dropped-record accounting.
- Platform test verifies non-decreasing monotonic clock readings.
- Existing schema/semantic validation and managed .NET build/self-test also passed; build manifest and artifact hashes were verified.
- CI artifact: [project-forge-m1-build-210.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50875759568/artifacts/17470412956); ZIP SHA-256: `f18d69c04a758b0885831d00f9c69ca518ef66aadad35ee11bb6a1310252eb40`.

**Not verified:** local Windows 11 build on the owner's machine, non-Windows platform builds, production Engine Host integration, C ABI exports, GPU/runtime behavior, and unimplemented Core services (jobs, event bus, memory allocator suite and transactions).
