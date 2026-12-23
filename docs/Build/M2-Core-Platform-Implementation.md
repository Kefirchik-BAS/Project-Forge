# M2 — Native Core and Platform Foundation

**Status:** In progress; FrameAllocator, fixed-step scheduler, Native ABI diagnostics and UUIDv7 verified in Windows CI run #446; command/transaction journal primitives implemented and verified by Windows CI run #465  
**Authorization:** Covered by owner authorization OD-010 (21 December 2026).  
**Base:** M1 build/validation infrastructure, latest M1 Windows PR CI run #274.  
**Scope:** Implement the first real native engine services without importing third-party runtime dependencies.

## 1. Vertical slice

The first M2 slice implements and tests:

- Platform.Contracts: an OS-independent monotonic clock interface.
- Platform.Host: a system monotonic clock implementation.
- Core: typed errors/results, UUID parsing/formatting and UUIDv7 generation, bounded structured logging, lifecycle orchestration with reverse-order rollback, typed Event Bus with synchronous/deferred delivery, aligned HeapAllocator, fixed-capacity ArenaAllocator, fixed-size PoolAllocator and frame-scoped FrameAllocator with per-tag accounting, bounded priority-aware Job System, fixed-step simulation scheduler, and journaled command transactions with reverse rollback.
- Native unit tests registered through CTest, without an external test framework.

## 2. Explicit exclusions from this slice

- No renderer, physics, audio, ECS, scene runtime, gameplay or Editor functionality.
- The first command/transaction primitives are now implemented; durable file-backed journal storage, checksum/framing, torn-tail handling, startup recovery execution and command factory registration remain future increments. The provisional C-compatible header, Core-to-ForgeResult mapping, Forge_GetApiVersion, thread-local Forge_GetLastError and Forge_GetDiagnosticId are implemented and tested; engine-session ABI functions and the managed P/Invoke bridge remain future work.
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
6. Event Bus tests cover typed subscriptions, RAII removal, noncritical/critical exceptions, reentrancy rejection, bounded async queue, FIFO draining and competing-consumer ordering.
7. Heap/Arena/Pool/Frame allocator tests cover alignment, per-tag accounting, invalid requests, exhaustion, ownership/release, reset/reuse and frame-boundary state transitions.
8. JobSystem tests cover priority order, successful/failed dependencies, cooperative cancellation, pending limits, shutdown timeout recovery and bounded completed history.
9. Platform clock tests prove non-decreasing readings.
10. Registry/contract dependency direction remains acyclic.
11. Build manifest and artifact hashes continue to pass.

## 5. Next increments

- Extend JobSystem with task groups, fairness policies and optional work-stealing only after profiling baselines.
- Extend Event Bus with producer/consumer stress, shutdown lifetime and performance tests; cross-process event serialization remains a separate contract.
- Implement the Platform.Host root-scoped filesystem with handle-level symlink/reparse checks, then bind the file-backed journal adapter and add startup recovery execution.
- Extend allocator diagnostics with allocation-site metadata only after measuring the cost.
- Add Platform filesystem/path services with root scoping and symlink/reparse-point policy, then bind the journal storage adapter to that sandboxed filesystem.
- Implement the remaining Native C ABI functions and managed interop only after their internal Core contracts and handle/session lifetime rules are tested.

## 6. Verification record

**Windows CI — PASS (run #258, 21 December 2026)**

- Source commit: `eb1d344341926d02f3c723d28f34b32604dd7460`.
- Native configure/build: passed with MSVC 2022 x64 and C++20 warnings-as-errors.
- CTest: 3/3 passed — existing native build smoke, Core unit suite, Platform clock unit test.
- Core tests cover Result success/failure, UUID canonical parse/format and malformed input, lifecycle startup/shutdown ordering, rollback after failed initialization, cleanup callback failure reporting with stable repeated-shutdown result, bounded logger retention, text truncation metadata and dropped-record accounting, typed Event Bus subscriptions, callback failure isolation, reentrancy rejection, bounded FIFO queue delivery, and aligned HeapAllocator ownership/tag accounting.
- Platform test verifies non-decreasing monotonic clock readings.
- Logger text is bounded per record (subsystem 128 chars, event code 128 chars, message 16 KiB); truncated records carry an explicit flag.
- Existing schema/semantic validation and managed .NET build/self-test also passed; build manifest and artifact hashes were verified.
- CI artifact: [project-forge-m1-build-258.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50879051901/artifacts/17471609832); artifact ID `17470558608`; ZIP SHA-256 `30b22cb33bf36aa9d3d89d5bad588d66a85ba57bbac4ac6aa79f0e5d277ebcfc`.

**Not verified:** local Windows 11 build on the owner's machine, non-Windows platform builds, production Engine Host integration, C ABI exports, GPU/runtime behavior, and unimplemented Core services (full allocator suite/pools/arenas, transaction journal and C ABI).


**Merged M1/M2 integration CI — PASS (run #280, 22 December 2026)**

- Source commit: `0998eabb706975aaa151d7e6e738a9040087139e`.
- 12 schemas, 102 offline references and all 163 fixture outcomes passed; all 11 validator unit tests passed.
- Native C++20 build passed; CTest 3/3 passed (native smoke, Core unit including HeapAllocator, Platform clock).
- Managed .NET build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-280.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50957143350/artifacts/17505121849), ID `17505121849`, ZIP SHA-256 `e847c75778cdf534504de41438e3534edbee5f50db5c1558772d87e526f28565`.
- This confirms M1 validation hardening and the M2 native Core/Platform slice build together on Windows Server 2022. Local Windows 11 owner-machine validation and non-Windows builds remain pending.


**Windows CI — PASS (run #291, 22 December 2026)**

- Source commit: `75c939a7d7b498e1f445c8ed6dd13e9c9e33ae07`.
- Event Bus now returns typed allocation failures, rejects overlong event names, and reports subscription-ID exhaustion without reusing IDs.
- Core tests include a concurrent-drain regression that verifies a competing consumer cannot remove a later FIFO item while an earlier callback is still active.
- Native C++20 build passed; CTest 3/3 passed (native smoke, Core unit, Platform clock). Core unit completed with the concurrency regression included.
- M1 validator: 12 schemas, 102 offline refs, 163 fixtures and 11 validator unit tests passed.
- Managed .NET build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-291.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50957937941/artifacts/17504198304), ID `17504198304`, ZIP SHA-256 `80ce73d381d4ec3223c989d4405c44f7f9667682f0d3cc6c10f4d3489f8061f8`.


**Windows CI — PASS (run #314, 22 December 2026)**

- Source commit: `b1e17238219914f10cf91baf33a29b04b44c398f`.
- JobSystem implements a bounded worker pool, High/Normal/Low priorities, dependency gating and failure propagation, cooperative cancellation, task exception isolation, timed waits/shutdown and bounded completed-job history.
- Pending jobs are capped by configuration (default 1,024); completed history is capped (default 4,096) and does not prune records still referenced by waiting dependencies or active waiters.
- Core tests cover priority order, successful and failed dependencies, cancellation, pending limit, shutdown timeout/retry and history expiry.
- Native C++20 build passed; CTest 3/3 passed (native smoke, Core unit, Platform clock).
- M1 validator: 12 schemas, 102 offline refs, 163 fixtures and 11 validator unit tests passed.
- Managed .NET build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-314.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50959668291/artifacts/17505063799), ID `17505063799`, ZIP SHA-256 `5dcd31b882c218ddb2cd939acaac6dfb6c48e4841a6c83ad6ac067b4e1cdf03d`.


**Windows CI — PASS (run #325, 22 December 2026)**

- Source commit: `a15d1cde53f4d0d65a9f6fa11b6614f316f8a4a4`.
- Added fixed-capacity, thread-safe ArenaAllocator with checked aligned allocation, bounded backing storage, per-tag accounting, explicit unsupported individual deallocation and scope reset.
- Core tests cover capacity/alignment validation, alignment after non-aligned allocation sizes, accounting, invalid tags/requests, exhaustion, reset and reuse.
- Native C++20 build passed; CTest 3/3 passed, including the expanded Core unit suite.
- M1 validator passed: 12 schemas, 102 offline references, 163 fixtures (97 schema-pass, 54 schema-fail, 12 semantic-negative), 22 authoritative modules and zero third-party engine packages.
- All 11 validator unit tests passed; managed .NET build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-325.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50962038420/artifacts/17505848737), artifact ID `17505848737`, ZIP SHA-256 `d6160621ac52a5f13a29a90950888496da89c4f30acb0fe4a34eaa95686947dd`.
- This verifies the Windows Server 2022 CI runner. A clean local Windows 11 owner-machine build remains pending.


**Windows CI — PASS (run #351, 22 December 2026)**

- Source commit: `d9ca54bef26a23ffea22509c68e22cd7169c51af`.
- Added fixed-size PoolAllocator with preallocated slot metadata, aligned fixed-capacity storage, ownership-checked release, double-free/foreign-pointer rejection and per-tag accounting.
- Core tests cover pool creation validation, per-slot alignment, size/tag validation, exhaustion, accounting, repeated/foreign release, exact slot reuse and complete release.
- Native C++20 build passed; CTest 3/3 passed, including the expanded ArenaAllocator and PoolAllocator tests.
- M1 validator passed: 12 schemas, 102 offline references, 163 fixtures (97 schema-pass, 54 schema-fail, 12 semantic-negative), 22 authoritative modules and zero third-party engine packages.
- All 11 validator unit tests passed; managed .NET build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-351.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50962866289/artifacts/17508065009), artifact ID `17508065009`, ZIP SHA-256 `a0b9c7df9a8aa9420a6710bf3afed3316b07614ed76b35482b6ed90f2b78b908`.
- This verifies the Windows Server 2022 CI runner. A clean local Windows 11 owner-machine build remains pending.


### FrameAllocator — implementation and verification complete

- Added a frame-scoped allocator facade over ArenaAllocator. Allocation is permitted only between begin_frame/end_frame; beginning the next frame resets the arena and invalidates pointers from the previous frame.
- end_frame closes allocation but keeps pointers valid until the next begin_frame call.
- The frame index is monotonic and refuses to wrap; individual deallocation is unsupported.
- Core tests cover state transitions, invalid allocation states, alignment, frame index, reset/reuse and pointer-address reuse.
- Windows CI run #390 passed the FrameAllocator state, alignment, frame-index, reset/reuse and pointer-reuse tests as part of the Core unit suite.


**Windows CI — PASS (run #390, 22 December 2026)**

- Source commit: `edc5074392dcdf4404e3855b9a377c6d3c5afd8b`.
- FrameAllocator frame-boundary lifecycle and reuse tests passed with the full Core suite.
- Added C11 header-compatibility and C++ x64 ABI layout tests. The C test compiles the public header as C11; C++ static assertions verify struct sizes, alignments, offsets and fixed result-code values.
- Native C++20/C11 build passed; CTest 5/5 passed: native smoke, Core unit (Heap/Arena/Pool/Frame/EventBus/JobSystem), C ABI layout, C11 header and Platform clock.
- M1 validator passed: 12 schemas, 102 offline references, 163 fixtures (97 schema-pass, 54 schema-fail, 12 semantic-negative), 22 authoritative modules and zero third-party engine packages.
- All 11 validator unit tests passed; managed .NET build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-390.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50964131156/artifacts/17506649212), artifact ID `17506649212`, ZIP SHA-256 `910e1b0f7d503c58f04849236555e35cbaf9fad190c6c156779c7b15df2a6c81`.
- This verifies Windows Server 2022 x64. Local Windows 11 owner-machine build and non-Windows builds remain pending.


### Native ABI header — provisional declarations and layout conformance

- Added `engine/native/core/include/forge/abi/forge_abi.h` from the proposed Native ABI Function Catalog.
- The header defines fixed-width result/handle types, permanent draft result constants, versioned POD structs, export/calling-convention macros and the proposed C function declarations.
- Added C11 and C++20 compile tests. C++ tests assert x64 struct size, alignment and field offsets; both tests verify fixed result-code values.
- The header is a proposed draft contract. Forge_GetApiVersion, Forge_GetLastError and Forge_GetDiagnosticId are implemented in the static Core build and exercised from C11/C++; the remaining engine-bound function bodies and managed P/Invoke bridge are not implemented, and ABI 1.0 is not frozen.

**Windows CI — PASS (run #390, 22 December 2026)**

- Source commit: `edc5074392dcdf4404e3855b9a377c6d3c5afd8b`.
- MSVC 19.44 compiled the C11 ABI header test and C++20 layout test under warnings-as-errors.
- CTest: 5/5 passed — native build smoke, Core unit suite (including FrameAllocator), ABI x64 layout contract, C11 header compatibility and Platform clock unit test.
- Schema/semantic validation passed: 12 Draft 2020-12 schemas, 102 offline references, 163 fixtures (97 schema-pass, 54 schema-fail, 12 semantic-negative), 22 modules and zero third-party engine packages.
- All 11 validator unit tests passed; managed .NET build/self-test passed; build manifest and artifact sizes/SHA-256 passed verification.
- Artifact [project-forge-m1-build-390.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50964131156/artifacts/17506649212), artifact ID `17506649212`, ZIP SHA-256 `910e1b0f7d503c58f04849236555e35cbaf9fad190c6c156779c7b15df2a6c81`.
- This verifies Windows Server 2022 CI, not a local Windows 11 owner-machine build.


### Core error mapping and Forge_GetApiVersion — implementation and verification complete

- Added `to_abi_result(ErrorCode)` as an explicit, constexpr boundary mapping. Internal errors map to stable ForgeResult values; QueueFull/ResourceExhausted map to RESOURCE_EXHAUSTED, AlreadyExists maps to CONFLICT, and DependencyFailed maps to INVALID_STATE.
- Appended `FORGE_UNSUPPORTED = 16` to the draft ABI catalog rather than overloading an unrelated result category.
- Implemented process-independent `Forge_GetApiVersion`. It validates the caller-provided struct_size, rejects null/undersized outputs without modifying them, writes only the known version prefix and reports ABI 1.0 / engine 0.1.0.
- Added C11 and C++ tests for version query, undersized buffers, forward-compatible trailing fields, null arguments and every Core error mapping.

**Windows CI — PASS (run #411, 22 December 2026)**

- Source commit: `b9351872dedc1e1b3866b0b43795b0bca5c80c95`.
- CTest: 6/6 passed — native smoke, Core unit suite, ABI layout/mapping contract, C11 header and version-query tests, Platform clock test.
- MSVC 19.44 compiled C11 and C++20 with warnings-as-errors.
- 12 schemas, 102 offline references, 163 fixtures and 22 module records validated; all 11 validator unit tests passed.
- Managed .NET 10 build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-411.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50964726696/artifacts/17507547682), artifact ID `17507547682`, ZIP SHA-256 `2d44ed2e2ec198e7997bee91514d1e0bee8f5889c5c02bf6788384f4b0c3f799`.
- This verifies Windows Server 2022 CI only; local Windows 11 owner-machine validation remains pending.


**Windows CI — PASS (run #411, 22 December 2026)**

- Source commit: `b9351872dedc1e1b3866b0b43795b0bca5c80c95`.
- Added and tested the first native ABI function, `Forge_GetApiVersion`: process-independent version query, null/undersized output handling, caller-sized structure prefix semantics and preservation of caller extension bytes.
- Added compile-time mapping checks from every Core ErrorCode to its fixed ForgeResult category.
- C11 and C++20 builds passed with warnings-as-errors; CTest 6/6 passed: native smoke, Core unit (including all allocators/EventBus/JobSystem), ABI layout, C11 header, ABI version query and Platform clock.
- M1 validator passed: 12 schemas, 102 offline references, 163 fixtures (97 schema-pass, 54 schema-fail, 12 semantic-negative), 22 authoritative modules and zero third-party engine packages.
- All 11 validator unit tests passed; managed .NET build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-411.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50964726696/artifacts/17507547682), artifact ID `17507547682`, ZIP SHA-256 `2d44ed2e2ec198e7997bee91514d1e0bee8f5889c5c02bf6788384f4b0c3f799`.
- This verifies Windows Server 2022 x64. Local Windows 11 owner-machine build and non-Windows builds remain pending.


### Thread-local ABI diagnostics — implementation and verification complete

- Added thread-local last-error text and diagnostic UUID state; successful calls do not clear the latest error.
- Implemented `Forge_GetLastError` with mandatory required-size output, trailing-NUL accounting, zero-capacity size queries, safe termination for undersized buffers and no diagnostic replacement for expected size queries.
- Implemented `Forge_GetDiagnosticId`; it returns NOT_FOUND when the calling thread has no prior ABI error.
- Diagnostic IDs use RFC 9562 UUIDv7 layout with a process-varying monotonic sequence. They are correlation identifiers, not authentication tokens.
- `Forge_GetApiVersion` failures populate the calling thread's diagnostic context.
- Added C11 and C++ tests for error text, buffer sizing, UUID version/variant, stable repeated IDs and thread isolation.

**Windows CI — PASS (run #431, 22 December 2026)**

- Source commit: `e88e6ea63cc29997657ac3982719b3fd00050180`.
- CTest: 6/6 passed, including C11 ABI calls and C++ thread-local diagnostic isolation.
- MSVC 19.44, managed .NET 10 build/self-test, 12 schemas, 102 offline references, 163 fixtures and 11 validator unit tests all passed.
- Build manifest and artifact sizes/SHA-256 passed verification.
- Artifact [project-forge-m1-build-431.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/50965338663/artifacts/17508282828), artifact ID `17508282828`, ZIP SHA-256 `94eede60c6aaf3748664304232351ccc62df00c0b446a52760de582593414c69`.
- Windows Server 2022 CI only; local Windows 11 owner-machine validation remains pending.


### Fixed-step simulation scheduler — implementation and verification complete

- Added `FixedStepScheduler` using monotonic frame deltas supplied by the caller; it does not read wall-clock time itself.
- Default policy is 1/60 s fixed delta, 0.25 s maximum accepted frame delta, five catch-up steps and time scale 1.0.
- The scheduler returns steps-to-run, interpolation alpha, scaled frame delta and dropped simulation time. It clamps long frame hitches and drops excess whole-step backlog while retaining the fractional remainder to avoid the spiral of death.
- Pause ignores elapsed time; single-step is accepted only while paused; time scale is finite/non-negative and zero freezes accumulation.
- Tests cover half-tick accumulation, exact tick completion, bounded catch-up, dropped-time accounting, pause/single-step, half speed, freeze and negative/NaN/infinite input rejection.
- Windows CI run #431 passed the scheduler tests as part of Core unit CTest; CTest total remained 6/6.


### Fixed-step simulation scheduler — Windows CI verification

- `FixedStepScheduler` is included in the Core unit suite. Run #431 passed its partial-tick, hitch-clamp, bounded catch-up, dropped-time, pause/single-step, time-scale and invalid-input cases.
- CTest remained 6/6; the scheduler is a deterministic accumulator driven by caller-supplied monotonic frame deltas, not a platform clock implementation.


### Command and transaction primitives — implementation pending CI

- Added `ICommand` with stable type/schema identity, validation, versioned payload serialization, prepare, rollback-data serialization, execute and rollback contracts.
- Added `ITransactionJournal` append/flush/read interface and bounded journal records with transaction/command UUIDs, per-transaction sequence, state, diagnostic ID, typed error, command payload and opaque rollback data.
- Added a serialized `TransactionManager` with command-count and 1 MiB per-payload limits. It validates the full batch before mutation, flushes each journal transition, rejects concurrent/re-entrant execution and rolls every prepared command back in reverse order.
- A failed flush consumes the appended record's sequence number to prevent sequence reuse. Rollback failures are explicitly recorded and returned as incomplete transactions.
- Added isolated unit coverage for commit, reverse rollback, journal flush failure, rollback failure, command/rollback payload persistence, validation limits and re-entrant rejection.
- Durable file-backed journal storage, checksums/framing, torn-tail handling and startup recovery execution are not yet implemented.


### Commit durability ambiguity — implementation and verification complete

- A final commit marker append followed by a failed durability flush is not treated as an ordinary rollback case: the marker may already be durable.
- The manager now leaves the applied state untouched, reports an indeterminate outcome, exposes `is_indeterminate()` and rejects further transactions until startup recovery resolves the journal.
- Earlier append/flush failures continue to trigger reverse rollback. Journal append failures are required to be atomic and not expose partial records.
- Added a regression test that injects failure specifically on the final commit flush and verifies there are no contradictory rollback records.


**Windows CI — PASS (run #475, 22 December 2026)**

- Source commit: `881107626a026e2867db25245cf9e931400d825c`.
- CTest: 7/7 passed, including transaction commit/rollback, injected journal flush failure, rollback failure, command payload persistence, re-entrant rejection and indeterminate commit handling.
- Native C++20/MSVC build, C11 ABI checks, Core and Platform tests passed.
- Schema/semantic validation, managed .NET 10 build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-475.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51080985622/artifacts/17555738137), artifact ID `17555738137`, ZIP SHA-256 `bb6fc25a4d1126b6a704cbe5c8da5389c1d2070a7d7ebb3a78efb2b99a7e7611`.
- Windows Server 2022 x64 only; local Windows 11 owner-machine build and non-Windows builds remain pending.


### FJNL v1 binary journal codec — implementation and verification complete

- Added a portable little-endian, length-framed record format with fixed network-order UUID fields and CRC-32.
- Added strict format/version/length/event/error/UUID validation and 1 MiB command/rollback payload limits.
- Decoder preserves complete preceding records and reports a truncated final tail with the exact valid prefix; checksum corruption in a complete record is a hard error.
- Added isolated tests for round-trip, multi-record order, torn-tail handling, CRC corruption and payload bounds.
- This is a codec only; the durable file-backed adapter and startup recovery executor remain future work.


**Windows CI — PASS (run #489, 22 December 2026)**

- Source commit: `872d48cb76c2bd526a112fc1f8fe3e3151dabbb5`.
- CTest: 8/8 passed, including FJNL v1 round-trip, multi-record ordering, torn-tail detection, CRC corruption rejection and payload bounds.
- Native C++20/MSVC build, Core/Platform, C11 ABI checks, transaction tests, schema/semantic validation and managed .NET 10 build/self-test passed.
- Build manifest source commit, artifact sizes and SHA-256 passed verification.
- Artifact [project-forge-m1-build-489.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51082034039/artifacts/17557111682), artifact ID `17557111682`, ZIP SHA-256 `e2c43277e2ac3460a643fff96c8ccdb7fc58140d784055e919faba2895f8adca`.


### Side-effect-free transaction recovery planner — implementation and verification complete

- Added recovery-plan models for commands and transactions, retaining command payloads, rollback data, applied state and rollback outcome.
- Added journal-state analysis with per-transaction sequence continuity, command identity/schema matching, legal phase ordering and terminal-state validation.
- Classifies histories as Committed, RolledBack, RequiresRollback or RequiresInspection. A commit marker that is present in the recovered journal wins over an earlier caller-side indeterminate result; if absent, unfinished work is scheduled for rollback.
- Added tests for committed, interrupted, rolled-back, failed-rollback and invalid-sequence histories.
- Rollback records without a matching durable prepare record are preserved as incomplete command identities and force RequiresInspection; missing payload bytes are never fabricated.
- The planner is side-effect-free. File-backed storage, command factories, backup resolution and startup recovery execution remain future work.


### Recovery planner edge-case hardening — verified in Windows CI #507

- A command can be prepared in memory even when its prepare journal record is absent (for example, atomic append failure or rollback-data serialization failure).
- The planner now preserves an orphan rollback record as an incomplete command identity and forces RequiresInspection instead of rejecting the whole journal or attempting unsafe automatic replay.
- Added a regression test for missing durable prepare data.


**Windows CI — PASS (run #507, 22 December 2026)**

- Source commit: `1be38049da4141c159e4819c41ca4ff239151652`.
- CTest: 9/9 passed, including committed/interrupted/rolled-back/failed recovery histories, sequence validation and orphan rollback records without durable prepare data.
- Native C++20/MSVC build, Core/Platform, C11 ABI checks, journal codec and transaction tests passed.
- Schema/semantic validation, managed .NET 10 build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-507.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51084353565/artifacts/17557297560), artifact ID `17557297560`, ZIP SHA-256 `642e43bcc3bb99f339d94f764e159f7d6141a80893e72dd84458044774017126`.


### Platform project paths and filesystem contracts — implementation and verification complete

- Added `ProjectPath` parsing/normalization with UTF-8 validation, traversal/absolute/device-path rejection, Windows reserved-name checks and bounded path/segment lengths.
- Added Platform.Contracts `PlatformResult<T>` and stable `PlatformErrorCode`, independent of Native Core.
- Added root-scoped `IFileSystem` contract for bounded reads, atomic replacement, durable append, exists, directory creation, file removal and bounded direct-child enumeration.
- Added contract tests for path attacks/normalization, typed platform results and bounded filesystem operations using an in-memory probe.
- This is not yet a production filesystem: Host-side root containment and symlink/reparse-point checks at open time remain mandatory before the journal adapter can use it.


**Windows CI — PASS (run #523, 22 December 2026)**

- Source commit: `fb993765558f00026c0d7cef59367a76bad80d13`.
- CTest: 11/11 passed, including project path traversal/absolute/device-name/UTF-8/length tests and PlatformResult/IFileSystem contract tests.
- Native C++20/MSVC build, Core/Platform, ABI, transaction, journal codec and recovery planner tests passed.
- Schema/semantic validation, managed .NET 10 build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-523.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51086276550/artifacts/17558227548), artifact ID `17558227548`, ZIP SHA-256 `87739b417dfea7e4cf304f714ff95ac8715a3f526d49a14a7a5a5c8c8413b3d5`.


### Windows Host sandboxed filesystem — implementation and verification complete

- Added `SandboxedFileSystem` using a retained project-root handle and handle-relative component traversal.
- Rejects reparse-point traversal and hard-linked regular files; keeps root and ancestor directory handles pinned without delete sharing while each operation runs.
- Implements bounded reads, same-directory atomic replacement using a canonical extended-length destination derived from the pinned parent handle, durable append with `FlushFileBuffers`, exists, directory creation, file removal and bounded direct-child enumeration.
- Non-Windows hosts explicitly return UnsupportedCapability; POSIX adapter is not yet implemented.

**Windows CI — PASS (run #554, 22 December 2026)**

- Source commit: `98049087c794e0b6a4b931a8cbb78c9952db4894`.
- CTest: 12/12 passed, including Windows filesystem operations, hard-link rejection and symlink-escape rejection.
- Native C++20/MSVC build, Core/Platform, ABI, transaction, journal codec and recovery tests passed.
- Schema/semantic validation, managed .NET 10 build/self-test and build-manifest source/size/SHA-256 verification passed.
- Artifact [project-forge-m1-build-554.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51093064133/artifacts/17562250825), artifact ID `17562250825`, ZIP SHA-256 `cd74393c120bc009b9e82aa37a0d8bb3374bff59f6d8afb3892fe01038e660e0`.

### FJNL stream and Platform filesystem contract hardening — Windows CI #582

- Corrected FJNL v1 sequence validation to scope monotonic sequence numbers to each transaction, matching the TransactionManager's per-transaction sequence model and allowing multiple transactions in one append-only journal.
- Sequence gaps are retained as evidence of uncertain durability; the recovery planner marks the affected transaction `RequiresInspection` instead of scheduling automatic rollback from incomplete history. Duplicate/decreasing sequence values within one transaction remain invalid.
- Reserved FJNL v1 bytes are rejected as `Unsupported` before checksum validation, keeping unsupported format extensions distinct from accidental record corruption.
- Aligned the Platform filesystem contract, Windows Host implementation and contract probe around bounded atomic replacement and bounded durable append. Both operations now enforce their configured maximum resulting file size.
- Windows CI run #582 passed native C++20/MSVC build, CTest 12/12, 12 schemas/102 offline refs/163 fixtures, 11 validator unit tests, managed .NET 10 smoke test, build-manifest verification and artifact upload.
- Artifact [project-forge-m1-build-582.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51098921823/artifacts/17565150243), artifact ID `17565150243`, ZIP SHA-256 `df3dedaa29f409e1a489245a6b419ce7cef6d7bf2383420412764a451ea6ca63`.

### File-backed transaction journal adapter — Windows CI #596

- Added `Platform.Host::FileTransactionJournal`, adapting the root-scoped `IFileSystem` contract to Core's `ITransactionJournal` interface without leaking host paths or native handles into Core.
- Records are encoded and staged in memory by `append`; `flush` persists the staged bytes through the filesystem's durable append boundary. Default journal size is bounded to 64 MiB and is caller-configurable.
- Existing journals are decoded and validated with the recovery planner on open. Torn tails and invalid histories fail closed; duplicate/decreasing per-transaction sequences and appends after terminal records are rejected. Sequence gaps remain inspection-required.
- An uncertain durable append poisons the adapter instance so it cannot append behind a potentially partial record. The adapter serializes its own calls; exclusive writer ownership of the path remains a caller responsibility.
- Tests cover multiple transactions sharing one journal, independent sequence spaces, reopen/replay, torn-tail rejection, partial append poisoning, size bounds, duplicate sequences and a real TransactionManager commit through the adapter.
- Windows CI run #596 passed native C++20/MSVC build and CTest 13/13, plus all schema/semantic validation, managed .NET 10 smoke, manifest verification and artifact upload.
- Artifact [project-forge-m1-build-596.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51101027232/artifacts/17565821743), artifact ID `17565821743`, ZIP SHA-256 `17b04fd8aa62ad13acc5ff3fb9111753c4842b446c746d1d3cb8dc086fa3c70e`.

### File journal recovery gate — Windows CI #604

- Hardened `FileTransactionJournal` so opening a journal with any `RequiresRollback` or `RequiresInspection` transaction allows read-only inspection but rejects new writes. A durable `TransactionRollbackFailed` marker also blocks further writes in the current instance.
- This prevents a restarted process or a second TransactionManager from starting fresh work on top of unresolved transaction history before startup recovery is implemented.
- Expanded tests to cover interrupted-history read access, write blocking after reopen and multiple valid transactions with independent sequence spaces.
- Windows CI run #604 passed native C++20/MSVC build and CTest 13/13, plus schema/semantic validation, managed .NET 10 smoke, manifest verification and artifact upload.
- Artifact [project-forge-m1-build-604.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51102296016/artifacts/17564573095), artifact ID `17564573095`, ZIP SHA-256 `16775537762c72cd58a40a1179e5a2856452b6e1fcfa37666bc77948ed767f0a`.

### File journal sequencing and active-transaction gate — Windows CI #612

- The file-backed adapter now enforces one active transaction at a time, preventing two TransactionManager instances from interleaving separate transaction histories through the same adapter.
- A per-transaction sequence gap is retained in the journal for diagnosis but immediately switches the adapter to inspection-only mode; subsequent writes are rejected.
- Tests cover rejection of interleaved transactions, sequence-gap write blocking and recovery-planner classification as `RequiresInspection`.
- Windows CI run #612 passed native C++20/MSVC build, CTest 13/13, all 12 schemas/102 offline refs/163 fixtures, 11 validator unit tests, managed .NET 10 smoke, manifest verification and artifact upload.
- Artifact [project-forge-m1-build-612.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51103179429/artifacts/17567150165), artifact ID `17567150165`, ZIP SHA-256 `cfe8932196d37f7dc482fef61352e201555c02feabb528bc43769a46e5960bdc`.

### Recovery planner command-order validation — Windows CI #619

- The side-effect-free recovery planner now rejects `CommandApplied` records that skip an earlier prepared command.
- Rollback records must unwind prepared commands in reverse order. Added rejection tests for out-of-order apply/rollback and a positive test for a complete reverse-order rollback.
- Windows CI run #619 passed native C++20/MSVC build, CTest 13/13, 12 schemas, 102 offline refs, 163 fixtures, 11 validator unit tests, managed .NET 10 smoke, manifest verification and artifact upload.
- Artifact [project-forge-m1-build-619.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51104032608/artifacts/17567021194), artifact ID `17567021194`, ZIP SHA-256 `f5a1985f3931e2c12c82de1c46e991b32027f2d22c98965fa18e4446983d3ac9`.

### Core recovery executor — Windows CI #633

- Added `RecoveryCommandRegistry` with duplicate-safe registration by stable command type and schema version.
- Added recovery command/factory contracts that restore command state from durable payloads and require idempotent rollback behavior.
- Added `RecoveryExecutor`: it validates the complete journal before side effects, refuses histories requiring inspection, resumes partial rollbacks, skips already journaled rollback results and writes each recovery transition durably.
- Missing factories and failed restore/rollback operations produce durable failure records and an inspection-required terminal state.
- Updated `FileTransactionJournal` so reopening an interrupted transaction allows only rollback-recovery records; normal command execution and new transactions remain blocked until recovery is complete.
- Windows CI run #633 passed native C++20/MSVC build, CTest 14/14, 12 schemas, 102 offline refs, 163 fixtures, 11 validator unit tests, managed .NET 10 smoke, manifest verification and artifact upload.
- Artifact [project-forge-m1-build-633.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51108646092/artifacts/17568981860), artifact ID `17568981860`, ZIP SHA-256 `cc8d8c9099d207b593bd1acaff545ce84626ee9c144e26a81a80e7e3b51378f3`.

### Recovery preflight hardening — Windows CI #642

- Recovery now resolves every required command factory and restores all command rollback contexts before the first external rollback side effect.
- Recovery command restoration is explicitly side-effect-free. A missing factory, factory construction failure or payload restoration failure returns without writing journal markers, so the transaction can be retried after the required module or backup becomes available.
- Actual rollback failures still receive durable `CommandRollbackFailed` and `TransactionRollbackFailed` records and require manual inspection.
- Sequence capacity is checked for the complete recovery record batch before any append; sequence advancement no longer overflows after the final record.
- Windows CI run #642 passed native C++20/MSVC build, CTest 14/14, 12 schemas, 102 offline refs, 163 fixtures, 11 validator unit tests, managed .NET 10 smoke, manifest verification and artifact upload.
- Artifact [project-forge-m1-build-642.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51110441582/artifacts/17568033812), artifact ID `17568033812`, ZIP SHA-256 `f926c7306cf201bcc3e28e062d0bedfd27320cbf783f3826f6b3fc7f6d48da53`.

### Whole-journal recovery preflight tests — Windows CI #645

- Added tests proving that a missing factory in a later transaction prevents earlier transactions from starting rollback.
- Added restore-failure preflight coverage: invalid recovery data leaves the journal unchanged and does not invoke rollback.
- Added file-backed integration coverage showing a missing factory can be registered later and the same opened journal can then recover successfully.
- Windows CI run #645 passed native C++20/MSVC build and CTest 14/14, plus schema/semantic validation, managed .NET 10 smoke, manifest verification and artifact upload.
- Artifact [project-forge-m1-build-645.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51111219466/artifacts/17568997790), artifact ID `17568997790`, ZIP SHA-256 `9275f55895220c663c3ea004d8cd315476f8b3dfd856579fd98725cca316eca3`.

### Engine Host startup bootstrap — Windows CI #653

- Added the initial `forge_engine_host` native library and registered it in the root CMake dependency graph after Core and Platform.Host.
- `EngineHost::start` opens the project journal, runs recovery and only constructs/exposes its TransactionManager after recovery succeeds.
- The host owns the journal and transaction manager; the caller retains ownership of the filesystem capability and recovery registry, which must outlive the host.
- Startup returns a typed failure without exposing a ready host when recovery requires inspection or a command factory is unavailable.
- Added clean-start, interrupted-journal recovery, missing-factory fail-closed and post-recovery transaction tests.
- Windows CI run #653 passed native C++20/MSVC build and CTest 15/15, plus schema/semantic validation, managed .NET 10 smoke, manifest verification and artifact upload.
- Artifact [project-forge-m1-build-653.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51112503584/artifacts/17569941648), artifact ID `17569941648`, ZIP SHA-256 `afee99463d9ebb583206bcbba4a65e07d6ef6bf7acdb661f43ece3b719a61d7f`.

### EngineHost startup exception boundary — Windows CI #656

- Added a typed exception boundary around journal recovery during `EngineHost::start`, including explicit OutOfMemory mapping.
- Documented the lifetime contract: the caller-owned filesystem capability and recovery registry must outlive the host.
- Windows CI run #656 passed native C++20/MSVC build and CTest 15/15, plus schema/semantic validation, managed .NET 10 smoke, manifest verification and artifact upload.
- Artifact [project-forge-m1-build-656.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51113147734/artifacts/17570151727), artifact ID `17570151727`, ZIP SHA-256 `15e053f719f6942cbe60aebda8fead08769ce540ade05d77d1f0bab090db4822`.

### Engine Host module lifecycle manager — Windows CI #669

- Added `ModuleManager` with stable module IDs, semantic versions, in-process and IPC dependency modes, deterministic topological ordering and lifecycle state reporting.
- Exact and caret version ranges are validated before initialization. Missing in-process dependencies, malformed ranges, incompatible versions, duplicate dependencies/IDs and cycles are rejected without starting modules.
- Module initialization failure triggers cleanup of the failing module and reverse-order rollback of already started modules. Normal shutdown also proceeds in reverse order.
- Integrated ModuleManager into EngineHost: journal recovery completes first, then supplied module instances are registered and started. EngineHost is returned only after module startup succeeds; its manager shuts modules down when the host is destroyed.
- Windows CI run #669 passed native C++20/MSVC build, CTest 16/16, 12 schemas, 102 offline refs, 163 fixtures, 11 validator unit tests, managed .NET 10 smoke, manifest verification and artifact upload.
- Artifact [project-forge-m1-build-669.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51115446786/artifacts/17570547795), artifact ID `17570547795`, ZIP SHA-256 `d5baa0ce378fbc529f3745574ae1c73278e77e816264c485c9b04d98179e3ece`.

### ABI layout test include correction — Windows CI #686

- Corrected the ABI layout test to include `forge/abi/abi_mapping.hpp` from the ABI module's public include root. The test had referenced a stale Core-owned path.
- Windows CI run #686 passed native C++20/MSVC build, CTest 16/16, 12 schemas, 102 offline refs, 163 fixtures, 11 validator unit tests, managed .NET 10 smoke, build-manifest verification and artifact upload.
- Artifact [project-forge-m1-build-686.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51121207634/artifacts/17575205455), artifact ID `17575205455`, ZIP SHA-256 `01cc8ad05d3cfcf8bbb9b99d4349d240e2eb47ad2258c4f2c51addf1f2d6c380`.

### Linux Platform.Host filesystem — Windows/Linux CI #701

- Added a Linux implementation of SandboxedFileSystem using a retained project-root descriptor and descriptor-relative openat traversal with O_NOFOLLOW.
- Added bounded reads/enumeration, atomic same-directory replacement, durable append, directory creation and safe regular-file removal. File and directory durability boundaries use fsync; hard-link aliases and symlink escapes are rejected.
- Added POSIX integration tests for exact byte preservation, bounded operations, hard-link rejection, symlink escape rejection and directory enumeration.
- Added an Ubuntu 24.04 job to the primary CI workflow. Extended the hash-locked dependency file with the verified CPython 3.13 Linux rpds-py wheel SHA-256 7868b85224291c6cb6759f9b5adb9745f486d226f62b16a614dd5a2a5ab2b35b.
- Windows 2022 and Ubuntu 24.04 CI run #701 both passed CTest 16/16, schema/semantic validation and the managed .NET 10 smoke test. Windows build manifest and artifact hashes also passed.
- Windows artifact [project-forge-m1-build-701.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51124952017/artifacts/17576575470), artifact ID 17576575470, ZIP SHA-256 f10cfcb045498dd10374ae3739ff246b68f11565acbe49dbaa2a575d50b3e729.

### Shared Native ABI and managed P/Invoke bootstrap — Windows/Linux CI #710

- Kept the static forge_abi target for native contract tests and added a shared forge_abi library for runtime interop. Core, Platform.Host and EngineHost static dependencies are built position-independent for shared linking; Windows exports use the explicit FORGE_BUILDING_ENGINE macro and non-ABI C++ symbols remain hidden in the shared target.
- Added a .NET 10 source-generated Cdecl P/Invoke smoke probe. It loads the exact library path supplied by the build, verifies ABI 1.0, initializes a root-scoped Engine session, checks READY state, verifies idempotent shutdown, rejects stale handles and reads the thread-local diagnostic.
- The Windows build pipeline now packages forge_abi.dll as a third build artifact. Build manifest schema, fixtures, PowerShell verification and Python verification all require and hash the native DLL.
- Windows 2022 and Ubuntu 24.04 CI run #710 passed CTest 16/16 and the managed/native ABI lifecycle smoke on both platforms. Windows build manifest verification passed with 3 artifacts.
- Artifact [project-forge-m1-build-710.zip](https://github.com/Kefirchik-BAS/Project-Forge/actions/runs/51129516141/artifacts/17577646374), artifact ID 17577646374, ZIP SHA-256 c0be5b1d5fd2edd045f0871b75e368bede2233a3411cb360f3221c5f707f6c4a.
- World, scene, entity, component, rendering and asynchronous operation ABI functions remain declarations without exported definitions; the full managed runtime is not claimed complete.


### Module process-role enforcement — implementation added, CI pending

- Extended native module descriptors with an explicit process role and dependency metadata with the provider's process role.
- Module registration now rejects invalid boundary combinations before activation: in-process edges may target reusable libraries or modules in the same process role; IPC edges must connect two distinct process roles; reusable libraries cannot own IPC edges.
- Added regression coverage for valid cross-process IPC, cross-role in-process rejection, same-role IPC rejection and library-to-process IPC rejection.
- Changes are on `implementation/m2-core-platform`. No CI run has yet been associated with these commits; compilation and CTest verification remain pending. The existing CI #710 result predates this change.
