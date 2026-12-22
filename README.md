# Project Forge

**Project Forge** — универсальный игровой движок и редактор для создания 2D-, 2.5D- и 3D-игр.

Главная цель проекта — предоставить единое, понятное рабочее пространство, в котором начинающий пользователь сможет создавать игры визуальными инструментами и с помощью ИИ, а опытный разработчик получит доступ к C# и расширяемой архитектуре.

> **Текущий статус (22.12.2026):** M2 Native Core/Platform и начальный EngineHost bootstrap реализованы. Windows 2022 и Ubuntu 24.04 CI run #704 прошли CTest 16/16 на каждой платформе, schema/semantic validation и managed .NET 10 smoke. Реализованы Windows/Linux sandbox filesystem, durable transaction journal и recovery executor. Локальная чистая сборка на Windows 11 владельца ещё ожидается. ECS, renderer, physics, Editor и игровой runtime пока не реализованы.

## Принципы проекта

- Сначала работающий и проверяемый результат, затем расширение возможностей.
- Windows — первая целевая платформа.
- 2D — первый полноценный игровой конвейер; архитектура с самого начала учитывает 2.5D и 3D.
- C# — единственный основной пользовательский язык игровых скриптов.
- Визуальное программирование и ИИ — обязательные части продукта, а не внешние дополнения.
- ИИ работает через разрешённые инструменты движка, проверку изменений и транзакции с откатом.
- Плагины изолируются от редактора и игрового процесса.
- Проекты и библиотека расширений должны работать локально без обязательного облака.
- Каждая значимая функция сопровождается автоматическими тестами и критериями приёмки.

## Разработка и сборка

- [Журнал M1 — инфраструктура сборки](docs/Build/M1-Build-Infrastructure-Implementation.md)
- [Журнал M2 — Native Core и Platform](docs/Build/M2-Core-Platform-Implementation.md)
- [Правила и структура тестирования](tests/README.md)
- [Схема build manifest](docs/Build/schemas/build-manifest.schema.json)
- [Проверка build manifest и SHA-256 артефактов](scripts/verify-build-manifest.ps1)
- [Автоматический schema/semantic/dependency validator](tools/validation/validate_schemas.py)
- [Проверка происхождения и hash lock CI-инструментов](docs/Build/Validation-Toolchain-Provenance.md)
- [Реестр сторонних зависимостей](third_party/manifest.json)
- [Правила допуска сторонних компонентов](third_party/README.md)
- Локальная диагностика: `.\scripts\doctor.ps1`
- Сборка и smoke tests: `.\scripts\build.ps1`

## Документация

- [История изменений](CHANGELOG.md)

- [Технический дизайн TDD 1.2](docs/TDD/TDD-1.2.md)
- [Пакет согласования TDD 1.2](docs/TDD/TDD-1.2-Approval-Package.md)
- [Реестр архитектурных решений](docs/ADR/README.md)
- [Текущий статус проекта](docs/PROJECT-STATUS.md)
- [Статус и каталог документации](docs/README.md)
- [Матрица тестирования миграций форматов](docs/DataFormats/Migration-Test-Matrix.md)
- [Каталог семантической валидации](docs/Testing/Semantic-Validation-Catalog.md)
- [Спецификация модульной системы](docs/Architecture/Module-System-Specification.md)
- [Реестр 22 модулей и их зависимостей](docs/Architecture/Module-Registry-and-Contract-Matrix.md)
- [Машиночитаемый реестр модулей](docs/Architecture/module-registry.json)
- [Стандарт разработки и комментариев функций](docs/Development/Development-Workflow-and-Code-Documentation-Standard.md)
- [Отчёт перекрёстного аудита](docs/Architecture/Documentation-Audit-Report.md)
- [Требования к изоляции плагинов по платформам](docs/Security/Platform-Sandbox-Matrix.md)
- [Решения, требующие владельца проекта](docs/Decisions/Owner-Decisions.md)

## Этапы

1. Завершение технических спецификаций и архитектурных решений.
2. Инфраструктура сборки и автоматических проверок.
3. Минимальный работающий редактор и игровой runtime.
4. Полноценный 2D-конвейер.
5. Инструменты сцен, ресурсов, анимации, физики и аудио.
6. Визуальное программирование и Project Intelligence.
7. AI Studio и изолированные плагины.
8. 2.5D/3D, экспорт и расширение платформ.
9. Стабилизация, безопасность, документация и релиз.

## Важное правило

Документационная база TDD 1.2 утверждена, а владелец отдельно разрешил начало реализации (OD-009/OD-010). Работа ведётся в feature branches; архитектурные изменения фиксируются в документации и, если затрагивают принятые решения, в ADR.

## Репозиторий

https://github.com/Kefirchik-BAS/Project-Forge


## M2 implementation snapshot — 22 December 2026

- **Native Core:** typed Result/Error, UUIDv7, bounded Logger, lifecycle/event/job systems, allocators, fixed-step scheduler, transaction manager, FJNL v1 codec, recovery planner, command factory registry and recovery executor.
- **Platform:** root-scoped filesystem contracts; Windows handle-relative and Linux descriptor-relative sandbox adapters; durable file-backed transaction journal. macOS/BSD adapters, async filesystem facade and file watcher remain pending.
- **EngineHost:** startup recovery before module activation; static dependency-aware ModuleManager with deterministic start and reverse shutdown. Dynamic registry loading, IPC and child-process supervision remain pending.
- **Native ABI:** C11/C++20 ABI 1.0 header; currently implemented functions are GetApiVersion, GetLastError, GetDiagnosticId, Initialize, Shutdown and GetEngineState. World, scene, entity, component, rendering and async-operation exports remain declarations only. The shared forge_abi DLL/.so and .NET 10 source-generated P/Invoke lifecycle smoke are implemented and CI-verified.

**Verified CI:** Windows 2022 and Ubuntu 24.04 run #704 passed 16/16 CTest targets on both platforms, 12 schemas, 102 offline refs, 163 fixtures, 11 semantic validator tests and the managed .NET 10 smoke probe. Windows build manifest and artifact hashes passed.

**Still ahead:** dynamic module registry loading, IPC/process supervision, macOS/BSD filesystem hosts, then ECS, renderer, physics, audio, input, editor and playable runtime. The managed interop work is currently a tested bootstrap probe, not the full game scripting runtime.
