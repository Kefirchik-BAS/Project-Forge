# Project Forge

**Project Forge** — универсальный игровой движок и редактор для создания 2D-, 2.5D- и 3D-игр.

Главная цель проекта — предоставить единое, понятное рабочее пространство, в котором начинающий пользователь сможет создавать игры визуальными инструментами и с помощью ИИ, а опытный разработчик получит доступ к C# и расширяемой архитектуре.

> **Текущий статус (23.12.2026):** Native Core, Platform.Host, EngineHost и базовый ECS реализованы. Desktop Editor shell собирается на Windows и Linux. Редактор поддерживает создание/открытие/сохранение проектов, список недавних проектов, иерархию сцены, выбор/переименование/удаление объектов, инспектор Transform2D и импорт PNG/JPEG спрайтов. Run Preview запускает native EngineHost/ECS World, передаёт туда UUID, Transform2D и Sprite2D, а отдельное окно показывает снимки состояния native ECS средствами Avalonia. Это пока не native renderer backend. 2D viewport поддерживает zoom around cursor, middle-button pan, Fit All, camera-aware grid, корректный hit testing и горячие клавиши. Русский язык — по умолчанию, английский доступен в настройках. Avalonia 12.2.2 остаётся кандидатной зависимостью; проверка архивов и полного транзитивного состава обязательна перед релизом.

## Принципы проекта

- Сначала работающий и проверяемый результат, затем расширение возможностей.
- Windows — первая целевая платформа.
- 2D — первый полноценный игровой конвейер; архитектура с самого начала учитывает 2.5D и 3D.
- C# — единственный основной пользовательский язык игровых скриптов.
- Визуальное программирование и ИИ — обязательные части продукта, а не внешние дополнения.
- ИИ работает через разрешённые инструменты движка, проверку изменений и транзакции с откатом.
- Плагины изолируются от редактора и игрового процесса.
- Проекты и библиотека расширений должны работать локально без обязательного облака.
- Значимые функции сопровождаются проверками, соответствующими их рискам; тестовая инфраструктура не должна подменять разработку продукта.

## Запуск редактора

Требуется .NET 10 SDK. Из корня репозитория запусти:

```powershell
pwsh -File scripts/run-editor.ps1
```

Либо напрямую:

```powershell
dotnet run --project editor/ProjectForge.Editor/ProjectForge.Editor.csproj --configuration Release
```

## Управление 2D viewport

- «Спрайты» в панели проекта — выбор существующего изображения, назначение объекту или создание нового; в инспекторе можно снять ссылку, не удаляя ресурс.
- Поле «Поиск объектов» в иерархии — фильтрация списка по имени (не влияет на игровую сцену).
- Колесо мыши — масштабирование вокруг курсора.
- Средняя кнопка мыши — перемещение камеры.
- «Вписать всё» или `F` — показать все объекты сцены.
- `Ctrl+S` — сохранить проект; `Ctrl+O` — открыть проект; `Ctrl+N` — создать проект.
- `Delete` — удалить выбранный объект; `Escape` — снять выделение.

## Разработка и сборка

- [Журнал M1 — инфраструктура сборки](docs/Build/M1-Build-Infrastructure-Implementation.md)
- [Журнал M2 — Native Core и Platform](docs/Build/M2-Core-Platform-Implementation.md)
- [Журнал M3 — ECS и World](docs/Build/M3-ECS-Implementation.md)
- [Правила и структура тестирования](tests/README.md)
- [Схема build manifest](docs/Build/schemas/build-manifest.schema.json)
- [Проверка build manifest и SHA-256 артефактов](scripts/verify-build-manifest.ps1)
- [Автоматический schema/semantic/dependency validator](tools/validation/validate_schemas.py)
- [Проверка происхождения и hash lock CI-инструментов](docs/Build/Validation-Toolchain-Provenance.md)
- [Реестр сторонних зависимостей](third_party/manifest.json)
- [Правила допуска сторонних компонентов](third_party/README.md)
- Локальная диагностика: ` .\scripts\doctor.ps1`
- Сборка и smoke tests: ` .\scripts\build.ps1`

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
3. Первый рабочий Editor shell и создание/открытие проектов.
4. Редактор сцены, иерархия, инспектор и базовая навигация viewport — первый вертикальный срез готов.
5. Native renderer backend и полноценный запускаемый 2D runtime — в работе.
6. Ресурсы, анимация, физика и аудио.
7. Визуальное программирование и Project Intelligence.
8. AI Studio, плагины, 2.5D/3D и экспорт.

## Важное правило

TDD 1.2 утверждён, владелец отдельно разрешил начало реализации (OD-009/OD-010). Работа ведётся в feature branches; архитектурные изменения фиксируются в документации и, если затрагивают принятые решения, в ADR.

## Репозиторий

https://github.com/Kefirchik-BAS/Project-Forge
