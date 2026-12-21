# Module System Specification

**Версия:** Draft 1.0  
**Статус:** Architecture baseline — review required

## 1. Назначение

Модульная система должна позволять развивать, тестировать, заменять и отключать подсистемы без превращения проекта в набор взаимозависимых компонентов. Модуль — единица архитектурной ответственности и контрактов. Он не обязательно является отдельной DLL или процессом.

В Forge различаются четыре уровня:

1. Subsystem — крупная область продукта: Engine, Editor, AI Studio, Asset Pipeline.
2. Module — конкретная ответственность с публичным контрактом: Renderer, Physics, Audio, Input, Scene, Asset Database.
3. Package/Assembly — физическая единица сборки C++ или .NET; может содержать один или несколько тесно связанных модулей.
4. Plugin — стороннее/дополнительное расширение, устанавливаемое отдельно и выполняемое в изолированном процессе по Plugin SDK.

Не следует превращать каждый класс или файл в отдельный модуль. Граница проводится по ответственности, владению данными, жизненному циклу и стабильности API.

## 2. Архитектурные правила

- Зависимости направлены от верхнего уровня к нижнему через явные контракты.
- Core не зависит от Renderer, Physics, Editor, AI или игровых жанров.
- Core зависит только от Platform.Contracts; он не зависит от OS-specific Platform.Host implementation.
- Platform.Host реализует Platform.Contracts и может зависеть от Core diagnostics/jobs; contracts package остаётся dependency-free.
- Runtime не зависит от Editor UI.
- Editor использует Engine Host только через опубликованный IPC/API contract.
- AI и Project Intelligence используют разрешённые Tools/Commands, а не изменяют внутренние структуры модулей напрямую.
- Backend SDK (bgfx, Box2D, Jolt, miniaudio) изолированы за Forge API и не выходят в пользовательский C# SDK.
- Циклические зависимости запрещены.
- Зависимости объявляются явно; скрытые глобальные service locator зависимости запрещены.
- Модуль владеет своими изменяемыми данными и предоставляет доступ через контракт.
- Межмодульные операции, затрагивающие несколько владельцев данных, оформляются командами/транзакциями.
- Никакой модуль не должен требовать загрузки Editor для работы Game Runtime.

## 3. Карта слоёв

| Слой | Примеры | Может зависеть от |
|---|---|---|
| Foundation | Core, Platform, Diagnostics, Serialization | OS abstraction / approved third-party |
| Engine services | ECS, Resources, Scene, Job System, Events | Foundation |
| Domain services | Renderer, Physics, Audio, Input, Animation, UI | Foundation, Engine services, backend adapters |
| Runtime | Engine Host, Game Runtime, C# Runtime | Engine services, Domain services |
| Editor | Scene Editor, Inspector, Asset Browser, Profiler | Editor framework, IPC contracts, SDK |
| Intelligence | Project Intelligence, AI Core, Agents | Tools, Commands, public SDK, IPC |
| Extensions | Plugins, Templates, Importers | Plugin SDK / extension contracts only |

Таблица задаёт направление архитектуры, а не обязательную структуру каталогов или сборочных файлов.

## 4. Module contract

Каждый модуль до реализации обязан иметь паспорт со следующими полями:

- stable_module_id;
- display_name;
- execution_boundary;
- process_role;
- purpose;
- owner_responsibility;
- in_scope / out_of_scope;
- public_api;
- internal_implementation;
- required_dependencies;
- optional_dependencies;
- provided_services;
- owned_data;
- lifecycle;
- thread_affinity;
- error_model;
- configuration;
- serialization_and_migration;
- permissions_and_trust;
- performance_budget;
- diagnostics;
- tests;
- compatibility_policy;
- acceptance_criteria.

Сводная логическая поверхность и ownership каждого зарегистрированного модуля ведётся в [Module API Contract Matrix](Module-API-Contract-Matrix.md). Матрица не заменяет подробный паспорт: точные signatures, parameter/result schemas, error codes and lifecycle details должны быть закреплены в module specification/API reference до статуса Ready.

Изменение публичного контракта требует обновления спецификации и ADR, если затронута архитектурная граница.

## 5. Lifecycle

Модули используют единый управляемый lifecycle:

1. Discovered — модуль обнаружен и его metadata прочитана.
2. Validated — версия, зависимости, capabilities и конфигурация проверены.
3. Prepared — ресурсы и сервисы подготовлены без публикации частично готового состояния.
4. Started — модуль готов принимать запросы.
5. Quiescing — новые операции запрещены, текущие завершаются или отменяются.
6. Stopped — потоки, callbacks и ресурсы корректно остановлены.
7. Disposed — ресурсы освобождены, handles инвалидированы.

Если старт одного обязательного модуля завершается ошибкой, Engine Host не публикует частично работоспособное состояние: выполняется rollback уже подготовленных модулей в обратном порядке.

Опциональный модуль может перейти в Degraded/Unavailable, если его отсутствие не нарушает обязательные инварианты. Возможности должны объявляться через capabilities, а не определяться попыткой вызвать отсутствующий backend.

## 6. Dependency resolution

- Зависимость указывает stable_module_id и совместимый диапазон версий.
- Для одного запуска выбирается одна согласованная версия контракта модуля.
- Module registry requires globally unique stable_module_id values; duplicates are a validation error.
- Module IDs use lowercase dot-separated segments after `forge.`; empty segments, trailing separators and non-canonical IDs are rejected.
- Module specification paths are repository-relative; absolute paths, traversal segments and missing files are rejected by semantic validation.
- Разрешение зависимостей выполняется до запуска.
- Отсутствующая обязательная зависимость — ошибка запуска с диагностикой цепочки зависимостей.
- Необязательная зависимость проверяется через capability negotiation.
- Цикл dependency graph — ошибка валидации; JSON Schema shape validation is followed by semantic graph validation.
- Порядок запуска вычисляется топологической сортировкой.
- Порядок остановки — обратный порядку запуска.
- Runtime dependency graph сохраняется в диагностике проекта.

### 6.1 Process role and dependency mode validation

`execution_boundary` describes the broad hosting boundary; it is not sufficient to distinguish multiple worker processes. Every registered module therefore also declares `process_role`:

- `null` for reusable libraries with no fixed process owner;
- `engine_host`, `editor`, `build_worker`, `asset_worker`, `ai_worker`, or `plugin_host` for process-hosted modules.

Dependency mode is valid only when it matches the actual roles:
- `in_process` is allowed when the provider is a reusable library (`process_role: null`) or both modules have the same non-null `process_role`;
- `ipc` is required when both modules have different non-null process roles;
- a process-hosted module may not declare an `in_process` dependency on a module owned by a different process role;
- a reusable library may not depend on a process-hosted module, because that would invert the process boundary.

This distinction is mandatory for Build Worker and Asset Worker: both have `execution_boundary: worker_process`, but their `process_role` values differ, so their contract is IPC-only. Registry semantic validation enforces these rules in addition to JSON Schema validation.

## 7. API and data ownership

- Public API минимален и документирован.
- Internal API не используется внешними модулями.
- Долгоживущие данные имеют одного определённого владельца.
- Передача владения ресурсом должна быть явной.
- Не передавать STL/C++ object layout через Native ABI.
- Не возвращать указатели на внутренние коллекции или компоненты ECS.
- Handles проверяют тип, поколение и срок жизни.
- Async API имеет cancellation, timeout и определённую семантику завершения.
- Публичные события версионируются и не раскрывают внутреннюю реализацию.
- UI не должен синхронно ждать длительную операцию Engine Host.

## 8. Failure isolation

- Ошибка необязательного модуля не должна автоматически останавливать весь Engine Host.
- Ошибка критического модуля переводит Engine Host в диагностируемое безопасное состояние.
- Backend loss (например, GPU device loss или audio device loss) обрабатывается модулем-владельцем и публикуется как состояние/capability change.
- Исключения не пересекают C ABI или IPC границы.
- Повторный запуск разрешён только после cleanup/rollback и проверки состояния.
- Все отказы имеют стабильный machine-readable code и diagnostic_id.

## 9. Versioning and compatibility

- Контракт модуля использует SemVer.
- MAJOR: несовместимое изменение API, данных или lifecycle.
- MINOR: обратно совместимое расширение.
- PATCH: исправление без изменения контракта.
- Serialized data имеет отдельный schema_version и migration chain.
- Plugin SDK version и IPC protocol version версионируются отдельно от engine version.
- При запуске проверяются engine, module, plugin SDK и data schema compatibility.
- Миграция данных выполняется на копии/в транзакции; исходник сохраняется до успешной проверки.

## 10. Observability

Каждый модуль публикует:
- module_id/version/state;
- start/stop duration;
- active operation count;
- memory/resource counters, если применимо;
- diagnostic events;
- dependency/capability state;
- last failure and diagnostic_id.

Диагностика не должна раскрывать секреты, API keys, приватные данные проекта или содержимое файлов без необходимости.

## 11. Testing requirements

Для каждого модуля обязательны:
- contract tests публичного API;
- lifecycle tests (normal, failure, repeated start/stop);
- dependency validation tests;
- error/timeout/cancellation tests;
- serialization/migration tests, если модуль владеет данными;
- thread-safety tests для заявленных concurrency guarantees;
- integration tests с реальными соседними контрактами;
- performance baseline и regression tests для критических путей.

Тесты должны проверять поведение контракта, а не внутреннюю структуру реализации.

## 12. Acceptance criteria

Модуль считается готовым только если:
1. паспорт и спецификация актуальны;
2. публичные API и зависимости зафиксированы;
3. нет циклических зависимостей;
4. lifecycle rollback проверен;
5. ошибки диагностируемы;
6. контрактные и интеграционные тесты проходят;
7. производительность измерена на reference workload;
8. документация, примеры и release notes обновлены;
9. known limitations зарегистрированы.

## 13. Открытые вопросы

- Точная физическая гранулярность CMake targets и .NET assemblies будет подтверждена build graph prototype.
- Горячая перезагрузка внутренних модулей не входит в baseline; для неё требуется отдельный lifecycle и safety review.
- Динамическая загрузка native modules не является обязательной: расширяемость внешнего кода обеспечивается process-isolated Plugin SDK.
