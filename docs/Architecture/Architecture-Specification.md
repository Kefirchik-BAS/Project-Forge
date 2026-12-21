# Architecture Specification

**Статус:** Draft 1.0 — производная спецификация TDD 1.2  
**Область:** процессы, границы модулей, взаимодействие, отказоустойчивость.

## 1. Архитектурные инварианты

1. Editor не владеет runtime World и не вызывает backend API напрямую.
2. Engine Host — единственный владелец активного игрового World.
3. Сторонний плагин не загружается в процесс Editor или Engine Host.
4. Все межпроцессные контракты версионируются.
5. Все изменения проекта выполняются через команды; пакетные изменения — через транзакции.
6. Все ресурсы имеют стабильные UUID; путь — только местоположение.
7. Модули зависят от абстракций Forge, а не от конкретных сторонних backend.
8. Ошибки внешнего процесса не должны приводить к потере уже сохранённого проекта.

## 2. Процессы и обязанности

### 2.1 Forge Editor
Содержит Avalonia UI, workspace manager, project model, scene/asset/animation/logic editors, Project Intelligence UI, AI Studio UI, IPC client and the trusted Build Supervisor that issues job-scoped ProcessGrantId.

Не содержит:
- игровых world objects;
- загруженных сторонних runtime plugins;
- native renderer backend;
- игровых C# сборок пользователя.

### 2.2 Forge Engine Host
Содержит Native Core, ECS, renderer, physics, audio, resource runtime и CLR hosting bridge. Запускается как отдельный процесс, управляемый Editor или самостоятельно для standalone игры.

Режимы:
- EditorPreview;
- GameDevelopment;
- GameRelease;
- Headless.

### 2.3 Forge Plugin Host
Запускает один плагин либо небольшую группу плагинов с одинаковым уровнем доверия. В первом релизе предпочтителен отдельный процесс на плагин для уменьшения blast radius.

### 2.4 Forge Build Worker
Выполняет configure/build/test/package orchestration. Asset import/cook выполняет отдельный Asset Worker по IPC. Может запускаться как дочерний процесс с отдельными логами и cancellation. Получает ProcessGrantId от Editor-side Build Supervisor по authenticated IPC, включая отдельный grant для verified Engine Host executable при headless validation. Использует Platform.Host IProcessService: toolchain binaries запускаются по verified manifest grants, test/sample artifacts — по job-scoped hash-bound grants; shell и произвольный запуск процессов запрещены. Сборка не должна зависеть от открытого окна редактора.

### 2.5 Forge AI Worker
Содержит agent orchestration и provider adapters для локальных/облачных моделей. Получает минимальный разрешённый контекст и отправляет typed tool requests в Editor-side Project Intelligence/Tool Broker по IPC. Не имеет прямого доступа к проектной файловой системе и не владеет permission/transaction authority.

### 2.6 Forge Asset Worker
Выполняет импорт и обработку исходных assets в отдельном ограниченном процессе. Engine Host диспетчеризует jobs, полученные от Editor; Worker читает данные через scoped Platform.Host filesystem capability или session-scoped transfer IDs; готовые outputs регистрирует в Resource Manager через IPC. Не принимает произвольные пути от удалённого peer.

### 2.7 Logical process roles

Registry uses `process_role` in addition to the broad `execution_boundary`, because several independent workers share the broad `worker_process` category.

- `engine_host`: Engine Host composition root plus runtime services (Resources, Scene, Renderer, Physics, Animation, Audio, Input, In-Game UI, Scripting, Visual Logic).
- `editor`: Editor and Project Intelligence.
- `build_worker`: build/test/package orchestration.
- `asset_worker`: import/convert/validate/cook.
- `ai_worker`: model routing and agent orchestration.
- `plugin_host`: isolated plugin process instances.
- `null`: reusable libraries without a fixed process owner (Platform.Contracts, Core, Platform.Host, Serialization, ECS).

A module dependency is `in_process` only when the provider is a reusable library or both modules share the same non-null process role. Different non-null roles require IPC. Build Worker and Asset Worker are separate processes; the shared broad `worker_process` label must never be treated as proof that they share memory.

## 3. Модульная карта

- Core: lifecycle, memory, jobs, events, time, diagnostics, commands, transactions.
- Platform: window, input, filesystem, clipboard, dialogs, process.
- ECS: world, entity, component, system, query, command buffer.
- Renderer: device, resource, render graph, 2D/3D pipelines, shader/material.
- Physics: world2D, world3D, collision, query, joints.
- Animation: clips, state machine, blend, skeleton, events.
- Audio: device, mixer, source, listener, streaming.
- Resources: runtime asset identity, handles, loading, streaming, cache and UUID registry.
- Asset Pipeline: importers, validation, conversion, optimization, metadata and reimport.
- Scene: hierarchy, prefab, serialization, references.
- Scripting: CLR host, C# SDK, assembly lifecycle.
- Engine Host: process composition root, module activation, runtime modes, IPC sessions and crash recovery.
- Editor: workspaces, inspectors, scene view, asset browser, tools.
- Intelligence: analyzers, diagnostics, planners, quick fixes.
- AI: providers, router, context, agents, tools, policy.
- Plugins: manifests, host, SDK, package manager.
- Build: toolchain, profiles, packaging, export; Build Worker depends on Platform.Host for scoped process execution/filesystem and on Asset Pipeline via IPC for asset cooking.

## 4. Зависимости модулей

Правило направленности:
- Core зависит только от Core abstractions и Platform.Contracts; он не зависит от Platform.Host, Renderer, Physics, Editor, AI или Plugins.
- Platform.Host реализует Platform.Contracts и зависит от Core diagnostics/jobs plus OS APIs; Platform.Contracts не зависит от Core.
- ECS зависит от Core и Serialization contracts.
- Renderer/Physics/Audio зависят от Core и Platform.Contracts, но не друг от друга.
- Scene/Resources используют Core/ECS/Serialization contracts.
- Asset Worker использует scoped Platform.Host filesystem and transfer services, а Resource Manager — только через IPC; Resource Management не зависит от Asset Pipeline.
- Build Worker вызывает Asset Worker для asset cooking по IPC; он не линкуется с importer internals.
- AI Worker вызывает Editor-side Project Intelligence/Tool Broker через IPC; permission checks and transaction authority остаются на host side.
- Managed SDK обращается к Native API bridge, но не к backend library.
- Editor общается с Engine Host через IPC и project services; Project Intelligence размещается in-process в Editor role, а AI/Build/Plugin Host доступны по отдельным IPC contracts.
- Build Worker запускает/контролирует headless Engine Host build-service session по IPC; Engine Host диспетчеризует Asset Worker jobs по IPC.
- Project Intelligence uses Core command/transaction abstractions in-process; Editor hosts its UI, while AI Worker submits proposals to it over IPC.
- AI and Project Intelligence invoke mutations only through command/tool interfaces.
- Plugins интегрируются через SDK и IPC.

Циклические зависимости между модулями запрещены. Исключения допускаются только через event/interface boundary и оформляются ADR.

## 5. IPC contract

### 5.1 Транспорт
Windows Named Pipes; Unix Domain Sockets на Linux/macOS. Transport adapter предоставляет одинаковые семантики.

### 5.2 Framing
Каждое сообщение передаётся как:
- 4-byte unsigned length prefix (network byte order);
- UTF-8 JSON envelope указанной длины.

Максимальный размер control message в первой версии: 8 MiB. Большие данные передаются через broker-managed staging transfer: одноразовый opaque transfer_id, declared size и SHA-256. Произвольные пути не передаются. Получатель забирает payload через transfer API; временный объект имеет TTL и удаляется после подтверждения или истечения срока. Shared memory не входит в первый протокол. Лимит является конфигурационным, но не может быть снят без явного policy.

### 5.3 Envelope
Обязательные поля (snake_case, согласовано с TDD):
- protocol_version: string;
- message_id: UUID;
- correlation_id: UUID или null;
- sender_id: string;
- message_type: string;
- payload: object;
- sequence: decimal string with uint64 range (JSON numeric precision is insufficient for the full unsigned range).

Опционально:
- deadline_utc;
- cancellation_id;
- trace_id.

### 5.4 Ошибки
Стабильные категории:
- InvalidMessage;
- UnsupportedProtocol;
- Unauthorized;
- NotFound;
- Conflict;
- ValidationFailed;
- Timeout;
- Cancelled;
- ResourceExhausted;
- BackendFailure;
- InternalError.

Сообщение об ошибке содержит machine-readable code, human-readable message, optional diagnostics ID и retryable flag. Stack trace не отправляется в обычный UI без режима диагностики.

### 5.5 Надёжность
- request имеет timeout;
- длинные операции возвращают operation ID и события прогресса;
- cancellation идемпотентен;
- очередь ограничена;
- при backpressure отправитель получает ResourceExhausted/Busy;
- порядок гарантируется только в пределах одного канала/sequence;
- повторный запрос с тем же messageId не должен повторно применять destructive operation.

## 6. Viewport integration

Windows first:
- Engine Host создаёт renderer window;
- Editor предоставляет native host handle;
- Platform adapter выполняет child-window attachment;
- resize, DPI, focus и input routing проходят через единый viewport contract.

Ограничения:
- native window embedding является platform-specific;
- при потере embedding Engine Host должен открыть отдельное preview window;
- Linux/macOS не считаются поддержанными до отдельного E2E теста;
- никакая логика сцены не должна зависеть от конкретного HWND.

Для будущих платформ рассматривается shared texture transport, но он не является обязательной частью первого вертикального среза.

## 7. Запуск и завершение Engine Host

Запуск:
1. Проверить executable/runtime version.
2. Создать IPC endpoint с непредсказуемым локальным именем и ACL.
3. Запустить процесс с ограниченными аргументами.
4. Выполнить handshake и protocol negotiation.
5. Передать project descriptor и launch mode после успешного handshake.
6. Получить ready event только после полной инициализации renderer/runtime.

Завершение:
1. Stop request.
2. Остановка simulation.
3. Flush журналов/сохранённых данных.
4. Освобождение world/resources.
5. Shutdown acknowledgement.
6. Закрытие IPC и процесса.

При timeout Editor предлагает принудительное завершение и сохраняет crash diagnostics.

## 8. Состояния Engine Host

Stopped → Starting → Initializing → Ready → Running/Paused → Stopping → Stopped.

Любой этап может перейти в Failed. Повторный запуск требует нового session ID. Editor не считает Engine Host Ready по факту наличия процесса.

## 9. Критерии приёмки

- Editor запускает и останавливает Engine Host.
- Несовпадающая версия IPC корректно отклоняется с диагностикой.
- Потеря IPC не повреждает проектные файлы.
- Timeout и cancellation завершают ожидающие операции.
- Падение Plugin Host не завершает Editor.
- Повторная команда с одинаковым message ID не дублирует транзакцию.
- Viewport resize/focus/input работают в Windows E2E тесте.
- Headless Engine Host запускается без UI.
