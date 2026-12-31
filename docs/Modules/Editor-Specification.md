# Editor Module Specification

**Версия:** Draft 0.1.0  
**Статус:** Module passport baseline — API and UI behavior review pending  
**Модуль:** `forge.editor`  
**Process role:** `editor`  
**Связанные документы:** TDD 1.2, UX Specification, Architecture Specification, Module System Specification, Module API Contract Matrix, IPC Protocol Specification, Security Specification, Build Specification.

## 1. Назначение

Editor — отдельное desktop-приложение на Avalonia, предоставляющее единое рабочее пространство для создания, редактирования, проверки, запуска и сборки игр. Editor не является Engine Host и не содержит runtime state игровых миров.

## 2. Ответственность и границы

Editor owns:
- project/workspace session and editor preferences;
- dockable panels, workspaces, inspectors, command palette and editor navigation;
- editor selection, viewport presentation state and tool interaction state;
- editor-side command routing, undo/redo presentation and preview/apply UX;
- Build Supervisor trust boundary and issuance of scoped ProcessGrantId;
- user-facing diagnostics, progress, cancellation and recovery workflows.

Editor does not own:
- authoritative runtime world/entity/component state (Engine Host owns it);
- asset import implementation or runtime resource handles;
- AI provider credentials/session internals;
- plugin process memory;
- build worker process state or final artifact provenance;
- authoritative project mutation outside documented commands/transactions.

## 3. Process and technology boundary

- Runs as a standalone Editor process using Avalonia UI.
- Engine Host, Build Worker, Asset Worker, AI Worker and Plugin Host are separate process roles.
- Editor communicates with those processes through versioned IPC contracts.
- Editor may host trusted first-party editor services in-process only when they are registered as modules with the same `process_role: editor`.
- Project Intelligence is a separate logical module hosted in the same `editor` process role and declared as an `in_process` dependency of Editor.
- Editor UI must not link to private Engine Host implementation or backend SDK internals.

## 4. Dependencies and external contracts

Registry dependencies are explicit: Project Intelligence is an in-process module in the `editor` process role; Engine Host, AI Worker, Build Worker and Plugin Host are separate process roles reached over IPC. The Editor shell does not link to private Engine Host implementation. External contracts:
- Editor SDK for panel, command, menu, inspector and workspace extensions;
- IPC Protocol for Engine Host, Build Worker, AI Worker and Plugin Host sessions;
- Project Services for project metadata, asset index and transactional operations;
- Build Supervisor contract for trusted ProcessGrantId issuance.

Any future in-process dependency must be added to the registry and pass process-role validation. Editor must not introduce direct references to Engine Host implementation assemblies.

## 5. Public logical API surface

Proposed logical interfaces (not frozen source declarations):
- `IEditorApplication`: initialize, restore workspace, open/close project, shutdown;
- `IWorkspaceService`: create, activate, persist and reset workspace layouts;
- `IEditorExtensionRegistry`: register panels, menus, commands, inspectors and asset actions;
- `IEditorCommandService`: execute, undo, redo, preview and report command state;
- `IInspectorContext`: expose selected object/resource through permission-scoped DTOs;
- `IViewportService`: attach/detach preview surfaces and route resize/focus/input state;
- `IBuildSupervisor`: validate toolchain/artifact provenance and issue/revoke scoped process grants;
- `IDiagnosticsPresentation`: group, filter, navigate and resolve user-facing diagnostics.

Cross-process APIs use IPC DTOs; native pointers, UI controls and process handles never cross process boundaries.

## 6. Lifecycle

Editor lifecycle:
1. Starting — load settings, initialize logging and diagnostics.
2. Recovering — detect interrupted sessions and restore safe workspace state.
3. Ready — accept project/workspace commands.
4. OpeningProject — validate project manifest, permissions and required services.
5. ProjectReady — enable project-dependent panels and commands.
6. ClosingProject — cancel or finish operations, flush editor-owned state and detach remote sessions.
7. ShuttingDown — persist settings, revoke grants, stop child sessions and release UI resources.
8. Stopped — process exits.

A failed project open must leave Editor usable in a project-less state. A failed workspace restore falls back to a safe default layout and preserves the damaged workspace file for diagnostics.

## 7. State ownership and persistence

- Workspace layout and editor preferences are editor-owned and versioned.
- Project source data remains user-owned; Editor mutations go through commands and transaction APIs.
- Selection and viewport state are ephemeral unless explicitly saved as editor metadata.
- Build grants are short-lived, opaque, scoped to authenticated worker sessions and never persisted in project files.
- Session recovery uses a journal; recovery must not silently overwrite project files.
- User-facing undo history is distinct from runtime simulation history.

## 8. Error and recovery model

Stable error categories:
- `editor.invalid_state`;
- `editor.project_invalid`;
- `editor.project_access_denied`;
- `editor.workspace_corrupt`;
- `editor.extension_registration_failed`;
- `editor.command_failed`;
- `editor.remote_unavailable`;
- `editor.operation_cancelled`;
- `editor.resource_exhausted`;
- `editor.internal_error`.

Every surfaced failure includes a diagnostic ID, operation context, retryability and a safe recovery action when available. User-facing text is localized; program logic branches on stable codes. Remote process disconnects do not imply that a non-idempotent operation was rolled back; Editor queries operation state before offering retry.

## 9. Commands, transactions and user confirmation

- Mutating editor actions are represented as commands with validation, preview where appropriate, apply, undo and diagnostics.
- Multi-module changes use transactions with staging, commit and rollback.
- Deletion, dependency changes, external file access and system-level actions require explicit confirmation unless the user has configured a narrow pre-authorization.
- AI proposals enter the same command/transaction pipeline; AI does not bypass Editor permissions.
- Undo is not promised for operations whose external side effects cannot be reversed; those operations must state this before execution.

## 10. Asynchronous operations and responsiveness

- Import, analysis, build, AI and remote scene operations are asynchronous.
- Long-running operations expose operation ID, phase, progress, cancellation support and final diagnostics.
- UI rendering and input handling must not block while waiting for IPC or disk operations.
- Requests have deadlines and bounded concurrency; progress events may be coalesced.
- Cancellation is cooperative and final state is always reported.

## 11. Security and trust

- Editor is the user-facing trust authority for confirmations and Build Supervisor grants.
- ProcessGrantId is issued only after toolchain manifest or current-job artifact verification; Editor UI input or AI output cannot directly mint a grant.
- Plugin code remains out-of-process and receives only host-authorized capabilities.
- Secrets are stored using OS secure storage; they are excluded from logs, diagnostics and project files.
- External file access is scoped and auditable.
- The UI displays the actual platform sandbox guarantee and does not claim stronger isolation than the OS enforces.

## 12. Performance and diagnostics

Track startup time, project-open time, workspace-restore time, panel activation, inspector refresh, asset search latency, viewport frame time, IPC queue depth, UI thread stalls, memory use and background task count. Large project scans and indexing run incrementally. Diagnostics must identify the affected project/resource and offer a navigation action without exposing secret values.

## 13. Testing requirements

- application lifecycle and repeated open/close tests;
- workspace save/restore and corrupt-layout recovery;
- command undo/redo and transaction rollback;
- project open failure without application crash;
- IPC disconnect, timeout, cancellation and retry-state tests;
- plugin registration and permission denial;
- Build Supervisor grant scope, expiry and revocation tests;
- keyboard-only and screen-reader workflows;
- UI responsiveness during import, analysis, build and AI workloads;
- startup, project-open and large-project performance regression tests.

## 14. Acceptance criteria

Editor module is ready only when:
1. a new user can create/open a project and reach a working scene viewport;
2. project-less recovery remains available after invalid project/workspace input;
3. editor-owned state persists without overwriting user project data;
4. commands and transactions provide observable preview/undo/rollback semantics;
5. Engine Host and workers are accessed only through documented contracts;
6. Build Supervisor grants are scoped, revocable and verified;
7. critical workflows are keyboard accessible;
8. asynchronous work does not freeze the UI;
9. required tests pass and known limitations are recorded.

## 15. Open decisions and validation

- Exact viewport surface embedding is a technical spike and must not be assumed from Avalonia support alone.
- Exact public Editor SDK signatures and serialization DTOs are frozen only after the TDD approval gate.
- OS-level sandbox and process-tree guarantees require per-platform verification.
- Workspace schema versioning and migration fixtures must be added before the first stable editor release.

### Лаборатория маятника и пружины

В экспериментальной Box2D-сборке создайте проект из этого шаблона. F5 запускает два независимых груза: белая линия F8 — жёсткое расстояние, фиолетовая — пружина. Указаны текущая/заданная длины (в единицах сцены, первые четыре соединения). WASD или стрелками толкайте грузы; F6 выполняет шаг. B разрывает пружину, R создаёт её заново через визуальный граф. В инспекторе груза можно изменить опору, якоря и параметры соединения. Исходный пример не изменяется.

### Начальные параметры движения динамического тела

Инспектор динамического коллайдера сохраняет начальные скорости X/Y в мировых единицах в секунду (Y вниз), начальное вращение в градусах/с и два коэффициента демпфирования 0–100. Допустимые скорости ±10000; при блокировке вращения начальная угловая скорость равна нулю. Компонент схемы 15 хранит все пять полей при ненулевых настройках, прежняя схема 8 по-прежнему означает нулевые начальные скорости и демпфирование. При создании тела F5/Game.exe преобразуют скорости в SI (50 ед/м, градусы в радианы); движение контролируемого игрока может заменить начальную скорость при обработке управления. Пресеты материалов не изменяют движение.

### Лаборатория движения и векторы F8

В Box2D-сборке создайте «Лаборатория движения». Два тела имеют одинаковую начальную скорость 80 ед/с и вращение 60°/с; нижнее затухает (коэффициенты 3). R задаёт одинаковую линейную скорость, X её обнуляет, I прикладывает одинаковый импульс; робот отделён маской слоёв. Настройки и граф редактируются в копии проекта. F8 в 2D preview считывает до 128 динамических тел по native API, отображает голубые направленные векторы (экранная длина ограничена для читаемости) и фактическую скорость первых 4 тел в м/с; на паузе чтение не делает шаг. Без Box2D векторов нет.

### Локальная история редактирования 3D

Модальное окно 3D хранит до 64 снимков черновика для Undo/Redo. Последовательный ввод в одном поле объединяется, жест перемещения в мировой плоскости считается единственной операцией. Создание, дублирование, удаление, камера и освещение тоже обратимы; UUID, порядок и выбор восстанавливаются. Новый ввод сбрасывает redo. Если поле содержит отклонённое неполное значение, первое Undo возвращает последнюю допустимую форму, не отменяя предшествующее действие. Кнопки доступны независимо от фокуса; Ctrl+Z/Y вне текстовых полей используют историю черновика. Навигация камеры обзора и фильтр поиска не входят в историю. Импорт OBJ при отмене экземпляра не удаляет файл ресурса; Apply передаёт один атомарный снимок главному редактору, Cancel не меняет сцену.

### Библиотека существующих 3D-моделей

В модальном 3D-редакторе кнопка «Библиотека OBJ…» показывает до 128 прямых переносимых имён из Assets/Meshes без чтения вложенных каталогов и перенаправлений. Каталог ограничен 512 записями, неоднозначные по регистру имена отклоняются. Поиск по имени; выбранный файл проверяется и отображается в отдельном 3D-виде с числом треугольников. Повреждённая или удалённая модель не вставляется. При добавлении байты проверяются повторно и создаётся новый UUID экземпляра с прежним путём; общий лимит сцены остаётся 8192 треугольников. Undo/redo работает только с экземпляром, не удаляет или копирует исходный файл.

### Аудит 3D-моделей OBJ

Файл → «Проверка моделей OBJ…» читает исходные ссылки всех живых сцен, включая несохранённый черновик текущей сцены и выключенные объекты, и ограниченный прямой каталог Assets/Meshes. Отдельно отображает существующие модели с числом треугольников, отсутствующие/повреждённые/небезопасные ресурсы или неоднозначный регистр пути, а также файлы без известных ссылок. Список можно фильтровать и искать по пути; подробности содержат файл сцены, название объекта и UUID. Лимиты каталога и парсинга остаются прежними; если каталог недоступен или превышает лимит, отчёт не выдаётся как полный. Архивные сцены исключены. Ни один файл не изменяется и не удаляется.

### Замена геометрии выбранного объекта OBJ

Выбранный объект OBJ показывает путь ресурса и кнопку «Заменить модель OBJ…». Библиотека предварительно выбирает текущий ресурс; повреждённый или текущий ресурс недоступен для замены. Новый OBJ повторно валидируется и проверяется общий бюджет треугольников до записи в черновик. Меняется только AssetPath; UUID, имя, трансформации, цвет, физическое тело и графовые ссылки остаются неизменными. Undo/Redo восстанавливают геометрию, не затрагивая файлы. Cancel не изменяет сцену.

### UI 2.0 — выбор HUD, шаблоны, аудит и граф

UI 2.0 «Студия», каталоги HUD, шаблонов и проверка ресурсов: поиск, регулируемые панели, читаемые карточки с точными исходниками, счётчиками и предпросмотром. Для готового HUD видна реальная раскладка девятисегментной рамки; неприменимый цвет скрыт. Проверка ресурсов остаётся только чтением. В графе постоянно доступна кнопка «Выбор» для читаемого масштаба выбранных узлов. Переключатели воспроизведения анимации расположены отдельными строками без соприкосновения подписей. Канонический Windows PR запускает дополнительные целевые оконные сценарии по точному списку изменённых путей; при недостоверном списке или общей правке запускаются все. Полный профиль main, ручные и уникальные проверки платформ сохранены.

### UI 2.0 — полотна коллизий, частиц и каталог света

UI 2.0 «Студия», коллизии, частицы и свет: маска редактируется на большом полотне с группами инструментов, генерации, обработки и истории, виден точный счётчик заполненных клеток. В частицах крупный живой предпросмотр, отдельные группы излучения, движения и внешнего вида. F11 скрывает и возвращает точную ширину инспектора без изменения данных, не прерывая активную кисть маски. Каталог света показывает точный эффект с поиском по имени и идентификатору, область применения и предпросмотр существующей карты освещения. Редактор связи показывает фактические центры тел, точки крепления и текущую/заданную длину без запуска физики. Входящие связи используют каталог с точным UUID и явным подтверждением перехода. Отмена не меняет сцену; прежние форматы, обработка, лимиты и симуляция сохранены.

### UI 2.0 — навигация по объектам, источникам и ключам

UI 2.0 «Студия», навигация по объектам, источникам и ключам: поиск объекта показывает точный путь, UUID, состояние и исходное изображение выбранного объекта (начальный кадр и действительная область атласа). Результаты не меняют сцену и не загружают все изображения сразу. Выбор источника показывает точную роль, путь и доступность; каталог ключей показывает число сцен, выбранный ключ, точные места чтения и записи, регулируемый инспектор и явный переход. Отмена, прежние ограничения и защита устаревших результатов сохранены.
