# Native Core Specification

**Статус:** Draft 1.0  
**Основа:** TDD 1.2, ADR-0001, ADR-0008.

## 1. Назначение

Native Core предоставляет низкоуровневые службы движка: жизненный цикл, память, потоки, время, события, диагностику, платформенные абстракции и стабильный C ABI. Core не реализует UI и не содержит зависимости от конкретной физики или renderer.

## 2. Состав

| Подмодуль | Ответственность |
|---|---|
| Lifecycle | Инициализация/завершение и зависимости |
| Memory | Allocators, tags, tracking |
| Jobs | Worker pool, task dependencies, cancellation |
| Time | Monotonic clock, frame/tick timing |
| Events | Typed event dispatch |
| Logging | Structured logs, sinks, levels |
| Diagnostics | Error codes, reports, crash context |
| Commands | Command registry and execution |
| Transactions | Journal, commit, rollback |
| Platform.Contracts | OS-independent window/filesystem/clock/capability interfaces; Core references contracts only |
| ABI | Exported C interface |

## 3. Lifecycle contract

Core имеет состояния Uninitialized, Initializing, Initialized, ShuttingDown, Shutdown, Failed.

- Инициализация повторно не выполняется для активного экземпляра.
- Каждый этап регистрирует завершение/cleanup action.
- Initializer, который возвращает ошибку, обязан освободить собственные частично созданные ресурсы до возврата; Core откатывает ранее успешно завершённые этапы в обратном порядке.
- Ошибки cleanup фиксируются по имени этапа; оставшиеся cleanup callbacks всё равно выполняются.
- Shutdown идемпотентен.
- После Shutdown любые engine-bound ABI calls кроме повторного `Forge_Shutdown` для той же session возвращают InvalidState. `Forge_GetApiVersion`, `Forge_GetLastError` и `Forge_GetDiagnosticId` остаются доступными; diagnostics context is thread-local and remains readable after shutdown.

## 4. Memory

### 4.1 Правила
- Использовать allocator abstraction, а не глобальный custom new/delete на раннем этапе.
- Каждая аллокация может иметь tag/subsystem ID.
- Alloc/free должны быть парными через один allocator.
- Нельзя передавать владельца памяти через ABI без явного release contract.
- Большие временные буферы используют arenas/frame allocators только там, где lifetime гарантирован.

### 4.2 Handles
Handle содержит index + generation + type tag. Невалидный, stale или неверно типизированный handle возвращает ошибку, а не разыменовывается.

### 4.3 Диагностика
Debug builds ведут allocation counters, high-water marks и optional leak reports. Release builds сохраняют низкую стоимость telemetry.

## 5. Job System

- Worker count определяется hardware concurrency с возможностью пользовательского ограничения.
- Поддерживаются task dependencies, cancellation и priorities.
- UI/renderer thread affinity задаётся явно.
- Worker tasks не должны блокировать друг друга через синхронные ожидания без необходимости.
- Shutdown отменяет необязательные задачи, дожидается обязательных и имеет timeout.
- Очереди ограничены; система сообщает перегрузку.

## 6. Time and frame scheduler

- Monotonic clock — источник времени.
- Simulation использует fixed timestep.
- Render использует variable frame delta и interpolation.
- При большом frame hitch накопленный simulation time ограничивается, чтобы избежать spiral of death.
- Pause, single-step и time scale реализуются явно.
- Время сцены не смешивается с wall clock.

Стартовая конфигурация fixed timestep: 1/60 s; настраиваемая per project. Изменение tick rate требует проверки физики и сетевой детерминированности.

## 7. Event Bus

- События имеют тип и версию.
- Синхронная доставка допускается только для коротких внутренних событий.
- Асинхронная очередь ограничена.
- Subscriber lifecycle управляется token/RAII.
- Ошибка обработчика логируется и не прерывает остальных подписчиков, если событие не объявлено critical.
- Re-entrant dispatch запрещён по умолчанию или явно ограничивается.

## 8. Logging and Diagnostics

Структурированная запись:
- timestamp;
- severity;
- subsystem;
- event code;
- message;
- correlation/session ID;
- optional source location.

Уровни: Trace, Debug, Info, Warning, Error, Critical.

Initial implementation uses a thread-safe bounded ring (default capacity 4096). Per-record limits: subsystem 128 characters, event code 128 characters, message 16 KiB. Oversized fields are truncated and the record carries an explicit truncation flag; dropped-record count is observable.

Критические ошибки включают диагностический пакет: версия движка, OS, backend, последние события, crash context. Секреты и содержимое пользовательских файлов не добавляются автоматически.

## 9. Command and Transaction

Command имеет стабильный type ID, schema version, validate, serialize payload, prepare, serialize rollback data, execute и rollback. Transaction выполняет набор команд атомарно настолько, насколько это позволяет файловая система и backend. Native Core реализует синхронный TransactionManager: предварительно валидирует весь batch, ограничивает число команд, сериализует versioned payloads (до 1 MiB на команду), подготавливает rollback resources, фиксирует каждую фазу через append+flush и при ошибке откатывает подготовленные команды в обратном порядке. Один manager выполняет только одну транзакцию одновременно; re-entrant и конкурентный запуск отклоняется.

Journal хранит:
- transaction ID;
- список операций;
- затронутые пути/UUID;
- backup references;
- состояние Prepared/Applied/Committed/RolledBack;
- diagnostic ID;
- versioned command payload and opaque rollback data required to reconstruct a recovery operation (each bounded to 1 MiB in the initial Core implementation).

После аварии при старте выполняется recovery scan. Незавершённые транзакции не применяются повторно автоматически без проверки.

## 10. C ABI

### 10.1 Общие правила
- `extern "C"`;
- fixed-width types;
- opaque handles;
- POD structs;
- explicit buffer lengths;
- explicit ownership/release functions;
- versioned API entrypoint.

### 10.2 Ошибки
Каждый API возвращает ForgeResult. Last-error context доступен для текущего thread/session, изолирован по thread, сохраняется после успешных вызовов и читается через bounded UTF-8 buffer API. Diagnostic ID использует RFC 9562 UUIDv7 и является correlation ID, не security token. Код ошибки не зависит от локализованного текста.

### 10.3 Thread affinity and concurrency
Thread affinity and concurrency safety are separate contract dimensions. ABI functions declare affinity as `AnyThread`, `EngineThread`, `SimulationThread` or `RenderThread`, matching Native ABI Specification. Independently, each function declares its concurrency guarantee: `ThreadSafe`, `SerializedByEngine`, or `WorldLocked`. `MainThreadOnly` and `RenderThreadOnly` are not concurrency guarantees and must not be used as substitutes for affinity. No function may leave either dimension unspecified.

### 10.4 Версионирование
- ABI имеет major/minor.
- Добавление совместимого поля/функции — minor при соблюдении struct_size.
- Удаление/изменение смысла — major.
- Engine Host и Managed bridge сверяют ABI при запуске.

## 11. Ошибки и recovery

- Out-of-memory — controlled failure с диагностикой; не продолжать работу с частично изменённым состоянием.
- Device lost — renderer recovery path или controlled stop.
- Job queue overload — backpressure.
- Invalid handle — диагностируемая ошибка.
- File IO failure — операция не считается committed.

## 12. Performance and acceptance

- Core unit tests не зависят от GPU.
- ABI smoke test проверяет C11/C++ header, layout, error mapping, version query и thread-local diagnostics; initialize/version/shutdown из managed harness остаётся будущим gate после shared-library и session implementation.
- Memory tests проверяют stale handles и double release.
- Job tests проверяют cancellation, dependencies и shutdown.
- Transaction tests проверяют crash-recovery simulation.
- Benchmark фиксирует latency и throughput; пороги задаются после baseline build.
## 13. Scope

In scope: engine lifecycle, memory/allocator services, job scheduling, time/frame scheduler, event bus, logging/diagnostics, command/transaction coordination and the stable Native C ABI.

Out of scope: OS-specific implementations (Platform.Host), rendering/physics/audio backends, Editor UI, asset decoding/import, project-domain scene semantics and user gameplay logic.

## 14. Security boundary

- Native Core validates all opaque handles, generation values, buffer lengths and ABI struct_size values before dereferencing data.
- No arbitrary filesystem, network or process-launch authority is exposed by Core.
- User/project data is treated as untrusted at serialization and command boundaries.
- Diagnostics redact credentials and avoid dumping project file contents by default.
- Memory exhaustion and invalid handles produce controlled diagnostics; no partial state is published.


## 15. Initial implementation evidence

The first M2 code slice currently implements:
- Error/Result typed return primitives;
- canonical 128-bit UUID parse/format (uppercase input accepted, lowercase output); general-purpose UUID generation is not yet exposed by Core, while the ABI diagnostic subsystem generates UUIDv7 correlation IDs;
- bounded structured logger with truncation metadata;
- lifecycle manager with ordered initialization, reverse rollback, cleanup-failure reporting and stable repeated-shutdown results;
- bounded priority-aware JobSystem with task dependencies, cooperative cancellation, typed task errors, timeout-aware shutdown and completed-history pruning;
- typed Event Bus with RAII subscriptions, synchronous dispatch, critical/noncritical handler failure isolation, reentrancy rejection, bounded FIFO deferred queue and serialized concurrent drains;\n- EventBus allocation failures return typed OutOfMemory results, event names are bounded, and subscription IDs are never reused after exhaustion;\n- aligned HeapAllocator with ownership validation, fixed-capacity thread-safe ArenaAllocator with reset semantics, fixed-size PoolAllocator with ownership-checked slot reuse, and frame-lifetime FrameAllocator with begin/end/reset and pointer-reuse semantics; all maintain per-tag accounting;
- monotonic time injection through Platform.Contracts;
- C11-compatible public Native ABI header with x64 C/C++ size/alignment/offset tests, append-only ForgeResult constants and explicit Core ErrorCode mapping;
- process-independent Forge_GetApiVersion, thread-local Forge_GetLastError and Forge_GetDiagnosticId with bounded UTF-8 output, UUIDv7 correlation IDs and C/C++ thread-isolation tests; engine-session functions, shared native DLL and managed P/Invoke remain future work.

Windows CI run #431 passed 6/6 CTest targets on the M2 branch: native smoke, Core suite (JobSystem, allocators and FrameAllocator), ABI layout/error mapping, C11 header/version/diagnostics, ABI version/diagnostic/thread isolation and Platform clock. Run #291 verified EventBus concurrency hardening; runs #280 and #258 verified earlier slices. Transaction journal, crash recovery, engine-session ABI functions, shared native DLL, managed P/Invoke and full Engine Host remain future work.


### Event Bus — initial implementation contract

- Event types provide a stable EventTraits type name and non-zero schema version.
- Synchronous callbacks are serialized per EventBus. Reentrant synchronous dispatch on the same bus is rejected.
- Subscription tokens are move-only RAII handles. Reset removes the handler from future subscriber snapshots; a callback already copied into an in-flight snapshot may complete.
- Noncritical callback exceptions are logged and do not stop remaining handlers. Critical callback exceptions are logged, remaining handlers still run, and the publish/drain result reports the first critical failure.
- Deferred delivery uses a bounded FIFO queue (default capacity 1024). Drain callers are serialized so concurrently draining threads cannot reorder queued events. Queue overflow returns QueueFull.
- EventBus requires the injected Logger to outlive the bus. Cross-process event serialization and persistent event replay are not part of this initial implementation.


### Job System — initial implementation contract

- Worker count is explicit or automatically selected from hardware concurrency, bounded to 64 workers.
- Submission is rejected until all configured workers have started. The default pending-job limit is 1,024; the default completed-history limit is 4,096.
- Job names are limited to 128 characters; each task may declare at most 64 unique dependencies. Dependencies must refer to existing JobIds, so forward references and dependency cycles are rejected by construction.
- Ready work is selected by High, Normal, then Low priority; FIFO order is preserved within each priority queue.
- A dependent task is queued only after all prerequisites succeed. A failed/cancelled prerequisite cancels dependent work with DependencyFailed.
- Cancellation is cooperative for running jobs; queued and dependency-waiting jobs are cancelled immediately. Non-cancellable running tasks may cause a timed shutdown to return Timeout; shutdown may be called again after they finish.
- Task exceptions are converted to typed errors. Wait returns a terminal snapshot, Timeout, or NotFound when a completed record has expired from bounded history.
- Completed records still referenced by waiting dependencies or active waiters are retained until those references are no longer active.


### Arena Allocator — initial contract

- The arena owns one fixed-capacity backing allocation aligned to its configured maximum alignment (default 4096 bytes).
- Individual requests must have non-zero size, a known MemoryTag and a power-of-two alignment no greater than the configured maximum; invalid requests and exhaustion return typed errors without advancing the cursor.
- Allocation and reset are serialized by an internal mutex. This protects allocator metadata only: callers must ensure no thread continues using arena pointers while reset or destruction invalidates them.
- Individual deallocation is intentionally unsupported. A scope is reclaimed with reset; reset invalidates all previously returned pointers, resets the cursor and active-byte counters, and preserves lifetime allocation counts and historical peak counters.
- The used cursor includes alignment padding; active-byte statistics count requested payload bytes only.
- Arena storage is released with the same aligned allocation form used to create it.


### Pool Allocator — initial contract

- A pool owns a fixed number of equal-sized slots; its backing storage and slot metadata are allocated once during creation.
- Slot stride is rounded to a multiple of the configured maximum alignment so every slot satisfies all accepted request alignments.
- Each request must fit one slot, use a non-zero size, a known MemoryTag and a power-of-two alignment no greater than the configured maximum.
- Allocation does not grow the pool. Exhaustion returns OutOfMemory; invalid requests return InvalidArgument.
- Deallocation accepts only the exact start address of a currently allocated slot owned by this pool. Foreign, interior and repeated pointers return NotFound.
- Allocation and release are serialized. Pool metadata is preallocated, so releasing a slot does not allocate memory.
- Active-byte statistics count requested payload sizes rather than full slot strides; successful allocation counters and historical peaks are cumulative.


### Frame Allocator — initial contract

- FrameAllocator owns one fixed-capacity ArenaAllocator and requires an explicit begin_frame/end_frame lifecycle.
- Allocation is accepted only while a frame is open. Nested begin_frame, unmatched end_frame and allocation outside a frame return InvalidState.
- end_frame closes further allocation but does not invalidate pointers. The next begin_frame resets the backing arena and invalidates all pointers from the previous frame.
- Frame index starts at one on the first successful begin_frame and never wraps; reaching uint64 maximum returns ResourceExhausted.
- Individual deallocation is unsupported; frame memory is reclaimed as a whole at the next begin_frame.
- Metadata operations are synchronized. Callers must still ensure frame-boundary synchronization before using pointers that may be invalidated by the next begin_frame.
- The initial implementation is single-arena; multi-buffered GPU frames-in-flight allocation is a later optimization, not claimed here.


### Native ABI Header — layout verification

- The public ABI header is valid C11 and C++20; fixed-width integer types, C linkage and platform calling/export macros are declared in one header.
- Windows x64 tests assert pointer width, struct size/alignment, every field offset for ABI data structs, and fixed result/state constants.
- This is a compile-time layout and language-compatibility gate. The public C header now belongs to the standalone forge_abi module rather than Core; C11 and C++20 layout tests cover the ABI structs and constants.
- Windows CI run #701 passed CTest 16/16, including the ABI layout suite.


### Native ABI boundary — implemented subset

- Implemented the standalone forge_abi bridge over EngineHost. Forge_GetApiVersion remains process-independent; thread-local error/diagnostic queries are implemented.
- The caller initializes `struct_size`; undersized structures return `FORGE_BUFFER_TOO_SMALL` without mutation. Larger caller structures receive only the known ABI prefix, preserving extension bytes.
- ABI version is 1.0; the engine version is derived from the root CMake project version.
- Forge_Initialize, Forge_Shutdown and Forge_GetEngineState are implemented. Initialize creates a single root-scoped filesystem capability and starts EngineHost only after journal recovery succeeds; Shutdown stops modules and releases the host. World, scene, entity, component, frame and async-operation functions remain declarations without exported definitions.
- Windows CI run #701 passed C11/C++ ABI conformance and the EngineHost suite. The standalone forge_abi shared library is built on Windows and Linux, and the .NET 10 BuildProbe uses source-generated Cdecl P/Invoke to verify ABI version, Engine initialization, READY state, shutdown idempotency, stale-handle rejection and thread-local error retrieval. The full managed game/runtime wrapper remains future work.


### Fixed-step simulation scheduler — initial implementation contract

- `FixedStepScheduler` accepts frame deltas from a monotonic caller; it does not mix simulation time with wall clock.
- Defaults: fixed tick 1/60 s, maximum accepted frame delta 0.25 s, maximum five catch-up steps and time scale 1.0.
- `advance` returns the number of fixed steps the caller must execute, interpolation alpha in [0,1), scaled frame delta and dropped simulation time.
- Frame delta is clamped before accumulation. If the substep cap is reached, excess whole ticks are discarded while the fractional remainder is preserved; this bounds catch-up work and avoids spiral-of-death behavior.
- Pause ignores elapsed time; `single_step` emits one step only while paused. Time scale must be finite and non-negative; zero freezes accumulation.
- Invalid negative/non-finite frame deltas and overflowing scaled deltas return typed errors. Reset clears accumulator and lifetime counters while preserving pause/time-scale settings.
- Windows CI run #431 passed the fixed-step scheduler tests in the Core unit suite.


### Thread-local ABI diagnostics

- Each calling thread owns an independent last-error message and diagnostic UUID. Successful calls do not clear the latest failure context; the context remains queryable after Engine shutdown.
- `Forge_GetLastError` requires `out_required_bytes`, includes the trailing NUL in its size, permits a null buffer only for a zero-capacity size query, safely terminates undersized caller buffers and does not replace the stored error for expected size queries.
- `Forge_GetDiagnosticId` returns NOT_FOUND until that thread has an ABI failure. Diagnostic IDs use RFC 9562 UUIDv7 layout and are correlation identifiers, not security tokens.
- `Forge_GetApiVersion` failures populate the same thread-local context.
- C11 tests cover the public function calls and buffer contract; C++ tests cover UUID layout, stable repeated IDs and cross-thread isolation. Windows CI run #431 passed these tests.


### 9.1 Initial Native Core transaction contract

The first implementation provides `ICommand`, `ITransactionJournal` and `TransactionManager`. Journal records carry per-transaction sequence numbers, transaction/command UUIDs, command type and schema version, event state, diagnostic UUID, typed error code, serialized command payload and prepared rollback data. The manager flushes every phase before proceeding. Journal append failure must be atomic (no partial record is made visible); an append that succeeds but whose flush fails consumes its sequence number so later records never reuse it. If the final commit marker was appended but its flush fails, the outcome is indeterminate: the manager does not issue contradictory rollback records, exposes an indeterminate state and rejects further transactions until startup recovery resolves the journal. Earlier phase failures still trigger reverse rollback.

Execution phases are Started → CommandPrepared* → TransactionPrepared → CommandApplied* → Committed. Any prepare, apply or journal durability failure triggers reverse-order rollback of every successfully prepared command, including commands not yet applied. Command implementations must make failed prepare self-cleaning and failed execute failure-atomic. Rollback must be safe after prepare whether or not execute ran. Rollback failures are not hidden: the journal records TransactionRollbackFailed and the manager returns InternalError.

The Core transaction manager remains storage-agnostic through ITransactionJournal. Platform.Host provides FileTransactionJournal with bounded durable append and reopen/replay validation. FJNL v1 framing, CRC-32, torn-tail detection and strict per-transaction sequence validation are implemented in the Core codec. Recovery writes are staged and flushed through the journal adapter; uncertain storage failures poison the adapter and require reopen/inspection.


### 9.2 FJNL v1 binary record format

The Core codec encodes each journal entry as one independently framed record: four-byte `FJNL` magic, little-endian format version/flags/record length/sequence, fixed 16-byte network-order UUID fields, command schema/event/error metadata, bounded UTF-8 command type, opaque command payload, opaque rollback data and trailing CRC-32. The format is compiler/OS independent; it does not serialize native structs or pointers.

Command type is limited to 128 bytes and command/rollback payloads to 1 MiB each. The decoder validates framing, version, lengths, enum ranges and checksum before returning a record. A truncated final record is reported separately with the valid prefix length so a storage adapter can preserve earlier complete records; corruption in a complete record is a hard error. CRC-32 detects accidental damage and is not an authenticity or tamper-resistance mechanism.


### 9.3 Startup recovery planning

Core can analyze decoded journal entries into a side-effect-free `RecoveryTransaction` plan. It validates per-transaction sequence continuity, command identity/version matching, legal phase ordering and terminal markers. It classifies transactions as Committed, RolledBack, RequiresRollback or RequiresInspection and preserves command payloads, rollback data and applied/rollback state. An indeterminate commit is resolved from the durable journal: a valid commit marker is Committed; its absence leaves an unfinished transaction requiring rollback.

RecoveryCommandRegistry and RecoveryExecutor now resolve versioned factories, restore every required rollback context before side effects, then unwind eligible commands in reverse preparation order. The executor preflights the whole journal, resumes partial rollback phases, skips already durable rollback records and writes each recovery transition durably. Missing factories or restore failures leave the journal untouched for retry; actual rollback failures are recorded and force RequiresInspection. Rollback records without durable prepare data are retained as incomplete identities and are never auto-replayed. Application-specific recovery factories and backup resolution remain pending.
