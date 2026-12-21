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
