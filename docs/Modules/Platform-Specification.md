# Platform Specification

**Версия:** Draft 1.0  
**Статус:** Module contract draft

## 1. Назначение и границы

Platform — единственный слой, предоставляющий Engine и Runtime контролируемый доступ к возможностям ОС. Он скрывает Win32 и будущие platform-specific APIs за Forge contracts.

Входит: monotonic clock, filesystem abstraction, path normalization, file watching, process metadata, controlled process execution for approved host workloads, environment capabilities, clipboard/dialog abstractions where permitted, native window/surface lifecycle and OS diagnostics.

Не входит: Avalonia Editor UI, gameplay input mapping, rendering backend, arbitrary shell execution, plugin sandbox policy implementation.

## 2. Public contract

Публичные интерфейсы предоставляют:
- PlatformContext lifecycle and capabilities;
- IFileSystem with explicit roots and async operations;
- IPathService for normalized virtual/project paths;
- IClock using monotonic time for durations;
- IWindowService for window/surface creation and lifecycle;
- IFileWatcher with bounded event delivery;
- ISystemInfo for supported capability queries;
- IProcessService for capability-scoped process launch using a host-issued ProcessGrantId and argument array (never a shell command string), bounded stdio, explicit working directory/environment, timeout and process-tree cancellation.

### 2.1 Controlled process execution

IProcessService is available only to trusted host workloads that receive an explicit process-execution capability. `ProcessGrantId` is an opaque, unguessable, job/session-scoped capability issued by the trusted Build Supervisor; it is not a filesystem path and cannot be constructed by a caller. A grant binds executable identity/hash, permitted run profile, job/session, working-directory scope, environment allowlist, resource quotas, expiry and invocation limit. The Build Worker uses grants for verified toolchain binaries or verified artifacts produced by the current job. The service must:
- resolve a host-issued ProcessGrantId to either an approved toolchain executable or a verified artifact produced by the current build/test job; reject undeclared executables and caller-supplied arbitrary paths;
- pass arguments as an array without shell parsing or command-string concatenation;
- require a scoped working directory and an explicit environment allowlist;
- bound stdout/stderr capture, process count, runtime and resource usage;
- support timeout and cancellation that terminates the owned process tree;
- record executable identity, toolchain entry, exit code and diagnostics without logging secrets;
- reject arbitrary shell scripts and implicit process inheritance;
- job-artifact grants are scoped to the current job staging directory, artifact hash and declared run profile; they cannot be reused for unrelated executables;
- grants expire, can be revoked, and are not serialized into project files or exposed in normal logs;
- child processes are denied or remain inside the same supervised process group/job and inherit the same limits; breakaway is rejected.

Plugin process permissions are separate; a plugin never inherits the Build Worker's process capability.


Native OS handles остаются opaque и не пересекают Native ABI напрямую. Renderer получает opaque SurfaceToken и запрашивает platform-specific presentation bridge через Renderer API.

## 3. Filesystem and path security

- Все project-relative paths нормализуются и проверяются на traversal.
- Доступ ограничивается разрешёнными project roots и явно выданными capabilities.
- Symlink/reparse point handling задаётся policy и проверяется при открытии, а не только при нормализации строки.
- Запись конфигурации и project metadata выполняется через temp + flush + atomic replace, где это поддерживается.
- File watcher может объединять повторные события; consumers должны уметь перечитывать актуальное состояние.
- Нельзя трактовать пользовательский путь как shell command.
- Внешние диски/пути доступны только по явному разрешению проекта/пользователя.

## 4. Window and surface lifecycle

Window lifecycle: Create → Configure → Show/Attach → Resize/Focus events → Detach → Destroy.

- DPI, scaling, resize, focus, occlusion and device surface changes сообщаются событиями.
- Window service не владеет Renderer device.
- Surface token инвалидируется после detach/destroy.
- Renderer должен корректно обработать resize и surface loss.
- Game window и Editor window имеют разные владельцы и политики фокуса.
- Native viewport embedding — отдельный prototype gate, а не утверждённая реализация.

## 5. Threading and async

- OS event callbacks не выполняют тяжёлую работу.
- File I/O предоставляет async API с cancellation.
- Window operations выполняются на требуемом UI/platform thread.
- Callback lifetime и unsubscribe определены явно.
- File watcher использует bounded queues и сообщает overflow, после которого требуется rescan.
- Monotonic clock применяется для timeout, performance и simulation timing; wall clock — только для timestamps.

## 6. Errors and recovery

Stable categories: invalid_path, access_denied, not_found, already_exists, sharing_violation, device_unavailable, operation_cancelled, timeout, io_error, unsupported_capability.

Ошибки включают diagnostic_id и безопасный context без секретов и приватного содержимого файлов. OS-specific codes сохраняются как диагностические детали, но не становятся публичным cross-platform contract.

## 7. Performance and limits

- File I/O и directory scans не блокируют Editor UI thread.
- Watcher events coalesce and have explicit overflow handling.
- Platform capability queries cached for process lifetime unless OS reports change.
- Large file transfer uses streaming; no unbounded whole-file allocation.
- Window event processing is bounded and non-blocking for simulation/render loops.

## 8. Testing and acceptance

- path traversal and symlink/reparse point tests;
- permission boundary tests;
- atomic-write/recovery tests;
- watcher event coalescing and overflow tests;
- cancellation and timeout tests;
- window resize/DPI/focus/surface-loss tests;
- repeated create/destroy lifecycle tests;
- platform capability fallback tests.

Acceptance: no OS-specific handle leaks into public gameplay SDK; project file access is scoped; failures are diagnosable; UI and runtime remain responsive under slow I/O.


## 9. Dependency contract

Platform is split into two physical dependency roles: Platform.Contracts contains OS-independent interfaces/types and has no dependency on Core; Platform.Host implements those contracts and may depend on Core diagnostics/jobs plus OS APIs. Core references Platform.Contracts only, never Platform.Host. This keeps the dependency graph acyclic. Platform.Host receives diagnostics/cancellation callbacks from Core rather than making Platform.Contracts depend on Core. Renderer receives only opaque surface capabilities. Input mapping, physics, audio mixing and Editor UI are outside this module's dependency graph.

## 10. Lifecycle contract

Platform.Host context: Uninitialized → Initializing → Ready → Quiescing → Stopped. Initialization failure releases partially created OS resources in reverse order. Window/surface objects have independent Created/Attached/Detached/Destroyed states. Repeated destruction is safe and stale tokens are rejected.

## 11. Acceptance extension

Contract tests must also prove dependency direction, opaque native handle behavior, and cleanup after partial initialization.


## 12. Initial implementation evidence

The first M2 slice provides the OS-independent IMonotonicClock interface in Platform.Contracts and SystemMonotonicClock in Platform.Host. The implementation uses std::chrono::steady_clock and has a CTest non-decreasing-time check. Filesystem, path security, window/surface, process execution and other OS capabilities are not yet implemented.


### 12.1 Initial project path and filesystem contracts

Platform.Contracts now provides `ProjectPath`, a normalized UTF-8 project-relative path value. Parsing rejects absolute/drive/UNC/device paths, dot and parent segments, alternate data streams, control/reserved characters, Windows device names, malformed UTF-8, segments above 255 bytes and paths above 4096 bytes. Separators normalize to forward slashes; repeated separators collapse.

The first `IFileSystem` contract is root-scoped and exposes bounded reads, same-directory atomic replacement, durable append, existence checks, directory creation, file removal and bounded direct-child enumeration. `PlatformResult<T>` and stable `PlatformErrorCode` keep OS-specific errors out of the contract assembly. No raw host path or native handle crosses this boundary.

These are contracts and path validation only; lexical validation alone is not a security boundary. Windows and Linux Host adapters now enforce root containment with retained directory capabilities and no-follow traversal. File-backed transaction journaling and startup recovery are implemented. The async filesystem facade, file watcher, macOS/BSD Host adapters and additional window/process services remain future work.


### 12.2 Windows and Linux Host filesystem adapters

`Platform.Host::SandboxedFileSystem` now implements the root-scoped contract on Windows. It retains an authorized root directory handle and traverses each project path component relative to already-opened directory handles with `NtCreateFile` and `FILE_OPEN_REPARSE_POINT`. Reparse points are rejected; every ancestor handle is kept open without `FILE_SHARE_DELETE` for the duration of an operation so directories cannot be swapped or moved during path resolution. Regular-file operations reject files with multiple hard links.

Atomic replacement writes and flushes a same-directory temporary file, then renames it to a canonical extended-length destination path derived from the pinned parent handle. Durable append flushes the file handle before returning. Directory enumeration is bounded, non-recursive and omits reparse-point entries. Windows CI integration tests cover create/read/replace/append/remove/enumerate, bounded limits, symlink escape rejection and hard-link rejection.

Windows and Linux Host adapters are implemented; other platforms currently return UnsupportedCapability. Linux uses a retained project-root directory descriptor, descriptor-relative openat traversal with O_NOFOLLOW, regular-file and hard-link validation, same-directory temporary replacement with file and parent-directory fsync, durable append, bounded enumeration and non-following removal. Windows retains its handle-relative NtCreateFile implementation and reparse-point protection. macOS/BSD adapters, async facade and file watcher remain future work. The file-backed transaction journal adapter is implemented in Platform.Host and is described in section 12.4; recovery execution and EngineHost startup integration are implemented in later sections.


### 12.3 FJNL v1 stream validation hardening

The FJNL v1 decoder enforces strictly increasing sequence numbers independently for each transaction and rejects nonzero reserved bytes. Different transactions may each begin at sequence one in the same append-only journal. Sequence gaps are retained because a failed durability flush may leave uncertainty about whether an appended record reached stable storage; the recovery planner marks any transaction with a gap as inspection-required and never schedules automatic rollback from incomplete history. Duplicate or decreasing sequence values within one transaction are rejected. The codec and recovery unit suites cover independent transaction sequences, ordering, gaps and reserved-byte negative cases.


### 12.4 File-backed transaction journal adapter

Platform.Host provides `FileTransactionJournal`, an adapter from the root-scoped `IFileSystem` capability to Core's `ITransactionJournal` contract. It stores portable FJNL v1 records without exposing host paths or native handles to Core.

- `append` encodes and stages bounded records in memory; `flush` sends the staged byte range through `append_file_durable`, preserving Core's separate append/flush semantics.
- The default journal size limit is 64 MiB and can be reduced by the caller. The adapter tracks per-transaction sequence numbers, active transaction ownership and terminal states. It permits only one active transaction at a time, rejects duplicate/decreasing sequences and refuses appends after a terminal marker. A sequence gap is retained for diagnosis but immediately switches the adapter to inspection-only mode.
- Opening an existing journal decodes the complete byte stream and validates transaction history with the side-effect-free recovery planner. A torn tail or structurally invalid history fails closed; sequence gaps remain visible as inspection-required recovery state.
- Any uncertain durable-append failure poisons the adapter instance. It refuses further writes or reads rather than appending behind a potentially partial record; the caller must reopen and inspect the on-disk journal.
- If opening an existing journal yields `RequiresRollback`, the adapter remains readable and permits only rollback-recovery records for that transaction; it blocks normal command execution and new transactions until all recoverable histories reach a terminal state. `RequiresInspection` histories remain read-only. A `TransactionRollbackFailed` marker blocks further writes for that transaction.
- The adapter serializes calls made through one instance. The caller must ensure exclusive writer ownership of a journal path; separate instances/processes are not coordinated.
- Windows CI run #633 passed the file-backed adapter recovery-write tests and the Core recovery executor suite (CTest 14/14). The adapter uses Platform.Contracts only and does not depend on Windows APIs directly.

This adapter supplies durable storage and validated journal reads. The Core recovery executor and versioned command-factory registry are now implemented as a standalone startup-recovery primitive; Engine startup wiring and application-specific backup resolution remain future work.

### 12.5 Core transaction recovery executor

Core now provides `RecoveryCommandRegistry`, `IRecoveryCommandFactory`, `IRecoveryCommand` and `RecoveryExecutor`.

- Engine modules register factories by stable command type and exact schema version. Duplicate registrations are rejected.
- A recovery command restores its operation state from the durable command payload and rollback data without mutating external state, then performs an idempotent rollback. Idempotence is required because a process may stop after the side effect but before its completion record becomes durable.
- The executor reads and validates the complete journal first, then resolves every required factory and restores every command before performing any rollback side effects. If any transaction requires inspection or a factory/payload cannot be resolved, it refuses the entire recovery pass without writing recovery markers.
- Recoverable transactions are rolled back in reverse preparation order. Already journaled rollback results are skipped; each new result is appended and flushed before moving to the preceding command.
- Missing factories and factory/restore errors are returned before side effects, leaving the transaction eligible for a later retry after the required module or backup becomes available. A rollback operation that actually fails is recorded as `CommandRollbackFailed`, followed by a terminal `TransactionRollbackFailed`; the transaction then remains inspection-required.
- The file-backed adapter reconstructs unresolved transaction ownership on open, allows only rollback-recovery events for `RequiresRollback` histories, and keeps normal command execution/new transaction creation blocked until recovery reaches a terminal state.
- Windows CI run #645 passed CTest 14/14, including recovery ordering, partial-recovery continuation, whole-journal factory preflight, restore-failure preflight and retry after a missing factory is registered through both Core and the file-backed adapter. Artifact SHA-256: `9275f55895220c663c3ea004d8cd315476f8b3dfd856579fd98725cca316eca3`.

EngineHost now invokes the recovery executor before module activation and exposes its transaction manager only after module startup succeeds. Static module dependency resolution and lifecycle rollback are implemented; dynamic registry loading, IPC endpoint creation, full process lifecycle orchestration, application-specific recovery factories and backup resolution remain pending.

### 12.2.1 Linux descriptor-relative adapter — Windows/Linux CI #701

- Linux opens and retains the authorized root directory descriptor, then traverses each path segment relative to pinned directory descriptors with openat and O_NOFOLLOW.
- Regular-file operations reject non-regular files and hard-link aliases. Atomic replacement uses a same-directory temporary file, file fsync, renameat and parent-directory fsync; durable append flushes both file contents and the parent directory entry.
- Directory enumeration is bounded and non-recursive; symbolic links and special files are not followed. Removal uses unlinkat after metadata validation.
- Ubuntu 24.04 CI and Windows 2022 CI both passed CTest 16/16. Linux integration coverage exercises the sandbox boundary, symlink/hard-link handling, atomic replacement, durable append, size limits and enumeration.
