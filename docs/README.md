# Документация Project Forge

## Текущий статус

| Документ | Статус | Назначение |
|---|---|---|
| TDD 1.2 | Draft / baseline | Общая архитектура, системные границы, технические решения и план |
| TDD 1.2 Owner Review Package | Approved; implementation separately authorized | Зафиксированы OD-009/OD-010 и последующий M1 progress |
| ADR register | Initial | Реестр принятых архитектурных решений |
| Architecture Specification | Draft 1.0 | Процессы, границы модулей, IPC, запуск и отказоустойчивость |
| Module System Specification | Draft 1.0 | Границы модулей, зависимости, lifecycle, ownership и совместимость |
| Module Registry and Contract Matrix | Draft 1.0 | Реестр модулей, зависимости и готовность контрактов |
| Machine-readable Module Registry | Draft 1.0 | JSON registry and dependency graph for future automated checks |
| Development Workflow Standard | Draft 1.0 | Комментарии функций, Definition of Done, work log и правила изменений |
| Project Status | Active | Готовое, текущая работа, планы, блокеры и история работ |
| Native ABI Specification | Draft 1.0 | C ABI types, handles, errors, ownership and thread affinity |
| Native ABI Function Catalog | Draft 0.1.0 | Proposed exact C declarations, result codes, struct layouts and lifetime semantics |
| IPC Protocol Specification | Draft 1.0 | Handshake, envelopes, errors, cancellation and binary transfer |
| IPC Message Catalog | Draft 0.1.0 | Canonical session/request/operation/transfer messages and command namespace |
| IPC Message Payload Schemas | Draft 0.1.0 | Draft 2020-12 `$defs` for session, request/response, events, operations and transfer messages |
| IPC Command Argument Schemas | Draft 0.1.0 | Draft 2020-12 `$defs` for all 31 initial IPC commands |
| IPC Command Result Schemas | Draft 0.1.0 | Draft 2020-12 final-result `$defs` for all 31 initial IPC commands |
| Native Core Specification | Draft 1.0 | Жизненный цикл, память, потоки, события, C ABI |
| Engine Host Specification | Draft 0.1.0 | Process lifecycle, module composition, IPC sessions, runtime modes and recovery |
| Platform Specification | Draft 1.0 | OS abstraction, filesystem, window/surface and capabilities |
| Resource Management Specification | Draft 1.0 | Resource identity, handles, async loading, streaming and cache |
| Animation Specification | Draft 1.0 | Sprite/skeletal animation, state machines, blending and events |
| Serialization and Migration Specification | Draft 1.0 | Schema validation, migration, atomic save and recovery |
| Migration Test Matrix | Draft 0.1 | Migration fixture scenarios, rollback, recovery and release acceptance |
| Semantic Validation Catalog | Implemented / CI-enforced | Nine deterministic semantic rules, fixtures and maintained offline validator |
| Managed Runtime Specification | Draft 1.0 | .NET hosting, C# SDK, загрузка сборок, отладка |
| Managed Game SDK Specification | Draft 0.2 | Entity/Behaviour primary API, advanced ECS API and lifecycle contracts |
| Renderer Specification | Draft 1.0 | bgfx backend, render graph, ресурсы, шейдеры |
| Physics Specification | Draft 1.0 | Box2D, Jolt, общие контракты физики |
| ECS Specification | Draft 1.0 | Entity, Component, System, World, queries |
| Scene Format Specification | Draft 1.0 | Схемы сцен, prefab, UUID, миграции |
| Audio Specification | Draft 1.0 | Runtime audio, mixer, streaming, device recovery |
| Input Specification | Draft 1.0 | Actions, bindings, devices, focus and remapping |
| In-Game UI Specification | Draft 1.0 | UI создаваемых игр; отдельно от Avalonia Editor UI |
| Coordinate System | Draft 1.0 | Единая система координат и физические единицы |
| Documentation Audit Report | Cross-document baseline review complete | Исправления, подтверждения и оставшиеся implementation/owner gates |
| Asset Pipeline Specification | Draft 1.0 | Импорт, обработка, метаданные, кэш |
| Visual Logic Specification | Draft 1.0 | Типы узлов, граф, IR, исполнение и отладка |
| Plugin SDK Specification | Draft 1.0 | Манифесты, изоляция, IPC, разрешения |
| AI Agent Protocol | Draft 1.0 | Контракты инструментов, контекст, лимиты, подтверждения |
| AI Tool Catalog | Draft 1.0 | Permission tier, side effects and execution boundary for every AI tool |
| Project Intelligence Specification | Draft 1.0 | Анализ, диагностика, планирование и безопасное применение изменений |
| UX Specification | Draft 1.0 | Режимы интерфейса, рабочие пространства, доступность |
| Editor Module Specification | Draft 0.1.0 | Editor process lifecycle, state ownership, commands, Build Supervisor, diagnostics and acceptance |
| Testing Specification | Draft 1.0 | Автоматические и ручные проверки, регрессии |
| Security Specification | Draft 1.0 | Модель угроз, sandbox, права, секреты, аудит |
| Platform Sandbox Matrix | Draft | Platform-specific sandbox requirements and release gates; not yet implemented |
| Build Specification | Draft 1.0 | Компиляторы, профили сборки, упаковка и релизы |
| Dependency Inventory | Initial | Кандидаты зависимостей, лицензии, происхождение и lock policy |
| Owner Decisions Register | Open | Только продуктовые решения, требующие владельца проекта |

## Управление проектом

- [Текущий статус проекта](PROJECT-STATUS.md)
- [История изменений](../CHANGELOG.md)
- [Модульная система](Architecture/Module-System-Specification.md)
- [Реестр модулей и матрица контрактов](Architecture/Module-Registry-and-Contract-Matrix.md)
- [Машиночитаемый реестр модулей](Architecture/module-registry.json) (включает `process_role` для точной идентификации процессов)
- [JSON Schema реестра модулей](Architecture/schemas/module-registry.schema.json)
- [Стандарт разработки и документирования функций](Development/Development-Workflow-and-Code-Documentation-Standard.md)
- [Каталог AI-инструментов и уровней доступа](AI/AI-Tool-Catalog.md)
- [Спецификация Editor Module](Modules/Editor-Specification.md)
- [Спецификация Engine Host Module](Modules/Engine-Host-Specification.md)
- [Спецификация публичного C# Game SDK](API/Managed-Game-SDK-Specification.md)
- [Каталог функций Native ABI](API/Native-ABI-Function-Catalog.md)
- [Каталог сообщений IPC](API/IPC-Message-Catalog.md)

## Что означает Draft

Документы прошли структурный обзор и несколько циклов перекрёстной сверки ключевых границ (модули, Native ABI, IPC, Managed SDK/ECS/Physics, сериализация и sandbox-политики). Основные machine-readable schemas и fixture manifest опубликованы. До implementation approval остаётся явное согласование владельцем. Authoritative Draft 2020-12 schema-stage validation завершена; отдельная проверка semantic rules и migration execution остаётся implementation-stage work. Публичные API surfaces и Draft signatures описаны; окончательная signature freeze, compiler/API analyzer, contract tests, dependency lock и clean-build выполняются после разрешения на реализацию, до соответствующих стабильных релизов. Прототипные проверки выполняются только после разрешения на реализацию.

**Ни один документ не является подтверждением реализованной или протестированной функции.** Код не начинается до отдельного согласования документации владельцем продукта.

## Machine-readable schemas

JSON Schema Draft 2020-12 распределены по каталогам согласно владельцу контракта:

- `docs/DataFormats/schemas/`: `forgeproj.schema.json`, `forgeScene.schema.json`, `forgePrefab.schema.json`, `forgeGraph.schema.json`.
- `docs/API/schemas/`: `ipc-envelope.schema.json`, `ipc-error.schema.json`, `ipc-message-payloads.schema.json`, `ipc-command-arguments.schema.json`, `ipc-command-results.schema.json`.
- `docs/Architecture/schemas/`: `module-registry.schema.json`.

Схемы являются нормативным описанием структуры данных. Текстовые примеры в спецификациях не заменяют эти схемы. Все 10 схем прошли Draft 2020-12 metaschema validation; все 101 `$ref` разрешаются. Windows CI run #47 подтвердил 156 fixtures (95 schema-pass, 52 schema-fail, 9 semantic-negative), 22-module registry и четыре validator unit tests. Migration execution tests остаются отдельным будущим gate.

Положительные и отрицательные структурные/семантические fixtures: [Schema Validation Fixtures](../tests/Contract/SchemaFixtures/fixtures.json) (161 cases: 96 schema-pass, 53 schema-fail, 12 semantic-fail; schema and named semantic expectations pass in Windows CI run #82).

## Правила документации

1. Документы должны описывать наблюдаемое поведение и проверяемые контракты, а не только намерения.
2. У каждого модуля фиксируются ответственность, входы/выходы, зависимости, ошибки, ограничения, производительность, тесты и критерии приёмки.
3. Все внешние зависимости проходят проверку лицензии, происхождения, активности проекта и совместимости.
4. Версии библиотек фиксируются в едином dependency manifest/lock-файле после проверки совместной сборки.
5. Архитектурные изменения оформляются ADR.
6. Неизвестные параметры обозначаются явно. Предположения нельзя выдавать за проверенные факты.
7. Изменения файлов проекта выполняются с историей Git и возможностью возврата к предыдущему состоянию.

## Maintained validation tools

- [Schema and semantic validator](../tools/validation/validate_schemas.py)
- [Hash-locked CI validation dependencies and provenance](Build/Validation-Toolchain-Provenance.md)
- [Semantic validator unit tests](../tests/Contract/SchemaValidation/test_semantic_validation.py)
- [Third-party dependency manifest](../third_party/manifest.json)
- [Third-party manifest schema](../third_party/manifest.schema.json)
- [Third-party component admission policy](../third_party/README.md)

## Принцип версионирования

- TDD 1.2 — текущая проектная базовая версия.
- Изменения, меняющие публичные контракты или принятые архитектурные границы, требуют новой версии документа и/или ADR.
- Исправления формулировок и уточнения без изменения поведения могут вноситься без повышения основной версии.
