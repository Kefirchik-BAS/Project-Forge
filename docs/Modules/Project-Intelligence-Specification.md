# Project Intelligence Specification

**Статус:** Draft 1.0

## 1. Цель

Project Intelligence автоматически анализирует качество, структуру и целостность проекта, предлагает улучшения и безопасно применяет согласованные исправления.

## 2. Subsystems

- Code Analyzer;
- Visual Graph Analyzer;
- Architecture Analyzer;
- Dependency Analyzer;
- Asset Analyzer;
- Naming/Structure Analyzer;
- Duplicate Detector;
- Documentation Analyzer;
- Performance Hint Engine;
- Diagnostics Store;
- Suggestion Engine;
- Change Planner;
- Transaction/Undo integration.

## 3. Diagnostics model

Каждая диагностика:
- diagnosticId;
- ruleId;
- severity (Info/Hint/Warning/Error/Critical);
- category;
- message and explanation;
- file/resource/entity location;
- source span if applicable;
- confidence;
- suggested fixes;
- suppression state;
- engine/tool version.

## 4. Code analysis

Roslyn analyzers/code fixes — базовый механизм C# анализа. Проверки:
- compiler errors/warnings;
- unused symbols;
- naming;
- complexity;
- duplicated code;
- invalid SDK/API use;
- dependency cycles;
- missing tests/docs;
- risky allocations or blocking calls where detectable.

Анализатор не должен автоматически менять публичную семантику кода.

## 5. Graph analysis

Проверки:
- missing required input;
- type mismatch;
- invalid references;
- unreachable nodes;
- unsafe cycles;
- missing event handlers;
- unsupported node version;
- serialization issues.

## 6. Structure and dependency analysis

- orphan files;
- duplicate assets;
- oversized modules;
- circular dependencies;
- invalid folder placement;
- inconsistent naming;
- unused dependencies;
- dependency license metadata missing.

## 7. Modes

### Analyze
Read-only. Создаёт diagnostics и project health summary.

### Preview
Готовит Change Plan:
- files to create/update/move/delete;
- before/after diff;
- dependencies affected;
- risk level;
- backup plan;
- validation plan.

### Apply
Требует transaction. После применения запускаются validators и tests. При ошибке — rollback.

## 8. Automation policy

Автоматически допустимы:
- отчёт;
- подсказки;
- форматирование в preview;
- безопасные локальные исправления по явной настройке.

Требуют подтверждения:
- перемещение файлов;
- изменение публичного API;
- добавление/удаление зависимостей;
- массовые изменения;
- удаление;
- изменение build configuration.

## 9. Performance

- incremental analysis;
- background execution;
- cancellation;
- debouncing editor changes;
- bounded CPU/memory;
- cache by content hash;
- no UI blocking.

## 10. Acceptance

- анализирует sample C# project;
- выявляет намеренно внесённую ошибку;
- показывает location и explanation;
- preview показывает полный diff;
- apply creates transaction;
- failed validation triggers rollback;
- incremental scan не переанализирует неизменённые файлы без причины;
- suppressions сохраняются и версионируются.

## 11. Analyzer lifecycle

Analyzer discovery and rule registration happen before a scan. A scan captures an immutable project snapshot/version, runs incremental analyzers, stores diagnostics and releases snapshot resources. Apply plans are created separately and become stale if the project version changes. Apply always revalidates preconditions inside a transaction before modifying files. Analyzer crash or timeout is isolated and reported; it cannot leave a partial project mutation.

Acceptance extension: stale-snapshot detection, cancellation, analyzer timeout, rule-set version changes and rollback after apply failure.


## 12. Dependencies and ownership

Project Intelligence runs in the Editor process role. It depends on Core for command/transaction abstractions, diagnostics and cancellation primitives; Roslyn is an approved external analysis dependency. Editor hosts the user-facing panels and command presentation, while Project Intelligence owns analyzer registration, immutable analysis snapshots, diagnostics, suggestion plans and stale-plan state. Project source files remain user-owned and can be changed only through an approved transaction. Project Intelligence does not own Engine Host runtime state or AI provider sessions.

## 13. Error and recovery model

Stable diagnostic categories:
- `project_intelligence.snapshot_stale` — project changed after analysis/preview;
- `project_intelligence.analyzer_failed` — analyzer returned an unexpected failure;
- `project_intelligence.analyzer_timeout` — analyzer exceeded its execution budget;
- `project_intelligence.rule_invalid` — rule metadata or configuration is invalid;
- `project_intelligence.plan_invalid` — proposed change plan failed validation;
- `project_intelligence.precondition_failed` — apply preconditions no longer hold;
- `project_intelligence.transaction_failed` — transactional apply failed;
- `project_intelligence.rollback_failed` — rollback could not fully restore the previous state;
- `project_intelligence.unsupported_language` — no analyzer is available for the requested language;
- `project_intelligence.resource_exhausted` — bounded analysis capacity was reached.

Every failure includes a diagnostic ID, rule/analyzer ID, project snapshot version, affected resources, retryability and recovery guidance. Analyzer failures are isolated and do not mutate the project. Apply rechecks snapshot/version and all preconditions inside the transaction. If rollback itself fails, the module preserves the transaction journal and backup references and raises a Critical diagnostic; it must never claim that rollback succeeded without verification.


## 14. Security boundary

- Project source files, scripts, manifests and imported metadata are untrusted input to analyzers.
- Analyze and Preview modes are read-only; Apply is performed only through the Editor Tool Broker and transaction/journal services.
- Analyzer workers receive only the scoped project snapshot and declared file roots; no arbitrary process, network or external filesystem access is implied.
- Diagnostics and plans redact secrets and do not embed unrestricted source dumps by default.
- Analyzer plugins/rules are subject to the same origin, signature, capability and resource-quota policy as other extensions.

## 15. PI-01/02 — локальная диагностика редактора

Первый практический адаптер Analyze доступен через Файл → Сводка и диагностика проекта. На фоне, с возможностью отмены закрытием окна, получает сохранённые прямые сцены (до 256, до 4096 записей каталога, 16 МиБ суммарного JSON) и снимок активной сцены с правками. Показывает количество объектов, активных объектов, компонентов, элементов HUD и узлов. Отдельные повреждённые сцены не блокируют остальные строки; ссылки на отсутствующие сцены, спрайты/кадры, HUD, графы и WAV проверяются с устойчивыми кодами и относительными расположениями. До 16 МиБ графов, 100000 ссылок на спрайты, 500 показанных замечаний; превышение лимита отмечается явно. Не декодирует изображения, не играет звук, только проверяет заголовки WAV. Не читает произвольные C# файлы, не исполняет скрипты, не меняет проект и не передаёт данные. Отчёт можно выделить и скопировать вручную. Это не атомарный снимок внешнего диска: повторите анализ после изменения файлов. Roslyn, непрерывное индексирование, suppressions, транзакции и AI Tool Broker остаются следующими этапами.

PI-02 дополнительно проверяет прямой каталог Prefabs (до 4096 записей, 1 МиБ на файл, 16 МиБ суммарно), уникальность UUID и ссылки шаблонов. Прямые имена Scripts/Logic проверяются на канонический UUID владельца без чтения неизвестных графов (до 4096 записей). Не найденный владелец не означает, что граф можно удалить: сцена может быть повреждена или временно недоступна.

### UX-INSPECT-02 — переходы из диагностики между сценами

Отчёт **Файл → Сводка и диагностика проекта** (в том числе из проверки перед экспортом) проверяет все известные сцены, а не только открытую. Теперь замечания из других сохранённых сцен получают переходы:

- отсутствующий спрайт или неверная область спрайта → конкретный объект по UUID в его сцене;
- отсутствующее изображение HUD → конкретный элемент HUD по UUID; общая ошибка привязок → редактор HUD сцены;
- диагностированный поддерживаемый узел визуального графа → конкретный узел с выделением и прокруткой;
- общая проблема TileMap/графа/ссылки WAV без точного элемента → сохранённая сцена-владелец (не обещаем открытие отсутствующего файла или неподдерживаемого графа).

В выборе цели явно указано имя файла сцены; одинаковые имена и даже одинаковые UUID объектов в разных сценах остаются разными целями. Поиск включает имя файла сцены, в том числе для графов, чьи файлы названы UUID. Некорректные или неоднозначные UUID сцен не получают перехода.

Для открытой сцены сохраняется прежняя навигация в точном снимке редактора, в том числе при несохранённых изменениях (граф открывается в текущем несохранённом снимке без записи; сохранение — отдельное действие). **Переход в другую сцену не сохраняет и не отбрасывает черновик**: если текущая сцена изменена, цель видна, но действие заблокировано с подсказкой. Пользователь сам разрешает черновик вне отчёта, а затем повторяет проверку. При чистой сцене производится обычное явное переключение; история отмены текущей сцены сбрасывается, как при обычном открытии другой сцены. Предпросмотр восстановления портала остаётся только для открытой сцены.

Для другой сцены запоминаются точное имя файла, UUID и SHA-256 прочитанных при проверке байтов, а для узла графа — также точный SHA-256 его источника и UUID узла. Перед сменой сцены редактор сверяет ревизию манифеста проекта, повторно читает сцены через ограниченный валидатор (до 16 МиБ на документ), сравнивает UUID/ревизию, при переходе к узлу проверяет граф **до переключения** и повторно при открытии редактора графа. Изменившийся или недоступный источник отменяет переход; исходная сцена и выбор остаются открыты. Это не межпроцессная транзакция: при дальнейших внешних изменениях повторите диагностику.

Отчёт и переходы сами не изменяют файлы, не запускают игру/код и не исправляют находки. Открытые после перехода обычные редакторы HUD/графа позволяют внести изменения только отдельными штатными действиями автора.

**English:** Project inspection findings now navigate across clean saved scenes to exact entities, HUD images, supported graph nodes, or the owning scene for broader findings. Scene filenames and UUIDs disambiguate identical names/IDs, with the inspected exact source revision rechecked before switching. Cross-scene navigation is disabled while the current scene is dirty; no automatic Save/Discard or fix occurs. A normal explicit clean scene switch resets the previous scene's history. A changed project, destination scene or graph source rejects stale navigation, and unsupported graph files are never opened as graph drafts.
