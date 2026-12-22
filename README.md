# Project Forge

**Project Forge** — универсальный игровой движок и редактор для создания 2D-, 2.5D- и 3D-игр.

Главная цель проекта — предоставить единое, понятное рабочее пространство, в котором начинающий пользователь сможет создавать игры визуальными инструментами и с помощью ИИ, а опытный разработчик получит доступ к C# и расширяемой архитектуре.

> **Текущий статус:** документационная база TDD 1.2 утверждена. M1 build infrastructure прошла Windows CI; локальная проверка на Windows 11 владельца ещё ожидается. M2: Native Core/Platform, FrameAllocator, C ABI header, error mapping and Forge_GetApiVersion и thread-local diagnostics прошли Windows CI run #431 (6/6 CTest). Игровые функции, ECS, renderer, Editor и runtime ещё не реализованы.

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


**Current M2 work:** Native Core now has an initial journaled command/transaction manager with bounded serialized command and rollback payloads, flush-before-advance semantics and reverse-order rollback. This slice passed Windows CI run #475 (CTest 7/7); durable file-backed journal/recovery remains the next step.


**Journal codec:** FJNL v1 framing, CRC-32 validation and torn-tail detection are implemented in Native Core and passed Windows CI run #489 (CTest 8/8). Durable file-backed storage and startup recovery remain the next work.


**Recovery planning:** Native Core can now classify decoded journal histories as committed, rolled back, requiring rollback or requiring inspection. The planner passed Windows CI run #507 (CTest 9/9); file-backed storage and recovery execution remain future work.


**Platform contracts:** normalized project-relative paths and a root-scoped filesystem interface now exist in Platform.Contracts. Path traversal, Windows device paths and contract tests passed Windows CI run #523 (CTest 11/11). Production Host-side filesystem and handle-level symlink/reparse checks remain the next step.


**Windows Host filesystem:** a root-scoped handle-relative adapter now implements bounded reads, atomic replacement, durable append, directory operations and bounded enumeration. Reparse-point and hard-link escape tests passed Windows CI run #554 (CTest 12/12). POSIX Host support remains future work.
